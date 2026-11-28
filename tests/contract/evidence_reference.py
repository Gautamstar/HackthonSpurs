"""Validate a hand-reviewed Track 2 evidence reference manifest and exact original bytes."""
import argparse
from datetime import date
from hashlib import sha256
import json
from pathlib import Path
import re
from urllib.parse import urlsplit

from evidence_reference_rules import ContractError, fields, is_text, locator, require


FORMATS = {"pdf", "png", "jpeg", "xlsx", "html"}
RELEVANCE = {"matching_line", "different_line", "unconfirmed", "irrelevant"}
CASE_KEYS = {"productId", "lineId", "partId", "lotId", "supplierId"}
LINE_KEYS = {"productId", "lineId", "partId"}
SUPPLY_KEYS = {"partId", "lotId", "supplierId"}
STATUSES = {"supports", "conflict", "absent", "unreadable", "unknown", "not_applicable"}


def filename(source):
    """Return whether the source file name is a safe basename with the curated format's extension."""
    name, kind = source["fileName"], source["format"]
    extensions = {".jpg", ".jpeg"} if kind == "jpeg" else {"." + kind}
    return (is_text(name) and re.fullmatch(r'[^\\/:*?"<>|\x00-\x1f]+', name) is not None
            and name == name.strip() and Path(name).suffix.lower() in extensions)


def classify(source, case):
    """Verify relevance from reviewed join keys without treating document type as relevance."""
    join, relevance = source["join"], source["relevance"]
    require(isinstance(relevance, str) and relevance in RELEVANCE, "Unknown relevance")
    if join is None:
        require(relevance in {"irrelevant", "unconfirmed"}, "Joined source has no join evidence")
        return
    require(relevance != "irrelevant" and fields(join, {"keys", "locator", "quote"}) and is_text(join["quote"]),
            "Invalid join citation")
    keys = join["keys"]
    require(isinstance(keys, dict) and keys and keys.keys() <= CASE_KEYS and all(is_text(v) for v in keys.values()),
            "Invalid join keys")
    locator(join["locator"], source["format"])
    mismatched = any(case[key] is not None and value != case[key] for key, value in keys.items())
    matched = {key for key, value in keys.items() if value == case[key]}
    expected = ("different_line" if mismatched else "matching_line"
                if LINE_KEYS <= matched or SUPPLY_KEYS <= matched else "unconfirmed")
    require(relevance == expected, "Relevance does not match the reviewed join keys")


def check_source(source, case, original_bytes):
    """Verify source metadata, local origin, byte hash and the case join against original_bytes(name)."""
    required = {"fileName", "sha256", "format", "documentType", "relevance", "join"}
    require(fields(source, required, {"snapshot"}) and isinstance(source["format"], str)
            and source["format"] in FORMATS and filename(source) and is_text(source["documentType"]),
            "Invalid source metadata")
    digest = source["sha256"]
    require(isinstance(digest, str) and re.fullmatch(r"[0-9a-f]{64}", digest), "Invalid SHA-256 syntax")
    require(sha256(original_bytes(source["fileName"])).hexdigest() == digest, "Original SHA-256 mismatch")
    if source["format"] == "html":
        snap = source.get("snapshot")
        require(fields(snap, {"url", "observedOn"}) and is_text(snap["url"]) and is_text(snap["observedOn"]),
                "A web snapshot requires a source URL and observation date")
        url = urlsplit(snap["url"])
        require(url.scheme in {"https", "http"} and url.hostname and not url.username and not url.password,
                "Expected a web source URL without credentials")
        require(re.fullmatch(r"\d{4}-\d{2}-\d{2}", snap["observedOn"]), "Expected a calendar observation date")
        date.fromisoformat(snap["observedOn"])
    else:
        require("snapshot" not in source, "Only saved web sources have snapshot metadata")
    classify(source, case)


def reading(value):
    """Normalize an explicit {value, unit} observation to a hashable comparison token."""
    require(fields(value, {"value", "unit"}) and is_text(value["value"])
            and (value["unit"] is None or is_text(value["unit"])), "Expected a value and explicit unit or null")
    return value["value"], value["unit"]


def check_expectation(control, sources):
    """Verify a QA expectation and reject facts without joined, located and coherent evidence."""
    require(fields(control, {"id", "field", "status", "expected", "evidence", "reason"})
            and all(is_text(control[k]) for k in ("id", "field", "status", "reason"))
            and control["status"] in STATUSES and isinstance(control["evidence"], list) and control["evidence"],
            "Invalid expectation")
    status, expected, evidence = control["status"], control["expected"], control["evidence"]
    observed = {}
    for cite in evidence:
        require(fields(cite, {"source", "locator", "quote", "observed"}) and is_text(cite["source"])
                and cite["source"] in sources, "Invalid evidence source")
        source = sources[cite["source"]]
        require(status == "not_applicable" or source["relevance"] == "matching_line",
                "Evidence is not joined to the expected line")
        locator(cite["locator"], source["format"])
        require(cite["quote"] is None or is_text(cite["quote"]), "Evidence quote must be text or null")
        if status in {"supports", "conflict", "unknown"}:
            require(is_text(cite["quote"]), "Readable support, conflict or explicit unknown requires a quote")
        if status in {"supports", "conflict"}:
            position = (source["sha256"], json.dumps(cite["locator"], sort_keys=True))
            require(position not in observed, "Repeated evidence location")
            observed[position] = reading(cite["observed"])
        else:
            require(cite["observed"] is None, "Abstentions cannot include an observed value")
    values = set(observed.values())
    if status == "supports":
        require(values == {reading(expected)}, "Support must match the expected value and unit")
    else:
        require(expected is None, "A conflict or abstention cannot resolve to an expected value")
        require(status != "conflict" or len(values) >= 2, "Conflict requires at least two different observed values")


def validate(manifest, original_bytes):
    """Check a reference manifest and call original_bytes(name) for its listed originals only."""
    require(fields(manifest, {"version", "case", "sources", "expectations"})
            and type(manifest["version"]) is int and manifest["version"] == 1, "Expected reference manifest v1")
    case, sources, controls = manifest["case"], manifest["sources"], manifest["expectations"]
    require(fields(case, CASE_KEYS) and all(is_text(case[key]) for key in LINE_KEYS)
            and all(case[key] is None or is_text(case[key]) for key in SUPPLY_KEYS), "Invalid case line")
    require(isinstance(sources, dict) and sources and all(is_text(key) for key in sources), "Invalid source list")
    require(isinstance(controls, list) and controls, "Expected at least one named control")
    names = set()
    for source in sources.values():
        check_source(source, case, original_bytes)
        name = source["fileName"].casefold()
        require(name not in names, "Duplicate source file")
        names.add(name)
    ids = set()
    for control in controls:
        check_expectation(control, sources)
        require(control["id"] not in ids, "Duplicate expectation ID")
        ids.add(control["id"])


def local_original(root, name):
    """Read a validated original basename without resolving outside the local root."""
    path = (root / name).resolve()
    require(path.parent == root, "Original resolves outside its designated root")
    return path.read_bytes()


def strict_object(pairs):
    """Reject duplicate JSON members rather than letting a second value hide the first."""
    value = dict(pairs)
    require(len(value) == len(pairs), "Duplicate JSON member")
    return value


def main():
    """Validate only the manifest and local originals named by the CLI; never fetch sources."""
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("manifest", type=Path)
    parser.add_argument("originals", type=Path)
    args = parser.parse_args()
    try:
        manifest = json.loads(args.manifest.read_text(encoding="utf-8"), object_pairs_hook=strict_object)
        root = args.originals.resolve()
        validate(manifest, lambda name: local_original(root, name))
    except (OSError, ValueError) as exc:
        # Suppress I/O/decoding diagnostics that could expose a private path or literal.
        message = str(exc) if isinstance(exc, ContractError) else "Could not read or decode the reference pack"
        parser.exit(1, f"Reference pack failed: {message}\n")
    print("Reference pack passed manifest and byte-hash checks.")


if __name__ == "__main__":
    main()

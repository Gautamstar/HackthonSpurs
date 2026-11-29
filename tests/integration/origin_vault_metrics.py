"""Derive literal/cited baseline comparisons from an independent synthetic answer key."""
import json
from pathlib import Path

ORACLE = Path(__file__).with_name("fixtures") / "origin_vault_oracle.json"
FIELD_NAMES = {"countryOfOrigin": "declaredOrigin", "supplierName": "supplier"}


def load_oracle():
    """Load the independently annotated expected sheet and page values."""
    return json.loads(ORACLE.read_text(encoding="utf-8"))


def workbook_fields(sheet):
    """Yield the exact populated cell and expected field pairs for each annotated physical data row."""
    for number, row in enumerate(sheet["rows"], sheet["rowStart"]):
        if row is None:
            continue
        populated = {}
        for index, (field, literal) in enumerate(zip(sheet["columns"], row, strict=True)):
            if literal is None:
                continue
            cell = f"{chr(65 + index)}{number}"
            normalized = sheet.get("normalizedOverrides", {}).get(cell, literal)
            populated[cell] = (field, literal, normalized)
        yield number, populated


def citation_index(assertions):
    """Index assertions by exact source sheets and cell addresses without altering them."""
    by_cell = {}
    for assertion in assertions:
        for evidence in assertion["evidence"]:
            locator = evidence["locator"]
            if locator["kind"] != "cells":
                continue
            if evidence["excerpt"] == assertion["rawValue"]:
                by_cell.setdefault((locator["sheet"], locator["range"]), []).append(assertion)
            if assertion["field"] == "quantity" and evidence["excerpt"] == assertion["unit"]:
                by_cell.setdefault((locator["sheet"], locator["range"]), []).append({
                    "field": "unit", "rawValue": evidence["excerpt"], "normalizedValue": assertion["unit"],
                    "status": assertion["status"],
                })
    return by_cell


def matches(item, field, literal, normalized):
    """Require literal, normalization and candidate state for the corresponding semantic field."""
    return (item["field"] == FIELD_NAMES.get(field, field) and item["rawValue"] == literal
            and item["normalizedValue"] == normalized
            and item["status"] == ("candidate" if normalized is not None else "unresolved"))


def measure_workbook(oracle, result, assertions):
    """Count workbook observations by exact A1 citation and preserve misses for reproduction."""
    raw = {(f["locator"]["sheet"], f["locator"]["range"]): f["text"] for f in result["fragments"]
           if f["locator"]["kind"] == "cells"}
    cited = citation_index(assertions)
    fields, raw_fields, candidate_fields, rows, full_raw, full_projection, any_projection = (0,) * 7
    missing = []
    to_review = []
    metadata_missing = []
    for name, sheet in oracle["sheets"].items():
        for cell, value in sheet.get("metadata", {}).items():
            if raw.get((name, cell)) != value:
                metadata_missing.append(f"{name}!{cell}")
        for number, row in workbook_fields(sheet):
            fields += len(row)
            rows += 1
            row_raw = row_projected = 0
            for cell, (field, literal, normalized) in row.items():
                if raw.get((name, cell)) == literal:
                    row_raw += 1
                else:
                    missing.append(f"{name}!{cell}")
                if any(matches(item, field, literal, normalized) for item in cited.get((name, cell), [])):
                    row_projected += 1
                else:
                    to_review.append(f"{name}!{cell}:{field}")
            raw_fields += row_raw
            candidate_fields += row_projected
            full_raw += row_raw == len(row)
            full_projection += row_projected == len(row)
            any_projection += row_projected > 0
    return dict(expectedRows=rows, expectedFields=fields, rawExactRows=full_raw,
                rawExactFields=raw_fields, rawMisses=missing, rawMetadataMisses=metadata_missing,
                fullyCitedCandidateRows=full_projection, rowsWithAnyCitedCandidate=any_projection,
                exactCitedCandidateFields=candidate_fields, candidateFieldMisses=to_review,
                emittedCandidateCount=len(assertions))


def measure_pdf(oracle, result, assertions):
    """Measure raw located PDF token availability and conservative same-row projection."""
    raw = {f["locator"]["page"]: f["text"] for f in result["fragments"] if f["locator"]["kind"] == "page"}
    expected = [literal for row in oracle["rows"] for literal in row["literals"]]
    misses, details = [], []
    complete_rows = 0
    for row in oracle["rows"]:
        page = row["page"]
        seen = raw.get(page, "")
        missing = [literal for literal in row["literals"] if literal.casefold() not in seen.casefold().split()]
        misses += [f"page {page}: {literal}" for literal in missing]
        complete_rows += not missing
        candidates = [dict(field=a["field"], rawValue=a["rawValue"], normalizedValue=a["normalizedValue"],
                           status=a["status"], rowContext=a.get("rowContext"))
                      for a in assertions if any(e["locator"] == {"kind": "page", "page": page}
                                                 for e in a["evidence"])]
        if not any(d["page"] == page for d in details):
            details.append(dict(page=page, candidates=candidates))
    return dict(expectedRows=len(oracle["rows"]), expectedFields=len(expected),
                rawPageTokenRows=complete_rows, rawPageTokens=len(expected) - len(misses), rawMisses=misses,
                croppedPageWarning=any(w.get("locator", {}).get("page") == 3
                                       and w["code"] not in ("ocr_record_boundaries_unverified",)
                                       for w in result["warnings"]),
                emittedCandidateCount=len(assertions), candidatePages=details)

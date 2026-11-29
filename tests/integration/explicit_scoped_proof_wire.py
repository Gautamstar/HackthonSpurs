"""Check actual isolated V2 requests and responses against the canonical exact-case contract."""
import json
from pathlib import Path
import subprocess

from explicit_scoped_proof_cases import case_path
from origin_vault_directory_cases import stack
from workspace_client import api_json

CHECK = r"""
$ErrorActionPreference='Stop'
$spec=Get-Content -Raw docs/api/openapi.json | ConvertFrom-Json -AsHashtable
$path=$spec.paths['/api/documents/{id}/proof-case']
$failures=@()
foreach($case in ([Console]::In.ReadToEnd() | ConvertFrom-Json -AsHashtable -Depth 100)){
    $op=$path[$case.method]
    $node=if($case.status -eq 0){$op.requestBody}else{$op.responses[[string]$case.status]}
    if($node.'$ref'){
        $parts=$node.'$ref'.Substring(2).Split('/')
        $node=$spec
        foreach($part in $parts){$node=$node[$part]}
    }
    $schema=$node.content[$case.media].schema
    if(!$schema){throw "Missing schema: $($case.label) $($case.status) $($case.media)"}
    $root=@{'$schema'='https://json-schema.org/draft/2020-12/schema';components=@{schemas=$spec.components.schemas};allOf=@($schema)}
    $body=ConvertTo-Json -InputObject $case.body -Depth 100 -Compress
    if(!(Test-Json -Json $body -Schema ($root | ConvertTo-Json -Depth 100 -Compress) -ErrorAction SilentlyContinue)){
        $failures += "$($case.label): $($case.method) $($case.status)"
    }
}
if($failures.Count -gt 0){throw ("Invalid live proof exchange(s): "+($failures -join ', '))}
"""


class CaseWire:
    """Collect synthetic case exchanges without recording session cookies or starting services."""

    def __init__(self):
        """Start an empty set of samples for the caller's isolated stack."""
        self.samples = []

    def capture(self, cookie, path, label, body=None, status=200, marked=True):
        """Call one exact route with its expected status; record only safe schema sample data."""
        method = "get" if body is None else "post"
        code, headers, result = api_json(stack.DocumentsAPI.base, path, body, cookie, method.upper(), marked=marked)
        if code != status or headers.get("Cache-Control") != "no-store":
            raise AssertionError(f"{label}: expected {status} and no-store, got {code} and {headers.get('Cache-Control')}")
        if code >= 400 and (result or {}).get("status") != code:
            raise AssertionError(f"{label}: problem status differs from HTTP response")
        media = headers.get("Content-Type", "").partition(";")[0].lower()
        self.samples.append(dict(method=method, label=label, status=code, media=media, body=result))
        if method == "post" and code == 200:
            self.samples.append(dict(method=method, label=label + " request", status=0, media="application/json", body=body))
        return result

    def probe_selectors(self, reader, admin, target, source):
        """Verify the runtime rejects partial, repeated or unknown query members and a missing request marker."""
        route = case_path(target)
        for suffix in ("&sourceDocumentId=" + source[0], "&projectionVersion=1", "&lineId=" + target[0]):
            invalid = self.capture(reader, route + suffix, "malformed selectors", status=400)
            assert invalid["code"] == "invalid_proof_case", invalid["code"]
        absent = case_path((target[0], target[1], "invented-unknown-row"))
        missing_row = self.capture(reader, absent, "missing exact row", status=404)
        assert missing_row["code"] == "observation_row_not_found", missing_row["code"]
        missing = self.capture(admin, route, "missing request marker", {}, 403, marked=False)
        assert missing["code"] == "workspace_request_required", missing["code"]
        malformed = self.capture(admin, route, "unknown caller actor", {"actorId": source[0]}, 400)
        assert malformed["code"] == "invalid_product_request", malformed["code"]
        large = self.capture(admin, route, "oversize request", {"reason": "x" * 16384}, 413)
        assert large["code"] == "product_body_too_large", large["code"]

    def validate(self):
        """Validate all sampled bodies against canonical schemas in a single PowerShell invocation."""
        if not self.samples:
            raise AssertionError("No proof-case exchanges were collected")
        result = subprocess.run(["pwsh", "-NoProfile", "-NonInteractive", "-Command", CHECK],
                                cwd=Path(__file__).resolve().parents[2], input=json.dumps(self.samples, ensure_ascii=True),
                                text=True, capture_output=True, timeout=60)
        if result.returncode:
            raise AssertionError(result.stderr)

"""Validate sampled live continuation exchanges against the canonical OpenAPI contract."""
import json
from pathlib import Path
import subprocess

ROOT = Path(__file__).resolve().parents[2]
CHECK = r"""
$ErrorActionPreference='Stop'
$spec=Get-Content -Raw docs/api/openapi.json | ConvertFrom-Json -AsHashtable
$route=$spec.paths['/api/workspace/continuation']
$bundle=[Console]::In.ReadToEnd() | ConvertFrom-Json -AsHashtable -Depth 100
$failures=@()
foreach($case in $bundle){
    $op=$route[$case.method]
    $node=$op.responses[[string]$case.status]
    if($node.'$ref'){
        $parts=$node.'$ref'.Substring(2).Split('/')
        $node=$spec
        foreach($part in $parts){$node=$node[$part]}
    }
    $schema=$node.content[$case.media].schema
    if(!$schema){throw "Missing schema for $($case.method) $($case.status) $($case.media)"}
    $root=@{'$schema'='https://json-schema.org/draft/2020-12/schema';components=@{schemas=$spec.components.schemas};allOf=@($schema)}
    $valid=Test-Json -Json (ConvertTo-Json -InputObject $case.body -Depth 100 -Compress) -Schema ($root | ConvertTo-Json -Depth 100 -Compress) -ErrorAction SilentlyContinue
    if(!$valid){$failures += $case.label}
}
if($failures.Count -gt 0){throw ("Invalid live response(s): "+($failures -join ', '))}
"""


def live_case(method, label, response):
    """Record only safe values from a synthetic response, excluding cookies and other headers."""
    status, headers, body = response
    media = headers.get("Content-Type", "").partition(";")[0].strip().lower()
    if headers.get("Cache-Control") != "no-store":
        raise AssertionError(f"Missing private cache policy for {label}")
    if status >= 400 and (body or {}).get("status") != status:
        raise AssertionError(f"Problem status differs from HTTP status for {label}")
    return {"method": method, "label": label, "status": status, "media": media, "body": body}


def validate_wire(cases):
    """Compare the status/media/schema for the named live cases in one PowerShell invocation."""
    if not cases:
        return
    result = subprocess.run(["pwsh", "-NoProfile", "-NonInteractive", "-Command", CHECK], cwd=ROOT,
                            input=json.dumps(cases, ensure_ascii=True), text=True, capture_output=True,
                            timeout=30)
    if result.returncode:
        raise AssertionError(result.stderr)

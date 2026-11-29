"""Validate real private discovery responses against their published OpenAPI schemas on invented sources."""
from pathlib import Path
import json
import subprocess
import unittest

from origin_vault_directory_cases import (
    BOM, CERTIFICATE_SHEET, COLLECTIONS, DECLARATION_BOOK, PARTIAL, R1, SCAN, applicability,
    directory, exact_row, explicit_confirmed_link, observation, request, start_workspace,
)

ROOT = Path(__file__).resolve().parents[2]
CHECK = r"""
$ErrorActionPreference='Stop'
$spec=Get-Content -Raw docs/api/openapi.json | ConvertFrom-Json -AsHashtable
$bundle=[Console]::In.ReadToEnd() | ConvertFrom-Json -AsHashtable -Depth 100
$failures=@()
foreach($case in $bundle){
    $get=$spec.paths[$case.path].get
    $schema=$get.responses['200'].content['application/json'].schema
    if(!$schema){ throw "Missing schema: $($case.path)" }
    $root=@{'$schema'='https://json-schema.org/draft/2020-12/schema';components=@{schemas=$spec.components.schemas};allOf=@($schema)}
    $valid=Test-Json -Json ($case.body | ConvertTo-Json -Depth 100 -Compress) -Schema ($root | ConvertTo-Json -Depth 100 -Compress) -ErrorAction SilentlyContinue
    if(!$valid){$failures += $case.label}
}
if($failures.Count -gt 0){throw ("Invalid live response(s): "+($failures -join ', '))}
"""


class DiscoveryWireContract(unittest.TestCase):
    def test_private_wire_matches_published_openapi(self):
        """Sample every collection, source kind and link direction with real API output, not hand-authored examples."""
        admin, reader, docs = start_workspace(self.addCleanup)
        checks = []

        def capture(path, label, actual):
            """Keep the declared OpenAPI path and synthetic response for one named probe."""
            checks.append({"path": path, "label": label, "body": request(reader, actual)})

        for group in COLLECTIONS:
            capture("/api/workspace/evidence/{collection}", group, directory(group, limit=3))
        for name in (BOM, DECLARATION_BOOK, PARTIAL, SCAN):
            capture("/api/documents/{id}/observations", name, observation(docs[name], limit=5))
        declaration = exact_row(reader, docs[DECLARATION_BOOK], CERTIFICATE_SHEET, 2)
        material = exact_row(reader, docs[BOM], R1, 4)
        routes = {"declaration": applicability(docs[DECLARATION_BOOK], declaration["rowKey"]),
                  "material": applicability(docs[BOM], material["rowKey"])}
        for side, route in routes.items():
            capture("/api/documents/{id}/applicability", side + " proposals", route)
        line, _, _ = explicit_confirmed_link(admin, reader, docs, lambda: None)
        for side, route in routes.items():
            capture("/api/documents/{id}/applicability", side + " linked", route)
        capture("/api/product-lines/{id}", "linked product detail", "/api/product-lines/" + line)
        result = subprocess.run(["pwsh", "-NoProfile", "-NonInteractive", "-Command", CHECK], cwd=ROOT,
                                input=json.dumps(checks, ensure_ascii=True), text=True, capture_output=True)
        self.assertEqual(result.returncode, 0, result.stderr)


if __name__ == "__main__":
    unittest.main(verbosity=2)

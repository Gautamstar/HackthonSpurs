# Reference snapshot from PR #24

The nine `.cs.txt` files in this directory are byte-for-byte copies of the inactive, pre-reorganization source directories included in merge `3a6ed86`. Neither directory had a project file in the solution. In particular, editing that copy of Program or adding a route there did not modify the deployed host. They are reference material, not an alternate backend, a second supported ingestion pipeline, or part of a container build context. The original paths below `backend/` are preserved in the archive. No colleague UI files are archived here.

Active entry points are the API under `backend/Hosts/HackthonSpurs.Api`, Worker under `backend/Hosts/HackthonSpurs.Worker`, and bounded APIs under `backend/Core` and `backend/Adapters`. Keep the existing OCR and native worksheet readers; do not activate the legacy extractor or give private material to a provider by copying this snapshot.

"""Generate a source-only Docker build context for a named staging service, without local secrets."""
from pathlib import Path
import argparse
import json
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[2]
SOURCES = {
    "api": ("backend/Hosts/HackthonSpurs.Api/Dockerfile", None),
    "web": ("frontend/Dockerfile", None),
    "spur-reader": ("backend/OCR/HackthonSpurs.Reader.Spur/Dockerfile", None),
    "spur-worker": ("backend/Hosts/HackthonSpurs.Worker/Dockerfile", "document-ocr"),
    "spur-index-worker": ("backend/Hosts/HackthonSpurs.Worker/Dockerfile", "fixture"),
    "local-reading-worker": ("backend/Hosts/HackthonSpurs.Worker/Dockerfile", "local-pdf"),
    "observations-worker": ("backend/Hosts/HackthonSpurs.Worker/Dockerfile", "fixture"),
}
PRIVATE_WORKERS = {"local-reading-worker": "native", "observations-worker": "observations"}


def protect_web(dockerfile):
    """Guard the staging build step in dockerfile against compiling a public admin credential."""
    build_step = "RUN npm run build\n"
    if dockerfile.count(build_step) != 1 or 'ARG VITE_DEMO_ADMIN_PASSWORD=""' not in dockerfile:
        raise ValueError("Cannot locate the guarded staging web build step")
    guard = ('RUN if [ -n "$VITE_DEMO_ADMIN_PASSWORD" ]; then '
             'echo "Public demo sign-in is forbidden in staging" >&2; exit 1; fi && npm run build\n')
    return dockerfile.replace(build_step, guard)


def build(name, target):
    """Construct a new target directory from allowlisted source files for service name."""
    file, stage = SOURCES[name]
    prefix = "frontend/" if name == "web" else "backend/"
    # Source from Git's manifest, never enumerate a user's upload directory.
    tracked = subprocess.check_output(["git", "ls-files", "--", prefix], cwd=ROOT, text=True).splitlines()
    target.mkdir(parents=True, exist_ok=False)
    for rel in set(tracked):
        p = Path(rel)
        if p.name.startswith(".env") or p.suffix.lower() in {".pfx", ".pem", ".key"}:
            raise ValueError("Secret-like source excluded from deployment")
        if p.suffix.lower() not in {".cs", ".csproj", ".json", ".ts", ".tsx", ".css", ".html", ".conf",
                                     ".svg", ".png", ".jpg", ".webp", ".ico", ".woff", ".woff2", ".sql", ".config", ".py", ".csv", ".mjs", ".js", ".props", ".targets", ".xml"}:
            continue
        dest = target / (p.relative_to("frontend") if name == "web" else p)
        dest.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(ROOT / p, dest)
    dockerfile = (ROOT / file).read_text()
    if name == "web":
        dockerfile = protect_web(dockerfile)
        (target / "web-start.sh").write_bytes((ROOT / "deploy/railway/web-start.sh").read_bytes().replace(b"\r\n", b"\n"))
        revision = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
        (target / "release.json").write_text(json.dumps({"revision": revision}), encoding="utf-8")
        dockerfile += '\nCOPY release.json /srv/web/release.json\nCOPY web-start.sh /srv/web-start.sh\nENTRYPOINT ["sh", "/srv/web-start.sh"]\n'
    if stage:
        dockerfile += f"\nFROM {stage} AS staging-runtime\n"
    if lane := PRIVATE_WORKERS.get(name):
        (target / "document-workers.sh").write_bytes((ROOT / "deploy/railway/document-workers.sh").read_bytes().replace(b"\r\n", b"\n"))
        dockerfile += ('\nCOPY document-workers.sh /app/document-workers.sh\n'
                       + "ENTRYPOINT " + json.dumps(["/bin/bash", "/app/document-workers.sh", lane]) + "\n")
    if name == "spur-worker":
        # Retain existing service configuration but never duplicate the new local workers.
        dockerfile += ('\nENTRYPOINT ["env", "Workbook__Worker=false", "Pdf__Worker=false", '
                       '"OriginalMirror__Worker=false", "Indexing__Worker=false", '
                       '"Observations__Worker=false", "dotnet", "HackthonSpurs.Worker.dll"]\n')
    (target / "Dockerfile").write_text(dockerfile)
    if name == "web":
        cfg = (ROOT / "frontend/nginx.conf").read_text()
        # Use system DNS (including AAAA) for the private Railway API. Only web gets a public domain.
        cfg = cfg.replace("resolver 127.0.0.11 valid=5s ipv6=off;", "resolver RAILWAY_RESOLVERS valid=5s;")
        cfg = cfg.replace("set $backend http://api:8080;", "set $backend http://api.railway.internal:8080;")
        cfg = cfg.replace("proxy_cookie_flags ~ $session_flag;", "proxy_cookie_flags ~ secure httponly;")
        cfg = cfg.replace("location /assets/", 'location = /release.json { add_header Cache-Control "no-store"; }\n        location /assets/')
        (target / "nginx.conf").write_text(cfg)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("service", choices=SOURCES)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    build(args.service, args.output)

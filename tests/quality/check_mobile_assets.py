"""Check that the packaged WebView contains the current Vite build byte-for-byte."""
from pathlib import Path
import sys


def check_assets(dist: Path, public: Path) -> None:
    """Compare each file under dist with its counterpart in the native public folder."""
    if not (dist / "index.html").is_file():
        raise SystemExit("Missing web entry point in the reference build")
    for source in sorted(dist.rglob("*")):
        if source.is_file():
            relative = source.relative_to(dist)
            target = public / relative
            if not target.is_file() or source.read_bytes() != target.read_bytes():
                raise SystemExit(f"Missing or stale packaged asset: {relative}")
    print("All web assets match the reference build.")


if __name__ == "__main__":
    check_assets(Path(sys.argv[1]), Path(sys.argv[2]))

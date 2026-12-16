"""Stage only the desktop companion on the existing multiplayer Worker."""

from pathlib import Path
import shutil
import tempfile

ROOT = Path(__file__).resolve().parents[1]
WEB = ROOT / "platform/lobby"
PUBLIC = ROOT / "platform/cloudflare/public"
FILES = ("index.html", "style.css", "village.webp", "_headers", "lobby.js", "invites.js")


def package():
    # Replace the generated directory so an old browser client cannot ship.
    with tempfile.TemporaryDirectory(dir=PUBLIC.parent) as staging:
        fresh = Path(staging) / "public"
        fresh.mkdir()
        for name in FILES:
            source = WEB / name
            if source.is_symlink() or not source.is_file():
                raise SystemExit(f"Expected a regular lobby file at {source}")
            shutil.copyfile(source, fresh / name)
        if PUBLIC.is_symlink():
            raise SystemExit(f"Refusing to replace a symlink at {PUBLIC}")
        if PUBLIC.exists():
            PUBLIC.rename(Path(staging) / "previous")
        fresh.rename(PUBLIC)


if __name__ == "__main__":
    package()
    print(f"Desktop lobby staged at {PUBLIC.relative_to(ROOT)}")

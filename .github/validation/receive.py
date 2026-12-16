"""Restore this run's verified server on an empty Ubuntu validation runner."""

import os
from pathlib import Path
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools"))
sys.path.insert(0, str(ROOT / "platform/cloudflare"))
import server_image
from player.build import Checkout, local, receipt_path, require
from player.import_build import burst_libraries, extract, handoff
from player.package import file_digest


def restore(checkout, artifact, revision, archive_hash, receipt_hash):
    require(checkout.revision == revision and not checkout.dirty, "Expected a clean approved checkout")
    archive, job, raw = handoff(checkout, artifact, archive_hash, receipt_hash)
    require(job["job"] == "server", "Expected a dedicated server")
    server_image.check_receipt(job, checkout)
    builds = local(checkout.root / "Builds")
    pointer = receipt_path(checkout.root, "server")
    require(not builds.exists() and not pointer.exists(), "Expected an empty recovery runner")
    with tempfile.TemporaryDirectory(dir=checkout.root) as tmp:
        server = extract(archive, Path(tmp))
        burst_libraries(server, job)
        server_image.check_package(server, job)
        builds.mkdir(mode=0o700)
        pointer.parent.mkdir(parents=True, mode=0o700, exist_ok=True)
        server.rename(builds / "Server")
        with pointer.open("xb") as output:
            output.write(raw)
        require(file_digest(pointer) == receipt_hash, "Server receipt changed during staging")


if __name__ == "__main__":
    try:
        restore(Checkout.inspect(ROOT), Path(os.environ["RUNNER_TEMP"]) / "validation",
                os.environ["GITHUB_SHA"], os.environ["ARCHIVE_SHA256"], os.environ["RECEIPT_SHA256"])
    except Exception:
        raise SystemExit("Server handoff failed. Verify the checkout, digests and private server package.") from None

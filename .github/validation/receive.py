"""Restore this run's verified server on an empty Ubuntu validation runner."""

import os
from pathlib import Path
import shutil
import sys
import tarfile
import tempfile

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / ".github/validation"))
sys.path.insert(0, str(ROOT / "platform/cloudflare"))
import bundle
import server_image
from player.build import Checkout, local, read_json, receipt_path, require
from player.package import file_digest


def extract(archive, destination):
    # Write only ordinary files into new directories. Defer links until every
    # write has finished so an archive entry can never redirect a later write.
    links = []
    server = destination / "Server"
    available = shutil.disk_usage(destination).free // 2  # reserve a second copy for staging
    with tarfile.open(archive, "r|gz") as stream:
        for member in stream:
            name = Path(member.name)
            require(name.parts[:1] == ("Server",) and member.name == name.as_posix() and
                    "\\" not in member.name and not member.issparse(), "Unexpected server archive entry")
            bundle.clean_member(member)
            target = destination / name
            if member.isdir():
                target.mkdir(mode=0o700)
            elif member.isfile():
                available -= member.size
                require(member.size >= 0 and available >= 0, "Server exceeds staging space")
                with stream.extractfile(member) as source, target.open("xb") as output:
                    shutil.copyfileobj(source, output)
                target.chmod(0o700 if member.mode & 0o111 else 0o600)
            else:
                links.append((target, member.linkname))

    require(server.is_dir(), "Missing server root")
    for target, link in links:
        require(link and not Path(link).is_absolute() and
                (target.parent / link).resolve().is_relative_to(server), "Unsafe server link")
        target.symlink_to(link)
    require(all(target.resolve(strict=True).is_relative_to(server) for target, _ in links),
            "Unresolved or escaping server link")
    return server


def restore(checkout, artifact, revision, archive_hash, receipt_hash):
    require(checkout.revision == revision and not checkout.dirty, "Expected a clean approved checkout")
    require({p.name for p in local(artifact).iterdir()} == {"player.tar.gz", "receipt.json"},
            "Unexpected artifact contents")
    archive = local(artifact / "player.tar.gz")
    record = local(artifact / "receipt.json")
    require(record.is_file() and archive.is_file() and file_digest(record) == receipt_hash and
            file_digest(archive) == archive_hash, "Server handoff digest mismatch")
    job = read_json(record)
    # Reapply the builder's allowlist, including validation ID zero, and the
    # room service's contract before expanding any server files.
    expected = bundle.receipt(checkout, "server", job)
    require(job == dict(expected, archiveSha256=archive_hash, burstLibraries=job["burstLibraries"]),
            "Unexpected server receipt")
    server_image.check_receipt(job, checkout)
    builds = local(checkout.root / "Builds")
    pointer = receipt_path(checkout.root, "server")
    require(not builds.exists() and not pointer.exists(), "Expected an empty recovery runner")
    with tempfile.TemporaryDirectory(dir=checkout.root) as tmp:
        server = extract(archive, Path(tmp))
        bundle.burst_libraries(server, job)
        server_image.check_package(server, job)
        builds.mkdir(mode=0o700)
        pointer.parent.mkdir(parents=True, mode=0o700, exist_ok=True)
        server.rename(builds / "Server")
        with pointer.open("xb") as output:
            output.write(record.read_bytes())
        require(file_digest(pointer) == receipt_hash, "Server receipt changed during staging")


if __name__ == "__main__":
    try:
        restore(Checkout.inspect(ROOT), Path(os.environ["RUNNER_TEMP"]) / "validation",
                os.environ["GITHUB_SHA"], os.environ["ARCHIVE_SHA256"], os.environ["RECEIPT_SHA256"])
    except Exception:
        raise SystemExit("Server handoff failed. Verify the checkout, digests and private server package.") from None

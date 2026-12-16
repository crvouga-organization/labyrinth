"""Import a validation artifact into this checkout without running the package."""

import argparse
import fcntl
import hashlib
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tarfile
import tempfile

from .build import (Checkout, PRODUCTS, check_report, content_files, desktop, executable_in,
                    local, read_json, receipt_path, require)
from .package import file_digest, package_digest


ROOT = Path(__file__).resolve().parents[2]


def clean_member(member):
    name = Path(member.name)
    require(name.parts and not name.is_absolute() and member.name == name.as_posix()
            and "\\" not in member.name and not any(part.startswith(".") for part in name.parts)
            and name.name.lower() not in {"services-config.json", "upmconfig.toml", "credentials"}
            and name.suffix.lower() not in {".log", ".pem", ".key", ".pfx", ".p12", ".alf", ".ulf"}
            and not member.issparse() and member.size >= 0
            and (member.isfile() or (member.size == 0 and (member.isdir() or member.issym()))),
            "Unexpected file in player")
    member.uid = member.gid = member.mtime = 0
    member.uname = member.gname = ""
    member.mode &= 0o777
    return member


def receipt(checkout, target, source):
    def select(obj, fields):
        return {key: obj[key] for key in fields.split()}

    job = select(source, "revision job image release packagesSha256 executableSha256 packageSha256")
    job["contentInputs"] = select(source["contentInputs"], "format trees islands.index reusable")
    job["identity"] = select(source["identity"], "id revision protocol content generator schema")
    job["build"] = select(source["build"], "editor platform subtarget backend output unityBuildId release "
                           "size assemblies protocol generator schema hz")
    check_report(checkout, target, job)
    require(all(re.fullmatch(r"[A-Za-z0-9_.-]+", name) for name in job["build"]["assemblies"]),
            "Unexpected assembly name")
    job["leaseReturn"] = "unverified"
    return job


def burst_libraries(folder, source):
    names = sorted(p.name for p in folder.rglob("*burst_generated*") if p.is_file())
    require(names and source.get("burstLibraries") == names and
            all(re.fullmatch(r"[A-Za-z0-9_.-]+", name) for name in names),
            "Unexpected server Burst libraries")
    return names


def handoff(checkout, artifact, archive_hash, receipt_hash):
    """Match both independent builder digests before trusting the job or its contents."""
    require(not checkout.dirty, "Expected a clean validation checkout")
    require(all(re.fullmatch(r"[a-f0-9]{64}", digest) for digest in (archive_hash, receipt_hash)),
            "Expected the two lowercase SHA-256 values from the build job")
    require({p.name for p in local(artifact).iterdir()} == {"player.tar.gz", "receipt.json"},
            "Unexpected artifact contents")
    archive = local(artifact / "player.tar.gz")
    record = local(artifact / "receipt.json")
    require(record.is_file() and record.stat().st_size <= 1 << 20 and archive.is_file(),
            "Missing archive or oversized validation receipt")
    raw = record.read_bytes()
    require(hashlib.sha256(raw).hexdigest() == receipt_hash and file_digest(archive) == archive_hash,
            "Validation handoff digest mismatch")
    job = read_json(record)
    target = job.get("job")
    require(target in PRODUCTS, "Unknown validation target")
    expected = receipt(checkout, target, job)
    if target == "server":
        expected["burstLibraries"] = job["burstLibraries"]
    require(job == dict(expected, archiveSha256=archive_hash) and record.read_bytes() == raw,
            "Unexpected validation receipt")
    return archive, job, raw


def extract(archive, destination, target="server"):
    """Expand one new product root. Create framework links only after all writes."""
    folder = PRODUCTS[target][0]
    product = local(destination / folder)
    require(not product.exists(), "Expected a new package directory")
    available = shutil.disk_usage(destination).free // 2  # leave room for the launcher's staged copy
    links, directories = [], []
    with tarfile.open(archive, "r|gz") as stream:
        for member in stream:
            clean_member(member)
            name = Path(member.name)
            require(name.parts[0] == folder and (len(name.parts) > 1 or member.isdir()),
                    "Unexpected validation archive root")
            path = destination / name
            if member.isdir():
                path.mkdir(mode=0o700)
                directories.append((path, member.mode))
            elif member.isfile():
                available -= member.size
                require(available >= 0, "Package exceeds staging space")
                with stream.extractfile(member) as source, path.open("xb") as output:
                    shutil.copyfileobj(source, output)
                path.chmod(member.mode)
            else:
                links.append((path, member.linkname))

    require(product.is_dir(), "Missing validation package")
    for path, link in links:
        local(path.parent)
        require(link and "\\" not in link and not Path(link).is_absolute() and
                (path.parent / link).resolve().is_relative_to(product), "Unsafe package link")
        path.symlink_to(link)
    require(all(path.resolve(strict=True).is_relative_to(product) for path, _ in links),
            "Unresolved or escaping package link")
    for path, mode in reversed(directories):
        path.chmod(mode)
    return product


def verify_product(folder, job):
    target = job["job"]
    if target == "server":
        burst_libraries(folder, job)
    executable, data = executable_in(folder, target)
    expected = content_files(data, job["contentInputs"])
    expected[executable] = job["executableSha256"]
    require(package_digest(folder, expected_files=expected) == job["packageSha256"],
            "Packaged files differ from the build receipt")


def finish(transaction, destination, pointer, discard):
    # Moving receipt.json onto the live pointer commits the import. Until then
    # the old pointer stays in place. A retry can undo either directory move.
    if not transaction.exists():
        return
    incoming = local(transaction / destination.name)
    previous = local(transaction / "previous")
    pending = local(transaction / "receipt.json")
    require({p.name for p in transaction.iterdir()} <= {incoming.name, previous.name, pending.name},
            "Unexpected pending validation import")
    if pending.exists():
        require(pending.is_file(), "Invalid pending validation receipt")
        if not incoming.exists():
            require(destination.is_dir() and (previous.is_dir() or not pointer.exists()),
                    "Cannot recover the interrupted import")
            destination.rename(incoming)
        if previous.exists():
            require(previous.is_dir() and not destination.exists(), "Cannot restore the previous build")
            previous.rename(destination)
    else:
        require(destination.is_dir() and pointer.is_file() and not incoming.exists(),
                "Incomplete validation import")
    # Move the resolved transaction aside atomically before recursive cleanup.
    transaction.rename(discard)


def install(root, artifact, archive_hash, receipt_hash):
    checkout = Checkout.inspect(root)
    archive, job, raw = handoff(checkout, artifact, archive_hash, receipt_hash)
    target = job["job"]
    host = desktop()
    require(target == host or (host == "linux" and target == "server"),
            "This validation package is for another platform")

    pointer = receipt_path(root, target)
    work = pointer.parent
    builds = local(root / "Builds")
    destination = local(builds / PRODUCTS[target][0])
    work.mkdir(mode=0o700, parents=True, exist_ok=True)
    lock = local(work / "project.lock")
    require(not lock.exists() or lock.is_file(), "Invalid build lock")
    with lock.open("a") as owner:
        fcntl.flock(owner, fcntl.LOCK_EX | fcntl.LOCK_NB)
        builds.mkdir(mode=0o700, exist_ok=True)
        transaction = local(work / (target + ".importing"))
        with tempfile.TemporaryDirectory(dir=work) as scratch:
            temp = Path(scratch)
            finish(transaction, destination, pointer, temp / "recovered")
            require((destination.is_dir() and pointer.is_file()) or
                    (not destination.exists() and not pointer.exists()), "Incomplete existing build")
            prepared = temp / "prepared"
            prepared.mkdir()
            folder = extract(archive, prepared, target)
            verify_product(folder, job)
            (prepared / "receipt.json").write_bytes(raw)
            require(Checkout.inspect(root) == checkout, "Checkout changed while importing")
            prepared.rename(transaction)
            try:
                if destination.exists():
                    destination.rename(transaction / "previous")
                (transaction / destination.name).rename(destination)
                (transaction / "receipt.json").replace(pointer)
            finally:
                finish(transaction, destination, pointer, temp / "discard")
    return target


def main(argv=None):
    parser = argparse.ArgumentParser(prog="./lab import-build", description=__doc__, allow_abbrev=False)
    parser.add_argument("directory", type=Path, help="directory containing only player.tar.gz and receipt.json")
    parser.add_argument("--archive-sha256", required=True, help="archive digest reported by the builder")
    parser.add_argument("--receipt-sha256", required=True, help="separate receipt digest reported by the builder")
    args = parser.parse_args(argv)
    os.umask(0o077)
    try:
        target = install(ROOT, args.directory.absolute(), args.archive_sha256, args.receipt_sha256)
    except (OSError, ValueError, KeyError, TypeError, RuntimeError, EOFError, tarfile.TarError,
            subprocess.SubprocessError) as error:
        print(f"Validation import stopped. {error}", file=sys.stderr)
        return 1
    print(f"Verified local {target} package in Builds/{PRODUCTS[target][0]}")
    return 0


if __name__ == "__main__":
    sys.exit(main())

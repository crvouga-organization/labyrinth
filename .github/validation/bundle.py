"""Package only the verified private player and a minimal validation receipt."""

import json
import os
from pathlib import Path
import re
import sys
import tarfile
import tempfile

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools"))
from player.build import Build, Checkout, PRODUCTS, check_report, read_json, receipt_path, require
from player.package import file_digest, package_digest


def clean_member(member):
    name = Path(member.name)
    require(not name.is_absolute() and not any(part.startswith(".") for part in name.parts)
            and name.name.lower() not in {"services-config.json", "upmconfig.toml", "credentials"}
            and name.suffix.lower() not in {".log", ".pem", ".key", ".pfx", ".p12", ".alf", ".ulf"}
            and (member.isfile() or member.isdir() or member.issym()), "Unexpected file in player")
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


def package(checkout, target, revision, temp):
    require(target in PRODUCTS and checkout.revision == revision, "Unexpected validation checkout")
    pointer = receipt_path(checkout.root, target)
    output = temp / "validation"
    with tempfile.TemporaryDirectory(dir=temp) as staging:
        frozen = Build.stage(checkout, target, Path(staging))
        source = read_json(pointer)
        job = receipt(checkout, target, source)
        require(file_digest(pointer) == frozen.receipt_sha256 and job["packageSha256"] == frozen.digest,
                "Build receipt changed")
        folder = Path(staging) / PRODUCTS[target][0]
        if target == "server":
            job["burstLibraries"] = burst_libraries(folder, source)
        output.mkdir(mode=0o700)
        archive = output / "player.tar.gz"
        with tarfile.open(archive, "x:gz", compresslevel=1) as bundle:
            bundle.add(folder, arcname=folder.name, filter=clean_member)
        require(package_digest(folder) == frozen.digest, "Player changed during packaging")
        job["archiveSha256"] = file_digest(archive)
        record = output / "receipt.json"
        record.write_text(json.dumps(job, sort_keys=True) + "\n")
        receipt_hash = file_digest(record)
    print(f"Verified {target} archive SHA-256 {job['archiveSha256']}")
    print(f"Verified {target} receipt SHA-256 {receipt_hash}")
    return job["archiveSha256"], receipt_hash


if __name__ == "__main__":
    try:
        archive, record = package(Checkout.inspect(ROOT), os.environ["TARGET"], os.environ["GITHUB_SHA"],
                                  Path(os.environ["RUNNER_TEMP"]))
        with open(os.environ["GITHUB_OUTPUT"], "a") as output:
            print(f"archive_sha256={archive}", f"receipt_sha256={record}", sep="\n", file=output)
    except Exception:
        raise SystemExit("Validation package rejected. Inspect private build evidence.") from None

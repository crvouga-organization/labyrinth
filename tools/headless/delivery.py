"""Prepare the main build sequence and freeze verified, unsigned Unity products."""

import argparse
import json
import os
from pathlib import Path
import re
import shutil
import sys
import tarfile
import tempfile

import identity
import policy

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools"))
from player.build import Checkout, PRODUCTS, content_digest, local, read_json, receipt_path, require
from player.import_build import clean_member, extract, verify_product
from player.package import file_digest


def source(checkout):
    require(not checkout.dirty and checkout.revision == os.environ["GITHUB_SHA"] ==
            os.environ["GITHUB_WORKFLOW_SHA"], "Expected the protected release checkout")


def targets(browser):
    return ("server", "web") if browser else ("server", "linux", "mac")


def prepare(checkout, record, *, browser=False):
    source(checkout)
    for target in targets(browser):
        policy.module(target, release=True)
    group = os.environ["RELEASE_GROUP"]
    require(re.fullmatch(r"(?:org/|ent/)?[A-Za-z0-9][A-Za-z0-9_. -]*", group) and
            group == group.strip() and group.split("/")[-1].lower() != "default",
            "Missing protected release runner group")
    require(record["revision"] == checkout.revision and record["format"] == 1 and
            record["content"] == content_digest(record["contentInputs"], checkout.trees),
            "Content bake and release checkout differ")
    run, attempt = int(os.environ["GITHUB_RUN_ID"]), int(os.environ["GITHUB_RUN_ATTEMPT"])
    os.environ["BUILD"] = str(run * 1000 + attempt)
    return dict(id=identity.release_id(checkout.revision), content=record["content"], group=group,
                previous=os.environ["LABYRINTH_PREVIOUS_RELEASE_ID"])


def verify(checkout, target, job, product, *, reservation=None):
    policy.module(target, release=True)
    if reservation is None:
        source(checkout)
        build = identity.release_id(checkout.revision)
        content = os.environ["EXPECTED_CONTENT"]
        require("browserEditor" not in job, "Use the protected browser handoff")
    else:
        # The signed-in host and the consuming workflow independently read
        # the same protected reservation from GitHub. Neither borrows the
        # other process's Actions environment or accepts a test receipt.
        require(target in targets(True) and "browserEditor" in job and not checkout.dirty and
                reservation["revision"] == checkout.revision, "Different browser producer or source")
        build, content = reservation["id"], reservation["content"]
    require(job["job"] == target and job["release"] is True and job["identity"]["id"] == build and
            job["identity"]["content"] == content,
            "Product differs from the prepared release")
    if target == "server":
        sys.path.insert(0, str(ROOT / "platform/cloudflare"))
        import server_image
        server_image.check_receipt(job, checkout)
        server_image.check_package(product, job)
    elif target == "web":
        sys.path.insert(0, str(ROOT / "platform/cloudflare"))
        import web_player
        web_player.check_receipt(checkout, job, validation=False)
        # Exercise the same complete package, index and gzip checks as the Worker
        # stager without publishing any files to its public directory.
        with tempfile.TemporaryDirectory(dir=product.parent) as work:
            web_player.stage(product, job, Path(work) / "public", validation=False)
    else:
        sys.path.insert(0, str(ROOT / "platform/desktop"))
        import release
        release.check_report(checkout, target, job, build)
        verify_product(product, job)


def package(checkout, target, temp, *, browser=False, reservation=None):
    require(target in targets(browser), "Unexpected release target for this delivery")
    pointer = receipt_path(checkout.root, target)
    folder = PRODUCTS[target][0]
    product = local(checkout.root / "Builds" / folder)
    with tempfile.TemporaryDirectory(dir=temp) as work:
        stage = Path(work)
        frozen = stage / folder
        handoff = stage / "candidate"
        handoff.mkdir(mode=0o700)
        report = handoff / "receipt.json"
        shutil.copyfile(pointer, report)
        job = read_json(report)
        shutil.copytree(product, frozen, symlinks=True)
        verify(checkout, target, job, frozen, reservation=reservation)
        archive = handoff / "product.tar.gz"
        with tarfile.open(archive, "x:gz", compresslevel=1) as bundle:
            bundle.add(frozen, arcname=folder, filter=clean_member)
        receipt = file_digest(report)
        require(receipt == file_digest(pointer) and Checkout.inspect(checkout.root) == checkout,
                "Release inputs changed")
        result = dict(receipt_sha256=receipt, archive_sha256=file_digest(archive))
        destination = temp / "candidate"
        require(not destination.exists() and not destination.is_symlink(), "Candidate already present")
        handoff.rename(destination)
    return result


def restore_browser(checkout, artifacts, *, reservation=None, digests=None):
    """Reopen both protected jobs on a clean consumer before staging any site."""
    source(checkout)
    require((reservation is None) == (digests is None), "Incomplete browser authorization")
    builds = local(checkout.root / "Builds")
    evidence = local(checkout.root / ".local/headless")
    require(not builds.exists() and not evidence.exists(), "Expected a fresh browser review runner")
    pair = targets(True)
    require({p.name for p in local(artifacts).iterdir()} == set(pair), "Expected only server and Web handoffs")
    with tempfile.TemporaryDirectory(dir=checkout.root / ".local") as directory:
        temp = Path(directory)
        products, receipts = temp / "Builds", temp / "headless"
        products.mkdir()
        receipts.mkdir()
        jobs = {}
        for target in pair:
            folder = local(artifacts / target)
            require({p.name for p in folder.iterdir()} == {"product.tar.gz", "receipt.json"},
                    "Unexpected artifact contents")
            archive, receipt = local(folder / "product.tar.gz"), local(folder / "receipt.json")
            require(receipt.is_file() and 0 < receipt.stat().st_size <= 1 << 20 and archive.is_file(),
                    "Missing product or invalid job size")
            # The digests come from this run's builder outputs, never the downloaded bundle.
            report = receipts / (target + ".json")
            shutil.copyfile(receipt, report)
            prefix = target.upper()
            pins = os.environ if digests is None else digests
            expected = pins[prefix + "_ARCHIVE_SHA256"]
            require(file_digest(report) == pins[prefix + "_RECEIPT_SHA256"] and
                    file_digest(archive) == expected, "Release handoff digest mismatch")
            product = extract(archive, products, target)
            jobs[target] = read_json(report)
            verify(checkout, target, jobs[target], product, reservation=reservation)
            require(file_digest(archive) == expected, "Release archive changed")
        for name in ("identity", "contentInputs"):
            require(jobs["web"][name] == jobs["server"][name], "The browser and authority do not match")
        require(Checkout.inspect(checkout.root) == checkout, "Checkout changed during review")
        products.rename(builds)
        try:
            receipts.rename(evidence)
        except OSError:
            builds.rename(products)
            raise
    return {key + "_package": jobs[key]["packageSha256"] for key in pair}


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    parser.add_argument("step", choices=("prepare", "package", "restore"))
    parser.add_argument("--browser", action="store_true", help="build the web player and server only")
    args = parser.parse_args()
    os.umask(0o077)
    try:
        base = Checkout.inspect(ROOT)
        directory = local(Path(os.environ["RUNNER_TEMP"]))
        if args.step == "prepare":
            outputs = prepare(base, read_json(directory / "content/receipt.json"), browser=args.browser)
            outputs["jobs"] = json.dumps(["edit", "play", *targets(args.browser)], separators=(",", ":"))
        elif args.step == "restore":
            require(args.browser, "Only the browser pair can be restored here")
            local(ROOT / ".local").mkdir(mode=0o700, exist_ok=True)
            outputs = restore_browser(base, directory / "handoff")
        else:
            outputs = package(base, os.environ["TARGET"], directory, browser=args.browser)
        with Path(os.environ["GITHUB_OUTPUT"]).open("a") as stream:
            for key, value in outputs.items():
                if args.step == "package":
                    key = os.environ["TARGET"] + "_" + key
                print(f"{key}={value}", file=stream)
        if args.step == "package":
            print("Verified receipt SHA-256", outputs["receipt_sha256"])
            print("Verified product archive SHA-256", outputs["archive_sha256"])
    except (OSError, KeyError, ValueError, TypeError, policy.Blocked, tarfile.TarError) as error:
        raise SystemExit(f"Release candidate stopped. {error}") from None

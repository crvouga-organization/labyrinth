"""Build the exact streaming assets shared by the game and room authority."""

import argparse
import json
from pathlib import Path
import re
import subprocess
import sys
import tempfile

import identity
from policy import Blocked

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools"))
from player.build import Checkout


def version(value):
    if not re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9_.-]{0,79}", value):
        raise argparse.ArgumentTypeError("Use 1–80 letters, digits, dots, underscores or dashes")
    return value


def assemble(checkout, project, cache=None):
    (project / "Assets").mkdir(parents=True)
    catalogue = identity.stage_catalogue(checkout.root, project)
    ingredients = identity.stage_ingredients(checkout.root, project, cache)
    recipe, digest = identity.source_content(checkout.trees, catalogue.get("islands.index"),
                                             ingredients.get("ingredients.index"), True)
    return {"format": 1, "revision": checkout.revision, "content": digest, "contentInputs": recipe,
            "Labyrinth": catalogue, "Ingredients": ingredients}


def publish(target, name, rebuild):
    checkout = Checkout.inspect(ROOT)
    target = target.absolute()
    if target.exists() or target.is_symlink():
        raise Blocked("Choose a new output directory")
    target.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix=".content-", dir=target.parent) as temp:
        stage = Path(temp)
        work = stage / "build"
        record = assemble(checkout, work)
        if rebuild:
            cold = assemble(checkout, stage / "repeat", stage / "independent-cache")
            if cold != record:
                raise Blocked("A clean bake produced different bytes")
        if Checkout.inspect(ROOT).revision != checkout.revision:
            raise Blocked("Checkout changed during the bake")
        record["version"] = version(name)
        assets = work / "Assets"
        (assets / "receipt.json").write_text(json.dumps(record, sort_keys=True, indent=2) + "\n")
        if target.exists() or target.is_symlink():
            raise Blocked("Content was published by another job")
        assets.rename(target)
    print(f"Verified {name} at {checkout.revision}, content {record['content']}")
    return record


def main():
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--version", type=version, default="local")
    parser.add_argument("--rebuild", action="store_true", help="require an identical independent cold bake")
    args = parser.parse_args()
    try:
        publish(args.directory, args.version, args.rebuild)
    except (OSError, ValueError, subprocess.CalledProcessError) as error:
        raise SystemExit(str(error)) from error


if __name__ == "__main__":
    main()

"""Bind the protected Unity build and component jobs to one native desktop product."""

from dataclasses import dataclass
import os
from pathlib import Path
import re
import sys

from artifacts import CheckedFiles, copy, files, read, require
import bundle
from player.build import Checkout, PRODUCTS, content_digest, desktop

sys.path.insert(0, str(bundle.ROOT / "tools/headless"))
import identity
import policy


def pin(name):
    value = os.environ.get(name, "")
    require(re.fullmatch("[0-9a-f]{64}", value), "Missing protected job digest")
    return value


def check_report(checkout, target, job, build):
    """Release and worktree validation receipts are mutually exclusive."""
    folder, product, platform, backend = PRODUCTS[target]
    require(job["job"] == target and job["release"] is True and "nativeEditor" not in job and
            job["revision"] == checkout.revision and job["packagesSha256"] == checkout.packages and
            re.fullmatch("sha256:[0-9a-f]{64}", job["image"]) and checkout.editor == policy.VERSION,
            "Unexpected Headless Editor job or checkout")
    recipe = job["contentInputs"]
    require(set(recipe) == {"format", "trees", "islands.index", "reusable"}, "Unexpected content recipe")
    content = content_digest(recipe, checkout.trees)
    contract = bundle.record(checkout.root / "platform/cloudflare/room-contract.json")
    require(set(contract) == {"protocol", "generator", "schema"} and
            all(type(n) is int and n > 0 for n in contract.values()) and
            max(contract["protocol"], contract["schema"]) < 2**16 and contract["generator"] < 2**31,
            "Invalid room contract")
    expected = dict(contract, id=build, revision=checkout.revision, content=content)
    require(job["identity"] == expected and
            all(type(job["identity"][k]) is type(v) for k, v in expected.items()),
            "Wrong build sequence, source, content or contract")
    report = job["build"]
    expected = dict(contract, output=f"Builds/{folder}/{product}", platform=platform, backend=backend,
                    release=True, subtarget="Player", editor=checkout.editor, hz=30)
    require(all(type(report[k]) is type(v) and report[k] == v for k, v in expected.items()) and
            re.fullmatch("[0-9a-fA-F]{32}", report["unityBuildId"]) and
            type(report["size"]) is int and report["size"] > 0,
            "Unexpected release BuildReport")
    assemblies = report["assemblies"]
    require(isinstance(assemblies, list) and all(isinstance(a, str) for a in assemblies) and
            {"Labyrinth.Player", "Labyrinth.Session", "Labyrinth.Simulation"} <= set(assemblies) and
            not {"Labyrinth.Editor", "Labyrinth.Tests", "Labyrinth.PlayTests"}.intersection(assemblies),
            "Incomplete desktop player or test assemblies present")


# Ordinary Unity output only. Extend from a reviewed player build if the
# toolchain changes. StreamingAssets has its own exact inventory below.
DATA_FILE = re.compile(
    r"app\.info|boot\.config|RuntimeInitializeOnLoads\.json|ScriptingAssemblies\.json|"
    r"(?:globalgamemanagers|level[0-9]+|sharedassets[0-9]+|resources)(?:\.assets)?(?:\.resS|\.resource)?|"
    r"Resources/(?:unity default resources|unity_builtin_extra)|"
    r"(?:il2cpp_data|Managed)/(?:Metadata/global-metadata\.dat|Resources/[^/]+\.dll-resources\.dat)|"
    r"Plugins/(?:x86_64/)?[^/]+\.so(?:\.[0-9]+)*"
)


def check_player(root, inventory, job, companion, checkout):
    mac = job["job"] == "mac"
    base = "Labyrinth.app/Contents/" if mac else ""
    data = base + "Resources/Data/" if mac else "Labyrinth_Data/"
    prefix = data + "StreamingAssets/"
    recipe = job["contentInputs"]
    digest = recipe["islands.index"]
    require(read(checkout.root / "tools/catalogue/islands.sha256", 65) == (digest + "\n").encode("ascii"),
            "Unapproved island index")
    # The catalogue job verifies the page bytes. Its complete file set is
    # committed under the index digest and the player receipt binds each copy.
    catalogue = checkout.root / "content/islands" / digest
    pages = {path.stem for path in catalogue.glob("*.island.br")}
    require(len(pages) >= 2 and all(re.fullmatch(r"(0|[1-9][0-9]{0,19})\.island", p) for p in pages),
            "Missing installed island collection")
    ingredients = identity.ingredient_files(root / prefix / "Ingredients")
    streaming = {"Ingredients/" + name for name in ingredients}
    streaming.update("Labyrinth/" + name for name in pages | {"islands.index"})
    require({name[len(prefix):] for name in inventory if name.startswith(prefix)} == streaming,
            "Unexpected or missing StreamingAssets")
    components = {base + name for name in companion["files"]}
    player = inventory.keys() - components
    require(sorted(Path(p).name for p in player if "burst_generated" in Path(p).name) == job["burstLibraries"],
            "Player differs from the reported Burst libraries")
    if not mac:
        required = {"Labyrinth", "UnityPlayer.so", "GameAssembly.so"}
        require(required <= player, "Incomplete Linux IL2CPP player")
        for name in player - required:
            require(name.startswith(prefix) or name.startswith(data) and DATA_FILE.fullmatch(name[len(data):]),
                    "Unexpected Unity player file")
            if re.search(r"\.so(?:\.[0-9]+)*$", name):
                bundle.native(root / name, False)
            else:
                require(not inventory[name].st_mode & 0o111, "Executable player data")


def sealed_copy(app, original, companion, destination):
    """Run Apple checks and archive the same private, already stapled copy."""
    team = os.environ.get("LABYRINTH_APPLE_TEAM", "")
    require(app.name == "Labyrinth.app" and re.fullmatch("[A-Z0-9]{10}", team) and
            companion["LabyrinthAppleTeam"] == team,
            "Expected a sealed app from the approved Apple team")
    sealed = destination / app.name
    directories = []
    inventory = files(app, directories)
    sealed.mkdir(mode=0o700, parents=True)
    entries = copy(app, sealed, inventory, directories=directories)
    bundle.sealed_product(sealed, original / app.name, companion)
    return {app.name + "/" + name: item for name, item in entries.items()}


@dataclass(frozen=True)
class Release:
    checkout: Checkout
    job: dict
    receipt_hash: str
    companion: dict

    @classmethod
    def load(cls, args):
        target = bundle.target_of(args.product)
        policy.module(target, release=True)  # The experimental Mac target cannot enter this path.
        require((args.signed_app is not None) == (target == "mac") and desktop() == target,
                "A matching native packaging host and finished product are required")
        revision = os.environ.get("GITHUB_SHA", "")
        require(re.fullmatch("[0-9a-f]{40}", revision), "Missing protected revision")
        build = identity.release_id(revision)
        require(0 < build < 2**63, "Release sequence exceeds the player range")
        receipt_hash = pin("LABYRINTH_PLAYER_RECEIPT_SHA256")
        parts_hash = pin("LABYRINTH_DESKTOP_RECEIPT_SHA256")
        checkout = Checkout.inspect(bundle.ROOT)
        require(not checkout.dirty and checkout.revision == revision, "Expected a clean protected checkout")
        job = bundle.record(args.receipt, expected=receipt_hash)
        check_report(checkout, target, job, build)
        companion = bundle.record(args.parts_receipt, expected=parts_hash)
        return cls(checkout, job, receipt_hash, companion)

    def stage(self, args, work):
        root = work / "product"
        entries = bundle.assemble(self.checkout, args.product, self.job, self.receipt_hash,
                                  args.parts, self.companion, root)
        inventory = files(root)
        check_player(root, inventory, self.job, self.companion, self.checkout)
        if self.job["job"] == "mac":
            entries = sealed_copy(args.signed_app, root, self.companion, work / "sealed")
            root = work / "sealed"
            inventory = files(root)
        require(entries, "Missing verified file inventory")
        return root, CheckedFiles(entries, inventory)

    def supervisor(self, root, checked, work):
        # Never run a path from a receipt, the original inputs, or an extracted
        # ZIP. On Linux isolate the verified .NET runtime from Unity libraries.
        if self.job["job"] == "mac":
            app = root / "Labyrinth.app"
            require(bundle.package_digest(app) == self.companion["signedAppSha256"], "Sealed app changed")
            return app / "Contents/Helpers/Labyrinth.Bootstrap"
        distribution = work / "supervisor"
        distribution.mkdir(mode=0o700)
        expected = {name: checked.entries[name] for name in self.companion["files"]}
        actual = copy(root, distribution, {name: checked.stats[name] for name in expected})
        require(actual == expected, "Bootstrap distribution changed")
        return distribution / "Labyrinth.Bootstrap"

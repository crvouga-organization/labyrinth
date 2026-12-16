"""Run from the archived review checkout against a clean Unity candidate."""

import argparse
from collections import Counter, defaultdict
import json
import math
import os
from pathlib import Path
import re
import subprocess
import sys
from urllib.parse import unquote

sys.dont_write_bytecode = True
import quality
from quality import require

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import baseline


# Sorted name -> SHA-256 maps for the reviewed 38 Brotli sources and the
# corresponding 38 verified pages plus index. A new catalogue needs review.
COMPRESSED = "adc3361068178912537b7c18812d095697adb689347963d17791834595bf9c6b"
INDEX = "0e718465d4706fe63a151ae0ffd7630f656a9bea9acb0c56cef2435bc2e37e3e"
CATALOGUE = "28f98cf93616843f15d442e4aefc860f1eef1c39fad3b34542c1b65aaab2bdb4"


# The first ID per discipline is the test bound by the frozen path inventory.
# The other obligations cannot be inferred just by counting the files removed.
CASES = {
    "contracts": {
        "save.read": "Read all supported saves, preserving units, IDs, clocks, room identity and trophies.",
        "save.convert": "Convert a private copy once, interrupt at each write and recover the original.",
        "save.reject": "Reject damaged, incompatible and incomplete charts without replacing them.",
    },
    "survey": {
        "world.repeat": "Reproduce all 38 layouts and two unseen seeds independently after packaging.",
        "world.range": "Keep 0/32, 1/33, adjacent seeds and the unsigned maximum with successor wrap distinct.",
        "world.create": "Show offline progress, cancellation, cache recovery and a loaded voyage.",
        "world.cause": "Halve rain and trace runoff, farming and trade with the same geology.",
        "world.access": "Measure routes, loaded clearance, worst rejection, variety and compilation cost.",
    },
    "residents": {
        "life.day": "Observe a day and night on every island and a five-minute ordinary market.",
        "life.delay": "Replay a blocked errand from the same save and compare feeding, goods, motion and shelter.",
        "life.senses": "Check wildlife, memory, livelihood, weather and trade without scripted route triggers.",
    },
    "voyage": {
        "voyage.return": "Complete two voyages through real openings and verify the display after reloading.",
        "voyage.puzzle": "Prove two solutions, a moving-gate reload and the loaded shortcut both ways.",
        "voyage.transfer": "Drop, hand off, lose and recover the single relic. Pay dead and absent crew once.",
        "voyage.survive": "Exercise desertion, rescue, overnight shelter and a genuine wipe.",
    },
    "rooms": {
        "room.rejoin": "Admit four real clients, reject a fifth, restart and recover the same seats and cargo.",
        "room.chart": "Compare guest bytes, cold and cached joins and interruption before admission.",
        "room.storage": "Rehearse isolated room conversion, deletion, idle eviction and rollback.",
    },
    "art": {
        "art.import": "Rebuild licensed ingredients with reproducible identities, budgets and matching contacts.",
        "art.review": "Review matched walking-height views, two unseen seeds, misses and both gate directions.",
    },
    "player": {
        "player.voyage": "Use the installed controls, camera, focus recovery, prompts and completed photographs.",
        "player.sound": "Capture live stereo motion, interventions, return and at least six seconds after banking.",
        "player.timing": "Measure the whole warm four-player Metal trip on the M5 Air with live audio.",
    },
    "delivery": {
        "ota.transition": "Exercise the oldest installed starter, profile conversion and two signed updates.",
        "ota.recover": "Reject bad signatures, lost connectivity, low disk and failed launch or activation.",
        "ota.platforms": "Account for both Mac architectures, Windows x64 and both Linux architectures.",
        "ota.trust": "Verify production backend support, signing, notarization, transparency and rollback.",
    },
    "hosting": {
        "host.compat": "Preserve lobby, invitations, Worker, tickets, SQL, writer recovery and room endpoints.",
        "host.release": "Reconcile the frozen main delivery, installed builds, live pointers and dormant profiles.",
    },
    "verification": {
        "clean.build": "Use empty caches, a dedicated Editor and no previous game, toolchain or mounted checkout.",
        "clean.inputs": "Reconcile ignored build inputs, dependency graphs, layers, credentials and process traces.",
        "clean.lease": "Verify the floating lease returns after both interruption and normal exit.",
        "clean.replay": "Generate an unseen island, rejoin a hosted test, restore, bank and update.",
    },
    "guidance": {
        "review.clean": "Independently repeat the clean run and make one material and one locomotion change.",
        "review.launch": "Exercise the external Play Labyrinth action using the final operating instructions.",
    },
}


def obligations(frozen):
    cases = {key: (owner, assertion) for owner, group in CASES.items() for key, assertion in group.items()}
    for name, bank in frozen["banks"].items():
        cases["bank." + name] = ("survey" if bank["kind"] == "spatial" else "art",
                                 f"Rebuild {name} ({bank['kind']}) and compare with {bank['sha256']}.")
    require(len(frozen["files"]) == 753 and Counter(b["kind"] for b in frozen["banks"].values())
            == {"spatial": 24, "reusable": 10}, "frozen coverage changed")
    for path, item in frozen["files"].items():
        require(cases[item["test"]][0] == item["owner"] and item["destination"] and item["retirement"],
                f"incomplete mapping for {path}")
    return cases


ROOTS = re.compile(r"^(?:\.cargo|cartography|wire|client|desktop|sim|domain|physics|server|net|scenario|"
                   r"target|content/current)/|^docs/unity-migration\.md$", re.I)
FILES = re.compile(r"(?:^|/)(?:Cargo\.(?:lock|toml)|rust-toolchain(?:\.toml)?|\.cargo|target)(?:/|$)"
                   r"|\.(?:rs|rlib|rmeta|wgsl|pack|o|obj|pdb|pyc)$", re.I)
DEPENDENCY = re.compile(
    r"(?i)\b(?:rustc|rustup|rustfmt|cargo-xtask|xtask|bevy(?:_\w+)?|rapier(?:2d|3d)?|wgsl)\b"
    r"|(?:^|[/\s\"'])\.cargo[/\s]|cargo\.(?:toml|lock)|crates\.io|rust-toolchain|rust-cache"
    r"|(?<!\w)cargo(?:\.exe)?[\s,\"'\[\]]+(?:\+\S+\s+)?(?:build|run|test|check|fmt|fetch|install|"
    r"clean|metadata|clippy|publish|vendor|xtask|--\S+)\b|(?:^|\n)\s*(?:use|pub\s+use)\s+\w+::"
    r"|(?:^|\n)\s*(?:pub(?:\(crate\))?\s+)?fn\s+\w+\s*\(")
HISTORY = re.compile(
    r"\bRust\b|\bLegacy[A-Z]\w*|(?i:\blegacy\b|\b(?:unity[- ](?:migration|port)|port(?:ed|ing)? from|"
    r"(?:game|engine|code|unity|desktop|save)[- ]migration|migration[- /](?:tools?|plan|notes?|audit|reference)|"
    r"(?:old|previous|former|original)[- ](?:game|engine|toolchain|implementation|runtime|launcher)|"
    r"(?:transition|conversion)[- ](?:notes?|bridge|handoff|release)|compatibility wrapper|audit-port)\b"
    r"|(?:^|[/\s\x60])(?:migration/|wire/src/|desktop/src/|client/src/|content/current/)"
    r"|(?:^|[/\s_-])(?:legacy|unity[-_]migration|desktop[-_]migration)(?:[/\s_.-]|$))")
GUI = re.compile(r"(?i)\b(?:unity[\s._-]*hub\w*|(?:linux|windows|mac)editorinstaller|Unity\.app|"
                 r"unityci/editor|game-ci/unity-builder|xvfb|xwayland|x11vnc|xdotool|pyautogui|xvnc|weston)\b")
BINARY = re.compile(rb"(?:__rust_(?:alloc|dealloc|realloc)|rust_eh_personality|/rustc/[0-9a-f]{16}|"
                    rb"bevy_(?:app|ecs|render)::|rapier3d::|MILL[a-zA-Z]\d{3})")
LEGAL = re.compile(r"(?i)(?:^|/)(?:licen[cs]e|notice|attributions?|third[-_ ]?party[-_ ]?notices?)(?:\.(?:txt|md))?$")


def inspect(name, block, *, attribution=False):
    path = name.replace("!", "/")
    require(not FILES.search(path), "obsolete build input")
    require(not BINARY.search(block), "obsolete binary or bank signature")
    if block and b"\0" in block and not block.startswith((b"\xff\xfe", b"\xfe\xff")):
        return
    if block.startswith((b"\xff\xfe", b"\xfe\xff")):
        text = block.decode("utf-16", errors="replace")
    else:
        text = block.decode("utf-8", errors="replace") if block else path
    text = unquote(text).replace("\\", "/")
    if attribution and block:
        require(not re.search(r"(?i)\bcargo\s+(build|run|install|test)\b", text), "build command in attribution")
    else:
        require(not DEPENDENCY.search(text), "obsolete dependency")
        require(not HISTORY.search(text), "obsolete terminology")
    if not block or name == "command" or "/workflows/" in path or path.endswith(("Dockerfile", ".json", ".sh")):
        require(not GUI.search(text), "forbidden Editor or desktop automation")
    if name == "command":
        require(not re.search(r"(?i)(?:^|[/ ])cargo(?:\.exe)?(?: |$)", text), "obsolete process")
        if re.search(r"(?i)(?:^|/)unity install ", text):
            require(" --headless " in f" {text} ", "missing dedicated Editor selector")
        if re.search(r"(?:^|/)Unity(?:\s|$)", text):
            require(re.match(r"^/opt/unity/editors/[\d.f]+/Editor/Unity ", text)
                    and "-batchmode" in text and "-nographics" in text, "unexpected Editor invocation")


def git(root, *args):
    env = dict(os.environ, GIT_OPTIONAL_LOCKS="0", GIT_NO_LAZY_FETCH="1")
    return subprocess.check_output(["git", "-C", str(root), *args], env=env, stderr=subprocess.DEVNULL)


def files(root, revision):
    result = {}
    for row in git(root, "ls-tree", "-r", "-z", revision).split(b"\0")[:-1]:
        info, path = row.split(b"\t", 1)
        mode, kind, oid = info.decode().split()
        require(kind == "blob" and mode in ("100644", "100755"), "linked source or submodule")
        result[path.decode()] = oid
    return result


def mapped(rows, frozen, tracked, records):
    resolved = {}
    for row in rows:
        target = str(quality.relative(row["target"]))
        action = row["action"]
        require(target in tracked and row["reason"].strip() and row["paths"], "missing destination or rationale")
        for path in row["paths"]:
            source = frozen[path]
            require(path not in resolved and source["test"] == row["test"], "overlapping or wrong path resolution")
            if action == "retained":
                require(path == target and source["owner"] in ("hosting", "guidance", "verification"),
                        "invalid retained responsibility")
            elif action == "withdrawn":
                require(path not in tracked and records[row["approval"]]["kind"] == "approval",
                        "feature withdrawal needs an explicit decision")
            else:
                require(action == "replaced" and (path == target or path not in tracked),
                        "source still present alongside replacement")
            resolved[path] = {"action": action, "target": target, "reason": row["reason"]}
    return resolved


def verify_case(row, owner, records, tests):
    require(row["owner"] == owner and row["result"] == "passed" and row["test"] in tests,
            "missing or unsuccessful test")
    require(row["baseline"].strip() and row["observed"].strip() and records[row["reference"]]["kind"] == "reference"
            and records[row["artifact"]]["kind"] in ("observation", "approval", "metrics"),
            "missing baseline, observation or artifact")
    require(type(row["seconds"]) in (int, float) and math.isfinite(row["seconds"]) and row["seconds"] > 0,
            "missing test timing")
    if row["id"] == "review.clean":
        require(row["reviewer"].strip() and row["reviewer"] != row["implementer"], "independent review missing")
    if row["id"] == "art.review":
        require(records[row["artifact"]]["kind"] == "approval", "creative director approval missing")


def audit(root, evidence):
    frozen = baseline.inventory()
    cases = obligations(frozen)
    revision = git(root, "rev-parse", "HEAD").decode().strip()
    tracked = files(root, revision)
    original = files(baseline.ROOT, baseline.BASE)
    problems = defaultdict(list)
    report = {"revision": revision, "baseline": baseline.BASE, "paths": len(frozen["files"]),
              "owners": Counter(item["owner"] for item in frozen["files"].values()),
              "banks": Counter(b["kind"] for b in frozen["banks"].values()),
              "removed": len(original.keys() - tracked.keys()), "problems": problems}
    if git(root, "status", "--porcelain=v1", "--untracked-files=all"):
        problems["dirty candidate"].append("HEAD")
    ignored = git(root, "ls-files", "--others", "--ignored", "--exclude-standard", "--directory",
                  "--no-empty-directory", "-z")
    if ignored:
        problems["ignored local inputs"].extend(ignored.decode().split("\0")[:-1])
    for name in ("Assets", "Packages/manifest.json", "Packages/packages-lock.json",
                 "ProjectSettings/ProjectVersion.txt", "README.md", "AGENTS.md", ".github/pull_request_template.md",
                 *(f".github/workflows/{name}.yml" for name in ("pr", "verify", "content", "deploy"))):
        if not any(p == name or p.startswith(name + "/") for p in tracked):
            problems["missing production input"].append(name)
    stale = {oid for p, oid in original.items() if FILES.search(p)}
    compressed, indices = {}, []
    for name, oid in tracked.items():
        if name.startswith("migration/"):
            problems["temporary review source"].append(name)
            continue
        if name.startswith("Unity/"):
            problems["nested project path"].append(name)
        if name.startswith("client/web/"):
            problems["retained lobby still in retired client directory"].append(name)
        elif ROOTS.search(name) or FILES.search(name) or oid in stale:
            problems["obsolete path or blob"].append(name)
            continue
        try:
            path = root / quality.relative(name)
            require(path.is_file() and not path.is_symlink(), "missing tracked source")
            legal = bool(LEGAL.search(name))
            if legal:
                require(path.suffix in ("", ".txt", ".md") and b"\0" not in path.read_bytes(), "invalid attribution")
            visitor = quality.Contents(lambda member, block: inspect(member, block, attribution=legal and member == name))
            with path.open("rb") as stream:
                visitor.scan(name, stream)
            require(not visitor.binaries, "compiled program in source tree")
            if name.endswith(".br"):
                require(name.endswith(".island.br") and path.name not in compressed, "unknown Brotli source")
                compressed[path.name] = visitor.files[name]
            if path.name == "islands.index":
                indices.append(visitor.files[name])
            if legal:
                report.setdefault("attributions", {})[name] = visitor.files[name]
        except Exception as exc:
            problems[str(exc) if isinstance(exc, ValueError) else "uninspectable file"].append(name)

    if quality.inventory_digest(compressed) != COMPRESSED or indices != [INDEX]:
        problems["missing or changed compressed catalogue"].append("38 verified source pages and index")

    records, tests, resolutions, rows = {}, set(), {}, {}
    try:
        main = git(root, "rev-parse", "--verify", "refs/remotes/origin/main").decode().strip()
        report["main"] = main
        git(root, "merge-base", "--is-ancestor", baseline.BASE, main)
        git(root, "merge-base", "--is-ancestor", main, revision)
        changed = git(root, "diff", "--no-renames", "--name-only", "-z", baseline.BASE, main).decode().split("\0")[:-1]
        report["mainChanges"] = changed
        require(not evidence.is_relative_to(root), "evidence must be outside the tested project")
        require((evidence / "report.json").is_file() and not (evidence / "report.json").is_symlink(),
                "missing independent report.json")
        ledger = quality.read_json(evidence / "report.json")
        require(ledger["version"] == 1 and ledger["baseline"] == baseline.BASE and ledger["revision"] == revision
                and ledger["main"] == main, "wrong review revision")
        require(ledger["attributions"] == report.get("attributions", {}), "unreviewed attribution")
        require(set(ledger["mainChanges"]) == set(changed) and all(item["test"] in cases and item["reason"].strip()
                for item in ledger["mainChanges"].values()), "unreconciled change on main")
        require(isinstance(ledger["risks"], list), "missing residual risk assessment")
        report["risks"] = ledger["risks"]
        rows = quality.unique(ledger["checks"], "id")
        require(rows.keys() <= cases.keys(), "unknown behavior")
        records, tests = quality.release(evidence, ledger["artifacts"], revision, inspect, CATALOGUE)
        resolutions = mapped(ledger["resolutions"], frozen["files"], tracked, records)
    except Exception as exc:
        reason = str(exc) if isinstance(exc, ValueError) else type(exc).__name__
        if isinstance(exc, KeyError):
            reason = f"missing field or invalid reference {exc}"
        problems["unverified review"].append(reason)
    report["artifacts"] = records
    report["inventory"] = {p: dict(v, **resolutions.get(p, {})) for p, v in frozen["files"].items()}
    report["resolved"] = len(resolutions)
    report["missingPaths"] = sorted(frozen["files"].keys() - resolutions.keys())
    checks = report["checks"] = {}
    for key, (owner, assertion) in cases.items():
        item = checks[key] = dict(owner=owner, assertion=assertion, result="missing")
        if key in rows:
            row = rows[key]
            try:
                verify_case(row, owner, records, tests)
                if key.startswith("bank."):
                    bank = frozen["banks"][key[5:]]
                    require(row["sourceSha256"] == bank["sha256"]
                            and records[row["artifact"]]["sha256"] != bank["sha256"], "unreconciled bank")
                item.update(row, assertion=assertion)
            except (KeyError, TypeError, ValueError, AttributeError):
                item["result"] = "skipped" if row.get("result") == "skipped" else "unverified"
    report["behaviors"] = Counter(item["result"] for item in checks.values())
    report["status"] = ("passed" if not problems and not report["missingPaths"]
                        and report["behaviors"]["passed"] == len(cases) else "blocked")
    return report


def main():
    # Include the archived inventory helper in the local-only Git policy.
    os.environ.update(GIT_OPTIONAL_LOCKS="0", GIT_NO_LAZY_FETCH="1")
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--report-only", action="store_true")
    mode.add_argument("--self-test", action="store_true")
    parser.add_argument("--tree", type=Path, default=baseline.ROOT)
    parser.add_argument("--evidence", type=Path)
    args = parser.parse_args()
    if args.self_test:
        import controls
        return controls.run()
    root = args.tree.resolve()
    evidence = args.evidence or root.parent / (root.name + "-evidence")
    try:
        report = audit(root, evidence.resolve())
    except Exception as exc:
        print("BLOCKED unable to verify the frozen inventory or candidate:", type(exc).__name__, file=sys.stderr)
        return 2
    if args.report_only:
        print(json.dumps(report, sort_keys=True, indent=2, allow_nan=False))
        return 0
    print(report["status"].upper(), report["revision"])
    print(f"{report['resolved']}/{report['paths']} paths resolved. {len(report['checks'])} required behaviors.",
          dict(report["behaviors"]))
    for reason, names in sorted(report["problems"].items()):
        print(f"{len(names)} {reason}.", ", ".join(names[:3]))
    return int(report["status"] != "passed")


if __name__ == "__main__":
    raise SystemExit(main())

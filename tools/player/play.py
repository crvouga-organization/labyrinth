"""Continue the chosen expedition from a private, known working profile."""

from __future__ import annotations

from dataclasses import dataclass
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
import time
import uuid

from .build import Build, Checkout, local, read_json, receipt_path, require
from .launch import Child, player_args, player_ready, valid_profile, valid_seed
from .package import file_digest, package_digest


def publish(path, data):
    temporary = path.with_suffix(f".{uuid.uuid4().hex}.tmp")
    with temporary.open("x", encoding="utf-8") as stream:
        json.dump(data, stream, sort_keys=True, allow_nan=False)
        stream.write("\n")
        stream.flush()
        os.fsync(stream.fileno())
    os.replace(temporary, path)


def profile_digest(data, profile):
    """The session validates the contents on admission. Check publication here."""
    profiles = local(data / "profiles")
    selected = next((local(p) for p in profiles.iterdir() if p.name == profile), None)
    require(selected and selected.is_dir(), "The rendered seat has no saved profile")

    def present(path):
        return local(path).is_file() and path.stat().st_size > 0

    require(present(selected / "room.save") and present(selected / "room.chart") and
            any(present(ticket) for ticket in selected.glob("*.ticket")),
            "The expedition is missing its checkpoint, island chart or private return record")
    return package_digest(profiles)


@dataclass
class Expedition:
    work: Path
    seed: str
    previous: dict | None

    @property
    def index(self):
        return local(self.work / "history" / f"{self.seed}.json")

    @classmethod
    def select(cls, work, seed, profile, recover):
        history = local(work / "history")
        history.mkdir(mode=0o700, exist_ok=True)
        if profile is not None:
            require(valid_profile(profile), "Expected a local profile ID")
            matches = [p.stem for p in history.glob("*.json") if
                       read_json(p)["current"]["profile"] == profile]
            require(len(matches) == 1, "Profile not found in this checkout")
            seed = matches[0]
        require(valid_seed(seed), "Expected a decimal island seed")
        index = local(history / f"{seed}.json")
        entry = None
        if index.exists():
            records = read_json(index)
            entry = records["previous" if recover else "current"]
            require(isinstance(entry, dict) and valid_profile(entry.get("profile")) and
                    (profile is None or entry["profile"] == profile) and
                    re.fullmatch("[0-9a-f]{32}", entry["session"]),
                    "Missing or damaged local profile record")
        else:
            require(not recover and profile is None, "No previous expedition to recover")
        return cls(work, seed, entry)

    def prepare(self, build, session):
        data = session / "data"
        if self.previous is None:
            data.mkdir()
            return {"seed": self.seed}
        require(self.previous["compatibility"] == build.compatibility,
                "This build cannot resume the saved expedition. The original data is untouched.")
        source = local(self.work / "play" / self.previous["session"] / "data")
        # No trial may edit the only working copy, even on a crash during import.
        profile = self.previous["profile"]
        require(source.is_dir() and profile_digest(source, profile) == self.previous["profilesSha256"],
                "Saved expedition changed or is incomplete. Use --recover for the preceding clean session.")
        shutil.copytree(source / "profiles", data / "profiles", symlinks=True)
        settings = local(source / "desktop.settings")
        if settings.is_file():
            shutil.copyfile(settings, data / settings.name)
        require(profile_digest(data, profile) == self.previous["profilesSha256"], "Profile changed while copying")
        return {"profile": profile}

    def commit(self, build, session, ready):
        # Keep the next older copy available for an explicit recovery. Never
        # infer a profile path from its ID or discard a failed trial's files.
        record = {"session": session.name, "profile": ready["profile"],
                  "compatibility": build.compatibility, "packageSha256": build.digest,
                  "revision": build.identity["revision"],
                  "profilesSha256": profile_digest(session / "data", ready["profile"])}
        publish(self.index, {"current": record, "previous": self.previous})
        self.previous = record


def play(root, work, lock, target, options):
    expedition = Expedition.select(work, options.seed, options.profile, options.recover)
    modes = {"offscreen": options.offscreen, "silent": options.silent}
    receipt = receipt_path(root, target)
    with tempfile.TemporaryDirectory(dir=work, prefix="packages-") as stage:
        def prepare_build():
            return Build.stage(Checkout.inspect(root), target, Path(stage) / uuid.uuid4().hex)

        build = prepare_build()
        while True:
            session = local(work / "play" / uuid.uuid4().hex)
            (session / "output").mkdir(parents=True)
            selection = expedition.prepare(build, session)
            args = player_args(session, **selection, **modes)
            print(f"Play Labyrinth · {build.identity['revision'][:12]} · {session}", flush=True)
            replacement = None
            observed = build.receipt_sha256
            last_error = None
            player = Child(build.executable, args, session, lock, **modes)
            try:
                ready = player_ready(player.await_file("player-ready.json"), **selection, **modes)
                if not options.offscreen and not options.watch:
                    player.process.wait()
                elif options.watch:
                    while player.process.poll() is None:
                        time.sleep(0.5)
                        # The builder publishes this small file atomically, only
                        # after the entire new package has passed verification.
                        try:
                            signature = file_digest(receipt)
                            if signature == observed:
                                continue
                            observed = signature
                            candidate = prepare_build()
                            require(candidate.compatibility == build.compatibility,
                                    "New package is incompatible with the active expedition")
                            if candidate.digest != build.digest:
                                replacement = candidate
                                break
                        except (OSError, ValueError, subprocess.SubprocessError) as error:
                            if str(error) != last_error:
                                print(f"Keeping the current expedition. {error}", flush=True)
                                last_error = str(error)
            except KeyboardInterrupt:
                # Let the player finish pending photos and checkpoint the session.
                if not (session / "output/player-ready.json").is_file():
                    raise
                ready = player_ready(session / "output/player-ready.json", **selection, **modes)
            finally:
                player.stop()
            player.check_exit()
            expedition.commit(build, session, ready)
            if replacement is None:
                return
            build = replacement

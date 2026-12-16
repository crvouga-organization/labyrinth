"""Observe one isolated voyage with independent packaged players."""

from contextlib import ExitStack
from dataclasses import dataclass
from pathlib import Path
import tempfile
import time
import uuid

from . import actions
from .build import Build, Checkout, PRODUCTS, local, require
from . import evidence
from .launch import Child, player_args, player_ready, room_address, server_args
from . import media
from .package import file_digest, package_digest
from .play import publish


@dataclass
class Observer:
    child: Child
    request: dict
    digest: str
    ready: dict

    def check(self, player, raw, options, encoders):
        self.child.check_exit()
        output = self.child.output
        observed = evidence.validate_observation(output, self.request, self.digest, player, self.ready)
        measured, pictures = evidence.trace_frames(output, observed, self.ready, self.request, options.warmup_us)
        evidence.trace_inputs(output, self.request, observed, self.ready, raw)
        evidence.trace_contacts(output, observed)
        movie = None
        if self.request["movie"]:
            movie = media.movie(output, pictures, self.request, observed, encoders)
        else:
            media.check_stereo(output, observed, 0, 0, False)
            require(not (output / "frames").exists(), "Unexpected camera capture in timing trace")
        return {"seat": self.request["seat"], "source": "recorded" if raw is not None else
                ("neutral" if self.request["seat"] or options.offscreen else "manual"),
                "launchToReadyFileMs": round(self.child.ready_ms, 2), "offscreen": self.ready["offscreen"],
                "silent": self.ready["silent"], "observation": observed, "measurements": measured,
                "movie": movie, "outputSha256": package_digest(output)}


def mount(directory):
    (directory / "data").mkdir(parents=True)
    (directory / "output").mkdir()
    return directory


def review(root, work, lock, target, options):
    raw = actions.read_actions(options.actions, options.seed, options.crew)
    checkout = Checkout.inspect(root)
    session = uuid.uuid4().hex
    directory = local(work / "review" / session)
    directory.mkdir(mode=0o700, parents=True)
    observers = []
    server = None
    with tempfile.TemporaryDirectory(dir=work, prefix="packages-") as stage:
        staging = Path(stage)
        player = Build.stage(checkout, target, staging)
        if options.crew > 1:
            server = player if target == "mac" else Build.stage(checkout, "server", staging)
            require(server.identity == player.identity, "Server and player were built from different inputs")
        encoders = None if options.timings_only else media.tools()
        print(f"Review Labyrinth · seed {options.seed} · crew {options.crew} · {directory}", flush=True)
        with ExitStack() as processes:
            address = None
            if server:
                room = mount(directory / "room")
                args = server_args(room, options.seed, desktop=target == "mac")
                authority = Child(server.executable, args, room, lock)
                processes.callback(authority.stop)
                address = room_address(authority.await_file("endpoint"))

            # Start seats in order so the chosen observer owns seat zero.
            for seat in range(options.crew):
                client = mount(directory / f"seat-{seat}")
                output = client / "output"
                request = actions.request(options, seat, raw, session, player.digest)
                publish(output / "review.json", request)
                if raw is not None:
                    (output / "actions.csv").write_bytes(raw)
                digest = file_digest(output / "review.json")
                modes = {"offscreen": options.offscreen or seat > 0, "silent": options.silent or seat > 0}
                args = player_args(client, seed=None if address else options.seed, join=address, **modes)
                args += ["-screen-fullscreen", "0", "-screen-width", "1280", "-screen-height", "720"]
                child = Child(player.executable, args, client, lock, **modes)
                processes.callback(child.stop)
                seated = player_ready(child.await_file("player-ready.json"), seed=options.seed,
                                      seat=seat, hosted=server is not None, **modes)
                observers.append(Observer(child, request, digest, seated))

            for observer in observers:
                (observer.child.output / "begin").touch(exist_ok=False)
            limit = (sum(options.clip) / 1e6 if options.clip[1] else 3600) + 30
            deadline = time.monotonic() + limit
            while True:
                if server:
                    authority.check_running()
                for observer in observers:
                    observer.child.check_running()
                if all((o.child.output / "observation.json").is_file() for o in observers):
                    break
                require(time.monotonic() < deadline, f"Incomplete review. Raw observations retained in {directory}")
                time.sleep(0.1)

        if server:
            authority.check_exit()
        for build in (player, server if server is not player else None):
            if build:
                require(package_digest(staging / PRODUCTS[build.target][0]) == build.digest,
                        "Package changed during review")

    seats = [observer.check(player, raw, options, encoders) for observer in observers]
    evidence.write_recording(directory, options.seed, [s["observation"]["inputs"] for s in seats])
    result = {
        "format": 1, "seed": options.seed, "crew": options.crew, "build": player.identity,
        "dirty": checkout.dirty, "packageSha256": player.digest, "platform": target,
        "receiptSha256": player.receipt_sha256,
        "room": "loopback" if server else "solo", "serverPackageSha256": server.digest if server else None,
        "serverReceiptSha256": server.receipt_sha256 if server else None,
        "serverLaunchToReadyFileMs": round(authority.ready_ms, 2) if server else None,
        "requestedActionsSha256": observers[0].request["actionsSha256"],
        "submittedActionsSha256": file_digest(directory / "actions.csv"),
        "scope": "clip" if options.clip[1] else "voyage", "clipStartUs": options.clip[0],
        "clipLengthUs": options.clip[1], "warmupUs": options.warmup_us, "seats": seats,
        "timing": "Seated render callback intervals. Unity CPU and GPU samples arrive separately.",
        "startup": "Process launch through readiness file detection, polled at 50 ms.",
        "capture": "Trace only" if options.timings_only else "Trace, camera readback and encoding on seat zero",
        "unmeasured": ["display presentation", "server tick processing time", "streaming stall causes",
                       "network bandwidth", "audio device latency"]
    }
    publish(directory / "report.json", result)
    print(f"Local study · {directory / 'report.json'}")

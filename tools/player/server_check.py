"""Verify the Linux authority starts, admits a guest, saves and exits."""

import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import signal
import subprocess
import sys
import tempfile


ROOT = Path(__file__).resolve().parents[2]
if not __package__:
    sys.path.insert(0, str(ROOT / "tools"))

from player.build import Build, Checkout, PRODUCTS, native_host, git, local, read_json, require
from player.launch import Child, exclusive, room_address, server_args
from player.package import file_digest, package_digest


SEED = "7"

# The same diagnostic guest checks chart framing, seat confirmation and
# the first neutral command in room tests. Keep the return ticket in Node.
GUEST = """
import { createHash } from "node:crypto";
import { once } from "node:events";
import { readFileSync } from "node:fs";
import { hello, probeRoom } from "./room-probe.mjs";

const { address, identity, seed } = JSON.parse(readFileSync(0, "utf8"));
hello(identity);
const failed = new AbortController();
const signal = AbortSignal.any([failed.signal, AbortSignal.timeout(30000)]);
const ws = new WebSocket(address);
ws.addEventListener("error", () => failed.abort(), { once: true });
ws.addEventListener("close", () => failed.abort(), { once: true });
try {
    await once(ws, "open", { signal });
    const guest = await probeRoom(ws, identity, { seed }, signal);
    if (guest.seat !== 0 || guest.ack !== 1n || guest.tick === 0n) throw Error("No first tick");
    process.stdout.write(createHash("sha256").update(guest.bytes).digest("hex"));
} finally {
    ws.close();
}
"""


def guest(node, folder, endpoint, identity):
    request = {"address": room_address(endpoint), "identity": identity, "seed": SEED}
    try:
        result = subprocess.run([node, "--input-type=module", "--eval", GUEST],
                                input=json.dumps(request), text=True, cwd=folder, timeout=35,
                                env={"PATH": os.defpath, "HOME": str(folder), "TMPDIR": str(folder)},
                                stdout=subprocess.PIPE, stderr=subprocess.DEVNULL)
    except subprocess.TimeoutExpired:
        raise ValueError("Timed out waiting for the authority handshake") from None
    require(result.returncode == 0 and re.fullmatch("[0-9a-f]{64}", result.stdout),
            "The local room did not confirm a seat, chart and first command")
    return result.stdout


def generation(room):
    # RoomSave places a little-endian generation first and a SHA-256 last.
    # The authority owns the private accounts and simulation payload.
    path = local(room / "data/room.save")
    require(path.is_file() and 40 < path.stat().st_size <= 1024 * 1024, "Missing room checkpoint")
    data = path.read_bytes()
    value = int.from_bytes(data[:8], "little")
    require(0 < value < 2**53 and hashlib.sha256(data[:-32]).digest() == data[-32:],
            "Invalid room checkpoint")
    return value


def exercise(build, folder, lock, node):
    room = folder / "room"
    (room / "data").mkdir(parents=True)
    (room / "output").mkdir()
    authority = Child(build.executable, server_args(room, SEED), room, lock)
    try:
        endpoint = authority.await_file("endpoint")
        initial = generation(room)
        chart = guest(node, folder, endpoint, build.identity)
        authority.check_running()
    finally:
        authority.stop()
    authority.check_exit()
    require(local(room / "output/stop").is_file(), "Authority exited before a stop request")
    # Admission and departure both commit a checkpoint.
    saved = generation(room)
    require(saved >= initial + 2, "Room did not save admission and departure")
    published = local(room / "data/room.chart")
    require(published.is_file() and 0 < published.stat().st_size <= 64 * 1024 * 1024 and
            file_digest(published) == chart, "Guest and saved island charts differ")
    return {"seed": SEED, "readyMs": round(authority.ready_ms), "generation": saved, "ack": 1}


def check(root=ROOT):
    require(native_host() == "linux", "A Linux x86-64 host is required")
    checkout = Checkout.inspect(root)
    if os.environ.get("GITHUB_ACTIONS") == "true":
        require(checkout.revision == os.environ.get("GITHUB_SHA"), "Checkout differs from the workflow")
    with exclusive(root) as (work, lock), tempfile.TemporaryDirectory(dir=work) as temp:
        folder = Path(temp)
        build = Build.stage(checkout, "server", folder, local_server=True)
        node = shutil.which("node")
        require(node, "Node.js with built-in WebSocket support is required")
        # Load the guest from precisely the commit bound to this package.
        for name in ("room-probe.mjs", "room-contract.json"):
            text = git(root, "show", f"{checkout.revision}:platform/cloudflare/{name}")
            (folder / name).write_text(text + "\n", encoding="utf-8")
        require(build.compatibility == read_json(folder / "room-contract.json"),
                "Server and room protocol differ")
        result = exercise(build, folder, lock, node)
        require(package_digest(folder / PRODUCTS["server"][0]) == build.digest,
                "Server package changed while running")
        return {**result, "revision": checkout.revision, "packageSha256": build.digest,
                "protocol": build.identity["protocol"]}


def main():
    if len(sys.argv) != 1:
        sys.exit("Usage: python3 -IB tools/player/server_check.py")
    os.umask(0o077)

    def cancel(*_):
        signal.signal(signal.SIGTERM, signal.SIG_IGN)
        raise KeyboardInterrupt

    signal.signal(signal.SIGTERM, cancel)
    try:
        print(json.dumps(check(), sort_keys=True))
    except KeyboardInterrupt:
        sys.exit(130)
    except (OSError, ValueError, TypeError, KeyError, subprocess.SubprocessError) as error:
        sys.exit(f"Server check failed. {error}")


if __name__ == "__main__":
    main()

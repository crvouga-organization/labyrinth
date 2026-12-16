// Run only on an authorized Linux x64 runner with the pinned base already
// present. The server never sees a host mount, external network or published port.
import assert from "node:assert/strict";
import { execFileSync, spawn } from "node:child_process";
import { randomUUID } from "node:crypto";
import { once } from "node:events";
import { join } from "node:path";
import { createInterface } from "node:readline";
import { stageServer } from "./server.mjs";

const options = { cwd: import.meta.dirname, env: { PATH: process.env.PATH }, timeout: 120_000 };
const local = "--host=unix:///var/run/docker.sock";
const docker = (...args) => execFileSync("docker", [local, ...args],
  { ...options, encoding: "utf8", stdio: ["ignore", "pipe", "inherit"] }).trim();

// Share only loopback with a diagnostic guest. Use the same local image as
// its base and mount the runner's Node binary and explicit test inputs there.
export function guestArgs(stage, image, name) {
  const files = ["smoke-guest.mjs", "probe.mjs", "room-probe.mjs", "room-contract.json", "private-store.mjs",
    "offline.mjs", "fixture.mjs", "worker.ts", "rooms.ts", "chart.ts", "package.json",
    "migrations/0001_trophies.sql", "migrations/0002_rooms.sql", "migrations/0003_room_seed.sql"];
  const mount = (src, file) => ["--mount", "type=bind,readonly,src=" + src + ",dst=/verify/" + file];
  return ["run", ...stage.runOptions, "--network=none", "--name", name,
    ...mount(process.execPath, "node"), ...files.flatMap(file => mount(join(import.meta.dirname, file), file)),
    "--entrypoint=/verify/node", image, "/verify/smoke-guest.mjs", stage.json];
}

export function serverArgs(stage, image, guest, store) {
  assert.match(store, /^http:\/\/127\.0\.0\.1:[1-9][0-9]{0,4}$/);
  assert.ok(Number(new URL(store).port) <= 65535);
  return ["run", "-d", ...stage.runOptions, "--network=container:" + guest,
    "--env", "LABYRINTH_STORE=" + store, image];
}

export function checkRuntime(actual, stage, image, guestId) {
  assert.equal(actual.Image, image);
  assert.equal(actual.Config.User, "65534:65534");
  assert.deepEqual(actual.Config.Entrypoint, ["/opt/labyrinth/LabyrinthServer", ...stage.args]);
  assert.deepEqual(actual.Config.Cmd ?? [], []);
  assert.equal(actual.HostConfig.ReadonlyRootfs, true);
  assert.deepEqual(actual.HostConfig.Tmpfs, { "/tmp": "rw,nodev,nosuid,size=67108864,mode=1777" });
  assert.equal(actual.HostConfig.NetworkMode, "container:" + guestId);
  assert.ok(!Object.keys(actual.HostConfig.PortBindings ?? {}).length);
  assert.ok(actual.Mounts.every(mount => mount.Type === "tmpfs" && mount.Destination === "/tmp"));
}

async function smoke() {
  const stage = stageServer();
  assert.ok(process.platform === "linux" && process.arch === "x64", "Use the Linux x64 smoke runner");
  docker("image", "inspect", "--format", "{{.Id}}", stage.base);
  const suffix = randomUUID(), tag = "labyrinth-smoke:" + suffix, guest = "room-guest-" + suffix;
  docker("build", "--network=none", "--pull=false", "--platform=linux/amd64", "-q", "-t", tag, stage.context);
  let id, runner;
  try {
    const image = docker("image", "inspect", "--format", "{{.Id}}", tag);
    assert.match(image, /^sha256:[0-9a-f]{64}$/);
    assert.equal(docker("image", "inspect", "--format", "{{.Os}}/{{.Architecture}}", image), "linux/amd64");
    runner = spawn("docker", [local, ...guestArgs(stage, image, guest)],
      { ...options, stdio: ["ignore", "pipe", "inherit"] });
    const exit = once(runner, "exit");
    let origin;
    const output = createInterface({ input: runner.stdout });
    for await (const line of output) {
      const match = line.match(/Private store (http:\/\/127\.0\.0\.1:[0-9]+)$/);
      if (match) { origin = match[1]; break; }
    }
    assert.ok(origin, "Private store did not start");
    const guestId = docker("inspect", "--format", "{{.Id}}", guest);
    assert.match(guestId, /^[0-9a-f]{64}$/);
    assert.equal(docker("inspect", "--format", "{{.HostConfig.NetworkMode}}", guestId), "none");
    id = docker(...serverArgs(stage, image, guestId, origin));
    const [runtime] = JSON.parse(docker("inspect", id));
    checkRuntime(runtime, stage, image, guestId);
    assert.equal((await exit)[0], 0, "The image failed its four-guest room check");
    assert.equal(docker("inspect", "--format", "{{.State.Running}}", id), "true");
    const empty = performance.now();
    assert.equal(docker("wait", id), "0", "Dedicated server did not stop cleanly");
    assert.ok(performance.now() - empty >= 55_000, "Dedicated server stopped before the idle timeout");
    console.log("Linux image passed the four-guest room, checkpoint and idle shutdown checks.");
  } finally {
    try {
      if (runner) docker("rm", "-f", ...[id, guest].filter(Boolean));
    } finally {
      docker("image", "rm", tag);
    }
  }
}

if (import.meta.main) await smoke();

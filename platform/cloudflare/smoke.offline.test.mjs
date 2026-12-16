import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import { copyFileSync, mkdirSync, mkdtempSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { test } from "node:test";
import { guestArgs, serverArgs, checkRuntime } from "./smoke.mjs";

test("the diagnostic guest can load the Worker using only its mounted files", t => {
  const dir = mkdtempSync(join(tmpdir(), "labyrinth-guest-"));
  t.after(() => rmSync(dir, { recursive: true, force: true }));
  const args = guestArgs({ runOptions: [], json: "{}" }, "image", "check");
  for (const arg of args) {
    const mount = /^type=bind,readonly,src=(.+),dst=\/verify\/(.+)$/.exec(arg);
    if (!mount || mount[2] === "node") continue;
    const path = join(dir, mount[2]);
    mkdirSync(dirname(path), { recursive: true });
    copyFileSync(mount[1], path);
  }
  // A normal import in this checkout can find files missing from the container.
  execFileSync(process.execPath, ["--input-type=module", "--eval", `
    import { test } from "node:test";
    import { offline } from "./offline.mjs";
    import "./private-store.mjs";
    import "./probe.mjs";
    import "./room-probe.mjs";
    test("open the room store", t => { offline(t).room("mill"); });
  `], { cwd: dir, env: { HOME: dir }, timeout: 10_000 });
});

test("only the diagnostic process gets fixtures and both run on private loopback", () => {
  const scratch = "rw,nodev,nosuid,size=67108864,mode=1777";
  const stage = {
    entrypoint: ["/bin/sh", "/opt/room.sh", "/opt/labyrinth/LabyrinthServer",
      "-batchmode", "-nographics", "-noaudio", "-job-worker-count", "1", "-logFile", "-"],
    runOptions: ["--pull=never", "--platform=linux/amd64", "--read-only", "--tmpfs=/tmp:" + scratch],
    json: '{"identity":{}}',
  };
  const image = "sha256:" + "7".repeat(64);
  const probe = guestArgs(stage, image, "check");
  assert.ok(probe.includes("--network=none"));
  assert.deepEqual(probe.slice(-4), ["--entrypoint=/verify/node", image, "/verify/smoke-guest.mjs", stage.json]);
  for (const mount of probe.filter(value => value.startsWith("type=bind")))
    assert.match(mount, /^type=bind,readonly,src=.+,dst=\/verify\/(node|[-\w.]+\.(mjs|json|ts)|schema\/\w+\.sql)$/);
  const server = serverArgs(stage, image, "check", "http://127.0.0.1:31888");
  assert.deepEqual(server, ["run", "-d", ...stage.runOptions, "--network=container:check",
    "--env", "LABYRINTH_STORE=http://127.0.0.1:31888", image]);
  for (const store of ["http://127.0.0.1:65536", "http://127.0.0.1:0", "http://remote", "http://127.0.0.1:4/room"])
    assert.throws(() => serverArgs(stage, image, "check", store));
  const runtime = {
    Image: image, Mounts: [], Config: { User: "65534:65534", Entrypoint: [...stage.entrypoint] },
    HostConfig: { ReadonlyRootfs: true, Tmpfs: { "/tmp": scratch }, NetworkMode: "container:check", PortBindings: {} },
  };
  checkRuntime(runtime, stage, image, "check");
  assert.throws(() => checkRuntime(runtime, stage, "another-image", "check"));
  assert.throws(() => checkRuntime(runtime, stage, image, "other"));
  assert.throws(() => checkRuntime({ ...runtime, Mounts: [{ Type: "bind" }] }, stage, image, "check"));
  for (const [group, field, value] of [
    ["Config", "User", "0:0"], ["Config", "Entrypoint", ["other"]], ["Config", "Cmd", ["extra"]],
    ["HostConfig", "ReadonlyRootfs", false], ["HostConfig", "Tmpfs", {}],
    ["HostConfig", "NetworkMode", "host"], ["HostConfig", "PortBindings", { "8080/tcp": [] }],
  ]) {
    const changed = structuredClone(runtime);
    changed[group][field] = value;
    assert.throws(() => checkRuntime(changed, stage, image, "check"));
  }
});

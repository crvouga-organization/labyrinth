// The only source of native paths is this worktree's verified build context.
import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import { readFileSync, realpathSync } from "node:fs";
import { networkInterfaces } from "node:os";
import { dirname, join } from "node:path";
import { stagedIdentity } from "./room-probe.mjs";

export function imagePath(context) {
  assert.match(context, /^target\/server-[0-9a-f]{64}$/, "Invalid staged server context");
  return "./" + context + "/Dockerfile";
}

export function stageServer() {
  return stage(false);
}

export function stageLoopback() {
  // The packaged listener binds all interfaces. Verify isolation before
  // staging the first copy and again before restarting it.
  const interfaces = Object.values(networkInterfaces()).flat();
  assert.ok(interfaces.some(i => i.address === "127.0.0.1") && interfaces.every(i => i.internal),
    "Run the hosted test in a Linux network namespace with only loopback up");
  return stage(true);
}

function stage(loopback) {
  const command = ["-B", "server_image.py"];
  const env = { PATH: process.env.PATH };
  if ("GITHUB_ACTIONS" in process.env) env.GITHUB_ACTIONS = "true";
  else if (loopback) command.push("--loopback");
  const json = execFileSync("python3", command, {
    cwd: import.meta.dirname, encoding: "utf8", env,
    stdio: ["ignore", "pipe", "pipe"], timeout: 120_000,
  });
  const { context, packageSha256, runOptions } = JSON.parse(json);
  const identity = stagedIdentity(json);
  const local = /^target\/loopback-[0-9a-f]{64}$/.test(context);
  if (local) {
    assert.ok(loopback && !env.GITHUB_ACTIONS && identity.id === 0n && runOptions === undefined,
      "Only local Worker tests accept a native validation server");
  }
  const folder = local ? import.meta.dirname : join(import.meta.dirname, dirname(imagePath(context)));
  const recipe = readFileSync(join(folder, "Dockerfile"), "utf8");
  const entrypoint = JSON.parse(recipe.split("ENTRYPOINT ")[1]);
  const [shell, placement, product, ...args] = entrypoint;
  assert.deepEqual([shell, placement], ["/bin/sh", "/opt/room.sh"]);
  assert.equal(product, "/opt/labyrinth/LabyrinthServer");
  const executable = join(import.meta.dirname, context, "Server/LabyrinthServer");
  assert.equal(realpathSync(executable), executable);
  // Exercise the container's scheduling policy in both hosted recovery
  // tests. A private workstation lobby can run several uncapped rooms.
  const hosted = { executable: shell, args: [join(folder, "room.sh"), executable, ...args] };
  if (local) return { context, executable, args, hosted, identity, packageSha256 };
  const base = recipe.split("\n", 1)[0].split(" ").at(-1);
  return { context, executable, args, hosted, identity, packageSha256, entrypoint, runOptions, base, json };
}

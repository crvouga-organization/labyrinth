// The only source of native paths is this worktree's verified build context.
import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import { readFileSync, realpathSync } from "node:fs";
import { join } from "node:path";
import { stagedIdentity } from "./room-probe.mjs";

export function imagePath(context) {
  assert.match(context, /^target\/server-[0-9a-f]{64}$/, "Invalid staged server context");
  return "./" + context + "/Dockerfile";
}

export function stageServer() {
  const json = execFileSync("python3", ["-B", "server_image.py"], {
    cwd: import.meta.dirname, encoding: "utf8", env: { PATH: process.env.PATH },
    stdio: ["ignore", "pipe", "pipe"], timeout: 120_000,
  });
  const { context, packageSha256, runOptions } = JSON.parse(json);
  const identity = stagedIdentity(json);
  const recipe = readFileSync(join(import.meta.dirname, imagePath(context)), "utf8");
  const [product, ...args] = JSON.parse(recipe.split("ENTRYPOINT ")[1]);
  assert.equal(product, "/opt/labyrinth/LabyrinthServer");
  const executable = join(import.meta.dirname, context, "Server/LabyrinthServer");
  assert.equal(realpathSync(executable), executable);
  const base = recipe.split("\n", 1)[0].split(" ").at(-1);
  return { context, executable, args, identity, packageSha256, runOptions, base, json };
}

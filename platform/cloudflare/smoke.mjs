// Exercise the packaged Linux loader, non-root entrypoint and a real tick.
import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import { randomUUID } from "node:crypto";
import { once } from "node:events";
import { existsSync } from "node:fs";
import { setTimeout as wait } from "node:timers/promises";
import { hello, input, tick } from "./probe.mjs";

if (!existsSync("target/release/server")) {
  throw new Error("Run cargo build --locked --release -p server --target-dir target here first");
}
const docker = (...args) => execFileSync("docker", args, { encoding: "utf8" }).trim();
const tag = "labyrinth-smoke:" + randomUUID();
docker("build", "--platform", "linux/amd64", "-q", "-t", tag, ".");
let id;
try {
  id = docker("run", "--platform", "linux/amd64", "--read-only", "-d", "-p", "127.0.0.1::8080", tag);
  for (let i = 0; i < 100; i++) {
    if (docker("logs", id).includes("0.0.0.0:8080")) break;
    assert.equal(docker("inspect", "--format", "{{.State.Running}}", id), "true", "server exited");
    await wait(100);
  }
  const address = docker("port", id, "8080/tcp");
  assert.match(address, /^127\.0\.0\.1:\d+$/);
  const ws = new WebSocket(`ws://${address}/room`);
  ws.binaryType = "arraybuffer";
  const event = type => once(ws, type, { signal: AbortSignal.timeout(5000) });
  const exchange = async data => {
    const reply = event("message");
    ws.send(data);
    return Buffer.from((await reply)[0].data);
  };
  try {
    await event("open");
    const welcome = await exchange(hello());
    assert.equal(welcome.readUInt32LE(), 0);
    assert.equal(welcome[4], 0);
    const first = tick(await exchange(input(1)));
    assert.ok(tick(await exchange(input(2))) > first);
    console.log("Linux image accepted Hello and returned a live tick.");
  } finally {
    ws.close();
  }
} finally {
  if (id) docker("rm", "-f", id);
  docker("image", "rm", tag);
}

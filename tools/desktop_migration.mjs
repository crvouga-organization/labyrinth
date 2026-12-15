// Exercise the actual shipping binary against bytes written by the v7 authority.
// All room data is synthetic. There is no option to read a player's checkpoint.
import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import { once } from "node:events";
import { mkdir, mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join, resolve } from "node:path";
import { setTimeout as delay } from "node:timers/promises";
import { gunzipSync, gzipSync } from "node:zlib";
import { hello, input, tick } from "../platform/cloudflare/probe.mjs";

const fixture = new URL("fixtures/authority-v7.gz", import.meta.url);
const wire = await readFile(new URL("../wire/src/lib.rs", import.meta.url), "utf8");
const protocol = Number(wire.match(/^pub const VERSION: u32 = (\d+);/m)?.[1]);
assert(Number.isInteger(protocol) && protocol > 7, "Cannot locate the current wire protocol");
const record = process.argv[2] === "--record-v7";
const server = resolve(process.argv[record ? 3 : 2]);
const home = await mkdtemp(join(tmpdir(), "labyrinth-upgrade-"));
const save = join(home, "synthetic.save");
const members = [0, 1, 2, 3];
const limit = () => ({ signal: AbortSignal.timeout(10000) });

function exampleTicket(i) {
  const ticket = Buffer.alloc(16);
  ticket.writeUInt32LE(i + 1);
  return ticket;
}

async function send(socket, packet) {
  const message = once(socket, "message", limit());
  socket.send(packet);
  return Buffer.from((await message)[0].data);
}

async function run(legacy, priorTick) {
  // Request a different world when reopening. A reset must fail the seed and seat checks.
  const child = spawn(server, ["127.0.0.1:0", legacy ? "7" : "88", save], {
    cwd: home, env: { LAB_DESKTOP_PIPE: "1", LAB_DESKTOP_WORLD_ID: "1" },
    stdio: ["pipe", "pipe", "inherit"],
  });
  const sockets = [];
  try {
    const [line] = await once(child.stdout, "data", limit());
    const host = line.toString().trim();
    assert.match(host, /^127\.0\.0\.1:\d+$/);
    async function joinSeat(packet) {
      const socket = new WebSocket("ws://" + host + "/room");
      sockets.push(socket);
      socket.binaryType = "arraybuffer";
      await once(socket, "open", limit());
      return send(socket, packet);
    }
    // Only the legacy fixture writer predates the compiled survey handshake.
    const original = Buffer.alloc(20);
    original.writeUInt32LE(7);
    if (!legacy) {
      const stale = hello(exampleTicket(0));
      assert.equal(stale.readUInt32LE(), protocol, "Update the shipping protocol probe");
      stale.writeUInt32LE(protocol - 1);
      const denied = await joinSeat(stale);
      assert.equal(denied.readUInt32LE(0), 1, "Stale client unexpectedly joined");
      assert.match(denied.subarray(12).toString(), /incompatible protocol/);
      const mismatch = hello(exampleTicket(0));
      mismatch[20] ^= 1; // First byte of the world catalogue signature.
      const rejected = await joinSeat(mismatch);
      assert.equal(rejected.readUInt32LE(), 1, "Mismatched world catalogue unexpectedly joined");
      assert.match(rejected.subarray(12).toString(), /world content differs/);
    }
    const seats = [];
    const tickets = [];
    for (const i of members) {
      const reply = await joinSeat(legacy ? original : hello(exampleTicket(i)));
      assert.equal(reply.readUInt32LE(0), 0, "Unexpected rejection restoring seat " + i);
      assert.equal(reply[4], i, "Seat changed during restore");
      assert.equal(reply.readBigUInt64LE(21), 7n, "World was replaced during restore");
      tickets.push(reply.subarray(5, 21));
      if (!legacy) assert(tickets[i].equals(exampleTicket(i)), "Ticket changed during restore");
      seats.push(sockets.at(-1));
    }
    let latest;
    for (let seq = 1; seq <= (legacy ? 18 : 3); seq++) {
      const updates = await Promise.all(seats.map(s => send(s, input(seq))));
      latest = updates.map(tick).reduce((a, b) => a < b ? a : b);
      assert(latest > priorTick, "World clock reset on migration or restart");
      priorTick = latest;
    }
    for (const s of seats) s.close();
    if (legacy) {
      // v7 predates stdin shutdown. Wait for all four disconnects to be persisted.
      const account = i => 8 + 24 * i;
      let bytes;
      for (let n = 0; n < 100; n++) {
        await delay(50);
        bytes = await readFile(save);
        if (members.every(i => bytes.readBigUInt64LE(account(i) + 16) !== 0n)) break;
      }
      for (const i of members) {
        const start = account(i);
        assert(bytes.subarray(start, start + 16).equals(tickets[i]));
        assert(bytes.readBigUInt64LE(start + 16) > 0n);
        // Replace every OS-generated ticket and wall-clock timestamp.
        exampleTicket(i).copy(bytes, start);
        bytes.writeBigUInt64LE(0n, start + 16);
      }
      assert.equal(bytes.readUInt32LE(112), 7);
      await mkdir(new URL(".", fixture), { recursive: true });
      await writeFile(fixture, gzipSync(bytes, { level: 9 }));
    } else {
      const closed = once(child, "exit", limit());
      child.stdin.end();
      assert.equal((await closed)[0], 0, "Authority did not save cleanly");
    }
    return latest;
  } finally {
    for (const socket of sockets) socket.close();
    if (child.exitCode === null && child.signalCode === null) child.kill();
  }
}

try {
  if (record) {
    await run(true, 0n);
  } else {
    const old = gunzipSync(await readFile(fixture), { maxOutputLength: 1024 * 1024 });
    assert.equal(old.readUInt32LE(112), 7, "Expected the v7 authority fixture");
    await writeFile(save, old);
    let generation = old.readBigUInt64LE();
    let at = 18n;
    for (let pass = 0; pass < 2; pass++) {
      at = await run(false, at);
      const next = (await readFile(save)).readBigUInt64LE();
      assert(next > generation, "Checkpoint generation did not advance");
      generation = next;
    }
    console.log("Validated v7 → v" + protocol + " → restart, all four seats, seed 7, tick " + at);
  }
} finally {
  await rm(home, { recursive: true, force: true });
}

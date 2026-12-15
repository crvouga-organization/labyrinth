import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import { once } from "node:events";
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync } from "node:fs";
import { stripTypeScriptTypes } from "node:module";
import { test } from "node:test";
import { Miniflare } from "miniflare";

const read = path => readFileSync(new URL(path, import.meta.url), "utf8");
const config = JSON.parse(read("wrangler.example.json"));
async function locally(t, server = "", allowed = "mill") {
  const mf = new Miniflare({
    cf: false,
    telemetry: { enabled: false },
    enableDevRegistry: false,
    workers: [{ config: {
      name: config.name,
      compatibilityDate: config.compatibility_date,
      manifest: {
        mainModule: "fixture.mjs",
        modules: {
          "fixture.mjs": { type: "esm", contents: read("fixture.mjs") },
          "worker.js": { type: "esm", contents: stripTypeScriptTypes(read(config.main)) },
        },
      },
      exports: { LocalRoom: config.exports.Room },
      env: {
        ROOMS: { type: "durable-object", worker: config.name, exportName: "LocalRoom" },
        TROPHIES: { type: "d1", id: "local" },
        SERVER: { type: "text", value: server },
        LABYRINTH_ROOM: { type: "text", value: allowed },
      },
    } }],
  });
  t.after(() => mf.dispose());
  const rooms = await mf.getDurableObjectNamespace("ROOMS");
  const db = await mf.getD1Database("TROPHIES");
  await db.prepare(read("migrations/0001_trophies.sql")).run();
  const room = name => rooms.get(rooms.idFromName(name));
  const join = (name = "mill") => mf.dispatchFetch("http://local/rooms/" + name + "/join",
    { headers: { Upgrade: "websocket" } });
  return { mf, db, room, join };
}

function exchange(ws, data) {
  const result = once(ws, "message", { signal: AbortSignal.timeout(3000) });
  ws.send(data);
  return result.then(([event]) => Buffer.from(event.data));
}

test("public surface, concurrent capacity, binary relay and release", async t => {
  const { mf, room, join } = await locally(t);
  for (const path of ["/checkpoint", "/claim/0", "/rooms/Bad/join", "/rooms/a/stop"]) {
    assert.equal((await mf.dispatchFetch("http://local" + path)).status, 404);
  }
  assert.equal((await mf.dispatchFetch("http://local/rooms/mill/join")).status, 426);
  assert.equal((await mf.dispatchFetch("http://local/rooms/mill/join", { method: "POST" })).status, 405);
  await room("mill").fetch("http://local/warm");
  const responses = await Promise.all(Array.from({ length: 5 }, () => join()));
  assert.deepEqual(responses.map(r => r.status).sort(), [101, 101, 101, 101, 409]);
  assert.equal(await (await room("mill").fetch("http://local/starts")).text(), "1");
  const sockets = responses.filter(r => r.webSocket).map(r => r.webSocket);
  for (const ws of sockets) ws.accept();
  assert.equal(await (await room("mill").fetch("http://local/timeout")).text(), "60000");
  assert.equal((await join("brook")).status, 404);
  assert.deepEqual(await exchange(sockets[0], Buffer.alloc(256, 255)), Buffer.alloc(256, 255));
  for (const [ws, bad, code] of [[sockets[0], "text", 1003], [sockets[1], Buffer.alloc(257), 1009]]) {
    const closed = once(ws, "close", { signal: AbortSignal.timeout(3000) });
    ws.send(bad);
    assert.equal((await closed)[0].code, code);
  }
  await room("mill").fetch("http://local/fail");
  assert.equal((await join()).status, 503);
  for (let i = 0; i < 2; i++) {
    const next = await join();
    assert.equal(next.status, 101);
    next.webSocket.accept();
    sockets.push(next.webSocket);
  }
  for (const ws of sockets.slice(2)) ws.close();
});

test("only the configured room can start, even when the binding is empty", async t => {
  for (const allowed of ["", "*", "a,b", "mill", "brook"]) {
    const { mf, join } = await locally(t, "", allowed);
    for (const name of ["mill", "brook", "Mill", "m%69ll", "mill_", "mill-2"]) {
      const response = await join(name);
      assert.equal(response.status, name === allowed ? 101 : 404);
      response.webSocket?.accept();
      response.webSocket?.close();
    }
    const response = await mf.dispatchFetch("http://local/rooms/mill/join?room=brook",
      { headers: { Upgrade: "websocket" } });
    assert.equal(response.status, 404);
  }
});

test("private restore, generation and process fences, idempotent D1 claims", async t => {
  const { mf, db, room, join } = await locally(t);
  const mill = room("mill");
  const call = (path, method = "GET", body, writer = 0) =>
    mill.fetch("http://local" + path + "?writer=" + writer, { method, body });
  const save = Buffer.alloc(9);
  save.writeBigUInt64LE(2n);
  const ticket = Buffer.alloc(16, 42);
  const first = (await join()).webSocket;
  first.accept();
  assert.equal((await call("/checkpoint")).status, 204);
  assert.equal((await call("/checkpoint", "PUT", save)).status, 204);
  assert.equal((await call("/checkpoint", "PUT", save)).status, 204);
  save[8] = 1;
  assert.equal((await call("/checkpoint", "PUT", save)).status, 409);
  save.writeBigUInt64LE(1n);
  assert.equal((await call("/checkpoint", "PUT", save)).status, 409);
  assert.equal((await call("/checkpoint", "PUT", ticket)).status, 400);
  assert.equal((await call("/claim/0", "POST", Buffer.alloc(16))).status, 400);
  assert.equal((await call("/claim/0", "POST", ticket)).status, 204);
  first.close();
  await call("/stop");
  const second = (await join()).webSocket;
  second.accept();
  save.writeBigUInt64LE(3n);
  assert.equal((await call("/checkpoint", "PUT", save)).status, 409);
  assert.equal((await call("/claim/1", "POST", ticket)).status, 409);
  const restored = await call("/checkpoint", "GET", undefined, 1);
  assert.deepEqual([...new Uint8Array(await restored.arrayBuffer())], [2, 0, 0, 0, 0, 0, 0, 0, 0]);
  assert.equal((await call("/checkpoint", "PUT", save, 1)).status, 204);
  assert.equal((await call("/claim/0", "POST", ticket, 1)).status, 204);
  assert.deepEqual(await db.prepare("SELECT count(*) n, length(player) bytes FROM trophies").first(),
    { n: 1, bytes: 32 });
  const closed = once(second, "close", { signal: AbortSignal.timeout(3000) });
  second.close();
  await closed;
  await mf.unsafeEvictDurableObject(config.name, "LocalRoom", { name: "mill" });
  const fresh = (await join()).webSocket;
  fresh.accept();
  const loaded = await room("mill").fetch("http://local/checkpoint");
  assert.deepEqual(Buffer.from(await loaded.arrayBuffer()), save);
  fresh.close();
});

const binary = process.env.LABYRINTH_SERVER || "target/debug/server";
test("native Rust binary Hello, Welcome and Input over the Worker", {
  skip: !existsSync(binary) && !process.env.LABYRINTH_SERVER,
  timeout: 10000,
}, async t => {
  mkdirSync("target", { recursive: true });
  const dir = mkdtempSync("target/native-");
  const file = dir + "/room.bin";
  const proc = spawn(binary, ["127.0.0.1:0", "7", file]);
  t.after(async () => {
    if (proc.exitCode === null && proc.kill()) await once(proc, "exit");
    rmSync(dir, { recursive: true });
  });
  const [address] = await once(proc.stdout, "data");
  const { join, room } = await locally(t, "http://" + address.toString().trim());
  const res = await join();
  assert.equal(res.status, 101);
  const ws = res.webSocket;
  ws.accept();
  const hello = Buffer.alloc(20);
  hello.writeUInt32LE(5);
  const welcome = await exchange(ws, hello);
  assert.equal(welcome.readUInt32LE(), 0);
  assert.equal(welcome[4], 0);
  assert.notDeepEqual(welcome.subarray(5, 21), Buffer.alloc(16));
  const input = Buffer.alloc(30);
  input.writeBigUInt64LE(1n);
  const update = await exchange(ws, input);
  assert.ok(update.readBigUInt64LE() > 0n);
  // Exercise the actual server file format until Rust calls the store itself.
  const save = readFileSync(file);
  const store = room("mill");
  const put = await store.fetch("http://local/checkpoint", { method: "PUT", body: save });
  assert.equal(put.status, 204);
  const get = await store.fetch("http://local/checkpoint");
  assert.deepEqual(Buffer.from(await get.arrayBuffer()), save);
  ws.close();
});

import assert from "node:assert/strict";
import { spawn, spawnSync } from "node:child_process";
import { EventEmitter, on, once } from "node:events";
import { existsSync, readdirSync, readFileSync } from "node:fs";
import { createServer } from "node:http";
import { buffer } from "node:stream/consumers";
import { stripTypeScriptTypes } from "node:module";
import { test } from "node:test";
import { inflateRawSync } from "node:zlib";
import "../lobby/lobby.test.mjs";
import { setTimeout as wait } from "node:timers/promises";
import { Miniflare } from "miniflare";
import { configuration, verifyDatabase } from "./configure.mjs";
import { hello, input, tick } from "./probe.mjs";

const read = path => readFileSync(new URL(path, import.meta.url), "utf8");
const config = JSON.parse(read("wrangler.example.json"));

test("Worker assets contain only the desktop lobby and channel", {
  skip: !existsSync(new URL("./public", import.meta.url)),
}, () => {
  const files = ["index.html", "style.css", "village.webp", "_headers", "lobby.js", "invites.js"];
  for (const file of files) {
    assert.deepEqual(readFileSync(new URL("./public/" + file, import.meta.url)),
      readFileSync(new URL("../lobby/" + file, import.meta.url)), file);
  }
  const assets = new URL("./public/", import.meta.url);
  const desktop = new URL("desktop/", assets);
  if (existsSync(desktop)) {
    files.push("desktop");
    assert.deepEqual(readdirSync(desktop), ["current.json"]);
  }
  assert.deepEqual(readdirSync(assets).sort(), files.sort());
  assert.doesNotMatch(read("public/_headers"), /unsafe-eval/);
  assert.doesNotMatch(read("public/lobby.js"), /navigator\.gpu|WebAssembly|new WebSocket/);
});

test("deployment requires one exact room and an existing D1 identifier", () => {
  const env = { LABYRINTH_D1_ID: "00000000-0000-4000-a000-000000000000", LABYRINTH_ROOM: "brook-7" };
  const actual = configuration(env);
  assert.equal(actual.vars, undefined);
  assert.deepEqual(actual.secrets.required, ["LABYRINTH_ROOM"]);
  assert.ok(!JSON.stringify(actual).includes(env.LABYRINTH_ROOM));
  assert.equal(actual.d1_databases[0].database_id, env.LABYRINTH_D1_ID);
  assert.equal(actual.name, "labyrinth");
  assert.equal(actual.containers.length, 1);
  assert.equal(actual.containers[0].name, "labyrinth-rooms-room");
  assert.equal(actual.containers[0].scheduling_policy, "durable_object");
  assert.equal(actual.preview_urls, false);
  assert.equal(actual.workers_dev, true);
  assert.deepEqual(configuration({ ...env, LABYRINTH_CUSTOM_DOMAIN: "labyrinth.chrisvouga.dev" }), actual);
  assert.equal(actual.routes, undefined);
  assert.equal(actual.route, undefined);
  for (const name of ["", "*", "brook/7", "brook,7", "Hill", "a".repeat(33), undefined]) {
    assert.throws(() => configuration({ ...env, LABYRINTH_ROOM: name }), /LABYRINTH_ROOM/);
  }
  assert.throws(() => configuration({ LABYRINTH_ROOM: "brook" }), /LABYRINTH_D1_ID/);
  assert.throws(() => configuration({ ...env, LABYRINTH_D1_ID: "bad" }), /LABYRINTH_D1_ID/);
});

test("migration is pinned to the named database and the ID saved in Vault", async () => {
  const env = { CLOUDFLARE_ACCOUNT_ID: "0".repeat(32), CLOUDFLARE_API_TOKEN: "fixture",
    LABYRINTH_D1_ID: "00000000-0000-4000-a000-000000000000", LABYRINTH_ROOM: "brook-7" };
  const db = { uuid: env.LABYRINTH_D1_ID, name: "labyrinth-trophies" };
  const check = result => verifyDatabase(env, async (url, options) => {
    assert.ok(url.endsWith("/d1/database/" + db.uuid));
    assert.equal(options.redirect, "error");
    return Response.json({ success: true, result });
  });
  await check(db);
  for (const bad of [null, { ...db, name: "elsewhere" }, { ...db, uuid: "unknown" }]) {
    await assert.rejects(check(bad), /database identity/);
  }
});

async function locally(t, server = "", allowed = "mill", beforeSeeds) {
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
          "rooms.js": { type: "esm", contents: stripTypeScriptTypes(read("rooms.ts")) },
          "chart.js": { type: "esm", contents: stripTypeScriptTypes(read("chart.ts")) },
        },
      },
      exports: { LocalRoom: config.exports.Room },
      env: {
        ROOMS: { type: "durable-object", worker: config.name, exportName: "LocalRoom" },
        TROPHIES: { type: "d1", id: "local" },
        CREATIONS: { type: "rate-limit", namespace: "local", simple: config.ratelimits[0].simple },
        SERVER: { type: "text", value: server },
        LABYRINTH_ROOM: { type: "text", value: allowed },
      },
    } }],
  });
  t.after(() => mf.dispose());
  const rooms = await mf.getDurableObjectNamespace("ROOMS");
  const db = await mf.getD1Database("TROPHIES");
  await db.prepare(read("migrations/0001_trophies.sql")).run();
  await db.exec(read("migrations/0002_rooms.sql"));
  if (beforeSeeds) await beforeSeeds(db);
  await db.prepare(read("migrations/0003_room_seed.sql")).run();
  const room = name => rooms.get(rooms.idFromName(name));
  const join = (name = "mill") => mf.dispatchFetch("http://local/rooms/" + name + "/join",
    { headers: { Upgrade: "websocket" } });
  return { mf, db, room, join };
}

test("static requests never reach a room and missing files never fall back to HTML", async t => {
  const { mf } = await locally(t, "", "hidden-room");
  const home = "https://labyrinth.chrisvouga.dev/";
  assert.equal(config.assets.directory, "./public");
  assert.equal(config.assets.not_found_handling, "none");
  // Test the fallback Worker directly. Cloudflare handles matching assets before fetch.
  for (const path of ["", "?room=test", "index.html", "missing.js", "rooms/hidden-room/join/", "claim/0"]) {
    assert.equal((await mf.dispatchFetch(home + path)).status, 404);
  }
  assert.deepEqual(await mf.listDurableObjectIds("LocalRoom"), []);
});

function lobby(mf) {
  const origin = "https://local";
  const send = (method, cookie = "", id = "", name = "Westmill", from = origin, seed) =>
    mf.dispatchFetch(origin + "/api/rooms" + (id ? "/" + id : ""), {
      method, headers: { Cookie: cookie, Origin: from, "Content-Type": "application/json" },
      body: method === "POST" ? JSON.stringify({ name, seed }) : undefined,
    });
  const owner = async () => {
    const res = await send("GET");
    assert.equal(res.status, 200);
    assert.match(res.headers.get("cache-control"), /no-store/);
    const token = res.headers.get("set-cookie");
    assert.match(token, /HttpOnly; Secure; SameSite=Lax/);
    return token.split(";")[0];
  };
  const create = async (cookie, name, seed) => {
    const res = await send("POST", cookie, "", name, origin, seed);
    assert.equal(res.status, 201);
    const room = await res.json();
    assert.match(room.id, /^[a-f0-9]{32}$/);
    const keys = ["createdAt", "id", "name"];
    if (seed !== undefined) keys.push("seed");
    assert.deepEqual(Object.keys(room).sort(), keys);
    assert.equal(room.seed, seed);
    return room;
  };
  const list = async cookie => (await (await send("GET", cookie)).json()).rooms;
  return { owner, create, list, send };
}

test("players own independent saves, share invitations and revoke them while playing", async t => {
  const { mf, room, join } = await locally(t);
  const { owner, create, list, send } = lobby(mf);
  const a = await owner(), b = await owner();
  assert.notEqual(a, b);
  assert.equal((await send("POST", a, "", "first", "https://other.example")).status, 403);
  for (const invalid of ["", "  ", "x".repeat(49), 42]) {
    assert.equal((await send("POST", a, "", invalid)).status, 400);
  }
  const east = await create(a, "East"),
    west = await create(a, "West");
  assert.notEqual(east.id, west.id);
  assert.deepEqual(await list(a), [west, east]);
  assert.deepEqual(await list(b), []);
  assert.equal((await send("DELETE", b, east.id)).status, 404);
  assert.equal((await send("DELETE", a, east.id, "", "https://other.example")).status, 403);
  assert.equal((await join("0".repeat(32))).status, 404);
  assert.deepEqual(await mf.listDurableObjectIds("LocalRoom"), []);

  const connect = async id => {
    const peer = await join(id);
    assert.equal(peer.status, 101);
    peer.webSocket.accept();
    return peer.webSocket;
  };
  const host = await connect(east.id), guest = await connect(east.id), other = await connect(west.id);
  const save = Buffer.alloc(12);
  save.writeBigUInt64LE(1n);
  const write = { method: "PUT", body: save };
  assert.equal((await room(east.id).fetch("http://local/checkpoint", write)).status, 204);
  assert.equal((await room(west.id).fetch("http://local/checkpoint")).status, 204);
  const closed = [host, guest].map(ws => once(ws, "close", { signal: AbortSignal.timeout(3000) }));
  assert.equal((await send("DELETE", a, east.id)).status, 204);
  await Promise.all(closed);
  assert.deepEqual(await list(a), [west]);
  assert.equal((await join(east.id)).status, 404);
  assert.equal((await room(east.id).fetch("http://local/checkpoint", write)).status, 409);
  await mf.unsafeEvictDurableObject(config.name, "LocalRoom", { name: east.id });
  assert.equal((await room(east.id).fetch("http://local/join")).status, 404);
  assert.deepEqual(await exchange(other, Buffer.of(7)), Buffer.of(7));
  other.close();
});

function exchange(ws, data) {
  const result = once(ws, "message", { signal: AbortSignal.timeout(3000) });
  ws.send(data);
  return result.then(([event]) => Buffer.from(event.data));
}

test("only saved room membership chooses a private exact island seed", async t => {
  const { mf, room, db } = await locally(t);
  const { owner, list, create, send } = lobby(mf);
  const cookie = await owner();
  const max = "18446744073709551615";
  for (const bad of [null, 0, 7, 1e20, {}, "", "01", "-1", "1.5", "1e4", " 7", "7 ", "18446744073709551616"]) {
    assert.equal((await send("POST", cookie, "", "Bay", undefined, bad)).status, 400);
  }
  const first = await create(cookie, "West", max);
  const second = await create(cookie, "East", "0");
  const ordinary = await create(cookie, "Town");
  assert.deepEqual(await list(cookie), [ordinary, second, first]);
  assert.deepEqual(await list(await owner()), []);
  assert.deepEqual(await db.prepare("SELECT seed, typeof(seed) AS type FROM rooms WHERE id = ?")
    .bind(first.id).first(), { seed: max, type: "text" });
  assert.deepEqual(await mf.listDurableObjectIds("LocalRoom"), []);
  for (const { id, seed } of [ordinary, first, second, { id: "mill" }]) {
    const res = await mf.dispatchFetch("http://local/rooms/" + id + "/join",
      { headers: { Upgrade: "websocket", "X-Labyrinth-Seed": "99" } });
    assert.equal(res.status, 101);
    res.webSocket.accept();
    const instance = room(id);
    assert.equal(await (await instance.fetch("http://local/seed")).json(), seed ?? null);
    assert.equal((await instance.fetch("http://local/chart")).status, 204);
    if (!seed) {
      assert.equal((await instance.fetch("http://local/chart", { method: "PUT", body: Buffer.of(3) })).status, 409);
    }
    if (seed === max) {
      assert.equal((await instance.fetch("http://local/join", { headers: { "X-Labyrinth-Seed": "1" } })).status, 409);
      await instance.fetch("http://local/large");
      assert.deepEqual(await exchange(res.webSocket, Buffer.of(3)), Buffer.alloc(32 * 1024 + 32, 89));
    }
    res.webSocket.close();
  }
});

test("migration preserves existing invitations and leaves the default authority unchanged", async t => {
  const id = "af".repeat(16);
  const { db, room, join } = await locally(t, "", "mill", db =>
    db.prepare("INSERT INTO rooms VALUES (?, ?, ?, ?)").bind(id, Buffer.alloc(32), "Old harbor", 105).run());
  assert.deepEqual(await db.prepare("SELECT id, name, created_at, seed FROM rooms").first(),
    { id, name: "Old harbor", created_at: 105, seed: null });
  const ws = (await join(id)).webSocket;
  ws.accept();
  assert.equal(await (await room(id).fetch("http://local/seed")).json(), null);
  ws.close();
});

test("a short or oversized chart upload publishes no parts and the next attempt starts clean", async t => {
  const { mf, room, join } = await locally(t);
  const { owner, create } = lobby(mf);
  const { id } = await create(await owner(), "Wood", "0");
  const peer = (await join(id)).webSocket;
  peer.accept();
  const local = room(id);
  const write = (length, body) => local.fetch("http://local/interrupted?expected=" + length,
    { method: "PUT", body });
  assert.equal((await write(64 * 1024 * 1024 + 1, Buffer.of(1))).status, 413);
  assert.equal((await write(1024 * 1024, Buffer.alloc(512 * 1024 + 1, 67))).status, 400);
  assert.equal((await local.fetch("http://local/chart")).status, 204);
  assert.deepEqual(await (await local.fetch("http://local/parts")).json(), { parts: 0, largest: null });
  const body = Buffer.alloc(512 * 1024, 73);
  assert.equal((await local.fetch("http://local/chart", {
    method: "PUT", body, headers: { "Content-Length": String(body.length) },
  })).status, 204);
  assert.deepEqual(Buffer.from(await (await local.fetch("http://local/chart")).arrayBuffer()), body);
  peer.close();
});

test("immutable chart survives process replacement and eviction independently of the checkpoint", async t => {
  const { mf, room, join } = await locally(t);
  const { owner, create, send } = lobby(mf);
  const cookie = await owner();
  const { id } = await create(cookie, "Home", "7");
  const other = await create(cookie, "Harbor", "7");
  const connect = async key => {
    const res = await join(key);
    assert.equal(res.status, 101);
    res.webSocket.accept();
    return res.webSocket;
  };
  const call = (path, method = "GET", body, writer = 0) =>
    room(id).fetch("http://local" + path + "?writer=" + writer, {
      method, body, headers: body ? { "Content-Length": String(body.length) } : {},
    });
  const chart = Buffer.alloc(2 * 1024 * 1024 + 31);
  for (let i = 0; i < chart.length; i++) chart[i] = (i ^ (i >>> 16)) % 251;
  const save = Buffer.alloc(12);
  save.writeBigUInt64LE(1n);
  const first = await connect(id);
  const neighbor = await connect(other.id);
  assert.equal((await call("/chart")).status, 204);
  assert.equal((await call("/checkpoint", "PUT", save)).status, 409);
  assert.equal((await call("/chart", "PUT", Buffer.alloc(0))).status, 400);
  assert.equal((await call("/chart", "PUT", chart)).status, 204);
  assert.deepEqual(await (await call("/parts")).json(), { parts: 5, largest: 512 * 1024 });
  assert.equal((await call("/chart", "PUT", chart)).status, 204);
  assert.equal((await call("/chart", "PUT", chart.subarray(1))).status, 409);
  const different = Buffer.from(chart);
  different[different.length - 1] ^= 1;
  assert.equal((await call("/chart", "PUT", different)).status, 409);
  assert.equal((await call("/checkpoint")).status, 204);
  assert.equal((await call("/checkpoint", "PUT", save)).status, 204);
  assert.equal((await room(other.id).fetch("http://local/chart")).status, 204);
  const verify = async writer => {
    const read = await call("/chart", "GET", undefined, writer);
    assert.equal(read.status, 200);
    assert.equal(read.headers.get("content-length"), String(chart.length));
    assert.deepEqual(Buffer.from(await read.arrayBuffer()), chart);
    assert.deepEqual(Buffer.from(await (await call("/checkpoint", "GET", undefined, writer)).arrayBuffer()), save);
  };
  await verify(0);
  first.close();
  await call("/stop");
  const second = await connect(id);
  assert.equal((await call("/chart")).status, 409);
  assert.equal((await call("/chart", "PUT", chart)).status, 409);
  await verify(1);
  const closed = once(second, "close", { signal: AbortSignal.timeout(3000) });
  second.close();
  await closed;
  await mf.unsafeEvictDurableObject(config.name, "LocalRoom", { name: id });
  const returning = await connect(id);
  await verify(0);
  assert.equal((await send("DELETE", await owner(), id)).status, 404);
  await verify(0);
  const revoked = once(returning, "close", { signal: AbortSignal.timeout(3000) });
  assert.equal((await send("DELETE", cookie, id)).status, 204);
  await revoked;
  assert.equal((await call("/chart", "PUT", chart)).status, 409);
  assert.deepEqual(await (await call("/parts")).json(), { parts: 0, largest: null });
  neighbor.close();
});

test("public surface, concurrent capacity, binary relay and release", async t => {
  const { mf, room, join } = await locally(t);
  for (const path of ["/checkpoint", "/chart", "/claim/0", "/rooms/Bad/join", "/rooms/a/stop"]) {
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
  assert.equal(await (await room("mill").fetch("http://local/expire")).text(), "true");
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
  await Promise.all(sockets.slice(2).map(ws => {
    const closed = once(ws, "close", { signal: AbortSignal.timeout(3000) });
    ws.close();
    return closed;
  }));
  assert.equal(await (await room("mill").fetch("http://local/expire")).text(), "false");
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
  assert.equal((await call("/checkpoint", "PUT", Buffer.alloc(8))).status, 400);
  assert.equal((await call("/checkpoint", "PUT", Buffer.alloc(1_048_577))).status, 413);
  assert.equal((await call("/claim/4294967296", "POST", ticket)).status, 400);
  assert.equal((await call("/claim/0", "POST", Buffer.alloc(17))).status, 400);
  assert.equal((await call("/claim/0", "POST", Buffer.alloc(15))).status, 400);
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

const binary = process.env.LABYRINTH_SERVER ||
  (existsSync("target/release/server") ? "target/release/server" : "target/debug/server");

// Mirror net::survey's bounded transfer. Subscribe once before requesting
// bytes so several consecutive WebSocket frames can arrive in one turn.
async function receiveChart(ws, offer, seed, uploaded) {
  assert.equal(offer.length, 48);
  assert.equal(offer.readUInt32LE(), 2); // Reply::Chart
  assert.equal(offer.readBigUInt64LE(40), BigInt(seed));
  const frames = on(ws, "message", { close: ["close"], signal: AbortSignal.timeout(20000) });
  const receive = async () => {
    const { value, done } = await frames.next();
    assert.ok(!done, "room closed during chart transfer");
    return Buffer.from(value[0].data);
  };
  let compressed;
  try {
    ws.send(Buffer.of(1)); // Empty guest cache.
    const size = await receive();
    assert.equal(size.length, 4);
    const bytes = size.readUInt32LE();
    assert.ok(bytes > 0 && bytes <= 65 * 1024 * 1024);
    compressed = Buffer.alloc(bytes);
    const chunk = 32 * 1024;
    let received = 0;
    for (let offset = 0; offset < bytes; offset += chunk) {
      const packet = await receive();
      const length = Math.min(chunk, bytes - offset);
      assert.equal(packet.length, length + 8);
      assert.equal(packet.readBigUInt64LE(), BigInt(length));
      packet.copy(compressed, offset, 8);
      if (++received % 32 === 0) {
        const ack = Buffer.alloc(4);
        ack.writeUInt32LE(received);
        ws.send(ack);
      }
    }
    assert.ok(received >= 32, "exercise at least one flow-control window");
  } finally {
    await frames.return();
  }
  const { buffer: chart, engine } = inflateRawSync(compressed, {
    info: true, maxOutputLength: 64 * 1024 * 1024,
  });
  assert.equal(engine.bytesWritten, compressed.length);
  assert.ok(chart.equals(uploaded), "guest received the exact private upload");
  assert.equal(chart.readUInt32LE(8), offer.readUInt32LE(36));
  assert.equal(chart.readBigUInt64LE(12), BigInt(seed));
  assert.ok(chart.subarray(-32).equals(offer.subarray(4, 36)));
  // Use the production decoder for the BLAKE3 checks and derive-key XOF.
  const checked = spawnSync(binary, ["--chart-signature"], {
    input: chart, env: {}, timeout: 10000, maxBuffer: 4096,
  });
  assert.ifError(checked.error);
  assert.equal(checked.status, 0, "server rejected the chart downloaded by the guest");
  assert.equal(checked.stdout.length, 88);
  return { offer, signature: checked.stdout };
}

async function restartRoom(t, seed) {
  // Model Docker networking with an ephemeral loopback port. Worker RPC,
  // SQLite storage, WebSockets and the server's HTTP client all run unchanged.
  let proc, authority, mill, writer = -1;
  const reads = [], writes = [], starts = [];
  const stored = new EventEmitter();
  let upload, loadedChart, checkpoint, restored;
  const bridge = createServer(async (req, res) => {
    if (req.url === "/start") {
      if (!proc) {
        writer++;
        // Read the actual private Container environment captured by LocalRoom.
        const supplied = await (await mill.fetch("http://local/seed")).json();
        starts.push(supplied);
        const env = { LABYRINTH_STORE: authority };
        if (supplied !== null) env.LABYRINTH_SEED = supplied;
        proc = spawn(binary, ["127.0.0.1:0", "7"], {
          env, stdio: ["ignore", "pipe", "inherit"],
        });
        try {
          const [address] = await Promise.race([
            once(proc.stdout, "data", { signal: AbortSignal.timeout(supplied === null ? 3000 : 120000) }),
            once(proc, "exit").then(() => []),
          ]);
          if (!address) throw new Error("Authority exited before announcing its port");
          proc.address = "http://" + address.toString().trim();
        } catch (error) {
          // Mirror a stopped Container so the Worker ends its readiness loop.
          await mill.fetch("http://local/stop");
          console.error(error.message);
          return res.writeHead(503).end();
        }
      }
      return res.end(proc.address);
    }
    const body = req.method === "GET" ? undefined : await buffer(req);
    // A Durable Object stub does not infer Content-Length from a Node Buffer.
    // Forward the server's entity headers without synthesizing missing ones.
    const headers = {};
    for (const key of ["content-length", "content-type"]) {
      if (req.headers[key] !== undefined) headers[key] = req.headers[key];
    }
    const response = await mill.fetch("http://local" + req.url + "?writer=" + writer,
      { method: req.method, headers, body });
    const data = Buffer.from(await response.arrayBuffer());
    if (req.method === "GET") {
      reads.push([writer, req.url, response.status]);
      if (response.status === 200 && req.url === "/chart") loadedChart = data;
      if (response.status === 200 && req.url === "/checkpoint") restored = data;
    } else if (req.method === "PUT") {
      writes.push([writer, req.url, response.status]);
      if (req.url === "/chart") upload = body;
      if (req.url === "/checkpoint" && response.status === 204) {
        checkpoint = body;
        stored.emit("checkpoint");
      }
    }
    res.writeHead(response.status, response.status === 200 ? { "Content-Length": data.length } : {});
    res.end(data);
  });
  const kill = async () => {
    if (proc && proc.exitCode === null && proc.kill()) await once(proc, "exit");
    proc = undefined;
  };
  bridge.listen(0, "127.0.0.1");
  await once(bridge, "listening");
  authority = "http://127.0.0.1:" + bridge.address().port;
  t.after(async () => {
    await kill();
    bridge.close();
  });
  const { mf, join, room } = await locally(t, authority);
  const { owner, create } = lobby(mf);
  const { id } = await create(await owner(), "Persistence", seed);
  mill = room(id);
  let original, cache, saved, progressed;
  for (let round = 0; round < 2; round++) {
    const res = await join(id);
    assert.equal(res.status, 101);
    const ws = res.webSocket;
    ws.accept();
    let welcome = await exchange(ws, hello(original));
    if (seed !== undefined) {
      if (!cache) {
        assert.deepEqual(writes, [[0, "/chart", 204]], "publish before seating or saving");
        cache = await receiveChart(ws, welcome, seed, upload);
      } else {
        assert.ok(welcome.equals(cache.offer), "same seed, generation and digest after restart");
        assert.ok(loadedChart.equals(upload), "restored the exact uploaded survey");
        assert.ok(restored.equals(saved), "restored the guest's last checkpoint");
        ws.send(Buffer.of(0)); // Already verified. The next reply must be Welcome.
      }
      welcome = await exchange(ws, cache.signature);
    }
    assert.equal(welcome.readUInt32LE(), 0);
    assert.equal(welcome[4], 0);
    if (seed !== undefined) assert.equal(welcome.readBigUInt64LE(21), BigInt(seed));
    const ticket = welcome.subarray(5, 21);
    assert.ok(ticket.some(Boolean));
    if (round === 0) original = ticket;
    else assert.ok(ticket.equals(original));
    const first = tick(await exchange(ws, input(2 * round + 1)));
    assert.ok(first > 0n);
    if (round === 0) {
      await wait(2200); // The port readiness deadline must leave the upgraded socket alive.
      progressed = tick(await exchange(ws, input(2)));
      assert.ok(progressed > first);
      if (seed !== undefined) {
        const committed = once(stored, "checkpoint", { signal: AbortSignal.timeout(5000) });
        ws.close();
        await committed;
        saved = checkpoint;
      }
    } else if (seed !== undefined) {
      assert.ok(first > progressed, "the returning guest resumes the saved simulation");
    }
    await kill();
    if (seed === undefined || round !== 0) ws.close();
    await mill.fetch("http://local/stop");
  }
  assert.deepEqual(starts, [seed ?? null, seed ?? null]);
  assert.deepEqual(reads.filter(([, path]) => path === "/checkpoint"),
    seed === undefined ? [[0, "/checkpoint", 204], [1, "/checkpoint", 200]] :
      [[0, "/checkpoint", 204], [0, "/checkpoint", 204], [1, "/checkpoint", 200]]);
  assert.deepEqual(reads.filter(([, path]) => path === "/chart"),
    seed === undefined ? [] : [[0, "/chart", 204], [1, "/chart", 200]]);
  assert.deepEqual(writes.filter(([, path]) => path === "/chart"),
    seed === undefined ? [] : [[0, "/chart", 204]]);
}

test("The packaged authority loads and saves, then accepts a return ticket after restart", {
  skip: !existsSync(binary) && !process.env.LABYRINTH_SERVER,
  timeout: 15000,
}, t => restartRoom(t));

test("The packaged authority loads a seeded room, transfers its chart and restores the guest after restart", {
  skip: process.env.LABYRINTH_TEST_SEEDED !== "1",
  timeout: 160000,
}, t => {
  assert.ok(existsSync(binary), "set LABYRINTH_SERVER to the release server");
  return restartRoom(t, "18446744073709551615");
});

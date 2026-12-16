import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import { once } from "node:events";
import { existsSync, mkdtempSync, readdirSync, readFileSync, rmSync } from "node:fs";
import { networkInterfaces } from "node:os";
import { join as pathJoin } from "node:path";
import { stripTypeScriptTypes } from "node:module";
import { test } from "node:test";
import { setTimeout as wait } from "node:timers/promises";
import { privateStore } from "./private-store.mjs";
import { checkDenial, probeCrew } from "./probe.mjs";
import { stageServer } from "./server.mjs";

const read = path => readFileSync(new URL(path, import.meta.url), "utf8");
const config = JSON.parse(read("wrangler.example.json"));

test("Worker assets contain only the desktop lobby and channel", () => {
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

async function locally(t, server = "", allowed = "mill", beforeSeeds) {
  const { Miniflare } = await import("miniflare");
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

async function until(ready, message) {
  const limit = performance.now() + 5000;
  while (!await ready()) {
    assert.ok(performance.now() < limit, message);
    await wait(25);
  }
}

async function hosted(staged, store, seed, connect) {
  const home = mkdtempSync(pathJoin(import.meta.dirname, "target/room-"));
  const env = {
    HOME: home, TMPDIR: home, XDG_CONFIG_HOME: pathJoin(home, "config"),
    XDG_CACHE_HOME: pathJoin(home, "cache"), XDG_DATA_HOME: pathJoin(home, "data"),
    LABYRINTH_STORE: store.origin,
  };
  if (seed !== null) env.LABYRINTH_SEED = seed;
  const proc = spawn(staged.executable, staged.args, { cwd: home, env, stdio: "ignore" });
  const exit = once(proc, "exit");
  try {
    await Promise.race([connect(), exit.then(([code, signal]) => {
      throw new Error("Dedicated server exited early (" + (signal ?? code) + ")");
    })]);
  } finally {
    if (proc.pid && proc.exitCode === null && proc.signalCode === null) {
      // Replace the process only after observing the complete disconnect save.
      proc.kill("SIGKILL");
      await exit;
    }
    rmSync(home, { recursive: true, force: true });
  }
}

async function restartRoom(t, seed) {
  const staged = stageServer();
  // The hosted C# listener owns 8080 on all interfaces. Never expose a test
  // room on a workstation network, or fall back to the local file store.
  const interfaces = Object.values(networkInterfaces()).flat();
  assert.ok(interfaces.some(i => i.address === "127.0.0.1") && interfaces.every(i => i.internal),
    "Run the hosted test in a Linux network namespace with only loopback up");
  const { mf, join, room } = await locally(t, "hosted");
  const { owner, create, send } = lobby(mf);
  const cookie = await owner();
  const { id } = await create(cookie, "Persistence", seed);
  const connect = async (pending = join(id)) => {
    const response = await pending;
    assert.equal(response.status, 101);
    response.webSocket.accept();
    return response.webSocket;
  };
  let guests, saved;
  for (let round = 0; round < 2; ++round) {
    if (round) assert.equal(stageServer().context, staged.context, "Server changed before restart");
    const local = room(id);
    const call = (path, init) => local.fetch("http://local" + path + "?writer=0", init);
    const store = await privateStore(call);
    try {
      // The Worker installs the intercept and starts the container before its
      // first readiness attempt. Keep storage RPCs available during startup.
      const pending = join(id);
      await until(async () => (await (await call("/starts")).text()) === "1", "Missing private intercept");
      const supplied = await (await call("/seed")).json();
      assert.equal(supplied, seed ?? null);
      await hosted(staged, store, supplied, async () => {
        const first = await connect(pending);
        const status = round ? 200 : 204;
        const expected = [["GET", "/checkpoint", status]];
        if (seed !== undefined) {
          expected.push(["GET", "/chart", status]);
          if (!round) expected.push(["PUT", "/chart", 204]);
        }
        if (!round) expected.push(["PUT", "/checkpoint", 204]);
        assert.deepEqual(store.calls, expected, "Wrong publication order before admission");
        if (round) {
          assert.ok(store.restored.equals(saved), "The replacement received a different checkpoint");
          if (seed !== undefined) assert.ok(store.loadedChart.equals(guests[0].bytes));
        }
        await checkDenial(first, staged.identity);
        guests = await probeCrew(connect, async crew => {
          store.admitted(crew, seed);
          assert.equal((await join(id)).status, 409);
        }, staged.identity, seed, guests);
        if (!round && seed !== undefined) assert.ok(store.chart.equals(guests[0].bytes));
        await until(() => store.departed(guests, seed), "Missing final crew checkpoint");
        if (saved) assert.ok(store.checkpoint.readBigUInt64LE() > saved.readBigUInt64LE());
        saved = store.checkpoint;
        assert.equal(await (await call("/expire")).text(), "false");
      });
      assert.equal((await call("/checkpoint", { method: "PUT", body: saved })).status, 409);
    } finally {
      try { await local.fetch("http://local/stop"); }
      finally { await store.close(); }
    }
    await mf.unsafeEvictDurableObject(config.name, "LocalRoom", { name: id });
  }
  assert.equal((await send("DELETE", await owner(), id)).status, 404);
  assert.equal((await send("DELETE", cookie, id)).status, 204);
  assert.equal((await join(id)).status, 404);
}

test("The packaged authority restores the installed island and four tickets after eviction",
  { timeout: 90_000 }, t => restartRoom(t));
test("The packaged authority publishes the exact seeded chart and restores four guests",
  { timeout: 320_000 }, t => restartRoom(t, "18446744073709551615"));

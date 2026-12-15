import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import { once } from "node:events";
import { existsSync, readFileSync } from "node:fs";
import { createServer } from "node:http";
import { buffer } from "node:stream/consumers";
import { stripTypeScriptTypes } from "node:module";
import { test } from "node:test";
import { gunzipSync } from "node:zlib";
import { setTimeout as wait } from "node:timers/promises";
import { Miniflare } from "miniflare";
import { configuration, verifyDatabase } from "./configure.mjs";
import { hello, input, tick } from "./probe.mjs";

const read = path => readFileSync(new URL(path, import.meta.url), "utf8");
const config = JSON.parse(read("wrangler.example.json"));

test("the static client loads, speaks the Rust protocol and ships its art", {
  skip: !existsSync(new URL("./public", import.meta.url)),
}, async () => {
  const client = await import("./public/client.js");
  const gzip = readFileSync(new URL("./public/client.wasm.gz", import.meta.url));
  await client.default({ module_or_path: gunzipSync(gzip) });
  assert.deepEqual(Buffer.from(client.hello("0")), Buffer.from(hello()));
  assert.throws(() => client.welcome(new Uint8Array([1])), /Invalid room packet/);
  assert.match(read("public/index.html"), /id="game"/);
  assert.match(read("public/_headers"), /wasm-unsafe-eval/);
  for (const asset of ["sky.wgsl", "gouache.wgsl", "wind.wgsl", "packs/brook/flight/model.glb"]) {
    assert.ok(existsSync(new URL("./public/assets/" + asset, import.meta.url)), asset);
  }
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
          "rooms.js": { type: "esm", contents: stripTypeScriptTypes(read("rooms.ts")) },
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
  const send = (method, cookie = "", id = "", name = "Westmill", from = origin) =>
    mf.dispatchFetch(origin + "/api/rooms" + (id ? "/" + id : ""), {
      method, headers: { Cookie: cookie, Origin: from, "Content-Type": "application/json" },
      body: method === "POST" ? JSON.stringify({ name }) : undefined,
    });
  const owner = async () => {
    const res = await send("GET");
    assert.equal(res.status, 200);
    assert.match(res.headers.get("cache-control"), /no-store/);
    const token = res.headers.get("set-cookie");
    assert.match(token, /HttpOnly; Secure; SameSite=Lax/);
    return token.split(";")[0];
  };
  const create = async (cookie, name) => {
    const res = await send("POST", cookie, "", name);
    assert.equal(res.status, 201);
    const room = await res.json();
    assert.match(room.id, /^[a-f0-9]{32}$/);
    assert.deepEqual(Object.keys(room).sort(), ["createdAt", "id", "name"]);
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
test("Rust loads and saves through the private store, then accepts a return ticket after restart", {
  skip: !existsSync(binary) && !process.env.LABYRINTH_SERVER,
  timeout: 15000,
}, async t => {
  // Model Docker networking with an ephemeral loopback port. Worker RPC,
  // SQLite storage, WebSockets and the server's HTTP client all run unchanged.
  let proc, authority, mill, writer = -1;
  const reads = [];
  const bridge = createServer(async (req, res) => {
    if (req.url === "/start") {
      if (!proc) {
        writer++;
        proc = spawn(binary, ["127.0.0.1:0", "7"], {
          env: { LABYRINTH_STORE: authority }, stdio: ["ignore", "pipe", "inherit"],
        });
        const [address] = await once(proc.stdout, "data", { signal: AbortSignal.timeout(3000) });
        proc.address = "http://" + address.toString().trim();
      }
      return res.end(proc.address);
    }
    const response = await mill.fetch("http://local" + req.url + "?writer=" + writer, {
      method: req.method, body: req.method === "GET" ? undefined : await buffer(req),
    });
    if (req.method === "GET") reads.push(response.status);
    res.writeHead(response.status);
    res.end(Buffer.from(await response.arrayBuffer()));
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
  const { id } = await create(await owner(), "Persistence");
  mill = room(id);
  let original;
  for (let round = 0; round < 2; round++) {
    const res = await join(id);
    assert.equal(res.status, 101);
    const ws = res.webSocket;
    ws.accept();
    const welcome = await exchange(ws, hello(original));
    assert.equal(welcome.readUInt32LE(), 0);
    assert.equal(welcome[4], 0);
    const ticket = welcome.subarray(5, 21);
    assert.ok(ticket.some(Boolean));
    if (round === 0) original = ticket;
    else assert.ok(ticket.equals(original));
    const first = tick(await exchange(ws, input(2 * round + 1)));
    assert.ok(first > 0n);
    if (round === 0) {
      await wait(2200); // The port readiness deadline must leave the upgraded socket alive.
      assert.ok(tick(await exchange(ws, input(2))) > first);
    }
    await kill();
    ws.close();
    await mill.fetch("http://local/stop");
  }
  assert.deepEqual(reads, [204, 200]);
});

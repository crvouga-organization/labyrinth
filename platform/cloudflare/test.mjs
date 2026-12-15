import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import { once } from "node:events";
import { existsSync, readFileSync } from "node:fs";
import { createServer } from "node:http";
import { buffer } from "node:stream/consumers";
import { stripTypeScriptTypes } from "node:module";
import { test } from "node:test";
import { setTimeout as wait } from "node:timers/promises";
import { Miniflare } from "miniflare";
import { configuration } from "./configure.mjs";
import { ensureWorker } from "./domain.mjs";
import { hello, input, tick } from "./probe.mjs";

const read = path => readFileSync(new URL(path, import.meta.url), "utf8");
const config = JSON.parse(read("wrangler.example.json"));
test("deployment requires one exact room and an existing D1 identifier", () => {
  const env = { LABYRINTH_D1_ID: "00000000-0000-4000-a000-000000000000", LABYRINTH_ROOM: "brook-7" };
  const actual = configuration(env);
  assert.equal(actual.vars.LABYRINTH_ROOM, env.LABYRINTH_ROOM);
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

test("rename by ID preserves the domain, SQLite namespace and Container without another Worker", async () => {
  const hostname = "labyrinth.chrisvouga.dev";
  const account = "0".repeat(32);
  const env = { LABYRINTH_CUSTOM_DOMAIN: hostname, CLOUDFLARE_ACCOUNT_ID: account, CLOUDFLARE_API_TOKEN: "fixture" };
  const base = "https://api.cloudflare.com/client/v4/accounts/" + account + "/";
  const id = "1".repeat(32);
  const room = "2".repeat(32);
  let service = "other";
  let taken = true;
  let writes = 0;
  const request = async (url, options) => {
    assert.ok(url.startsWith(base));
    assert.equal(options.redirect, "error");
    assert.equal(options.headers.Authorization, "Bearer fixture");
    const ok = result => Response.json({ success: true, result });
    const path = url.slice(base.length);
    if (options.method !== "GET") {
      assert.equal(path, "workers/workers/" + id);
      assert.equal(options.method, "PATCH");
      assert.deepEqual(JSON.parse(options.body), { name: "labyrinth" });
      service = "labyrinth";
      writes++;
      return ok({ id, name: service });
    }
    if (path === "workers/domains?hostname=" + hostname) return ok([{ id: "domain", hostname, service }]);
    if (path === "workers/workers/" + service) return ok({ id, name: service });
    if (path === "workers/workers/labyrinth") return taken ? ok({ id: "other" }) : new Response(null, { status: 404 });
    if (path === "workers/durable_objects/namespaces?per_page=1000") return ok([{ id: room, class: "Room", script: service }]);
    assert.equal(path, "containers/applications/" + room);
    return ok({ id: room, name: "labyrinth-rooms-room", durable_objects: { namespace_id: room },
      scheduling_policy: "durable_object" });
  };
  await assert.rejects(ensureWorker(env, request), /Unexpected Worker/);
  service = "labyrinth-rooms";
  await assert.rejects(ensureWorker(env, request), /already in use/);
  assert.equal(writes, 0);
  taken = false;
  await ensureWorker(env, request);
  await ensureWorker(env, request);
  assert.equal(writes, 1);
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
          "landing.html": { type: "text", contents: read("landing.html") },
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

test("only the bare root serves the static native quick start without allocating a room", async t => {
  const { mf } = await locally(t, "", "hidden-room");
  const home = "https://labyrinth.chrisvouga.dev/";
  const get = await mf.dispatchFetch(home);
  assert.equal(get.status, 200);
  assert.equal(get.headers.get("content-type"), "text/html; charset=utf-8");
  assert.equal(get.headers.get("referrer-policy"), "no-referrer");
  const html = await get.text();
  assert.equal(html, read("landing.html"));
  for (const text of ["Saffron Mill", "https://github.com/crvouga-organization/labyrinth/tree/main",
    "python3 tools/play.py</code>", "python3 tools/play.py online", ".local/hosted-room"]) {
    assert.ok(html.includes(text), text);
  }
  assert.doesNotMatch(html, /hidden-room|wss:\/\/|\/rooms\/|<script|\/releases\b/i);
  const head = await mf.dispatchFetch(home, { method: "HEAD" });
  assert.equal(head.status, 200);
  assert.equal(await head.text(), "");
  for (const name of ["content-type", "cache-control", "content-security-policy", "referrer-policy"]) {
    assert.equal(head.headers.get(name), get.headers.get(name));
  }
  const post = await mf.dispatchFetch(home, { method: "POST" });
  assert.equal(post.status, 405);
  assert.equal(post.headers.get("allow"), "GET, HEAD");
  for (const path of ["?room=test", "index.html", "landing.html", "rooms/hidden-room/join/", "claim/0"]) {
    assert.equal((await mf.dispatchFetch(home + path)).status, 404);
  }
  assert.deepEqual(await mf.listDurableObjectIds("LocalRoom"), []);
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
  const { join, room } = await locally(t, authority);
  mill = room("mill");
  let original;
  for (let round = 0; round < 2; round++) {
    const res = await join();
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

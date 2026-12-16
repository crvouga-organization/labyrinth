import assert from "node:assert/strict";
import { once } from "node:events";
import { existsSync, readdirSync, readFileSync } from "node:fs";
import { execFileSync } from "node:child_process";
import { test } from "node:test";
import { setTimeout as delay } from "node:timers/promises";
import { pendingTab } from "./web-tab.mjs";
import { config, lobby, locally, read } from "./emulator.mjs";

test("Worker assets contain the checked lobby, optional browser package and desktop channel", () => {
  if (existsSync(new URL("./public/play", import.meta.url))) {
    const receipt = execFileSync("python3", ["-IB", "web_player.py", "--verify-public"], {
      cwd: import.meta.dirname, encoding: "utf8", env: { PATH: process.env.PATH }, timeout: 120_000,
    });
    assert.ok(JSON.parse(receipt).identity.id > 0);
    return;
  }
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

test("schema update preserves existing invitations and leaves the default authority unchanged", async t => {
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
  const replay = body => room(id).fetch("http://local/chart?writer=0&replay", {
    method: "PUT", headers: { "Content-Length": String(body.length) }, body,
  });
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
  assert.equal((await replay(chart.subarray(1))).status, 409);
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
  assert.equal((await replay(chart)).status, 409);
  await verify(1);
  const closed = once(second, "close", { signal: AbortSignal.timeout(3000) });
  second.close();
  await closed;
  await mf.unsafeEvictDurableObject(config.name, "LocalRoom", { name: id });
  const settled = await call("/published");
  assert.equal(settled.status, 200);
  assert.equal(settled.headers.get("X-Epoch"), "2");
  assert.equal(settled.headers.get("X-Seed"), "7");
  assert.ok(Buffer.from(await settled.arrayBuffer()).equals(Buffer.concat([save, chart])));
  assert.equal(await (await call("/starts")).text(), "0", "Reading the stored state restarted a room");
  const returning = await connect(id);
  await verify(0);
  assert.equal((await send("DELETE", await owner(), id)).status, 404);
  await verify(0);
  const revoked = once(returning, "close", { signal: AbortSignal.timeout(3000) });
  assert.equal((await send("DELETE", cookie, id)).status, 204);
  await revoked;
  assert.equal((await call("/published")).status, 500);
  assert.equal((await replay(chart)).status, 409);
  assert.deepEqual(await (await call("/parts")).json(), { parts: 0, largest: null });
  neighbor.close();
});

test("returning guests share one replacement if the idle listener exits during their upgrades",
  { timeout: 10_000 }, async t => {
    const release = Promise.withResolvers();
    const reached = Array.from({ length: 5 }, () => Promise.withResolvers());
    t.after(() => release.resolve());
    let holding = false, old = 0, fresh = 0;
    const { mf, room, join } = await locally(t, "", "mill", undefined, undefined, async req => {
      const { writer } = await req.json();
      if (holding && writer === 0) {
        reached[old++]?.resolve();
        await release.promise;
        return new Response(null, { status: 503 });
      }
      if (writer === 1) ++fresh;
      return new Response(null, { status: 204 });
    });
    const rooms = lobby(mf);
    const seed = "18446744073709551615";
    const { id } = await rooms.create(await rooms.owner(), "Harbor", seed);
    const local = room(id);
    const call = (path, writer = 0, body) => local.fetch("http://local" + path + "?writer=" + writer,
      body ? { method: "PUT", body, headers: { "Content-Length": String(body.length) } } : {});
    async function seats(expected) {
      for (let i = 0; i < 100; ++i) {
        if (Number(await (await call("/reservations")).text()) === expected) return;
        await delay(10);
      }
      assert.fail("Expected " + expected + " reservations");
    }
    const first = (await join(id)).webSocket;
    first.accept();
    const chart = Buffer.of(7, 8, 9), save = Buffer.alloc(12);
    save.writeBigUInt64LE(1n);
    assert.equal((await call("/chart", 0, chart)).status, 204);
    assert.equal((await call("/checkpoint", 0, save)).status, 204);
    first.close();
    await seats(0);

    holding = true;
    const tab = await pendingTab(t, mf, id);
    await reached[0].promise;
    const requests = [join(id), join(id), join(id)];
    await reached[3].promise;
    assert.equal((await join(id)).status, 409);
    await tab.cancel();
    await seats(3);
    requests.push(join(id));
    await reached[4].promise;
    assert.equal((await join(id)).status, 409);
    // Model the independent listener exit while four upgrades are in flight.
    // The idle alarm itself must leave occupied reservations alone.
    assert.equal(await (await call("/expire")).text(), "true");
    assert.equal((await call("/stop")).status, 200);
    release.resolve();
    const replies = await Promise.all(requests);
    assert.deepEqual(replies.map(r => r.status), [101, 101, 101, 101]);
    assert.deepEqual([old, fresh], [5, 4]);
    assert.equal(await (await call("/starts")).text(), "2");
    assert.equal(await (await call("/seed")).json(), seed);
    const later = Buffer.from(save);
    later.writeBigUInt64LE(2n);
    assert.equal((await call("/checkpoint", 0, later)).status, 409);
    assert.equal((await call("/chart", 0)).status, 409);
    for (const [path, expected] of [["/chart", chart], ["/checkpoint", save]])
      assert.deepEqual(Buffer.from(await (await call(path, 1)).arrayBuffer()), expected);
    assert.equal((await call("/checkpoint", 1, later)).status, 204);
    for (const { webSocket } of replies) {
      webSocket.accept();
      assert.deepEqual(await exchange(webSocket, Buffer.of(42)), Buffer.of(42));
      webSocket.close();
    }
    await seats(0);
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

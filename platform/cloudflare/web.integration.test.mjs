import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { once } from "node:events";
import { cpSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { createServer, request } from "node:http";
import { connect, createServer as tcp } from "node:net";
import { tmpdir } from "node:os";
import { join, resolve } from "node:path";
import { test } from "node:test";
import { setTimeout as delay } from "node:timers/promises";
import { gzipSync } from "node:zlib";
import { lobby, locally } from "./emulator.mjs";
import { bridge, frontend, lockSession } from "./web-local.mjs";
import { pendingTab } from "./web-tab.mjs";
import contract from "./room-contract.json" with { type: "json" };

function via(url, path, headers) {
  return new Promise((resolve, reject) => {
    const req = request(new URL(path, url), { headers }, res => {
      res.resume();
      resolve(res.statusCode);
    });
    req.on("error", reject);
    req.end();
  });
}

test("the relay drains the final partial block to a paused reader", { timeout: 5000 }, async t => {
  const tmp = mkdtempSync(join(tmpdir(), "drain-"));
  t.after(() => rmSync(tmp, { recursive: true, force: true }));
  const data = Buffer.alloc(248 << 10);
  for (let i = 0; i < data.length; ++i) data[i] = i % 251;
  const origin = tcp(socket => socket.once("data", () => socket.end(data))).listen(0, "127.0.0.1");
  await once(origin, "listening");
  t.after(() => origin.close());
  const path = join(tmp, "drain.sock");
  const relay = bridge(path, new URL("http://127.0.0.1:" + origin.address().port));
  await once(relay, "listening");
  t.after(() => relay.close());
  const reader = connect(path);
  t.after(() => reader.destroy());
  await once(reader, "connect");
  reader.pause();
  reader.write("start");
  // Let TCP deliver EOF while the Unix socket is still under backpressure.
  await delay(30);
  const parts = [];
  for await (const part of reader) parts.push(part);
  const actual = Buffer.concat(parts);
  assert.equal(actual.length, data.length);
  assert.deepEqual(actual, data);
});

test("closing a tab during a slow WebSocket upgrade cancels only its pending request",
  { timeout: 5000 }, async t => {
    const tmp = mkdtempSync(join(tmpdir(), "joining-"));
    const path = join(tmp, "pending.sock");
    const origin = createServer().listen(path);
    await once(origin, "listening");
    const server = frontend(path, 0);
    await once(server, "listening");
    const port = server.address().port;
    const sockets = [];
    t.after(() => {
      for (const socket of sockets) socket.destroy();
      server.close();
      origin.close();
      rmSync(tmp, { recursive: true, force: true });
    });

    async function open() {
      const tab = connect(port, "127.0.0.1");
      sockets.push(tab);
      await once(tab, "connect");
      const pending = once(origin, "upgrade");
      tab.write("GET /rooms/harbor/join HTTP/1.1\r\nHost: 127.0.0.1:" + port +
        "\r\nConnection: Upgrade\r\nUpgrade: websocket\r\n\r\n");
      const [, peer] = await pending;
      sockets.push(peer);
      peer.resume();
      return { tab, peer };
    }
    const live = await open();
    for (const reset of [false, true]) {
      const { tab, peer } = await open();
      const closed = once(peer, "end");
      if (reset) tab.resetAndDestroy();
      else tab.end();
      await closed;
      peer.destroy();
    }
    const switching = once(live.tab, "data");
    live.peer.write("HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n\r\n");
    assert.match(String((await switching)[0]), /^HTTP\/1\.1 101 /);
    for (const [from, to] of [[live.tab, live.peer], [live.peer, live.tab]]) {
      const packet = once(to, "data");
      from.write("aboard");
      assert.equal(String((await packet)[0]), "aboard");
    }
  });

for (const reset of [false, true]) test("a pending tab releases only its Worker seat on " + (reset ? "reset" : "EOF"),
  { timeout: 10_000 }, async t => {
    const gate = Promise.withResolvers();
    const reached = Array.from({ length: 5 }, () => Promise.withResolvers());
    let joins = 0;
    t.after(() => gate.resolve());
    const host = await locally(t, "", "mill", undefined, undefined, async req => {
      if (new URL(req.url).pathname === "/start") {
        reached[joins++]?.resolve();
        await gate.promise;
      }
      return new Response(null, { status: 204 });
    });
    const rooms = lobby(host.mf);
    const { id } = await rooms.create(await rooms.owner(), "Harbor", "77");
    const tab = await pendingTab(t, host.mf, id);
    await reached[0].promise;
    const crew = [host.join(id), host.join(id), host.join(id)];
    await reached[3].promise;
    assert.equal((await host.join(id)).status, 409);
    await tab.cancel(reset);

    // Cancellation crosses the private bridge and the object boundary.
    // A replacement must reach the listener before any startup reply.
    for (let i = 0; i < 50 && crew.length === 3; ++i) {
      const guest = host.join(id);
      const outcome = await Promise.race([guest.then(r => r.status), reached[4].promise.then(() => "pending")]);
      if (outcome === "pending") crew.push(guest);
      else { assert.equal(outcome, 409); await delay(10); }
    }
    assert.equal(crew.length, 4);
    assert.equal((await host.join(id)).status, 409);
    gate.resolve();
    const sockets = (await Promise.all(crew)).map(reply => {
      assert.equal(reply.status, 101);
      reply.webSocket.accept();
      return reply.webSocket;
    });
    assert.equal(joins, 5);
    assert.equal(await (await host.room(id).fetch("http://local/starts")).text(), "1");
    for (const ws of sockets) {
      const echo = once(ws, "message");
      ws.send(Buffer.of(42));
      assert.deepEqual(Buffer.from((await echo)[0].data), Buffer.of(42));
      ws.close();
    }
  });

test("a truncated upstream download closes the HTTP response", { timeout: 5000 }, async t => {
  const tmp = mkdtempSync(join(tmpdir(), "abort-"));
  t.after(() => rmSync(tmp, { recursive: true, force: true }));
  const path = join(tmp, "abort.sock");
  let source;
  const origin = createServer((req, res) => {
    source = res;
    res.writeHead(200, { "Content-Length": "4096" });
    res.write("partial");
  }).listen(path);
  await once(origin, "listening");
  t.after(() => { origin.closeAllConnections(); origin.close(); });
  const server = frontend(path, 0);
  await once(server, "listening");
  t.after(() => { server.closeAllConnections(); server.close(); });
  const client = request("http://127.0.0.1:" + server.address().port + "/play/Build/Web.wasm.gz");
  t.after(() => client.destroy());
  const ready = once(client, "response");
  client.end();
  const [res] = await ready;
  let received = "";
  await assert.rejects(async () => {
    for await (const chunk of res) {
      received += chunk;
      source.end();
    }
  }, { code: "ECONNRESET" });
  assert.equal(received, "partial");
  assert.equal(res.complete, false);
});

test("named validation reopens the D1 owner, invitation, chart and DO checkpoint after disposal",
  { timeout: 20_000, skip: process.platform !== "linux" }, async t => {
    const tmp = mkdtempSync(join(tmpdir(), "validation-"));
    t.after(() => rmSync(tmp, { recursive: true, force: true }));
    const identity = { ...contract, id: 0n, content: "a".repeat(64), revision: "b".repeat(40) };
    const server = { identity, packageSha256: "c".repeat(64) };
    const web = { identity, packageSha256: "d".repeat(64) };
    const chart = Buffer.from("test chart");
    const save = Buffer.alloc(12);
    save.writeBigUInt64LE(1n);
    const seed = "18446744073709551615";
    let cookie, saved;
    for (const reopen of [false, true]) {
      const lease = lockSession(join(tmp, "harbor"));
      const cleanup = [];
      try {
        const session = lease.bind(8790, server, web);
        assert.equal(session.reopen, reopen);
        const host = await locally({ after: f => cleanup.push(f) }, "", "mill", undefined, undefined, undefined, session);
        const management = lobby(host.mf);
        if (!reopen) {
          cookie = await management.owner();
          saved = await management.create(cookie, "Harbor", seed);
        }
        assert.deepEqual(await management.list(cookie), [saved]);
        assert.deepEqual(await management.list(await management.owner()), []);
        const entry = await host.join(saved.id);
        assert.equal(entry.status, 101);
        entry.webSocket.accept();
        const room = host.room(saved.id);
        for (const [name, bytes] of [["chart", chart], ["checkpoint", save]]) {
          const url = "http://local/" + name;
          if (!reopen) assert.equal((await room.fetch(url, {
            method: "PUT", body: bytes, headers: { "Content-Length": String(bytes.length) },
          })).status, 204);
          assert.deepEqual(Buffer.from(await (await room.fetch(url)).arrayBuffer()), bytes);
        }
        entry.webSocket.close();
      } finally {
        try { for (const close of cleanup) await close(); }
        finally { lease.close(); }
      }
    }
  });

test("the private HTTP and WebSocket relay keeps the Worker, rooms and Web assets on one origin",
  { timeout: 20_000 }, async t => {
    const tmp = mkdtempSync(join(tmpdir(), "web-"));
    t.after(() => rmSync(tmp, { recursive: true, force: true }));
    const assets = join(tmp, "public");
    const version = "4".repeat(64);
    const build = "/play/" + version + "/Build/";
    const parts = join(assets, "play/parts");
    const files = resolve(import.meta.dirname, "../lobby");
    mkdirSync(join(assets, build), { recursive: true });
    mkdirSync(parts);
    for (const name of ["index.html", "play/index.html", "play/play.js", "play/play.css"])
      cpSync(join(files, name), join(assets, name));
    writeFileSync(join(assets, "_headers"), readFileSync(join(files, "_headers"), "utf8") +
      readFileSync(join(files, "play/headers"), "utf8").replace("{sockets}", "ws://127.0.0.1:8787"));
    const wasm = Buffer.from([0, 97, 115, 109, 1, 0, 0, 0]);
    const data = gzipSync(wasm);
    const digest = createHash("sha256").update(data).digest("hex");
    writeFileSync(join(parts, digest + ".bin"), data);
    writeFileSync(join(assets, build, "Labyrinth.wasm.gz.parts.json"), JSON.stringify({ length: data.length, chunks: [digest] }));
    const launches = [];
    const { mf } = await locally(t, "", "mill", undefined, assets, async (req, runtime) => {
      const { id, writer, seed } = await req.json();
      const rooms = await runtime.getDurableObjectNamespace("ROOMS");
      assert.ok(rooms.idFromString(id));
      launches.push([new URL(req.url).pathname, writer, seed]);
      return new Response(null, { status: 204 });
    });
    const path = join(tmp, "local.sock");
    const bridgeServer = bridge(path, await mf.ready);
    await once(bridgeServer, "listening");
    t.after(() => bridgeServer.close());
    const server = frontend(path, 0);
    await once(server, "listening");
    t.after(() => { server.closeAllConnections(); server.close(); });
    assert.equal(server.address().address, "127.0.0.1");
    const base = "http://127.0.0.1:" + server.address().port;
    const alias = "http://localhost:" + server.address().port;
    assert.equal(await via(base, "/", { host: "invalid.invalid" }), 403);
    assert.equal(await via(base, "/api/rooms", { origin: "https://invalid.invalid" }), 403);
    assert.equal(await via(base, "/api/rooms", { origin: alias }), 200);
    assert.equal((await fetch(base)).status, 200);
    const page = await fetch(base + "/play/");
    assert.equal(page.status, 200);
    assert.match(page.headers.get("content-security-policy"), /wasm-unsafe-eval/);
    assert.doesNotMatch((await fetch(base)).headers.get("content-security-policy"), /unsafe-eval/);
    assert.match(await page.text(), /id="unity-canvas"/);
    const binary = await fetch(base + build + "Labyrinth.wasm.gz");
    assert.equal(binary.headers.get("content-type"), "application/wasm");
    assert.deepEqual(Buffer.from(await binary.arrayBuffer()), wasm);
    const rooms = base + "/api/rooms";
    const owner = await fetch(rooms);
    const cookie = owner.headers.get("set-cookie").split(";")[0];
    const response = await fetch(rooms, { method: "POST", headers: {
      Origin: alias, Cookie: cookie, "Content-Type": "application/json",
    }, body: JSON.stringify({ name: "Harbor", seed: "18446744073709551615" }) });
    assert.equal(response.status, 201);
    const { id } = await response.json();
    assert.match(id, /^[0-9a-f]{32}$/);
    assert.deepEqual(launches, []);
    const peer = new WebSocket(base.replace("http:", "ws:") + "/rooms/" + id + "/join");
    t.after(() => peer.close());
    await once(peer, "open");
    const echoed = once(peer, "message");
    peer.send(Buffer.from([42]));
    assert.deepEqual(Buffer.from(await (await echoed)[0].data.arrayBuffer()), Buffer.from([42]));
    peer.close();
    await once(peer, "close");
    assert.deepEqual(launches, [["/start", 0, "18446744073709551615"]]);
    const removed = await fetch(rooms + "/" + id, { method: "DELETE", headers: { Origin: base, Cookie: cookie } });
    assert.equal(removed.status, 204);
    assert.deepEqual(launches.at(-1), ["/stop", 0, "18446744073709551615"]);
  });

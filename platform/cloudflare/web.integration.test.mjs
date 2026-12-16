import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { once } from "node:events";
import { cpSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { request } from "node:http";
import { tmpdir } from "node:os";
import { join, resolve } from "node:path";
import { test } from "node:test";
import { gzipSync } from "node:zlib";
import { locally } from "./emulator.mjs";
import { bridge, frontend } from "./web-local.mjs";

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

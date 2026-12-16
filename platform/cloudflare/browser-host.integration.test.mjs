import assert from "node:assert/strict";
import { createHash, X509Certificate } from "node:crypto";
import { cpSync, mkdirSync, mkdtempSync, rmSync, symlinkSync, writeFileSync } from "node:fs";
import { request } from "node:https";
import { syncBuiltinESMExports } from "node:module";
import os from "node:os";
import { dirname, join } from "node:path";
import { test } from "node:test";
import { gzipSync } from "node:zlib";
import { browserHost } from "./browser-host.mjs";
import { HOST } from "./domain.mjs";
import contract from "./room-contract.json" with { type: "json" };

test("the browser host rejects an empty or shared network before staging", async t => {
  t.after(() => { t.mock.restoreAll(); syncBuiltinESMExports(); });
  const interfaces = {};
  t.mock.method(os, "networkInterfaces", () => interfaces);
  syncBuiltinESMExports();
  await assert.rejects(browserHost(t), /unprivileged Linux|only loopback/);
  interfaces.lo = [{ internal: true, address: "127.0.0.1" }];
  interfaces.other = [{ internal: false }];
  await assert.rejects(browserHost(t), /unprivileged Linux|only loopback/);
});

// The synthetic authority has no gameplay or tickets. It publishes one chart
// through the real Worker intercept and emits one binary byte on each upgrade.
async function fixtureServer({ generator, schema }) {
  const { createHash } = await import("node:crypto");
  const { createServer } = await import("node:http");
  const sha = bytes => createHash("sha256").update(bytes).digest();
  const base = process.env.LABYRINTH_STORE;
  for (const path of ["/checkpoint", "/chart"]) await fetch(base + path);
  const chart = Buffer.from("disposable survey");
  const save = Buffer.alloc(256);
  save.writeBigUInt64LE(1n);
  save.write("LRM1", 8);
  save.writeUInt16LE(schema, 12);
  save.writeUInt32LE(generator, 14);
  save[34] = 1;
  save.writeBigUInt64LE(BigInt(process.env.LABYRINTH_SEED), 35);
  sha(chart).copy(save, 43);
  sha(save.subarray(0, -32)).copy(save, save.length - 32);
  await fetch(base + "/chart", { method: "PUT", body: chart });
  await fetch(base + "/checkpoint", { method: "PUT", body: save });
  createServer().on("upgrade", (req, socket) => {
    const accept = createHash("sha1").update(req.headers["sec-websocket-key"] +
      "258EAFA5-E914-47DA-95CA-C5AB0DC85B11").digest("base64");
    socket.on("error", () => socket.destroy());
    socket.write("HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n" +
      "Sec-WebSocket-Accept: " + accept + "\r\n\r\n");
    socket.write(Buffer.of(130, 1, 42));
  }).listen(8080, "127.0.0.1");
}

function fixture(root, local) {
  for (const file of ["browser-host.mjs", "domain.mjs", "emulator.mjs", "private-store.mjs", "room-probe.mjs",
    "server.mjs", "Dockerfile", "room.sh", "room-contract.json", "wrangler.example.json", "schema", "fixture.mjs",
    "worker.ts", "web.ts", "rooms.ts", "chart.ts", "web-schema.sql"])
    cpSync(join(import.meta.dirname, file), join(root, file), { recursive: true });
  symlinkSync(join(import.meta.dirname, "node_modules"), join(root, "node_modules"));
  const context = "target/" + (local ? "loopback-" : "server-") + "a".repeat(64);
  const directory = join(root, context, "Server");
  mkdirSync(directory, { recursive: true });
  cpSync(join(root, "Dockerfile"), join(root, context, "Dockerfile"));
  cpSync(join(root, "room.sh"), join(root, context, "room.sh"));
  writeFileSync(join(directory, "LabyrinthServer"),
    "#!" + process.execPath + "\n(" + fixtureServer + ")(" + JSON.stringify(contract) + ");",
    { mode: 0o700 });
  const id = local ? 0n : 9223372036854775807n;
  const identity = { ...contract, id: JSON.rawJSON(String(id)), content: "b".repeat(64), revision: "c".repeat(40) };
  writeFileSync(join(root, "server_image.py"), "print('" + JSON.stringify({ context, identity }) + "')");
  const site = local ? "target/web-validation/public" : "public";
  const sockets = local ? "ws://127.0.0.1:8787 ws://localhost:8787" : "wss://" + HOST;
  const build = "/play/" + "d".repeat(64) + "/Build/Web.wasm.gz";
  const wasm = gzipSync(Buffer.of(0, 97, 115, 109, 1, 0, 0, 0));
  const digest = createHash("sha256").update(wasm).digest("hex");
  mkdirSync(dirname(join(root, site, build)), { recursive: true });
  mkdirSync(join(root, site, "play/parts"));
  writeFileSync(join(root, site, "play/parts", digest + ".bin"), wasm);
  writeFileSync(join(root, site, build + ".parts.json"), JSON.stringify({ length: wasm.length, chunks: [digest] }));
  writeFileSync(join(root, site, "play/index.html"), "Private fixture");
  mkdirSync(join(root, site, "play/rooms"));
  writeFileSync(join(root, site, "play/rooms/index.html"), "Browser lobby");
  writeFileSync(join(root, site, "play/rooms/invites.js"), "Browser link");
  writeFileSync(join(root, site, "_headers"), "/play/*\n  Content-Security-Policy: connect-src 'self' " + sockets + "\n");
  return {
    id, build, wasm, web(number) {
      const receipt = { public: site, identity: { ...identity, id: JSON.rawJSON(String(number)) } };
      writeFileSync(join(root, "web_player.py"),
        "import sys\nassert sys.argv[1:] == ['" + (local ? "--validation" : "--verify-public") +
        "']\nprint('" + JSON.stringify(receipt) + "')");
    },
  };
}

function pinnedClient({ port, spki, certificate }) {
  assert.ok(port > 1023);
  // Trust only the public certificate supplied by this fixture, including on upgrades.
  const cert = new X509Certificate(certificate);
  const der = cert.publicKey.export({ type: "spki", format: "der" });
  assert.equal(createHash("sha256").update(der).digest("base64"), spki, "Unexpected browser host SPKI");
  assert.ok(cert.verify(cert.publicKey) && cert.checkHost(HOST) === HOST);
  const endpoint = { hostname: "127.0.0.1", port, servername: HOST, ca: cert.toString(), rejectUnauthorized: true };
  return (path, headers = {}, body) => new Promise((resolve, reject) => {
    const req = request({ ...endpoint, path, method: body ? "POST" : "GET",
      agent: false, headers: { host: HOST, origin: "https://" + HOST, ...headers } });
    req.on("error", reject);
    req.on("response", res => res.toArray().then(chunks => resolve({
      status: res.statusCode, headers: res.headers, data: Buffer.concat(chunks),
    }), reject));
    req.on("upgrade", (res, socket, head) => {
      const receive = chunk => { socket.destroy(); resolve({ status: res.statusCode, data: chunk }); };
      if (head.length) receive(head);
      else socket.once("data", receive);
    });
    req.end(body);
  });
}

for (const local of [false, true]) test("pinned HTTPS/WSS room gates for a " +
  (local ? "native validation" : "release") + " pair", { timeout: 20_000 }, async t => {
  const root = mkdtempSync(join(os.tmpdir(), "paired-"));
  const cleanup = [];
  try {
    const pair = fixture(root, local);
    const { browserHost } = await import(join(root, "browser-host.mjs"));
    if (local && "GITHUB_ACTIONS" in process.env) {
      pair.web(pair.id);
      await assert.rejects(browserHost(t), /Only local Worker tests/);
      return;
    }
    pair.web(pair.id ? pair.id - 1n : 1n);
    await assert.rejects(browserHost(t), /Different browser and authority builds/);
    pair.web(pair.id);
    const host = await browserHost({ after: f => cleanup.push(f) });
    host.identity.id = -1n;
    assert.equal(host.identity.id, pair.id);
    assert.throws(() => host.chart(), /not published/);
    assert.throws(() => pinnedClient({ ...host, spki: "" }), /Unexpected browser host SPKI/);
    const send = pinnedClient(host);
    assert.equal((await send("/", { host: "other.invalid" })).status, 403);
    assert.equal((await send("/", { origin: "http://" + HOST })).status, 403);
    const page = await send("/play/");
    assert.equal(page.data.toString(), "Private fixture");
    assert.equal(page.headers["content-security-policy"], "connect-src 'self' wss://" + HOST);
    assert.equal((await send("/play/rooms/")).data.toString(), "Browser lobby");
    assert.equal((await send("/play/rooms/invites.js")).data.toString(), "Browser link");
    assert.equal((await send("/api/rooms")).status, 403);
    assert.equal((await send("/play/api/unknown")).status, 404);
    const compressed = await send(pair.build, { "accept-encoding": "gzip" });
    assert.equal(compressed.headers["content-encoding"], "gzip");
    assert.equal(compressed.headers["content-length"], String(pair.wasm.length));
    assert.deepEqual(compressed.data, pair.wasm);
    const path = "/play/api/rooms";
    const cookie = (await send(path)).headers["set-cookie"][0].split(";")[0];
    assert.match(cookie, /^__Host-labyrinth-web=[a-f0-9]{64}$/);
    const seed = "18446744073709551615";
    const created = await send(path, { cookie, "content-type": "application/json", "MF-Original-URL": "http://invalid.invalid/" },
      JSON.stringify({ name: "Test port", seed }));
    assert.equal(created.status, 201);
    const room = JSON.parse(created.data);
    assert.equal(room.seed, seed);
    const upgrade = { connection: "Upgrade", upgrade: "websocket", "sec-websocket-version": "13",
      "sec-websocket-key": "dGhlIHNhbXBsZSBub25jZQ==" };
    const joinPath = "/play/rooms/" + room.id + "/join";
    await assert.rejects(send("/rooms/" + room.id + "/join", upgrade));
    await assert.rejects(send(joinPath, { ...upgrade, origin: "https://other.invalid" }));
    for (let i = 0; i < 2; ++i) {
      const reply = await send(joinPath, upgrade);
      assert.equal(reply.status, 101);
      assert.deepEqual(reply.data, Buffer.of(130, 1, 42));
      assert.equal(host.chart().toString(), "disposable survey");
      host.chart().fill(0);
    }
  } finally {
    try { for (const close of cleanup) await close(); }
    finally { rmSync(root, { recursive: true, force: true }); }
  }
});

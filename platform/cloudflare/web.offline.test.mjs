import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { EventEmitter } from "node:events";
import { existsSync, mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { test } from "node:test";
import { gzipSync, gunzipSync } from "node:zlib";
import { offline } from "./offline.mjs";
import { authority, sessionPort } from "./web-local.mjs";

test("private validation accepts only a single approved loopback port", () => {
  assert.equal(sessionPort([]), 8787);
  for (const port of ["8787", "8788", "8789", "8790"]) assert.equal(sessionPort(["--port", port]), Number(port));
  for (const args of [["--port"], ["--port", "0"], ["--port", "8791"], ["--port", "8786"],
    ["--port", "08789"], ["--port", "8789", "--port", "8787"], ["--host", "127.0.0.1"]])
    assert.throws(() => sessionPort(args), /--port/);
});

const digest = bytes => createHash("sha256").update(bytes).digest("hex");
const prefix = "/play/" + "a".repeat(64) + "/Build/Labyrinth.";

function privateRooms(t, ready = true) {
  const home = mkdtempSync(join(tmpdir(), "web-rooms-"));
  const runs = [];
  const owner = authority({ executable: "fixture", args: [], identity: { id: 0n } }, home, (exe, args, options) => {
    assert.equal(exe, "fixture");
    assert.equal(options.env.LABYRINTH_STORE, undefined);
    const get = key => args.includes(key) ? args[args.indexOf(key) + 1] : null;
    const child = new EventEmitter();
    const run = { endpoint: get("--listen"), root: get("--data-root"), seed: get("--seed"),
      ready: get("--ready-output"), stop: get("--stop-file"), child };
    runs.push(run);
    if (ready) writeFileSync(run.ready, run.endpoint);
    const timer = setInterval(() => { if (existsSync(run.stop)) child.emit("exit", 0); }, 5);
    child.once("exit", () => { clearInterval(timer); run.stopped = true; });
    return child;
  });
  t.after(async () => { await owner.close(); rmSync(home, { recursive: true, force: true }); });
  const launch = (url, init) => owner.launch(new Request(url, init));
  return { runs, launch };
}

test("local room joins select separate authorities and recover only their own store after idle", async t => {
  const { runs, launch } = privateRooms(t);
  const host = offline(t);
  const cookie = (await host.api("GET")).headers.get("set-cookie").split(";")[0];
  const routes = [];
  t.mock.method(globalThis, "fetch", async url => {
    routes.push(url);
    return new Response(null, { status: 101, webSocket: new WebSocketPair()[0] });
  });
  const enter = async seed => {
    const { id } = await (await host.api("POST", cookie, { name: "Port", seed })).json();
    const room = host.room(id);
    room.ctx.id = digest(id);
    room.env.AUTHORITY = { fetch: launch };
    room.env.SERVER = "browser";
    const { webSocket } = await host.join(id);
    assert.ok(webSocket);
    return { id, room, webSocket };
  };
  const first = await enter("18446744073709551615");
  const second = await enter("0");
  assert.equal(runs[0].seed, "18446744073709551615");
  assert.equal(runs[1].seed, "0");
  assert.notEqual(runs[0].root, runs[1].root);
  assert.notEqual(runs[0].endpoint, runs[1].endpoint);
  const guest = (await host.join(first.id)).webSocket;
  assert.ok(guest);
  assert.equal(runs.length, 2);
  guest.close();
  first.webSocket.close();
  await first.room.alarm();
  assert.ok(runs[0].stopped);
  assert.ok(!runs[1].stopped);
  assert.equal((await host.join(first.id)).status, 101);
  assert.equal(runs[2].root, runs[0].root);
  assert.notEqual(runs[2].ready, runs[0].ready);
  assert.deepEqual(routes, [0, 1, 0, 2].map(i => "http://" + runs[i].endpoint + "/room"));
  assert.equal((await host.api("DELETE", cookie, undefined, "/" + first.id)).status, 204);
  assert.equal((await host.join(first.id)).status, 404);
  assert.equal((await host.join(second.id)).status, 101);
  assert.equal(routes.at(-1), "http://" + runs[1].endpoint + "/room");
});

test("private authorities bound capacity and refuse unready, incorrect or stale endpoints", async t => {
  const { runs, launch } = privateRooms(t, false);
  const start = (id, writer = 0, seed = null) => launch("http://authority/start", {
    method: "POST", body: JSON.stringify({ id: digest(id), seed, writer }),
  });
  assert.equal((await start("a")).status, 503);
  writeFileSync(runs[0].ready, "127.0.0.1:8080");
  assert.equal((await start("a")).status, 500);
  writeFileSync(runs[0].ready, runs[0].endpoint);
  assert.equal(await (await start("a")).text(), runs[0].endpoint.split(":")[1]);
  assert.equal((await start("a", 0, "1")).status, 409);
  await Promise.all(["b", "c", "d"].map(id => start(id)));
  assert.equal((await start("e")).status, 429);
  assert.equal(runs.length, 4);
  assert.equal((await start("a", 1)).status, 503);
  assert.equal((await start("a", 0)).status, 409);
  assert.equal(runs[4].root, runs[0].root);
  assert.ok(runs[0].stopped);
});

function host(t, resources) {
  const accessed = [];
  const assets = { fetch(url) {
    assert.equal(new URL(url).origin, "https://assets.local");
    const { pathname } = new URL(url);
    accessed.push(pathname);
    const bytes = resources.get(pathname);
    return new Response(bytes, { status: bytes ? 200 : 404 });
  } };
  return { ...offline(t, { assets }), accessed };
}

test("the Worker reassembles verified gzip bytes and never allocates a room for player files", async t => {
  const data = gzipSync(Buffer.alloc((8 << 20) + 200, 42), { level: 0 });
  const parts = [data.subarray(0, 8 << 20), data.subarray(8 << 20)];
  const chunks = parts.map(digest);
  const resources = new Map(parts.map((part, i) => ["/play/parts/" + chunks[i] + ".bin", part]));
  const { request, accessed, directory } = host(t, resources);
  for (const [name, type] of [["wasm.gz", "application/wasm"], ["data.gz", "application/octet-stream"],
    ["framework.js.gz", "application/javascript"]]) {
    const path = prefix + name;
    resources.set(path + ".parts.json", JSON.stringify({ length: data.length, chunks }));
    const head = await request(path, { method: "HEAD" });
    assert.equal(head.body, null);
    assert.equal(head.headers.get("content-length"), String(data.length));
    const response = await request(path, { headers: { Range: "bytes=0-1", Cookie: "private" } });
    assert.equal(response.status, 200);
    assert.equal(response.headers.get("Content-Type"), type);
    assert.equal(response.headers.get("Content-Encoding"), "gzip");
    assert.deepEqual(Buffer.from(await response.arrayBuffer()), data);
  }
  assert.equal(accessed.length, 12);
  assert.equal(directory.prepare("SELECT count(*) AS n FROM rooms").get().n, 0);
  resources.set("/play/parts/" + chunks[1] + ".bin", Buffer.from([1]));
  const broken = await request(prefix + "wasm.gz");
  await assert.rejects(broken.arrayBuffer());
});

test("untrusted resource names and partial or oversized manifests fail closed", async t => {
  const resources = new Map();
  const { request, accessed } = host(t, resources);
  const path = prefix + "data.gz";
  for (const invalid of ["/play/unknown", "/play/Build/Labyrinth.data.gz", path + "?id=1",
    prefix + "data.gz/extra", prefix + "loader.js", prefix + "data.br", prefix + "wasm", path.replace("Labyrinth", "a%2Fb")])
    assert.equal((await request(invalid)).status, 404);
  assert.equal((await request(path, { method: "POST" })).status, 405);
  assert.deepEqual(accessed, []);
  assert.equal((await request(path)).status, 404);
  for (const invalid of ["{", "null", "[]", ...[
    { length: 20, chunks: ["https://invalid.invalid"] },
    { length: 20, chunks: [] },
    { length: 1, chunks: ["a".repeat(64), "b".repeat(64)] },
    { length: 49 * (8 << 20), chunks: Array(49).fill("a".repeat(64)) },
  ].map(value => JSON.stringify(value))]) {
    resources.set(path + ".parts.json", invalid);
    assert.equal((await request(path)).status, 502);
  }
  const body = gzipSync("test web build");
  resources.set(path + ".parts.json", JSON.stringify({ length: body.length, chunks: [digest(body)] }));
  resources.set("/play/parts/" + digest(body) + ".bin", body);
  assert.equal(gunzipSync(await (await request(path)).arrayBuffer()).toString(), "test web build");
  resources.set("/play/parts/" + digest(body) + ".bin", Buffer.alloc(body.length));
  await assert.rejects((await request(path)).arrayBuffer());
});

test("only a validated room fragment can boot the authenticated loader with its own streaming path", async t => {
  const version = "c".repeat(64);
  const fields = {
    game: { dataset: { package: version, build: "Harbor", integrity: "sha256-fixture", extension: ".gz" } },
    "unity-canvas": { focus() { this.focused = true; } },
    voyage: {}, rooms: {}, message: {}, progress: {}, fullscreen: {},
  };
  const scripts = [];
  const starts = [];
  const globals = {
    location: new URL("http://localhost:8787/play/?ticket=123#west"),
    document: {
      getElementById: id => fields[id], createElement: tag => ({ tag }), fullscreenEnabled: true,
      head: { append(element) { scripts.push(element); element.onload(); } },
    },
    window: {
      async createUnityInstance(canvas, config, progress) {
        starts.push({ canvas, config });
        progress(1);
        return { SetFullscreen(on) { fields.fullscreen.called = on; } };
      },
    },
  };
  for (const [key, value] of Object.entries(globals)) {
    const prior = Object.getOwnPropertyDescriptor(globalThis, key);
    Object.defineProperty(globalThis, key, { value, configurable: true });
    t.after(() => prior ? Object.defineProperty(globalThis, key, prior) : delete globalThis[key]);
  }
  await import("../lobby/play/play.js?invalid");
  assert.deepEqual(scripts, []);
  assert.deepEqual(starts, []);
  assert.match(fields.message.textContent, /invalid/);
  globals.location.search = "";
  await import("../lobby/play/play.js?valid");
  assert.equal(scripts.length, 1);
  assert.equal(scripts[0].integrity, "sha256-fixture");
  const base = "/play/" + version;
  assert.equal(scripts[0].src, base + "/Build/Harbor.loader.js");
  assert.equal(starts.length, 1);
  const { canvas, config } = starts[0];
  assert.equal(canvas, fields["unity-canvas"]);
  assert.deepEqual(config.arguments, ["--join", "west"]);
  assert.equal(config.streamingAssetsUrl, base + "/StreamingAssets");
  assert.equal(config.codeUrl, base + "/Build/Harbor.wasm.gz");
  assert.equal(config.frameworkUrl, base + "/Build/Harbor.framework.js.gz");
  assert.equal(config.dataUrl, base + "/Build/Harbor.data.gz");
  assert.equal(fields.voyage.hidden, true);
  assert.ok(canvas.focused);
  fields.fullscreen.onclick();
  assert.equal(fields.fullscreen.called, 1);
});

import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { test } from "node:test";
import { gzipSync, gunzipSync } from "node:zlib";
import { offline } from "./offline.mjs";
import { sessionPort } from "./web-local.mjs";

test("private validation accepts only a single approved loopback port", () => {
  assert.equal(sessionPort([]), 8787);
  for (const port of ["8787", "8788", "8789"]) assert.equal(sessionPort(["--port", port]), Number(port));
  for (const args of [["--port"], ["--port", "0"], ["--port", "8790"], ["--port", "8786"],
    ["--port", "08789"], ["--port", "8789", "--port", "8787"], ["--host", "127.0.0.1"]])
    assert.throws(() => sessionPort(args), /--port/);
});

const digest = bytes => createHash("sha256").update(bytes).digest("hex");
const prefix = "/play/" + "a".repeat(64) + "/Build/Labyrinth.";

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

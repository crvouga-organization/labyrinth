// One disposable, seeded browser expedition in the isolated validation job.
import assert from "node:assert/strict";
import { execFileSync, spawn } from "node:child_process";
import { createHash, X509Certificate } from "node:crypto";
import { once } from "node:events";
import { mkdtempSync, readFileSync, rmSync, unlinkSync } from "node:fs";
import { request } from "node:http";
import { createServer } from "node:https";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { pipeline } from "node:stream";
import { setTimeout as delay } from "node:timers/promises";
import { HOST } from "./domain.mjs";
import { locally } from "./emulator.mjs";
import { advancingCrew, privateStore } from "./private-store.mjs";
import { stagedIdentity } from "./room-probe.mjs";
import { stageLoopback } from "./server.mjs";

const origin = "https://" + HOST;
const sha = bytes => createHash("sha256").update(bytes).digest();

function assets(identity) {
  const local = identity.id === 0n;
  const env = { PATH: process.env.PATH };
  if ("GITHUB_ACTIONS" in process.env) env.GITHUB_ACTIONS = "true";
  const json = execFileSync("python3", ["-IB", "web_player.py", local ? "--validation" : "--verify-public"], {
    cwd: import.meta.dirname, encoding: "utf8", env, stdio: ["ignore", "pipe", "pipe"], timeout: 120_000,
  });
  const path = local ? "target/web-validation/public" : "public";
  assert.equal(JSON.parse(json)?.public, path, "Expected the verified Web player");
  assert.deepEqual(stagedIdentity(json), identity, "Different browser and authority builds");
  return join(import.meta.dirname, path);
}

function certificate(home) {
  // Remove the temporary key before accepting requests or launching the room.
  const path = join(home, "origin.key");
  const cert = execFileSync("openssl", ["req", "-new", "-x509", "-sha256", "-days", "1",
    "-newkey", "ec", "-pkeyopt", "ec_paramgen_curve:P-256", "-nodes", "-keyout", path,
    "-subj", "/CN=" + HOST, "-addext", "subjectAltName=DNS:" + HOST,
    "-addext", "basicConstraints=critical,CA:FALSE", "-addext", "extendedKeyUsage=serverAuth"], {
    cwd: home, env: { PATH: process.env.PATH }, stdio: ["ignore", "pipe", "pipe"], timeout: 10_000,
  });
  const key = readFileSync(path);
  unlinkSync(path);
  const publicKey = new X509Certificate(cert).publicKey.export({ type: "spki", format: "der" });
  return { key, cert, spki: sha(publicKey).toString("base64") };
}

async function listen(url, validation, home) {
  assert.equal(url.hostname, "127.0.0.1");
  assert.equal(url.protocol, "http:");
  const { key, cert, spki } = certificate(home);
  const server = createServer({ key, cert });
  const clients = new Set();
  server.on("connection", client => {
    clients.add(client);
    client.once("close", () => clients.delete(client));
  });
  function relay(req, res, head) {
    const upgrade = head !== undefined;
    const from = req.headers.origin;
    if (req.headers.host !== HOST || req.headersDistinct.host.length !== 1 ||
        (from !== undefined && from !== origin) || !req.url.startsWith("/play/") || req.url.includes("\\") ||
        !["GET", "HEAD", "POST", "DELETE"].includes(req.method) ||
        (upgrade && (from !== origin || req.method !== "GET" || req.headers.upgrade?.toLowerCase() !== "websocket" ||
          !/^\/play\/rooms\/[a-f0-9]{32}\/join$/.test(req.url)))) {
      return upgrade ? res.destroy() : res.writeHead(403).end();
    }
    // Supply the same URL as Miniflare.dispatchFetch, but stream the original
    // gzip and WebSocket bytes. Never accept routing headers from the client.
    const headers = { host: HOST, "MF-Original-URL": origin + req.url };
    for (const key of ["origin", "cookie", "sec-fetch-site", "content-length", "content-type", "accept", "accept-encoding"])
      if (req.headers[key] !== undefined) headers[key] = req.headers[key];
    if (upgrade) {
      headers.connection = "Upgrade";
      headers.upgrade = "websocket";
      for (const key of ["sec-websocket-key", "sec-websocket-version", "sec-websocket-extensions", "sec-websocket-protocol"])
        if (req.headers[key] !== undefined) headers[key] = req.headers[key];
    }
    const upstream = request(url, { path: req.url, method: req.method, headers, agent: false });
    upstream.on("error", () => res.destroy());
    const abort = () => upstream.destroy();
    res.once("close", abort);
    upstream.on("response", reply => {
      if (upgrade) { reply.resume(); return res.destroy(); }
      const policy = reply.headers["content-security-policy"];
      // A validation package normally serves HTTP on the local QA port.
      // Restrict it to the same secure socket origin as a staged release.
      if (validation && policy) reply.headers["content-security-policy"] =
        policy.replace("ws://127.0.0.1:8787 ws://localhost:8787", "wss://" + HOST);
      res.writeHead(reply.statusCode, reply.headers);
      pipeline(reply, res, () => {});
    });
    if (!upgrade) return req.pipe(upstream);
    upstream.on("upgrade", (reply, peer, buffered) => {
      if (res.destroyed) return peer.destroy();
      res.off("close", abort);
      res.write("HTTP/1.1 101 Switching Protocols\r\n");
      for (const [name, value] of Object.entries(reply.headers)) res.write(name + ": " + value + "\r\n");
      res.write("\r\n");
      if (buffered.length) res.write(buffered);
      if (head.length) peer.write(head);
      for (const [from, to] of [[res, peer], [peer, res]]) {
        from.once("error", () => to.destroy());
        from.once("close", () => {
          if (to.destroyed) return;
          if (from.readableEnded) to.destroySoon();
          else to.destroy();
        });
        from.pipe(to);
      }
    });
    upstream.end();
  }
  server.on("request", relay).on("upgrade", relay).listen(0, "127.0.0.1");
  await once(server, "listening");
  return {
    port: server.address().port, spki, certificate: cert.toString("ascii"),
    async close() {
      const closed = once(server, "close");
      server.close();
      for (const client of clients) client.destroy();
      await closed;
    },
  };
}

async function verifyStore(call, store, seed, identity, previous) {
  const status = previous ? 200 : 204;
  assert.deepEqual(store.calls.slice(0, 2), [["GET", "/checkpoint", status], ["GET", "/chart", status]]);
  if (previous) {
    assert.ok(store.loadedChart?.equals(previous.chart) && store.restored?.equals(previous.checkpoint),
      "The replacement server did not read the last committed checkpoint and chart");
    assert.ok(!store.chart && store.checkpoint.readBigUInt64LE() > previous.checkpoint.readBigUInt64LE(),
      "Expected a new checkpoint on the original chart");
  } else {
    assert.deepEqual(store.calls.slice(2, 4), [["PUT", "/chart", 204], ["PUT", "/checkpoint", 204]]);
  }
  assert.ok(store.calls.slice(2).every(([, , code]) => code === 204), "Private storage request failed");
  const chart = store.chart ?? store.loadedChart;
  const { checkpoint } = store;
  assert.ok(checkpoint.readBigUInt64LE() > 0n && checkpoint.toString("ascii", 8, 12) === "LRM1" &&
    checkpoint.readUInt16LE(12) === identity.schema && checkpoint.readUInt32LE(14) === identity.generator &&
    checkpoint[34] === 1 && checkpoint.readBigUInt64LE(35).toString() === seed &&
    checkpoint.subarray(43, 75).equals(sha(chart)) &&
    checkpoint.subarray(-32).equals(sha(checkpoint.subarray(0, -32))), "Invalid seeded checkpoint");
  // Once the browsers leave, the object can lose its in-memory container
  // intercept. Compare every committed byte even after object eviction.
  const saved = await call("/published");
  assert.ok(saved.status === 200 && saved.headers.get("X-Seed") === seed &&
    saved.headers.get("X-Epoch") === (previous ? "2" : "1") &&
    Buffer.from(await saved.arrayBuffer()).equals(Buffer.concat([checkpoint, chart])),
    "Stored seed, writer, chart or final checkpoint differs from the authority");
}

// Read through the real private store while the room is playing. Never
// log or export seat data. A periodic save may arrive during a read.
async function activeStore(call, store) {
  const chart = await call("/chart");
  assert.ok(chart.status === 200 && Buffer.from(await chart.arrayBuffer()).equals(store.chart ?? store.loadedChart),
    "Worker chart disagrees with the authority");
  const before = store.checkpoint;
  const response = await call("/checkpoint");
  const bytes = Buffer.from(await response.arrayBuffer());
  assert.ok(response.status === 200 && (bytes.equals(before) || bytes.equals(store.checkpoint)),
    "Worker checkpoint disagrees with the authority");
}

export async function browserHost(t) {
  assert.ok(process.platform === "linux" && process.getuid() !== 0, "Expected an unprivileged Linux user");
  // stageLoopback rejects an empty interface set and any non-loopback interface
  // before invoking the first packager or opening any listeners.
  const staged = stageLoopback();
  const site = assets(staged.identity);
  const home = mkdtempSync(join(tmpdir(), "labyrinth-browser-"));
  let host, binding, store, child, exited, started, failure, listener, dispose, previous;
  let closing = false;
  async function start(id, seed) {
    const { results } = await host.db.prepare("SELECT id, seed FROM web_rooms").all();
    assert.equal(results.length, 1);
    const name = results[0].id;
    const rooms = await host.mf.getDurableObjectNamespace("ROOMS");
    assert.equal(rooms.idFromName(name).toString(), id);
    assert.equal(results[0].seed, seed);
    const local = host.room(name);
    // Each fresh object has its own first intercept. The durable epoch,
    // checked separately at launch and publication, survives eviction.
    const call = (path, init) => local.fetch("http://local" + path + "?writer=0", init);
    assert.equal(await (await call("/starts")).text(), "1");
    assert.equal(await (await call("/seed")).json(), seed);
    binding = { id, name, seed, call };
    store = await privateStore(call);
    const work = mkdtempSync(join(home, "authority-"));
    const env = {
      HOME: work, TMPDIR: work, XDG_CONFIG_HOME: join(work, "config"),
      XDG_CACHE_HOME: join(work, "cache"), XDG_DATA_HOME: join(work, "data"),
      LABYRINTH_STORE: store.origin, LABYRINTH_SEED: seed,
    };
    child = spawn(staged.hosted.executable, staged.hosted.args, { cwd: work, env, stdio: "ignore" });
    exited = once(child, "exit").catch(error => { failure ??= error; });
  }
  async function launch(req) {
    try {
      const { id, writer, seed } = await req.json();
      if (closing) return new Response(null, { status: 503 });
      assert.ok(req.url === "http://authority/start" && writer === (previous ? 1 : 0) && typeof seed === "string");
      await (started ??= start(id, seed));
      assert.ok(binding.id === id && binding.seed === seed && child.exitCode === null && child.signalCode === null);
      return new Response(null, { status: 204 });
    } catch (error) {
      failure ??= error;
      return new Response(null, { status: 500 });
    }
  }
  t.after(async () => {
    closing = true;
    try {
      await listener?.close();
      await started;
      if (child?.pid) {
        const running = child.exitCode === null && child.signalCode === null;
        if (running) child.kill("SIGTERM");
        const timer = setTimeout(() => child.kill("SIGKILL"), 5000);
        try { await exited; } finally { clearTimeout(timer); }
        assert.ok(running, "Authority exited early");
      }
      if (failure) throw failure;
      if (store) await verifyStore(binding.call, store, binding.seed, staged.identity, previous);
    } finally {
      try { await store?.close(); }
      finally {
        try { await dispose?.(); }
        finally { rmSync(home, { recursive: true, force: true }); }
      }
    }
  });
  host = await locally({ after: f => { dispose = f; } }, "hosted", null, undefined, site, launch);
  listener = await listen(await host.mf.ready, staged.identity.id === 0n, home);
  return {
    port: listener.port, spki: listener.spki, certificate: listener.certificate,
    async checkPlaying() {
      assert.ok(binding && store, "No connected authority");
      await activeStore(binding.call, store);
    },
    async evict() {
      // Keep both browsers connected through the periodic save. Abruptly
      // stop just this test's server, without giving it a leave or final save.
      assert.ok(!previous && child?.pid && store.checkpoint);
      const saved = store.checkpoint;
      const deadline = performance.now() + 30_000;
      const advanced = () => store.checkpoint !== saved &&
        advancingCrew(saved, store.checkpoint, store.chart, binding.seed, [0, 1]);
      while (!advanced()) {
        assert.ok(performance.now() < deadline, "No periodic checkpoint while both browsers were on the pier");
        await delay(25);
      }
      assert.ok(child.kill("SIGKILL"));
      assert.deepEqual(await exited, [null, "SIGKILL"]);
      child = undefined;
      assert.equal((await binding.call("/stop")).status, 200);
      await verifyStore(binding.call, store, binding.seed, staged.identity);
      assert.ok(advanced(), "Landed crew checkpoint did not advance");
      previous = { chart: store.chart, checkpoint: store.checkpoint };
      await store.close();
      store = undefined;
      started = undefined;
      await host.mf.unsafeEvictDurableObject(host.name, "LocalRoom", { name: binding.name });
    },
    get identity() { return { ...staged.identity }; },
    get survey() { return store?.survey; },
    chart() {
      const chart = store?.chart ?? store?.loadedChart;
      assert.ok(chart, "Authority has not published the room survey");
      return Buffer.from(chart);
    },
  };
}

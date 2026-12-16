// An opt-in local browser session. Only the HTTP front end is reachable on
// the host. Miniflare, the private store and the verified player share a
// separate loopback-only network namespace and an empty home.
import assert from "node:assert/strict";
import { execFileSync, spawn } from "node:child_process";
import { once } from "node:events";
import { mkdtempSync, rmSync, statSync } from "node:fs";
import { createServer, request } from "node:http";
import { connect, createServer as listen } from "node:net";
import { join } from "node:path";
import { createInterface } from "node:readline";
import { locally } from "./emulator.mjs";
import { privateStore } from "./private-store.mjs";
import { stagedIdentity } from "./room-probe.mjs";
import { stageLoopback } from "./server.mjs";
import { validationPorts } from "../lobby/invites.js";

const defaultPort = Number(validationPorts[0]);
const socket = home => join(home, "web.sock");

export function sessionPort(args) {
  if (!args.length) return defaultPort;
  assert.ok(args.length === 2 && args[0] === "--port" && validationPorts.includes(args[1]),
    "Use web-local.mjs [--port 8787|8788|8789]");
  return Number(args[1]);
}

function pair(a, b) {
  a.on("error", () => b.destroy());
  b.on("error", () => a.destroy());
  a.on("close", () => b.destroy());
  b.on("close", () => a.destroy());
  a.pipe(b).pipe(a);
}

// Never let a Host, path or upgrade choose a destination. Only this private
// socket, created inside the session directory, reaches the Worker.
export function frontend(path, listenPort = defaultPort) {
  const server = createServer();
  function forward(req, res, head) {
    const upgrade = head !== undefined;
    const host = req.headers.host;
    const local = value => ["127.0.0.1", "localhost"].some(name => value === name + ":" + server.address().port);
    const origin = req.headers.origin;
    const fail = () => upgrade ? res.destroy() : res.writeHead(403).end();
    if (!local(host) || (origin && (!origin.startsWith("http://") || !local(origin.slice(7)))) ||
        !/^\/(?!\/)/.test(req.url) || req.url.includes("\\") ||
        !["GET", "HEAD", "POST", "DELETE"].includes(req.method) ||
        (upgrade && (req.method !== "GET" || req.headers.upgrade?.toLowerCase() !== "websocket" ||
          !/^\/rooms\/[a-z0-9_-]{1,32}\/join$/.test(req.url)))) return fail();
    const headers = { host };
    if (origin) headers.origin = "http://" + host;
    for (const key of ["accept", "accept-encoding", "content-type", "content-length", "cookie", "sec-fetch-site"])
      if (req.headers[key] !== undefined) headers[key] = req.headers[key];
    if (upgrade) {
      headers.connection = "Upgrade";
      headers.upgrade = "websocket";
      for (const key of ["sec-websocket-key", "sec-websocket-version", "sec-websocket-extensions", "sec-websocket-protocol"])
        if (req.headers[key] !== undefined) headers[key] = req.headers[key];
    }
    const upstream = request({ socketPath: path, path: req.url, method: req.method, headers, agent: false });
    upstream.on("error", () => res.destroy());
    upstream.on("response", reply => {
      if (upgrade) { reply.resume(); return res.destroy(); }
      res.writeHead(reply.statusCode, reply.headers);
      reply.pipe(res);
      res.on("close", () => reply.destroy());
    });
    if (upgrade) {
      upstream.on("upgrade", (reply, peer, buffered) => {
        res.write("HTTP/1.1 101 Switching Protocols\r\n");
        for (const [name, value] of Object.entries(reply.headers)) res.write(name + ": " + value + "\r\n");
        res.write("\r\n");
        if (buffered.length) res.write(buffered);
        if (head.length) peer.write(head);
        pair(res, peer);
      });
      upstream.end();
    } else req.pipe(upstream);
  }
  server.on("request", forward);
  server.on("upgrade", forward);
  server.listen(listenPort, "127.0.0.1");
  return server;
}

export function bridge(path, url) {
  assert.equal(url.hostname, "127.0.0.1");
  return listen(client => pair(client, connect(Number(url.port), "127.0.0.1"))).listen(path);
}

// A single packaged authority owns :8080. Fence a second room so a visitor
// can never be silently admitted to the wrong expedition.
function authority(staged, home) {
  let active, busy = Promise.resolve();
  async function stop() {
    if (!active) return;
    const { process: child, store, exited, folder } = active;
    active = undefined;
    if (child.exitCode === null && child.signalCode === null) {
      child.kill("SIGTERM");
      const timer = setTimeout(() => child.kill("SIGKILL"), 4000);
      try { await exited; } finally { clearTimeout(timer); }
    }
    await store.close();
    rmSync(folder, { recursive: true, force: true });
  }
  async function handle(req, mf) {
    const { id, writer, seed } = await req.json();
    if (active && (id !== active.id || writer !== active.writer)) return new Response(null, { status: 409 });
    if (req.url === "http://authority/stop") await stop();
    else if (!active) {
      assert.equal(req.url, "http://authority/start");
      const rooms = await mf.getDurableObjectNamespace("ROOMS");
      const room = rooms.get(rooms.idFromString(id));
      const store = await privateStore((path, init) => room.fetch("http://local" + path + "?writer=" + writer, init));
      const folder = mkdtempSync(join(home, "room-"));
      const env = {
        HOME: folder, TMPDIR: folder, XDG_CONFIG_HOME: join(folder, "config"),
        XDG_CACHE_HOME: join(folder, "cache"), XDG_DATA_HOME: join(folder, "data"),
        LABYRINTH_STORE: store.origin,
      };
      if (seed !== null) env.LABYRINTH_SEED = seed;
      const child = spawn(staged.executable, staged.args, { cwd: folder, env, stdio: "ignore" });
      const exited = once(child, "exit").catch(() => {});
      active = { id, writer, process: child, exited, folder, store };
    }
    return new Response(null, { status: 204 });
  }
  return {
    launch(req, mf) { return busy = busy.then(() => handle(req, mf)); },
    async close() { try { await busy; } finally { await stop(); } },
  };
}

async function inside(home, port) {
  assert.ok(process.getuid() !== 0 && !process.env.GITHUB_ACTIONS);
  const privateHome = statSync(home);
  assert.ok(privateHome.isDirectory() && privateHome.uid === process.getuid() && !(privateHome.mode & 0o077));
  const server = stageLoopback();
  const json = execFileSync("python3", ["-IB", "web_player.py", "--validation", "--port", String(port)], {
    cwd: import.meta.dirname, encoding: "utf8", env: { PATH: process.env.PATH }, timeout: 120_000,
  });
  assert.deepEqual(stagedIdentity(json), server.identity, "Different browser and authority builds");
  const publicPath = port === defaultPort ? "target/web-validation/public" : "target/web-validation-" + port + "/public";
  assert.equal(JSON.parse(json).public, publicPath);
  const owner = authority(server, home);
  const cleanup = [];
  const { mf } = await locally({ after: f => cleanup.push(f) }, "hosted", "mill", undefined,
    join(import.meta.dirname, publicPath), owner.launch);
  const tunnel = bridge(socket(home), await mf.ready);
  try {
    await once(tunnel, "listening");
    process.stdout.write("READY\n");
    process.stdin.resume();
    await once(process.stdin, "end");
  } finally {
    tunnel.close();
    await owner.close();
    for (const close of cleanup) await close();
  }
}

async function local(port) {
  const uid = process.getuid(), gid = process.getgid();
  assert.ok(uid && gid && !process.env.GITHUB_ACTIONS && process.platform === "linux");
  const home = mkdtempSync("/tmp/labyrinth-web-");
  const inner = spawn("sudo", ["-n", "/usr/bin/unshare", "--net", "--", "/bin/sh", "-eu", "-c", [
    "/usr/sbin/ip link set dev lo up",
    'exec /usr/bin/setpriv --reuid "$1" --regid "$2" --clear-groups --no-new-privs ' +
      '--bounding-set=-all --inh-caps=-all --ambient-caps=-all /usr/bin/env -i HOME="$3" TMPDIR="$3" ' +
      'PATH="$4" WRANGLER_SEND_METRICS=false "$5" "$6" --inside "$3" --port "$7"',
  ].join("\n"), "sh", String(uid), String(gid), home, process.env.PATH, process.execPath, import.meta.filename, String(port)],
  { stdio: ["pipe", "pipe", "inherit"] });
  const exit = once(inner, "exit");
  const lines = createInterface({ input: inner.stdout });
  let server;
  function finish() { server?.close(); inner.stdin.end(); }
  process.once("SIGINT", finish);
  process.once("SIGTERM", finish);
  try {
    for await (const line of lines) {
      if (line !== "READY") continue;
      server = frontend(socket(home), port);
      await once(server, "listening");
      console.log("Private Labyrinth session at http://127.0.0.1:" + port + "/");
      break;
    }
    assert.ok(server, "Private Worker failed to start");
    const [code] = await exit;
    assert.equal(code, 0, "Private Worker stopped unexpectedly");
  } finally {
    finish();
    await exit;
    rmSync(home, { recursive: true, force: true });
  }
}

if (import.meta.main) {
  if (process.argv[2] === "--inside") await inside(process.argv[3], sessionPort(process.argv.slice(4)));
  else await local(sessionPort(process.argv.slice(2)));
}

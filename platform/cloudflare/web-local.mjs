// An opt-in local browser session. Only the HTTP front end is reachable on
// the host. Miniflare, the private store and the verified player share a
// separate loopback-only network namespace and an empty home.
import assert from "node:assert/strict";
import { execFileSync, spawn } from "node:child_process";
import { once } from "node:events";
import { mkdtempSync, readFileSync, rmSync, statSync, writeFileSync } from "node:fs";
import { createServer, request } from "node:http";
import { connect, createServer as listen } from "node:net";
import { join } from "node:path";
import { createInterface } from "node:readline";
import { pipeline } from "node:stream";
import { locally } from "./emulator.mjs";
import { stagedIdentity } from "./room-probe.mjs";
import { stageLoopback } from "./server.mjs";
import { validationPorts } from "../lobby/invites.js";

const defaultPort = Number(validationPorts[0]);
const socket = home => join(home, "web.sock");

export function sessionPort(args) {
  if (!args.length) return defaultPort;
  assert.ok(args.length === 2 && args[0] === "--port" && validationPorts.includes(args[1]),
    "Use web-local.mjs [--port 8787|8788|8789|8790]");
  return Number(args[1]);
}

function pair(a, b) {
  function relay(from, to) {
    from.on("error", () => to.destroy());
    from.on("close", () => {
      if (to.destroyed) return;
      // EOF can arrive with the last bytes still in the other socket's
      // write queue. Drain them before closing the duplex connection.
      if (from.readableEnded) to.destroySoon();
      else to.destroy();
    });
    from.pipe(to);
  }
  relay(a, b);
  relay(b, a);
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
      // Abort the HTTP response on a short upstream body. A bare pipe
      // leaves a browser waiting forever for the declared Content-Length.
      pipeline(reply, res, () => {});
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
    } else {
      res.once("close", () => upstream.destroy());
      req.pipe(upstream);
    }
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

// Validation servers can use an isolated file store and a loopback listener.
// Keep one port and store per Durable Object for this session, including across
// idle exits. A late upgrade must never reach another room on a recycled port.
export function authority(staged, home, run = spawn) {
  assert.equal(staged.identity.id, 0n);
  const rooms = new Map();
  const status = code => new Response(null, { status: code });
  let busy = Promise.resolve(), closing = false;

  async function stop(room) {
    const task = room.task;
    if (!task) return;
    if (!task.done) {
      writeFileSync(task.stop, "", { flag: "wx" });
      const timer = setTimeout(() => task.child.kill("SIGKILL"), 5000);
      try { await task.exited; } finally { clearTimeout(timer); }
    }
    rmSync(task.folder, { recursive: true, force: true });
    room.task = null;
  }

  function start(room) {
    const folder = mkdtempSync(join(room.root, "run-"));
    const ready = join(folder, "endpoint"), stop = join(folder, "stop");
    const args = [...staged.args, "--listen", "127.0.0.1:" + room.port,
      "--data-root", join(room.root, "data"), "--ready-output", ready, "--stop-file", stop];
    if (room.seed !== null) args.push("--seed", room.seed);
    const env = {
      HOME: folder, TMPDIR: folder, XDG_CONFIG_HOME: join(folder, "config"),
      XDG_CACHE_HOME: join(folder, "cache"), XDG_DATA_HOME: join(folder, "data"),
    };
    const child = run(staged.executable, args, { cwd: folder, env, stdio: "ignore" });
    const task = { folder, ready, stop, child };
    task.exited = once(child, "exit").then(([code]) => { task.failed = code !== 0; },
      () => { task.failed = true; }).finally(() => { task.done = true; });
    room.task = task;
  }

  async function handle(req) {
    const { id, writer, seed } = await req.json();
    if (typeof id !== "string" || !/^[a-f0-9]{64}$/.test(id) || !Number.isSafeInteger(writer) || writer < 0 ||
        !(seed === null || typeof seed === "string" && /^(0|[1-9][0-9]{0,19})$/.test(seed) &&
          BigInt(seed) < (1n << 64n))) return status(400);
    let room = rooms.get(id);
    if (room && (writer < room.writer || seed !== room.seed)) return status(409);
    if (req.url === "http://authority/stop") {
      if (room) {
        await stop(room);
        room.writer = writer + 1;
      }
      return status(204);
    }
    if (req.url !== "http://authority/start") return status(400);
    if (room?.task && (room.task.done || room.writer !== writer)) {
      const failed = room.task.failed;
      await stop(room);
      if (failed) return status(500);
    }
    if (!room?.task) {
      if ([...rooms.values()].filter(entry => entry.task && !entry.task.done).length >= 4) return status(429);
      if (!room) {
        if (rooms.size >= 1000) return status(429);
        room = { seed, root: mkdtempSync(join(home, "room-")), port: 18000 + rooms.size };
        rooms.set(id, room);
      }
      room.writer = writer;
      start(room);
    }
    try {
      if (readFileSync(room.task.ready, "utf8") !== "127.0.0.1:" + room.port) return status(500);
    } catch (error) {
      if (error.code === "ENOENT") return status(503);
      throw error;
    }
    return new Response(String(room.port));
  }
  return {
    launch(req) {
      if (closing) return Promise.resolve(status(503));
      const result = busy.then(() => handle(req));
      busy = result.catch(() => {});
      return result;
    },
    async close() {
      closing = true;
      await busy;
      await Promise.all([...rooms.values()].map(stop));
    },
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
  const { mf } = await locally({ after: f => cleanup.push(f) }, "browser", "mill", undefined,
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

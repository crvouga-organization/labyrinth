// An opt-in local browser session. Only the HTTP front end is reachable on
// the host. Miniflare, the private store and the verified player share a
// separate loopback-only network namespace and an empty home.
import assert from "node:assert/strict";
import { execFileSync, spawn, spawnSync } from "node:child_process";
import { once } from "node:events";
import { closeSync, constants, fstatSync, fsyncSync, lstatSync, mkdirSync, mkdtempSync, openSync,
  readdirSync, readFileSync, realpathSync, renameSync, rmSync, statSync, writeFileSync } from "node:fs";
import { createServer, request } from "node:http";
import { connect, createServer as listen } from "node:net";
import { basename, dirname, isAbsolute, join, resolve } from "node:path";
import { createInterface } from "node:readline";
import { pipeline } from "node:stream";
import { locally } from "./emulator.mjs";
import { stagedIdentity } from "./room-probe.mjs";
import { stageLoopback } from "./server.mjs";
import { validationPorts } from "../lobby/invites.js";

const defaultPort = Number(validationPorts[0]);
const socket = home => join(home, "web.sock");

const sessionName = /^[a-z0-9][a-z0-9_-]{0,31}$/;
const usage = "Use web-local.mjs [--port " + validationPorts.join("|") + "] [--session NAME]";
export function sessionOptions(args) {
  let port, name;
  for (let i = 0; i < args.length; i += 2) {
    const value = args[i + 1];
    if (args[i] === "--port" && !port && validationPorts.includes(value)) port = Number(value);
    else if (args[i] === "--session" && !name && typeof value === "string" && sessionName.test(value))
      name = value;
    else assert.fail(usage);
  }
  return { port: port ?? defaultPort, name };
}

export function sessionPort(args) {
  return sessionOptions(args).port;
}

function privateFolder(path) {
  const info = lstatSync(path);
  assert.ok(info.isDirectory() && info.uid === process.getuid() && !(info.mode & 0o077),
    "Validation state must be a private directory");
}

function record(path, value) {
  const temp = mkdtempSync(join(dirname(path), ".pending-"));
  try {
    const scratch = join(temp, "record");
    writeFileSync(scratch, JSON.stringify(value), { flag: "wx", mode: 0o600, flush: true });
    renameSync(scratch, path);
    const fd = openSync(dirname(path), "r");
    try { fsyncSync(fd); } finally { closeSync(fd); }
  } finally {
    rmSync(temp, { recursive: true, force: true });
  }
}

// Hold an advisory lock on the directory itself for the inner process's
// entire lifetime. The kernel releases it even after an abrupt shutdown.
export function lockSession(path) {
  assert.ok(isAbsolute(path) && resolve(path) === path && sessionName.test(basename(path)));
  const parent = dirname(path);
  // Check existing ancestors before creating anything beneath them.
  for (let ancestor = parent; ; ancestor = dirname(ancestor)) {
    try {
      assert.equal(realpathSync(ancestor), ancestor, "Unexpected validation state link");
      break;
    } catch (error) { if (error.code !== "ENOENT" || ancestor === "/") throw error; }
  }
  mkdirSync(parent, { mode: 0o700, recursive: true });
  privateFolder(parent);
  try { mkdirSync(path, { mode: 0o700 }); }
  catch (error) { if (error.code !== "EEXIST") throw error; }
  const fd = openSync(path, constants.O_RDONLY | constants.O_DIRECTORY | constants.O_NOFOLLOW);
  let closed = false;
  function close() { if (!closed) { closed = true; closeSync(fd); } }
  try {
    const info = fstatSync(fd);
    assert.ok(info.uid === process.getuid() && !(info.mode & 0o077), "Unexpected validation session owner or mode");
    const locked = spawnSync("/usr/bin/flock", ["--nonblock", "3"], { stdio: ["ignore", "ignore", "ignore", fd] });
    assert.equal(locked.status, 0, "Validation session is already open or cannot be locked");
    return {
      close,
      bind(port, server, web) {
        assert.ok(!closed && validationPorts.includes(String(port)));
        assert.deepEqual(server.identity, web.identity, "Different browser and authority builds");
        const { id, revision, content, protocol, generator, schema } = server.identity;
        assert.equal(id, 0n);
        for (const value of [content, server.packageSha256, web.packageSha256]) assert.match(value, /^[a-f0-9]{64}$/);
        assert.match(revision, /^[a-f0-9]{40}$/);
        const expected = { format: 1, port, revision, content, protocol, generator, schema,
          server: server.packageSha256, web: web.packageSha256 };
        const pin = join(path, "release.json");
        const worker = join(path, "worker"), rooms = join(path, "rooms"), index = join(path, "rooms.json");
        const reopen = readdirSync(path).length > 0;
        if (reopen) {
          // Never accept a missing pin or redirect a saved room into another tree.
          for (const entry of readdirSync(path, { recursive: true, withFileTypes: true }))
            assert.ok(entry.isDirectory() || entry.isFile(), "Unexpected validation state entry");
          assert.deepEqual(JSON.parse(readFileSync(pin, "utf8")), expected, "Different release or validation port");
          privateFolder(worker);
          privateFolder(rooms);
        } else {
          mkdirSync(worker, { mode: 0o700 });
          mkdirSync(rooms, { mode: 0o700 });
          record(index, []);
          record(pin, expected);
        }
        return { worker, rooms, index, reopen };
      },
    };
  } catch (error) { close(); throw error; }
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
      // A seeded room may still be starting when its tab is reloaded.
      // Own the raw socket from upgrade request until pair takes over.
      const cancel = () => { upstream.destroy(); res.destroy(); };
      res.once("end", cancel);
      res.once("close", cancel);
      res.once("error", cancel);
      upstream.on("upgrade", (reply, peer, buffered) => {
        if (res.destroyed || res.readableEnded || res.writableEnded) {
          peer.destroy();
          return res.destroy();
        }
        res.off("end", cancel);
        res.off("close", cancel);
        res.off("error", cancel);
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
  return listen(client => {
    const worker = connect(Number(url.port), "127.0.0.1");
    // The private HTTP front end keeps its stream open for the reply.
    // Earlier EOF abandons the request. A TCP half-close alone still
    // lets the Worker send an upgrade and does not abort its signal.
    client.once("end", () => {
      if (!worker.destroyed && worker.bytesRead === 0) worker.resetAndDestroy();
    });
    pair(client, worker);
  }).listen(path);
}

// Validation servers can use an isolated file store and a loopback listener.
// Keep one port and store per Durable Object for this session, including across
// idle exits. A late upgrade must never reach another room on a recycled port.
export function authority(staged, home, run = spawn, session) {
  assert.equal(staged.identity.id, 0n);
  const rooms = new Map();
  const status = code => new Response(null, { status: code });
  let busy = Promise.resolve(), closing = false;

  function valid({ id, writer, seed }) {
    return typeof id === "string" && /^[a-f0-9]{64}$/.test(id) && Number.isSafeInteger(writer) && writer >= 0 &&
      (seed === null || typeof seed === "string" && /^(0|[1-9][0-9]{0,19})$/.test(seed) && BigInt(seed) < (1n << 64n));
  }

  function saveIndex() {
    if (session) record(session.index, [...rooms].map(([id, { writer, seed, ready }]) => ({ id, writer, seed, ready })));
  }

  if (session) {
    const records = JSON.parse(readFileSync(session.index, "utf8"));
    assert.ok(Array.isArray(records) && records.length <= 1000);
    for (const item of records) {
      assert.ok(valid(item) && typeof item.ready === "boolean" && !rooms.has(item.id), "Invalid saved room entry");
      const root = join(session.rooms, item.id);
      privateFolder(root);
      rooms.set(item.id, { seed: item.seed, writer: item.writer, ready: item.ready, root, port: 18000 + rooms.size });
    }
  }

  function verifyStore(room) {
    // Only the authority decodes a save. Once ready, a missing file must
    // never look like an invitation to initialize a fresh game.
    const folder = join(room.root, "data");
    assert.ok(lstatSync(folder).isDirectory());
    for (const name of room.seed === null ? ["room.save"] : ["room.save", "room.chart"]) {
      const file = lstatSync(join(folder, name));
      assert.ok(file.isFile() && file.size > 0, "Incomplete saved validation room");
    }
  }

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
    // Keep transient launcher signals and the process home out of saved data.
    const folder = mkdtempSync(join(home, "run-"));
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
    if (!valid({ id, writer, seed })) return status(400);
    let room = rooms.get(id);
    if (room && (writer < room.writer || seed !== room.seed)) return status(409);
    if (req.url === "http://authority/stop") {
      if (room) {
        await stop(room);
        room.writer = writer + 1;
        saveIndex();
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
        const root = session ? join(session.rooms, id) : mkdtempSync(join(home, "room-"));
        if (session) mkdirSync(root, { mode: 0o700 });
        room = { seed, root, port: 18000 + rooms.size, ready: false };
        rooms.set(id, room);
      }
      if (session && room.ready) {
        try { verifyStore(room); } catch { return status(500); }
      }
      room.writer = writer;
      saveIndex();
      start(room);
    }
    try {
      if (readFileSync(room.task.ready, "utf8") !== "127.0.0.1:" + room.port) return status(500);
      if (session && !room.ready) {
        verifyStore(room);
        room.ready = true;
        saveIndex();
      }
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

async function inside(home, port, directory) {
  assert.ok(process.getuid() !== 0 && !process.env.GITHUB_ACTIONS);
  const privateHome = statSync(home);
  assert.ok(privateHome.isDirectory() && privateHome.uid === process.getuid() && !(privateHome.mode & 0o077));
  process.umask(0o077);
  const lease = directory ? lockSession(directory) : undefined;
  try { await serve(home, port, lease); }
  finally { lease?.close(); }
}

async function serve(home, port, lease) {
  const server = stageLoopback();
  const json = execFileSync("python3", ["-IB", "web_player.py", "--validation", "--port", String(port)], {
    cwd: import.meta.dirname, encoding: "utf8", env: { PATH: process.env.PATH }, timeout: 120_000,
  });
  const identity = stagedIdentity(json);
  assert.deepEqual(identity, server.identity, "Different browser and authority builds");
  const publicPath = port === defaultPort ? "target/web-validation/public" : "target/web-validation-" + port + "/public";
  const web = JSON.parse(json);
  assert.equal(web.public, publicPath);
  const session = lease?.bind(port, server, { ...web, identity });
  const owner = authority(server, home, spawn, session);
  const cleanup = [];
  let tunnel;
  try {
    const { mf } = await locally({ after: f => cleanup.push(f) }, "browser", "mill", undefined,
      join(import.meta.dirname, publicPath), owner.launch, session);
    tunnel = bridge(socket(home), await mf.ready);
    await once(tunnel, "listening");
    process.stdout.write("READY\n");
    process.stdin.resume();
    await once(process.stdin, "end");
  } finally {
    tunnel?.close();
    try { await owner.close(); }
    finally { for (const close of cleanup) await close(); }
  }
}

async function local({ port, name }) {
  const uid = process.getuid(), gid = process.getgid();
  assert.ok(uid && gid && !process.env.GITHUB_ACTIONS && process.platform === "linux");
  const directory = name ? join(process.env.XDG_STATE_HOME || join(process.env.HOME, ".local/state"),
    "labyrinth", "web-validation", name) : "";
  if (directory) {
    const checkout = resolve(import.meta.dirname, "../..");
    assert.ok(isAbsolute(directory) && !directory.startsWith(checkout + "/"),
      "Use an absolute validation state directory outside this checkout");
  }
  const home = mkdtempSync("/tmp/labyrinth-web-");
  // Reserve the host port before staging. A duplicate invocation must not
  // replace the public directory of a session already serving that port.
  const server = frontend(socket(home), port);
  try { await once(server, "listening"); }
  catch (error) { rmSync(home, { recursive: true, force: true }); throw error; }
  const inner = spawn("sudo", ["-n", "/usr/bin/unshare", "--net", "--", "/bin/sh", "-eu", "-c", [
    "/usr/sbin/ip link set dev lo up",
    'exec /usr/bin/setpriv --reuid "$1" --regid "$2" --clear-groups --no-new-privs ' +
      '--bounding-set=-all --inh-caps=-all --ambient-caps=-all /usr/bin/env -i HOME="$3" TMPDIR="$3" ' +
      'PATH="$4" WRANGLER_SEND_METRICS=false "$5" "$6" --inside "$3" "$8" --port "$7"',
  ].join("\n"), "sh", String(uid), String(gid), home, process.env.PATH, process.execPath, import.meta.filename,
    String(port), directory],
  // Ctrl+C closes the control pipe. Let the named authority complete its
  // checkpoint instead of delivering the terminal interrupt to it directly.
  { stdio: ["pipe", "pipe", "inherit"], detached: Boolean(name) });
  const exit = once(inner, "exit");
  const lines = createInterface({ input: inner.stdout });
  let ready = false;
  function finish() { server.close(); inner.stdin.end(); }
  process.once("SIGINT", finish);
  process.once("SIGTERM", finish);
  try {
    for await (const line of lines) {
      if (line !== "READY") continue;
      ready = true;
      console.log("Private Labyrinth session at http://127.0.0.1:" + port + "/");
      break;
    }
    assert.ok(ready, "Private Worker failed to start");
    const [code] = await exit;
    assert.equal(code, 0, "Private Worker stopped unexpectedly");
  } finally {
    finish();
    await exit;
    rmSync(home, { recursive: true, force: true });
  }
}

if (import.meta.main) {
  if (process.argv[2] === "--inside") await inside(process.argv[3], sessionPort(process.argv.slice(5)), process.argv[4]);
  else await local(sessionOptions(process.argv.slice(2)));
}

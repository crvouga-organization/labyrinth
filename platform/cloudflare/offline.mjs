// Node host for the actual Worker, private Store, room SQL and D1 tables.
// Use fresh databases and the in-process Container fixture for every test.
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { registerHooks } from "node:module";
import { DatabaseSync } from "node:sqlite";
import { setTimeout as wait } from "node:timers/promises";

const classes = "export class DurableObject { constructor(ctx,env){this.ctx=ctx;this.env=env} }" +
  "export class WorkerEntrypoint extends DurableObject {}";
const hooks = registerHooks({
  resolve(name, context, next) {
    if (name === "cloudflare:workers")
      return { shortCircuit: true, url: "data:text/javascript," + encodeURIComponent(classes) };
    if (["./worker.js", "./rooms.js", "./chart.js", "./web.js"].includes(name))
      return { shortCircuit: true, url: new URL(name.replace(".js", ".ts"), import.meta.url).href };
    return next(name, context);
  },
});
const { default: worker, LocalRoom, Store } = await import("./fixture.mjs");
hooks.deregister();

// Only stand in for the host APIs missing from Node's Fetch implementation.
class Socket extends EventTarget {
  accept() {}
  send(bytes) {
    const data = ArrayBuffer.isView(bytes) ? Uint8Array.from(bytes).buffer : bytes;
    queueMicrotask(() => this.peer.dispatchEvent(new MessageEvent("message", { data })));
  }
  close(code = 1000) {
    if (this.closed) return;
    this.closed = this.peer.closed = true;
    for (const end of [this, this.peer]) end.dispatchEvent(new CloseEvent("close", { code }));
  }
}

function installHost(t) {
  const types = {
    scheduler: { wait },
    WebSocketPair: class {
      constructor() {
        const a = new Socket(), b = new Socket();
        a.peer = b;
        b.peer = a;
        return [a, b];
      }
    },
    Response: class extends Response {
      constructor(body, init) {
        if (init?.status !== 101) return super(body, init);
        super(null);
        Object.defineProperty(this, "status", { value: 101 });
        this.webSocket = init.webSocket;
      }
    },
    FixedLengthStream: class extends TransformStream {
      constructor(length) {
        super({
          transform(chunk, controller) {
            length -= chunk.byteLength;
            assert.ok(length >= 0);
            controller.enqueue(new Uint8Array(chunk));
          },
          flush() { assert.equal(length, 0); },
        });
      }
    },
  };
  for (const [name, value] of Object.entries(types)) {
    const previous = Object.getOwnPropertyDescriptor(globalThis, name);
    t.after(() => previous ? Object.defineProperty(globalThis, name, previous) : delete globalThis[name]);
    Object.defineProperty(globalThis, name, { value, configurable: true });
  }
}

function storage(db) {
  return {
    sql: { exec(query, ...args) {
      const stmt = db.prepare(query);
      if (!stmt.columns().length) return { rowsWritten: stmt.run(...args).changes };
      const rows = stmt.all(...args);
      for (const row of rows)
        for (const [key, value] of Object.entries(row))
          if (value instanceof Uint8Array) row[key] = value.buffer;
      return { toArray: () => rows, one() { assert.equal(rows.length, 1); return rows[0]; } };
    } },
    transactionSync(action) {
      db.exec("BEGIN");
      try { action(); db.exec("COMMIT"); }
      catch (error) { db.exec("ROLLBACK"); throw error; }
    },
    setAlarm() {}, deleteAlarm() {},
  };
}

export function offline(t, { beforeSeeds, creations, assets } = {}) {
  installHost(t);
  function database() {
    const db = new DatabaseSync(":memory:");
    t.after(() => db.close());
    return db;
  }
  const directory = database();
  for (const file of ["0001_trophies", "0002_rooms", "0003_room_seed"]) {
    if (file === "0003_room_seed") beforeSeeds?.(directory);
    directory.exec(readFileSync(new URL("./schema/" + file + ".sql", import.meta.url), "utf8"));
  }
  const databases = new Map(), instances = new Map();
  const env = {
    LABYRINTH_ROOM: "mill",
    CREATIONS: creations,
    ASSETS: assets,
    TROPHIES: { prepare: query => ({ bind: (...args) => ({
      first: () => directory.prepare(query).get(...args),
      all: () => ({ results: directory.prepare(query).all(...args) }),
      run: () => directory.prepare(query).run(...args),
    }) }) },
    ROOMS: {
      idFromString: id => id, get: id => room(id),
      getByName: id => ({ fetch: (url, init) => room(id).fetch(new Request(url, init)) }),
    },
  };
  function room(id) {
    if (!databases.has(id)) databases.set(id, database());
    if (!instances.has(id)) {
      const ctx = {
        id, storage: storage(databases.get(id)), waitUntil() {}, blockConcurrencyWhile: f => f(),
        exports: { Store({ props }) {
          const store = new Store({ props }, env);
          return { fetch: (url, init) => store.fetch(new Request(url, init)) };
        } },
      };
      instances.set(id, new LocalRoom(ctx, env));
    }
    return instances.get(id);
  }
  const request = (path, init) => worker.fetch(new Request("https://local" + path, init), env);
  const api = (method, cookie = "", body, path = "") => request("/api/rooms" + path, {
    method, headers: { Origin: "https://local", Cookie: cookie, "Content-Type": "application/json" },
    body: JSON.stringify(body),
  });
  const join = id => request("/rooms/" + id + "/join", { headers: { Upgrade: "websocket" } });
  return { room, join, request, api, directory, sql: id => databases.get(id), evict: id => instances.delete(id) };
}

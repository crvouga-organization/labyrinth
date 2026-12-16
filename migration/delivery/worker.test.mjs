// Exercise the retained Worker implementation and migrations without a Cloudflare
// account. Only the host APIs are substitutes. No public request leaves this process.
import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { readdirSync, readFileSync } from "node:fs";
import { registerHooks } from "node:module";
import { DatabaseSync } from "node:sqlite";
import { test } from "node:test";
import { hello, input } from "../../platform/cloudflare/probe.mjs";
import "../../platform/lobby/lobby.test.mjs";

const here = new URL(".", import.meta.url);
const cloud = new URL("../../platform/cloudflare/", here);
const read = path => readFileSync(new URL(path, cloud), "utf8");
const { host, starter } = JSON.parse(readFileSync(new URL("baseline-v1.json", here)));
const classes = "export class DurableObject { constructor(ctx,env){ this.ctx=ctx; this.env=env; } }" +
  "export class WorkerEntrypoint extends DurableObject {}";
const hooks = registerHooks({
  resolve(name, context, next) {
    if (name === "cloudflare:workers")
      return { shortCircuit: true, url: "data:text/javascript," + encodeURIComponent(classes) };
    if (context.parentURL === new URL("worker.ts", cloud).href && ["./rooms.js", "./chart.js"].includes(name))
      return { shortCircuit: true, url: new URL(name.replace(".js", ".ts"), cloud).href };
    return next(name, context);
  },
});
const { Room } = await import(new URL("worker.ts", cloud));
hooks.deregister();

function database(t) {
  const db = new DatabaseSync(":memory:");
  t.after(() => db.close());
  return db;
}

function openRoom(t, trophies, name, seed) {
  const db = database(t);
  const sql = {
    exec(query, ...args) {
      const stmt = db.prepare(query);
      if (!stmt.columns().length) return { rowsWritten: stmt.run(...args).changes };
      const rows = stmt.all(...args);
      return { toArray: () => rows, one() { assert.equal(rows.length, 1); return rows[0]; } };
    },
  };
  const container = {
    running: false,
    async destroy() { this.running = false; },
    getTcpPort(port) {
      assert.equal(port, host.containerPort);
      return { fetch: async () => new Response(null, { status: 500 }) };
    },
  };
  const storage = { sql, transactionSync: fn => fn(), deleteAlarm() {}, setAlarm() {} };
  const room = new Room({ id: name, storage, container, waitUntil() {} }, {
    TROPHIES: { prepare: statement => ({ bind: (...args) => ({ run: () => trophies.prepare(statement).run(...args) }) }) },
  });
  // Stand in for the directory and the first successful container startup.
  assert.equal(room.chart.admit(seed), true);
  container.running = true;
  db.exec("UPDATE state SET epoch = 1");
  return {
    db, room,
    async call(path, body, epoch = 1, length = body?.byteLength) {
      const request = new Request(host.store + path, {
        method: !body ? "GET" : path.startsWith("/claim/") ? "POST" : "PUT",
        headers: body ? { "Content-Length": String(length) } : {},
        body,
      });
      return room.control(epoch, request);
    },
  };
}

test("the startup fingerprint includes all verified pack receipts and domain definitions", () => {
  const root = new URL("../../", here);
  const inputs = {};
  const packs = readdirSync(new URL("content/current/", root)).filter(name => name.endsWith(".json"));
  assert.equal(packs.length, starter.packCount);
  for (const name of packs) {
    const record = JSON.parse(readFileSync(new URL("content/current/" + name, root)));
    assert.equal(name, record.domain + ".json");
    inputs["content/current/" + record.domain + ".pack"] = record.sha256;
  }
  const definitions = readdirSync(new URL("domain/packs/", root), { recursive: true })
    .map(path => path.replaceAll("\\", "/")).filter(path => path.endsWith("/pack.json"));
  assert.equal(definitions.length, starter.definitionCount);
  for (const path of definitions) {
    const name = "domain/packs/" + path;
    inputs[name] = createHash("sha256").update(readFileSync(new URL(name, root))).digest("hex");
  }
  const canonical = JSON.stringify(inputs, Object.keys(inputs).sort());
  assert.equal(createHash("sha256").update(canonical).digest("hex"), starter.content);
});

test("the retained service, room catalogue and pre-seat greeting match the pinned build", () => {
  const config = JSON.parse(read("wrangler.example.json"));
  assert.equal(config.name, host.worker);
  assert.deepEqual(config.containers.map(c => [c.name, c.class_name]), [[host.container, host.roomClass]]);
  assert.deepEqual(config.d1_databases.map(db => db.database_name), [host.database]);
  assert.equal(hello().toString("hex"), host.bundledHelloHex);
  assert.equal(hello().length, 108);
  assert.equal(input(1).length, 30);
  assert.equal(input(1).readBigUInt64LE(), 1n);
  assert.ok(input(1).length <= host.inboundMessageBytes);
  assert.ok(host.transferChunkBytes + 8 <= host.outboundMessageBytes);
});

test("existing D1 room ownership survives the optional seed migration and preserves all decimal digits", t => {
  const db = database(t);
  db.exec(read("migrations/0002_rooms.sql"));
  const owner = Buffer.alloc(32, 9);
  db.prepare("INSERT INTO rooms VALUES (?, ?, ?, ?)").run("old", owner, "Old port", 12);
  db.exec(read("migrations/0003_room_seed.sql"));
  const original = db.prepare("SELECT owner, seed FROM rooms WHERE id = 'old'").get();
  assert.equal(original.seed, null);
  assert.deepEqual(Buffer.from(original.owner), owner);
  const add = db.prepare("INSERT INTO rooms VALUES (?, ?, 'New port', 17, ?)");
  for (const id of ["0", "1", "32", "33", "9007199254740993", "18446744073709551615"]) {
    add.run(id, owner, id);
    assert.equal(db.prepare("SELECT seed FROM rooms WHERE id = ?").get(id).seed, id);
  }
  for (const bad of ["", "00", "+1", "18446744073709551616"])
    assert.throws(() => add.run("bad", owner, bad), /CHECK constraint/);
});

test("four pending upgrades hold all reservations and a failed listener releases them", async t => {
  const warnings = t.mock.method(console, "warn", () => {});
  const { room, db } = openRoom(t, database(t), "test", null);
  const reserve = () => room.fetch(new Request("http://room/join"));
  const attempts = Array.from({ length: host.maximumSeats }, reserve);
  const count = () => db.prepare("SELECT count(*) AS n FROM seats").get().n;
  assert.equal(count(), 4);
  assert.equal((await reserve()).status, 409);
  for (const result of await Promise.all(attempts)) assert.equal(result.status, 503);
  assert.equal(count(), 0);
  assert.equal(warnings.mock.callCount(), 4);
  for (const warning of warnings.mock.calls)
    assert.deepEqual(warning.arguments, ["Authority unavailable", true, "port HTTP 500"]);
});

test("chart publication, bounded checkpoint retries and deletion use the same writer epoch", async t => {
  const trophies = database(t);
  const { db, room, call } = openRoom(t, trophies, "east", "0");
  const save = Buffer.alloc(host.checkpointBytes);
  save.writeBigUInt64LE(1n);
  const chart = Buffer.alloc(host.storagePartBytes + 1, 71);
  assert.equal((await call("/checkpoint", save)).status, 409);
  assert.equal((await call("/chart", chart, 1, host.chartBytes + 1)).status, 413);
  assert.equal((await call("/chart", chart, 1, chart.length + 1)).status, 400);
  assert.equal((await call("/chart")).status, 204);
  assert.equal(db.prepare("SELECT count(*) AS n FROM chart_parts").get().n, 0);
  assert.equal((await call("/chart", chart)).status, 204);
  assert.equal((await call("/chart", chart)).status, 204);
  const parts = db.prepare("SELECT body FROM chart_parts ORDER BY offset").all().map(row => row.body);
  assert.deepEqual(parts.map(p => p.length), [host.storagePartBytes, 1]);
  assert.deepEqual(Buffer.concat(parts), chart);
  chart[chart.length - 1] ^= 1;
  assert.equal((await call("/chart", chart)).status, 409);
  assert.equal((await call("/checkpoint", save)).status, 204);
  assert.equal((await call("/checkpoint", save)).status, 204);
  save[save.length - 1] ^= 1;
  assert.equal((await call("/checkpoint", save)).status, 409);
  assert.equal((await call("/checkpoint", save, 1, save.length + 1)).status, 413);
  db.exec("UPDATE state SET epoch = 2");
  save.writeBigUInt64LE(BigInt(host.maxGeneration));
  assert.equal((await call("/checkpoint", save)).status, 409);
  assert.equal((await call("/checkpoint", save, 2)).status, 204);
  save.writeBigUInt64LE(BigInt(host.maxGeneration) + 1n);
  assert.equal((await call("/checkpoint", save, 2)).status, 400);
  assert.equal((await room.fetch(new Request("http://room/delete", { method: "DELETE" }))).status, 204);
  assert.equal((await call("/checkpoint", save, 2)).status, 409);
  assert.equal((await call("/chart", chart, 2)).status, 409);
  assert.equal(db.prepare("SELECT count(*) AS n FROM chart_parts").get().n, 0);
  assert.equal(db.prepare("SELECT save FROM state").get().save, null);
});

test("a lost trophy acknowledgement can be retried without crediting another room or participant", async t => {
  const trophies = database(t);
  trophies.exec(read("migrations/0001_trophies.sql"));
  const east = openRoom(t, trophies, "east", null);
  const west = openRoom(t, trophies, "west", null);
  const synthetic = Buffer.alloc(16);
  synthetic.writeUInt32LE(1);
  assert.equal((await east.call("/chart", Buffer.of(1))).status, 409);
  assert.equal((await east.call("/claim/3", synthetic)).status, 204);
  assert.equal((await east.call("/claim/3", synthetic)).status, 204);
  assert.equal((await west.call("/claim/3", synthetic)).status, 204);
  assert.equal((await east.call("/claim/3", Buffer.alloc(16))).status, 400);
  assert.equal((await east.call("/claim/4294967296", synthetic)).status, 400);
  const rows = trophies.prepare("SELECT room, run, player FROM trophies ORDER BY room").all();
  assert.deepEqual(rows.map(row => [row.room, row.run]), [["east", 3], ["west", 3]]);
  assert.deepEqual(Buffer.from(rows[0].player), createHash("sha256").update(synthetic).digest());
  await east.room.fetch(new Request("http://room/delete", { method: "DELETE" }));
  assert.equal((await east.call("/claim/4", synthetic)).status, 409);
  assert.equal(trophies.prepare("SELECT count(*) AS n FROM trophies").get().n, 2);
});

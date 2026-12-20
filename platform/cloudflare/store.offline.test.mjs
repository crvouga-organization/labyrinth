import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { request } from "node:http";
import { buffer } from "node:stream/consumers";
import { test } from "node:test";
import { offline } from "./offline.mjs";
import { advancingCrew, privateStore, savedCrew } from "./private-store.mjs";

const sha = bytes => createHash("sha256").update(bytes).digest();
const privateOrigin = "http://store.internal";
const maxSeed = "18446744073709551615";
const maxSave = 1024 * 1024;

// The public shape of RoomSave.Encode, with an opaque synthetic game payload.
// The authority alone decides who earned a claim.
function checkpoint({ generation = 1n, chart, seed, history, accounts = [], claims = [], bytes = 512 }) {
  const save = Buffer.alloc(bytes);
  save.writeBigUInt64LE(generation);
  save.write("LRM1", 8);
  save.writeUInt16LE(1, 12);
  save.writeUInt32LE(2, 14);
  history.copy(save, 18);
  save[34] = Number(seed !== undefined);
  save.writeBigUInt64LE(BigInt(seed ?? 32), 35);
  sha(chart).copy(save, 43);
  for (const { seat, ticket, left } of accounts) {
    ticket.copy(save, 75 + seat * 24);
    save.writeBigUInt64LE(left, 91 + seat * 24);
  }
  save.writeInt32LE(claims.length, 171);
  let at = 175;
  for (const { run, ticket } of claims) {
    save.writeUInt32LE(run, at);
    ticket.copy(save, at + 4);
    at += 20;
  }
  save.writeInt32LE(bytes - at - 4 - 32, at);
  save.fill(77, at + 4, bytes - 32);
  sha(save.subarray(0, -32)).copy(save, bytes - 32);
  return save;
}

test("a browser restart requires a newer intact save with both original seats connected", () => {
  const chart = Buffer.from("synthetic chart");
  const room = { chart, seed: maxSeed, history: Buffer.alloc(16, 8) };
  const accounts = [0, 1].map(seat => ({ seat, ticket: Buffer.alloc(16, seat + 9), left: 0n }));
  const save = (generation, crew = accounts) => checkpoint({ ...room, generation, accounts: crew });
  const advanced = (before, after) => advancingCrew(before, after, chart, maxSeed, [0, 1]);
  const before = save(3n), after = save(4n);
  assert.equal(advanced(before, after), true);
  assert.equal(advanced(before, Buffer.from(before)), false);
  assert.equal(advanced(before, save(2n)), false);

  for (const seat of [0, 1]) {
    const left = accounts.with(seat, { ...accounts[seat], left: 123n });
    assert.throws(() => advanced(save(3n, left), after), /already disconnected/);
    assert.throws(() => advanced(before, save(4n, left)), /leave was saved/);
    const absent = [accounts[1 - seat]];
    assert.throws(() => advanced(save(3n, absent), after), /Missing seat/);
    assert.throws(() => advanced(before, save(4n, absent)), /ticket changed/);
    const other = accounts.with(seat, { ...accounts[seat], ticket: Buffer.alloc(16, 42) });
    assert.throws(() => advanced(before, save(4n, other)), /ticket changed/);
  }
  const duplicate = accounts.map(a => ({ ...a, ticket: accounts[0].ticket }));
  assert.throws(() => advanced(save(3n, duplicate), save(4n, duplicate)), /Duplicate restart ticket/);
  const swapped = accounts.map(({ seat }) => ({ ...accounts[1 - seat], seat }));
  assert.throws(() => advanced(before, save(4n, swapped)), /ticket changed/);
  for (const damaged of [before, after]) {
    damaged[180] ^= 1;
    assert.throws(() => advanced(before, after), assert.AssertionError);
    damaged[180] ^= 1;
  }
  assert.equal(advanced(before, after), true);
});

test("the loopback callback forwards one writer and observes the final four-seat save", async t => {
  const host = offline(t);
  const cookie = (await host.api("GET")).headers.get("Set-Cookie").split(";")[0];
  const { id } = await (await host.api("POST", cookie, { name: "Cliff", seed: maxSeed })).json();
  const open = async () => {
    const { socket } = await connect(host, id);
    const writer = host.room(id).stores.at(-1);
    const store = await privateStore((path, init) => writer.fetch(privateOrigin + path, init));
    t.after(() => store.close());
    const call = (path, body) => new Promise((resolve, reject) => {
      const req = request(store.origin + path, {
        method: body ? path.startsWith("/claim/") ? "POST" : "PUT" : "GET",
        agent: false, signal: AbortSignal.timeout(3000),
        headers: body ? { "Content-Length": body.length, "Content-Type": "application/octet-stream" } : {},
      }, res => buffer(res).then(data => resolve([res.statusCode, data]), reject));
      req.on("error", reject);
      req.end(body);
    });
    return { call, socket, store };
  };
  const first = await open();
  const chart = Buffer.alloc(512 * 1024 + 1, 43), history = Buffer.alloc(16, 8);
  const crew = [0, 1, 2, 3].map(seat => ({
    seat, ticket: Buffer.alloc(16, seat + 9), seed: maxSeed, bytes: chart, history, left: 1780n,
  }));
  const room = { chart, history, seed: maxSeed, accounts: crew };
  assert.equal((await first.call("/checkpoint"))[0], 204);
  assert.equal((await first.call("/chart"))[0], 204);
  assert.equal(first.store.survey, undefined);
  assert.equal((await first.call("/chart", chart))[0], 204);
  const survey = first.store.survey;
  assert.ok(survey.createMs > 0 && survey.publishMs > 0);
  assert.equal(survey.bytes, chart.length);
  assert.ok(first.store.chart.equals(chart));
  const connected = checkpoint({ ...room, accounts: crew.map(seat => ({ ...seat, left: 0n })) });
  assert.equal((await first.call("/checkpoint", connected))[0], 204);
  first.store.admitted(crew, maxSeed);
  assert.equal(first.store.departed(crew, maxSeed), false);
  const partial = checkpoint({ ...room, generation: 2n, accounts: crew.slice(0, 3) });
  assert.equal((await first.call("/checkpoint", partial))[0], 204);
  assert.equal(first.store.departed(crew, maxSeed), false);
  const final = checkpoint({ ...room, generation: 3n });
  assert.equal((await first.call("/checkpoint", final))[0], 204);
  assert.equal(first.store.departed(crew, maxSeed), true);
  assert.throws(() => first.store.admitted(crew, maxSeed), /connected crew/);
  const altered = Buffer.from(final);
  altered[220] ^= 1;
  assert.throws(() => savedCrew(altered, crew, maxSeed));
  assert.equal((await first.call("/claim/0", crew[0].ticket))[0], 204);
  first.socket.close();
  await host.room(id).alarm();
  const next = await open();
  assert.equal((await first.call("/checkpoint", final))[0], 409);
  assert.equal((await first.call("/claim/1", crew[0].ticket))[0], 409);
  assert.ok((await next.call("/checkpoint"))[1].equals(final));
  assert.ok((await next.call("/chart"))[1].equals(chart));
  assert.ok(next.store.loadedChart.equals(chart));
  assert.equal(next.store.survey, undefined);
  assert.equal(first.store.survey, survey);
  assert.ok(next.store.restored.equals(final));
  assert.deepEqual(next.store.calls, [["GET", "/checkpoint", 200], ["GET", "/chart", 200]]);
  next.socket.close();
});

async function connect(host, id) {
  const response = await host.join(id);
  assert.equal(response.status, 101);
  response.webSocket.accept();
  const writer = host.room(id).stores.at(-1);
  const call = (path, body, length = body?.byteLength) => writer.fetch(privateOrigin + path, {
    method: body === undefined ? "GET" : path.startsWith("/claim/") ? "POST" : "PUT",
    headers: body === undefined ? {} : {
      "Content-Type": "application/octet-stream", ...(length == null ? {} : { "Content-Length": String(length) }),
    },
    body, duplex: "half",
  });
  return { call, socket: response.webSocket };
}

async function read(call, path, expected) {
  const result = await call(path);
  assert.equal(result.status, 200);
  assert.equal(result.headers.get("Content-Length"), String(expected.length));
  assert.deepEqual(Buffer.from(await result.arrayBuffer()), expected);
}

test("the optional seed column preserves owners and exact unsigned decimal choices", async t => {
  const id = "ab".repeat(16), owner = Buffer.alloc(32, 9);
  const host = offline(t, { beforeSeeds(db) {
    db.prepare("INSERT INTO rooms VALUES (?, ?, ?, ?)").run(id, owner, "Harbor", 12);
  } });
  const original = host.directory.prepare("SELECT owner, seed FROM rooms WHERE id = ?").get(id);
  assert.equal(original.seed, null);
  assert.ok(Buffer.from(original.owner).equals(owner));
  const prior = await connect(host, id);
  assert.equal(host.room(id).seed, undefined);
  prior.socket.close();

  const cookie = (await host.api("GET")).headers.get("Set-Cookie").split(";")[0];
  const seeds = ["0", "1", "32", "33", "9007199254740993", maxSeed];
  for (const seed of seeds) {
    const response = await host.api("POST", cookie, { name: "Island", seed });
    assert.equal(response.status, 201);
    const room = await response.json();
    const row = host.directory.prepare("SELECT seed, typeof(seed) AS kind FROM rooms WHERE id = ?").get(room.id);
    assert.equal(row.kind, "text");
    assert.equal(row.seed, seed);
    const guest = await connect(host, room.id);
    assert.equal(host.room(room.id).seed, seed);
    guest.socket.close();
  }
  const invalid = ["", "00", "+1", "-1", "1.0", "1e3", " 1", "18446744073709551616"];
  const insert = host.directory.prepare("INSERT INTO rooms VALUES ('invalid', ?, 'Bay', 13, ?)");
  for (const seed of invalid) assert.throws(() => insert.run(owner, seed), /CHECK constraint/);
  for (const seed of [...invalid, null, 0, 1, 1e20, {}, []])
    assert.equal((await host.api("POST", cookie, { name: "Island", seed })).status, 400);
  const listed = (await (await host.api("GET", cookie)).json()).rooms;
  assert.deepEqual(listed.map(room => room.seed), seeds.toReversed());
});

test("an edge creation limit denies only new rooms and never allocates a seat", async t => {
  const attempts = [];
  const host = offline(t, { creations: { limit({ key }) { attempts.push(key); return { success: false }; } } });
  const cookie = (await host.api("GET")).headers.get("Set-Cookie").split(";")[0];
  const room = await (await host.api("POST", cookie, { name: "Bay" })).json();
  const headers = { "CF-Connecting-IP": "192.0.2.1", Cookie: cookie, Origin: "https://local",
    "Content-Type": "application/json" };
  const denied = await host.request("/api/rooms", { method: "POST", headers, body: '{"name":"Hill"}' });
  assert.equal(denied.status, 429);
  assert.deepEqual((await (await host.request("/api/rooms", { headers })).json()).rooms, [room]);
  assert.equal(host.sql(room.id), undefined);
  assert.equal((await host.request("/api/rooms/" + room.id, { method: "DELETE", headers })).status, 204);
  assert.deepEqual(attempts, ["192.0.2.1"]);
});

test("four pending upgrades share one start and a failed listener releases every reservation", async t => {
  const host = offline(t);
  const room = host.room("mill");
  const warnings = t.mock.method(console, "warn", () => {});
  const listener = t.mock.method(room.container, "getTcpPort", port => {
    assert.equal(port, 8080);
    return { fetch: () => new Response(null, { status: 500 }) };
  });
  const count = () => host.sql("mill").prepare("SELECT count(*) AS n FROM seats").get().n;
  const attempts = Array.from({ length: 4 }, () => host.join("mill"));
  assert.equal(count(), 4);
  assert.equal((await host.join("mill")).status, 409);
  for (const response of await Promise.all(attempts)) assert.equal(response.status, 503);
  assert.equal(room.stores.length, 1);
  assert.equal(count(), 0);
  assert.equal(warnings.mock.callCount(), 4);
  for (const warning of warnings.mock.calls)
    assert.deepEqual(warning.arguments, ["Authority unavailable", true, "port HTTP 500"]);
  listener.mock.restore();
  const retry = await connect(host, "mill");
  assert.equal(count(), 1);
  retry.socket.close();
  assert.equal(count(), 0);
  await room.alarm();
  assert.equal(room.container.running, false);
});

test("a failed fresh authority cannot start another process for the same request", async t => {
  const host = offline(t);
  const room = host.room("mill");
  t.mock.method(console, "warn", () => {});
  t.mock.method(room.container, "getTcpPort", () => ({
    fetch() {
      room.container.running = false;
      return new Response(null, { status: room.stores.length === 1 ? 503 : 500 });
    },
  }));
  assert.equal((await host.join("mill")).status, 503);
  assert.equal(room.stores.length, 1);
  assert.equal(host.sql("mill").prepare("SELECT count(*) AS n FROM seats").get().n, 0);
});

test("the last exact checkpoint generation survives restart and only identical retries", async t => {
  const host = offline(t);
  const first = await connect(host, "mill");
  const room = { chart: Buffer.from("installed"), history: Buffer.alloc(16, 4), bytes: maxSave };
  const last = 2n ** 53n - 1n;
  const save = checkpoint({ ...room, generation: last });
  assert.equal((await first.call("/checkpoint", save, save.length + 1)).status, 413);
  assert.equal((await first.call("/checkpoint", save)).status, 204);
  first.socket.close();
  await host.room("mill").alarm();
  const next = await connect(host, "mill");
  assert.equal((await first.call("/checkpoint", save)).status, 409);
  assert.equal((await next.call("/checkpoint", save)).status, 204);
  const different = Buffer.from(save);
  different[different.length - 1] ^= 1;
  assert.equal((await next.call("/checkpoint", different)).status, 409);
  for (const generation of [0n, last + 1n, BigInt(maxSeed)])
    assert.equal((await next.call("/checkpoint", checkpoint({ ...room, generation }))).status, 400);
  await read(next.call, "/checkpoint", save);
  next.socket.close();
});

test("short checkpoint and claim bodies cannot change durable state, even without a declared length", async t => {
  const host = offline(t);
  const { call, socket } = await connect(host, "mill");
  const save = checkpoint({ chart: Buffer.from("installed"), history: Buffer.alloc(16, 1) });
  assert.equal((await call("/checkpoint", save, save.length + 1)).status, 400);
  assert.equal((await call("/checkpoint", save, "5.12e2")).status, 400);
  assert.equal((await call("/checkpoint", Buffer.alloc(maxSave + 1), null)).status, 413);
  let cancelled = false;
  const endless = new ReadableStream({
    pull(controller) {
      if (this.sent) return controller.error(new Error("read past the limit"));
      this.sent = true;
      controller.enqueue(Buffer.alloc(maxSave + 1));
    },
    cancel() { cancelled = true; },
  }, { highWaterMark: 0 });
  assert.equal((await call("/checkpoint", endless, null)).status, 413);
  assert.ok(cancelled);
  assert.equal((await call("/checkpoint")).status, 204);
  assert.equal((await call("/checkpoint", save)).status, 204);
  await read(call, "/checkpoint", save);
  const ticket = Buffer.alloc(16, 74);
  assert.equal((await call("/claim/1", ticket, 15)).status, 400);
  assert.equal((await call("/claim/1", Buffer.alloc(17, 74), null)).status, 400);
  assert.equal(host.directory.prepare("SELECT count(*) AS n FROM trophies").get().n, 0);
  socket.close();
});

test("a missing or damaged checkpoint is never reported as a new room", async t => {
  const host = offline(t);
  const { call, socket } = await connect(host, "mill");
  const save = checkpoint({ chart: Buffer.from("installed"), history: Buffer.alloc(16, 3) });
  assert.equal((await call("/checkpoint", save)).status, 204);
  const db = host.sql("mill");
  db.exec("UPDATE state SET generation = 2");
  assert.equal((await call("/checkpoint")).status, 500);
  db.exec("UPDATE state SET save = NULL");
  assert.equal((await call("/checkpoint")).status, 500);
  socket.close();
});

test("a suspended upload cannot finish in a new writer's lifetime", async t => {
  const host = offline(t);
  const first = await connect(host, "mill");
  const original = checkpoint({ chart: Buffer.from("installed"), history: Buffer.alloc(16, 3) });
  assert.equal((await first.call("/checkpoint", original)).status, 204);
  const later = checkpoint({ generation: 2n, chart: Buffer.from("installed"), history: Buffer.alloc(16, 3) });
  const { promise: started, resolve: reading } = Promise.withResolvers();
  let controller;
  const stream = new ReadableStream({
    start(c) { controller = c; c.enqueue(later.subarray(0, 12)); },
    pull() { reading(); },
  });
  const delayed = first.call("/checkpoint", stream, later.length);
  await started;
  first.socket.close();
  await host.room("mill").alarm();
  const second = await connect(host, "mill");
  assert.equal(host.room("mill").seed, undefined);
  assert.equal((await second.call("/chart", Buffer.from("other"))).status, 409);
  controller.enqueue(later.subarray(12));
  controller.close();
  assert.equal((await delayed).status, 409);
  await read(second.call, "/checkpoint", original);
  second.socket.close();
});

test("room creation, publication, eviction and payment preserve the original history and tickets", async t => {
  const host = offline(t);
  const owner = async () => (await host.api("GET")).headers.get("Set-Cookie").split(";")[0];
  const cookie = await owner(), outsider = await owner();
  const create = async name => (await host.api("POST", cookie, { name, seed: maxSeed })).json();
  const east = await create("East"), west = await create("West");
  assert.notEqual(east.id, west.id);
  assert.equal(east.seed, maxSeed);
  assert.deepEqual((await (await host.api("GET", outsider)).json()).rooms, []);
  for (const path of ["/chart", "/checkpoint", "/claim/1"])
    assert.equal((await host.request(path)).status, 404);
  const first = await connect(host, east.id);
  const other = await connect(host, west.id);
  assert.equal(host.room(east.id).seed, maxSeed);
  assert.equal(host.room(east.id).stores.length, 1);
  const chart = Buffer.alloc(512 * 1024 + 9, 91);
  const claims = [1, 2, 3, 4].map(i => ({ run: 0, ticket: Buffer.alloc(16, i) }));
  const room = { chart, seed: maxSeed, history: Buffer.alloc(16, 63), claims };
  const save = checkpoint({ ...room, bytes: maxSave });
  assert.equal((await first.call("/checkpoint", save)).status, 409);
  assert.equal((await first.call("/chart", chart, null)).status, 411);
  assert.equal((await first.call("/chart", chart, 64 * 1024 * 1024 + 1)).status, 413);
  assert.equal((await first.call("/chart", chart, chart.length + 1)).status, 400);
  assert.equal((await first.call("/chart")).status, 204);
  assert.equal(host.sql(east.id).prepare("SELECT count(*) AS n FROM chart_parts").get().n, 0);
  for (let attempt = 0; attempt < 2; ++attempt) {
    assert.equal((await first.call("/chart", chart)).status, 204);
    assert.equal((await first.call("/checkpoint", save)).status, 204);
  }
  const changed = Buffer.from(chart);
  const parts = host.sql(east.id).prepare("SELECT body FROM chart_parts ORDER BY offset").all();
  assert.deepEqual(parts.map(row => row.body.length), [512 * 1024, 9]);
  assert.ok(Buffer.concat(parts.map(row => row.body)).equals(chart));
  changed[changed.length - 1] ^= 1;
  assert.equal((await first.call("/chart", changed)).status, 409);
  assert.equal((await first.call("/checkpoint", checkpoint(room))).status, 409);
  assert.equal((await other.call("/checkpoint")).status, 204);
  assert.equal((await other.call("/chart", chart)).status, 204);
  const neighbor = checkpoint({ ...room, history: Buffer.alloc(16, 22) });
  assert.equal((await other.call("/checkpoint", neighbor)).status, 204);
  await read(first.call, "/chart", chart);
  await read(first.call, "/checkpoint", save);
  // An acknowledgement is lost after committing the first winner to D1.
  await first.call("/claim/0", claims[0].ticket);
  first.socket.close();
  await host.room(east.id).alarm();
  assert.equal(host.room(east.id).container.running, false);
  host.evict(east.id);
  const next = await connect(host, east.id);
  await read(next.call, "/chart", chart);
  await read(next.call, "/checkpoint", save);
  for (const path of ["/chart", "/checkpoint", "/claim/1"])
    assert.equal((await first.call(path, claims[0].ticket)).status, 409);
  for (const { run, ticket } of claims)
    assert.equal((await next.call("/claim/" + run, ticket)).status, 204);
  assert.equal((await other.call("/claim/0", claims[0].ticket)).status, 204);
  const awards = id => host.directory.prepare("SELECT player FROM trophies WHERE room = ?").all(id)
    .map(row => Buffer.from(row.player).toString("hex")).sort();
  const earned = claims.map(({ ticket }) => sha(ticket).toString("hex")).sort();
  assert.deepEqual(awards(east.id), earned);
  assert.deepEqual(awards(west.id), [sha(claims[0].ticket).toString("hex")]);
  const settled = checkpoint({ ...room, generation: 2n, claims: [] });
  assert.equal((await next.call("/checkpoint", settled)).status, 204);
  assert.equal((await next.call("/checkpoint", save)).status, 409);
  assert.equal((await host.api("DELETE", outsider, undefined, "/" + east.id)).status, 404);
  await read(next.call, "/checkpoint", settled);
  const captain = claims[0].ticket;
  const another = checkpoint({ ...room, generation: 3n, claims: [{ run: 1, ticket: captain }] });
  assert.equal((await next.call("/checkpoint", another)).status, 204);
  for (let attempt = 0; attempt < 2; attempt++)
    assert.equal((await next.call("/claim/1", captain)).status, 204);
  const both = [...earned, sha(captain).toString("hex")].sort();
  assert.deepEqual(awards(east.id), both);
  assert.equal((await host.api("DELETE", cookie, undefined, "/" + east.id)).status, 204);
  assert.equal((await host.join(east.id)).status, 404);
  assert.equal(host.sql(east.id).prepare("SELECT count(*) AS n FROM chart_parts").get().n, 0);
  assert.equal(host.sql(east.id).prepare("SELECT save FROM state").get().save, null);
  assert.equal((await next.call("/chart", chart)).status, 409);
  assert.equal((await next.call("/checkpoint", settled)).status, 409);
  assert.equal((await next.call("/claim/2", captain)).status, 409);
  assert.deepEqual(awards(east.id), both);
  await read(other.call, "/checkpoint", neighbor);
  other.socket.close();
});

test("overlapping chart publication is transient until the original bytes settle", async t => {
  const host = offline(t);
  const cookie = (await host.api("GET")).headers.get("Set-Cookie").split(";")[0];
  const { id } = await (await host.api("POST", cookie, { name: "Quay", seed: maxSeed })).json();
  const first = await connect(host, id);
  const bytes = Buffer.alloc(512 * 1024 + 1, 37);
  const { promise: started, resolve: reading } = Promise.withResolvers();
  let controller;
  const stream = new ReadableStream({
    start(c) { controller = c; c.enqueue(bytes.subarray(0, -1)); },
    pull() { reading(); },
  });
  const original = first.call("/chart", stream, bytes.length);
  await started;
  assert.equal((await first.call("/chart", bytes)).status, 503);
  assert.equal((await first.call("/chart", bytes.subarray(1))).status, 409);
  assert.equal((await first.call("/chart")).status, 204);
  assert.equal((await first.call("/checkpoint", Buffer.alloc(9, 1))).status, 409);
  controller.enqueue(bytes.subarray(-1));
  controller.close();
  assert.equal((await original).status, 204);
  assert.equal((await first.call("/chart", bytes)).status, 204);
  const changed = Buffer.from(bytes);
  changed[changed.length - 1]++;
  assert.equal((await first.call("/chart", changed)).status, 409);
  first.socket.close();
  await host.room(id).alarm();
  const next = await connect(host, id);
  assert.equal((await first.call("/chart", bytes)).status, 409);
  await read(next.call, "/chart", bytes);
  next.socket.close();
});

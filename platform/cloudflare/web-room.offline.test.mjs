import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { readFileSync } from "node:fs";
import { test } from "node:test";
import { offline } from "./offline.mjs";

const schema = readFileSync(new URL("./web-schema.sql", import.meta.url), "utf8");
const api = "/play/api/rooms";
const socket = id => "/play/rooms/" + id + "/join";
const origin = "https://local";
const max = "18446744073709551615";

function browser(t, options) {
  const host = offline(t, options);
  const db = host.directory;
  db.exec(schema);
  const env = host.room("fixture").env;
  delete env.LABYRINTH_ROOM;
  const prepare = env.TROPHIES.prepare;
  env.TROPHIES.prepare = sql => {
    assert.doesNotMatch(sql, /\b(rooms|trophies)\b/i);
    return prepare(sql);
  };
  const send = (method, cookie = "", details, suffix = "", headers = {}) => host.request(api + suffix, {
    method, body: JSON.stringify(details),
    headers: { Cookie: cookie, Origin: origin, "Content-Type": "application/json", ...headers },
  });
  const owner = async (prior = "") => {
    const response = await send("GET", prior);
    assert.deepEqual(await response.json(), { rooms: [] });
    const header = response.headers.get("Set-Cookie");
    assert.match(header, /^__Host-labyrinth-web=[a-f0-9]{64}; Path=\/; HttpOnly; Secure; SameSite=Lax;/);
    return header.split(";")[0];
  };
  const create = async (cookie, seed) => {
    const response = await send("POST", cookie, { name: "Quay", seed });
    assert.equal(response.status, 201);
    const room = await response.json();
    assert.match(room.id, /^[a-f0-9]{32}$/);
    assert.equal(room.seed, seed);
    return room;
  };
  const join = (id, headers = {}) => host.request(socket(id), {
    headers: { Upgrade: "websocket", Origin: origin, ...headers },
  });
  return { ...host, env, send, owner, create, join };
}

test("browser-only schema is additive and replayable even when room IDs and awards collide", async t => {
  const host = browser(t);
  const db = host.directory;
  const old = "__Host-labyrinth=" + "a".repeat(64);
  const owner = await host.owner(old), visitor = await host.owner();
  const room = await host.create(old + "; " + owner, max);
  const { id } = room;
  // Force the same ID and owner digest in both directories. A table mix-up
  // must be visible even if all the other checks would authorize the caller.
  db.prepare("INSERT INTO rooms SELECT id, owner, 'Desktop', created_at, '7' FROM web_rooms").run();
  const ticket = Buffer.alloc(16, 23);
  const player = createHash("sha256").update(ticket).digest();
  db.prepare("INSERT INTO trophies VALUES (?, ?, ?)").run(id, 7, player);
  db.exec(schema);
  assert.deepEqual(await (await host.send("GET", owner + "; " + old)).json(), { rooms: [room] });
  assert.deepEqual(await (await host.send("GET", visitor)).json(), { rooms: [] });
  assert.equal((await host.send("POST", old, { name: "Orphan" })).status, 409);
  for (const stranger of [old, visitor, ""]) {
    assert.equal((await host.send("DELETE", stranger, undefined, "/" + id)).status, 404);
  }
  assert.equal(host.sql(id), undefined);

  const instance = host.room(id);
  const start = t.mock.method(instance.container, "start");
  const guest = await host.join(id, { "X-Labyrinth-Seed": "7" });
  assert.equal(guest.status, 101);
  assert.deepEqual(start.mock.calls[0].arguments, [{
    image: "test-image", instance: "basic", enableInternet: false,
    env: { LABYRINTH_STORE: "http://store.internal", LABYRINTH_SEED: max },
  }]);
  const call = (path, method = "GET", body) => instance.stores[0].fetch("http://store.internal" + path, {
    method, body, headers: body && { "Content-Length": String(body.length) },
  });
  const chart = Buffer.of(1, 2, 3);
  const save = Buffer.alloc(12);
  save.writeBigUInt64LE(1n);
  assert.equal((await call("/chart", "PUT", chart)).status, 204);
  assert.equal((await call("/checkpoint", "PUT", save)).status, 204);
  assert.deepEqual(Buffer.from(await (await call("/checkpoint")).arrayBuffer()), save);
  for (const run of [7, 7, 8]) assert.equal((await call("/claim/" + run, "POST", ticket)).status, 204);
  db.exec(schema);
  const awards = table => db.prepare(`SELECT run FROM ${table} WHERE room = ? AND player = ? ORDER BY run`)
    .all(id, player).map(row => row.run);
  assert.deepEqual(awards("web_trophies"), [7, 8]);
  assert.equal((await host.send("DELETE", owner, undefined, "/" + id)).status, 204);
  assert.ok(guest.webSocket.closed);
  assert.equal((await host.join(id)).status, 404);
  assert.equal((await call("/claim/9", "POST", ticket)).status, 409);
  assert.equal((await call("/checkpoint", "PUT", save)).status, 409);
  assert.deepEqual(await (await host.send("GET", owner)).json(), { rooms: [] });
  assert.deepEqual(awards("web_trophies"), [7, 8]);
  assert.deepEqual(awards("trophies"), [7]);
  assert.equal(db.prepare("SELECT seed FROM rooms WHERE id = ?").get(id).seed, "7");
});

test("only exact browser invitations and same-origin requests can enter the browser directory", async t => {
  const host = browser(t, { creations: { limit: async () => ({ success: false }) } });
  const owner = await host.owner();
  for (const seed of [null, 0, "01", "18446744073709551616", "-1"])
    assert.equal((await host.send("POST", owner, { name: "East", seed })).status, 400);
  for (const headers of [{ Origin: "https://other.example" }, { "Sec-Fetch-Site": "cross-site" }]) {
    assert.equal((await host.send("GET", owner, undefined, "", headers)).status, 403);
    assert.equal((await host.send("POST", owner, { name: "East" }, "", headers)).status, 403);
  }
  assert.equal((await host.send("POST", owner, { name: "East" }, "", { "CF-Connecting-IP": "192.0.2.1" })).status, 429);
  const zero = await host.create(owner, "0"), bundled = await host.create(owner);
  assert.deepEqual(await (await host.send("GET", owner)).json(), { rooms: [bundled, zero] });
  const id = zero.id;
  assert.equal((await host.request(socket(id), { headers: { Upgrade: "websocket" } })).status, 403);
  assert.equal((await host.join(id, { Origin: "https://other.example" })).status, 403);
  assert.equal((await host.request(socket(id), { headers: { Origin: origin } })).status, 426);
  assert.equal((await host.send("DELETE", owner, undefined, "/" + id, { Origin: "https://other.example" })).status, 403);
  // A mistaken extra binding must never make this a named-room service.
  host.env.LABYRINTH_ROOM = "a".repeat(32);
  for (const bad of ["mill", host.env.LABYRINTH_ROOM, "A".repeat(32), id.slice(1), id + "b", id + "/other"])
    assert.equal((await host.join(bad)).status, 404);
  for (const path of ["/play/api/rooms?seed=7", socket(id) + "?seed=7",
    "/play/api/rooms/invalid", "/play/claim/7", "/play/rooms/" + id + "/delete"])
    assert.equal((await host.request(path, { headers: { Origin: origin, Upgrade: "websocket" } })).status, 404);
  assert.equal(host.sql(id), undefined);
});

test("the browser Worker serves both static entry points without leaking private request headers", async t => {
  const calls = [];
  const host = browser(t, { assets: { fetch: async (url, init) => {
    calls.push(new Request(url, init));
    return new Response(null);
  } } });
  for (const path of ["/play/", "/play/play.js", "/play/rooms/", "/play/rooms/index.html",
    "/play/rooms/lobby.js", "/play/rooms/invites.js", "/play/rooms/style.css", "/play/rooms/village.webp",
    // The Unity loader and streaming files the staged player requests itself.
    "/play/" + "a".repeat(64) + "/Build/Web.loader.js", "/play/" + "a".repeat(64) + "/StreamingAssets/Labyrinth/islands.index",
    "/play/" + "a".repeat(64) + "/StreamingAssets/Ingredients/ingredients.index",
    "/play/" + "a".repeat(64) + "/StreamingAssets/Ingredients/" + "b".repeat(64) + ".ingredient"]) {
    const result = await host.request(path, { headers: {
      Cookie: "private", Authorization: "private", "If-None-Match": '"cache"', "X-Labyrinth-Seed": "19",
    } });
    assert.equal(result.status, 200);
    const forwarded = calls.pop();
    assert.equal(forwarded.url, origin + path);
    assert.deepEqual([...forwarded.headers], [["if-none-match", '"cache"']]);
  }
  // Unprefixed /api/rooms is the original directory on this same Worker.
  for (const path of ["/", "/play/api/other", "/play/rooms/mill/join", "/play/rooms/id/join/",
    "/play/rooms/" + "b".repeat(32) + "/join", "/play/rooms/id/delete", "/play/bad.wasm.gz",
    // Only the player's own requests: never its part manifests, the part store or a guessed file.
    "/play/" + "a".repeat(64) + "/Build/Web.wasm.gz.parts.json", "/play/parts/" + "c".repeat(64) + ".bin",
    "/play/" + "a".repeat(64) + "/Build/Web.loader.jsx", "/play/" + "a".repeat(63) + "/Build/Web.loader.js",
    "/play/" + "a".repeat(64) + "/StreamingAssets/Labyrinth/7.island", "/play/" + "a".repeat(64) + "/StreamingAssets/Ingredients/x.ingredient",
    "/play/" + "a".repeat(64) + "/StreamingAssets/other.index"])
    assert.equal((await host.request(path, { headers: { Origin: origin, Upgrade: "websocket" } })).status, 404);
  assert.equal(calls.length, 0);
});

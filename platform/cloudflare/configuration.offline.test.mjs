import assert from "node:assert/strict";
import { test } from "node:test";
import { DatabaseSync } from "node:sqlite";
import { readdirSync, readFileSync } from "node:fs";
import { configuration, verifyBrowser, verifyDatabase, verifySchema } from "./configure.mjs";
import template from "./wrangler.example.json" with { type: "json" };

const staged = { context: "target/server-" + "b".repeat(64), identity: { id: 0n } };

test("the optional browser package must match the authority including every build ID digit", () => {
  const identity = { protocol: 14, schema: 1, generator: 2, content: "a".repeat(64), revision: "b".repeat(40) };
  const release = { ...identity, id: 9223372036854775806n };
  const json = (id, changes = {}) => JSON.stringify({ identity: { ...identity, ...changes, id: JSON.rawJSON(id) } });
  verifyBrowser(release, "null");
  verifyBrowser(release, json("9223372036854775806"));
  assert.throws(() => verifyBrowser(release, json("9223372036854775807")), /differ/);
  assert.throws(() => verifyBrowser(release, json("9223372036854775806", { content: "c".repeat(64) })), /differ/);
  assert.throws(() => verifyBrowser({ ...identity, id: 0n }, json("0")), /differ/);
});

test("deployment requires one exact room and an existing D1 identifier", () => {
  const env = { LABYRINTH_D1_ID: "00000000-0000-4000-a000-000000000000", LABYRINTH_ROOM: "brook-7" };
  const actual = configuration(env, staged);
  assert.equal(actual.vars, undefined);
  assert.deepEqual(actual.secrets.required, ["LABYRINTH_ROOM"]);
  assert.ok(!JSON.stringify(actual).includes(env.LABYRINTH_ROOM));
  assert.equal(actual.d1_databases[0].database_id, env.LABYRINTH_D1_ID);
  assert.equal(actual.name, "labyrinth");
  assert.equal(actual.main, "worker.ts");
  assert.deepEqual(actual.durable_objects.bindings, [{ name: "ROOMS", class_name: "Room" }]);
  assert.deepEqual(actual.exports, { Room: { type: "durable-object", storage: "sqlite" } });
  assert.deepEqual(actual.d1_databases, [
    { database_id: env.LABYRINTH_D1_ID, binding: "TROPHIES", database_name: "labyrinth-trophies" },
  ]);
  assert.deepEqual(actual.ratelimits, [
    { name: "CREATIONS", namespace_id: "74931", simple: { limit: 20, period: 60 } },
  ]);
  assert.equal(actual.containers.length, 1);
  assert.equal(actual.containers[0].class_name, "Room");
  assert.equal(actual.containers[0].name, "labyrinth-rooms-room");
  assert.equal(actual.containers[0].scheduling_policy, "durable_object");
  assert.equal(actual.preview_urls, false);
  assert.equal(actual.workers_dev, true);
  assert.deepEqual(configuration({ ...env, LABYRINTH_CUSTOM_DOMAIN: "labyrinth.chrisvouga.dev" }, staged), actual);
  assert.equal(actual.routes, undefined);
  assert.equal(actual.route, undefined);
  for (const name of ["", "*", "brook/7", "brook,7", "Hill", "a".repeat(33), undefined]) {
    assert.throws(() => configuration({ ...env, LABYRINTH_ROOM: name }), /LABYRINTH_ROOM/);
  }
  assert.throws(() => configuration({ LABYRINTH_ROOM: "brook" }), /LABYRINTH_D1_ID/);
  assert.throws(() => configuration({ ...env, LABYRINTH_D1_ID: "bad" }), /LABYRINTH_D1_ID/);
});

test("generated configuration changes only the database ID and the verified server image", () => {
  const env = { LABYRINTH_D1_ID: "00000000-0000-4000-a000-000000000000", LABYRINTH_ROOM: "brook" };
  const expected = structuredClone(template);
  expected.d1_databases[0].database_id = env.LABYRINTH_D1_ID;
  expected.containers[0].images.server.dockerfile = "./" + staged.context + "/Dockerfile";
  assert.deepEqual(configuration(env, staged, "dry-run"), expected);
  assert.equal(template.containers[0].images.server.dockerfile, "./Dockerfile");
  assert.throws(() => configuration(env, staged, "deploy"), /validation/);
  assert.deepEqual(configuration(env, { ...staged, identity: { id: 1n } }, "deploy"), expected);
  for (const context of [".", "target/server-4", "../" + staged.context, staged.context + "/../other"])
    assert.throws(() => configuration(env, { ...staged, context }), /context/);
});

test("schema inspection is pinned to the named database and the ID saved in Vault", async () => {
  const env = { CLOUDFLARE_ACCOUNT_ID: "0".repeat(32), CLOUDFLARE_API_TOKEN: "fixture",
    LABYRINTH_D1_ID: "00000000-0000-4000-a000-000000000000", LABYRINTH_ROOM: "brook-7" };
  const db = { uuid: env.LABYRINTH_D1_ID, name: "labyrinth-trophies" };
  const check = result => verifyDatabase(env, async (url, options) => {
    assert.ok(url.endsWith("/d1/database/" + db.uuid));
    assert.equal(options.redirect, "error");
    return Response.json({ success: true, result });
  });
  await check(db);
  for (const bad of [null, { ...db, name: "elsewhere" }, { ...db, uuid: "unknown" }]) {
    await assert.rejects(check(bad), /database identity/);
  }
});

test("deployment checks room and trophy definitions without reading or writing player records", async t => {
  const env = { CLOUDFLARE_ACCOUNT_ID: "0".repeat(32), CLOUDFLARE_API_TOKEN: "fixture",
    LABYRINTH_D1_ID: "00000000-0000-4000-a000-000000000000", LABYRINTH_ROOM: "brook-7" };
  const db = new DatabaseSync(":memory:");
  t.after(() => db.close());
  const root = new URL("./schema/", import.meta.url);
  const request = async (url, options) => {
    if (!url.endsWith("/query"))
      return Response.json({ success: true, result: { name: "labyrinth-trophies", uuid: env.LABYRINTH_D1_ID } });
    assert.equal(options.redirect, "error");
    const { sql } = JSON.parse(options.body);
    assert.match(sql, /^SELECT name, sql FROM sqlite_master WHERE [^;]+$/);
    return Response.json({ success: true, result: [{ success: true, results: db.prepare(sql).all() }] });
  };
  for (const file of readdirSync(root).sort()) {
    await assert.rejects(verifySchema(env, request), /schema differs/);
    db.exec(readFileSync(new URL(file, root), "utf8"));
  }
  await verifySchema(env, request);
  db.exec("DROP INDEX rooms_by_owner");
  await assert.rejects(verifySchema(env, request), /schema differs/);
  db.exec("CREATE INDEX rooms_by_owner ON rooms (created_at, owner)");
  await assert.rejects(verifySchema(env, request), /schema differs/);
});

import assert from "node:assert/strict";
import { test } from "node:test";
import { configuration, verifyDatabase } from "./configure.mjs";

test("deployment requires one exact room and an existing D1 identifier", () => {
  const env = { LABYRINTH_D1_ID: "00000000-0000-4000-a000-000000000000", LABYRINTH_ROOM: "brook-7" };
  const actual = configuration(env);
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
  assert.deepEqual(configuration({ ...env, LABYRINTH_CUSTOM_DOMAIN: "labyrinth.chrisvouga.dev" }), actual);
  assert.equal(actual.routes, undefined);
  assert.equal(actual.route, undefined);
  for (const name of ["", "*", "brook/7", "brook,7", "Hill", "a".repeat(33), undefined]) {
    assert.throws(() => configuration({ ...env, LABYRINTH_ROOM: name }), /LABYRINTH_ROOM/);
  }
  assert.throws(() => configuration({ LABYRINTH_ROOM: "brook" }), /LABYRINTH_D1_ID/);
  assert.throws(() => configuration({ ...env, LABYRINTH_D1_ID: "bad" }), /LABYRINTH_D1_ID/);
});

test("migration is pinned to the named database and the ID saved in Vault", async () => {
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

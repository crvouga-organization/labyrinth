import assert from "node:assert/strict";
import { cpSync, mkdirSync, mkdtempSync, readFileSync, rmSync, symlinkSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { DatabaseSync } from "node:sqlite";
import { test } from "node:test";
import { plan, preflight, release, verifyAssets } from "./browser-deploy.mjs";
import { HOST } from "./domain.mjs";
import { offline } from "./offline.mjs";
import contract from "./room-contract.json" with { type: "json" };
import template from "./wrangler.example.json" with { type: "json" };

const schema = readFileSync(new URL("./web-schema.sql", import.meta.url), "utf8");
const identity = { ...contract, id: 9223372036854775806n, revision: "a".repeat(40), content: "c".repeat(64) };
const server = { context: "target/server-" + "b".repeat(64), packageSha256: "d".repeat(64), identity };
const version = "e".repeat(64);
const web = (changes = {}) => JSON.stringify({ public: "public", packageSha256: version, identity: {
  ...identity, id: JSON.rawJSON(String(identity.id)), ...changes,
} });
const env = {
  GITHUB_ACTIONS: "true", GITHUB_REPOSITORY: "crvouga-organization/labyrinth",
  GITHUB_WORKFLOW_REF: "crvouga-organization/labyrinth/.github/workflows/deploy.yml@refs/heads/main",
  GITHUB_REF_PROTECTED: "true", GITHUB_REF: "refs/heads/main", GITHUB_EVENT_NAME: "workflow_dispatch",
  GITHUB_SHA: identity.revision, GITHUB_WORKFLOW_SHA: identity.revision, LABYRINTH_ENVIRONMENT: "labyrinth-production",
  BUILD: String(identity.id), EXPECTED_CONTENT: identity.content, CLOUDFLARE_API_TOKEN: "fixture",
  CLOUDFLARE_ACCOUNT_ID: "9".repeat(32), LABYRINTH_D1_ID: "11111111-1111-4111-a111-111111111111",
};
const route = { pattern: HOST + "/play/*", script: "labyrinth-web" };

test("one browser route and independent Worker, objects and quota, with no production inputs on dry run", async () => {
  const dry = plan("dry-run", {}, server, web());
  const { config, route: live } = plan("deploy", env, server, web());
  assert.deepEqual(live, route);
  assert.equal(config.name, route.script);
  assert.equal(config.workers_dev, false);
  assert.equal(config.preview_urls, false);
  for (const key of ["secrets", "routes", "route", "account_id"]) assert.equal(config[key], undefined);
  assert.deepEqual(config.vars, { BROWSER_ROOMS: "isolated" });
  assert.deepEqual(config.exports, template.exports);
  assert.deepEqual(config.durable_objects.bindings, [{ name: "ROOMS", class_name: "Room" }]);
  assert.equal(config.containers.length, 1);
  assert.deepEqual(config.containers[0], { name: "labyrinth-web-rooms", class_name: "Room",
    scheduling_policy: "durable_object", images: { server: { dockerfile: join(import.meta.dirname, server.context, "Dockerfile") } } });
  assert.equal(config.assets.directory, join(import.meta.dirname, "target/browser-public"));
  assert.equal(config.assets.run_worker_first, true);
  assert.equal(config.assets.not_found_handling, "none");
  assert.notEqual(config.ratelimits[0].namespace_id, template.ratelimits[0].namespace_id);
  assert.deepEqual(config.ratelimits[0].simple, template.ratelimits[0].simple);
  assert.equal(config.d1_databases[0].database_id, env.LABYRINTH_D1_ID);
  assert.notEqual(dry.config.d1_databases[0].database_id, env.LABYRINTH_D1_ID);
  assert.doesNotMatch(JSON.stringify(dry), /LABYRINTH_ROOM|fixture/);
  const calls = [];
  await release("dry-run", {}, server, web(), assert.fail, (config, dry) => calls.push(dry));
  assert.deepEqual(calls, [true]);
});

test("no deployment with a different dispatch, environment, validation build, lobby-only tree or mixed pair", async () => {
  for (const key of Object.keys(env)) {
    const wrong = { ...env, [key]: "" };
    await assert.rejects(release("deploy", wrong, server, web(), assert.fail, assert.fail));
  }
  for (const change of [{ LABYRINTH_ROOM: "original" }, { GITHUB_EVENT_NAME: "pull_request" },
    { GITHUB_REF_PROTECTED: "false" }, { BUILD: String(identity.id + 1n) }, { EXPECTED_CONTENT: version }])
    assert.throws(() => plan("deploy", { ...env, ...change }, server, web()));
  for (const mode of ["dry-run", "deploy"]) {
    for (const invalid of ["null", web({ id: 0 }), web({ id: JSON.rawJSON(String(identity.id + 1n)) }),
      web({ protocol: 0 }), web({ content: version }), web({ revision: "f".repeat(40) })])
      assert.throws(() => plan(mode, env, server, invalid));
    assert.throws(() => plan(mode, env, { ...server, identity: { ...identity, id: 0n } }, web({ id: 0 })));
    assert.throws(() => plan(mode, env, { ...server, context: "target/loopback-" + version }, web()));
  }
  assert.throws(() => plan("preview", env, server, web()));
});

test("the upload contains only the verified play files and root headers, with no static room API", t => {
  const root = mkdtempSync(join(tmpdir(), "browser-assets-"));
  t.after(() => rmSync(root, { recursive: true, force: true }));
  const original = join(root, "public"), staged = join(root, "target/browser-public");
  const put = (base, file, data) => {
    mkdirSync(join(base, file, ".."), { recursive: true });
    writeFileSync(join(base, file), data);
  };
  const manifests = ["data", "framework.js", "wasm"].map(k => "play/" + version + "/Build/Web." + k + ".gz.parts.json");
  for (const file of ["_headers", "play/index.html", "play/rooms/index.html", "play/parts/part.bin", ...manifests])
    put(original, file, file);
  cpSync(original, staged, { recursive: true });
  put(original, "desktop/current.json", "desktop pointer");
  verifyAssets(root, version);
  assert.throws(() => verifyAssets(root, "f".repeat(64)));
  for (const file of ["_headers", "play/rooms/index.html", "play/parts/part.bin", ...manifests]) {
    put(staged, file, "x".repeat(file.length));
    assert.throws(() => verifyAssets(root, version));
    put(staged, file, file);
  }
  for (const file of ["desktop/current.json", "index.html", "play/api/rooms", "play/rooms/abc/join", "play/rooms/index.php"]) {
    put(staged, file, "unexpected");
    if (file.startsWith("play/")) put(original, file, "unexpected");
    assert.throws(() => verifyAssets(root, version));
    for (const dir of [staged, original]) {
      const entry = file.startsWith("play/") ? file.split("/").slice(0, 3).join("/") : file.split("/")[0];
      rmSync(join(dir, entry), { recursive: true, force: true });
    }
  }
  rmSync(join(staged, "_headers"));
  symlinkSync(join(original, "_headers"), join(staged, "_headers"));
  assert.throws(() => verifyAssets(root, version));
});

// A strict in-memory model. Every call, SQL batch, method and route must be
// known. No credentials, Wrangler, sockets or Cloudflare services are used.
function rehearsal(t) {
  const db = new DatabaseSync(":memory:");
  t.after(() => db.close());
  for (const f of ["0001_trophies", "0002_rooms", "0003_room_seed"])
    db.exec(readFileSync(new URL("./schema/" + f + ".sql", import.meta.url), "utf8"));
  db.exec("INSERT INTO rooms VALUES ('prior', X'11', 'Saved', 1, '7'); INSERT INTO trophies VALUES ('prior', 2, X'22')");
  const account = "https://api.cloudflare.com/client/v4/accounts/" + env.CLOUDFLARE_ACCOUNT_ID;
  const domain = { hostname: HOST, service: "labyrinth", zone_id: "1".repeat(32) };
  const dbPath = account + "/d1/database/" + env.LABYRINTH_D1_ID;
  const routesPath = "https://api.cloudflare.com/client/v4/zones/" + domain.zone_id + "/workers/routes";
  const state = { db, domain, database: { name: "labyrinth-trophies", uuid: env.LABYRINTH_D1_ID },
    routes: [{ pattern: HOST + "/other/*", script: "other" }], actions: [] };
  const ok = result => Response.json({ success: true, result });
  async function request(url, options) {
    assert.equal(options.redirect, "error");
    assert.equal(options.headers.Authorization, "Bearer fixture");
    if (options.method === "GET") {
      if (url === account + "/workers/domains?hostname=" + HOST) return ok([domain]);
      if (url === dbPath) return ok(state.database);
      assert.equal(url, routesPath);
      return ok(state.routes);
    }
    assert.equal(options.method, "POST");
    const body = JSON.parse(options.body);
    if (url === routesPath) {
      assert.deepEqual(body, route);
      state.actions.push("attach");
      if (!state.skipRoute) state.routes.push(route);
      return ok(route);
    }
    assert.equal(url, dbPath + "/query");
    if (body.sql.startsWith("SELECT name, sql FROM sqlite_master WHERE ")) {
      state.actions.push("inspect");
      return ok([{ success: true, results: db.prepare(body.sql).all() }]);
    }
    assert.deepEqual(body, { sql: schema });
    assert.doesNotMatch(body.sql, /\b(DELETE|DROP|INSERT|REPLACE|UPDATE|ALTER)\b/i);
    state.actions.push("create");
    if (!state.skipSchema) db.exec(schema);
    return ok(Array.from({ length: 3 }, () => ({ success: true, results: [] })));
  }
  state.run = () => release("deploy", env, server, web(), request, (config, dry) => {
    state.actions.push(dry ? "dry" : "publish");
    state.onBuild?.(dry);
  });
  state.request = request;
  return state;
}

test("protected pushes can only inspect domain, routes, database identity and definitions", async t => {
  const s = rehearsal(t);
  const { BUILD, EXPECTED_CONTENT, ...push } = { ...env, GITHUB_EVENT_NAME: "push" };
  const read = (url, options) => {
    if (options.method !== "GET") {
      assert.equal(options.method, "POST");
      assert.ok(url.endsWith("/query"));
      const { sql } = JSON.parse(options.body);
      assert.match(sql, /^SELECT name, sql FROM sqlite_master WHERE [^;]+ ORDER BY name$/);
    }
    return s.request(url, options);
  };
  assert.deepEqual(await preflight(push, read), { routed: false, schema: "needs browser tables" });
  assert.deepEqual(s.actions, ["inspect"]);
  assert.throws(() => plan("deploy", { ...env, GITHUB_EVENT_NAME: "push" }, server, web()));
  for (const change of [{ GITHUB_EVENT_NAME: "pull_request" }, { LABYRINTH_ENVIRONMENT: "" },
    { GITHUB_REF_PROTECTED: "false" }, { GITHUB_SHA: undefined, GITHUB_WORKFLOW_SHA: undefined }])
    await assert.rejects(preflight({ ...push, ...change }, assert.fail), /protected/);
  s.db.exec(schema);
  s.routes.push(route);
  assert.deepEqual(await preflight(env, read), { routed: true, schema: "ready" });
  s.db.exec("DROP INDEX web_rooms_by_owner");
  await assert.rejects(preflight(push, read), /schema/);
  assert.deepEqual(s.actions, ["inspect", "inspect", "inspect"]);
});

test("readiness failures identify the denied operation without echoing an API response", async t => {
  const s = rehearsal(t);
  const steps = ["original Custom Domain inspection", "zone route inspection", "D1 database identity", "D1 schema inspection"];
  for (const [index, expected] of steps.entries()) {
    let phase, count = 0;
    const read = (url, options) => count++ === index ?
      Response.json({ errors: [{ message: "private detail" }] }, { status: 403 }) : s.request(url, options);
    await assert.rejects(preflight(env, read, value => { phase = value; }), { message: "HTTP 403" });
    assert.equal(phase, expected);
  }
  await assert.rejects(preflight(env, () => { throw new Error("private detail"); }),
    { message: "request or response failed" });
});

test("new deployment rereads the exact schema, activates last, keeps both ledgers on retry", async t => {
  const s = rehearsal(t);
  await s.run();
  assert.deepEqual(s.actions, ["dry", "inspect", "create", "inspect", "publish", "attach"]);
  s.db.exec("INSERT INTO web_trophies VALUES ('second', 4, X'33')");
  s.actions.length = 0;
  await s.run();
  assert.deepEqual(s.actions, ["dry", "inspect", "publish"]);
  assert.deepEqual(s.routes, [{ pattern: HOST + "/other/*", script: "other" }, route]);
  assert.equal(s.db.prepare("SELECT seed FROM rooms").get().seed, "7");
  assert.equal(s.db.prepare("SELECT run FROM trophies").get().run, 2);
  assert.equal(s.db.prepare("SELECT run FROM web_trophies").get().run, 4);
});

test("conflicting identity, domain, route or partial schema leaves all data untouched", async t => {
  for (const change of [
    s => { s.domain.service = "wrong"; }, s => { s.database.uuid = "wrong"; },
    s => s.routes.push({ ...route, script: "other" }), s => s.routes.push({ ...route, pattern: HOST + "/api/*" }),
    s => s.routes.push({ pattern: "https://" + HOST + "/play/api/*", script: "other" }),
    s => s.routes.push({ pattern: "*.chrisvouga.dev/play/*" }), s => s.routes.push(route),
    s => s.db.exec("DROP INDEX rooms_by_owner"), s => s.db.exec("CREATE TABLE web_rooms (id TEXT)"),
    s => s.db.exec("CREATE TABLE WEB_TROPHIES (id TEXT)"),
    s => s.db.exec("CREATE TABLE spare (id TEXT); CREATE INDEX web_rooms ON spare(id)"),
    s => s.db.exec(schema + " DROP INDEX web_rooms_by_owner"),
    s => s.db.exec(schema + " ALTER TABLE web_rooms ADD COLUMN more TEXT"),
  ]) {
    const s = rehearsal(t);
    change(s);
    await assert.rejects(s.run());
    assert.ok(s.actions.every(a => a === "inspect" || a === "dry"));
    assert.equal(s.db.prepare("SELECT run FROM trophies").get().run, 2);
  }
});

test("unconfirmed writes, concurrent route changes and failed builds cannot complete deployment", async t => {
  for (const phase of ["dry", "schema", "publish", "conflict", "route"]) {
    const s = rehearsal(t);
    s.onBuild = dry => {
      if ((dry ? "dry" : "publish") === phase) throw new Error("stopped");
      if (!dry && phase === "conflict") s.routes.push({ ...route, script: "another" });
    };
    s.skipSchema = phase === "schema";
    s.skipRoute = phase === "route";
    await assert.rejects(s.run());
    assert.equal(s.actions.includes("attach"), phase === "route");
    if (phase === "dry" || phase === "schema") assert.ok(!s.actions.includes("publish"));
  }
});

test("the selected browser Worker and desktop Worker cannot serve each other's room APIs", async t => {
  const host = offline(t);
  const { env: bindings } = host.room("fixture");
  const id = "c".repeat(32);
  for (const path of ["/play/api/rooms", "/play/rooms/" + id + "/join"])
    assert.equal((await host.request(path)).status, 404);
  Object.assign(bindings, plan("deploy", env, server, web()).config.vars);
  delete bindings.LABYRINTH_ROOM;
  bindings.ASSETS = { fetch: () => assert.fail("unexpected asset fallback") };
  for (const path of ["/api/rooms", "/rooms/" + id + "/join", "/play/rooms/index.php", "/play/api/unknown"])
    assert.equal((await host.request(path)).status, 404);
});

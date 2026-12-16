// The existing Custom Domain stays with the desktop service. Only the browser
// prefix gets a route, after the new Worker and its image have both deployed.
import { execFileSync } from "node:child_process";
import { createHash } from "node:crypto";
import { lstatSync, mkdtempSync, readFileSync, readdirSync, realpathSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { DatabaseSync } from "node:sqlite";
import { HOST } from "./domain.mjs";
import { imagePath, stageServer } from "./server.mjs";
import { stagedIdentity } from "./room-probe.mjs";
import template from "./wrangler.example.json" with { type: "json" };

const here = import.meta.dirname;
const name = "labyrinth-web";
const pattern = HOST + "/play/*";
const repository = "crvouga-organization/labyrinth";
const fixture = "00000000-0000-4000-a000-000000000000";
const sha256 = bytes => createHash("sha256").update(bytes).digest("hex");
const hexId = value => typeof value === "string" && /^[0-9a-f]{32}$/i.test(value);
const required = (ok, message) => { if (!ok) throw new Error(message); };

function authorize(env, readOnly = false) {
  // GitHub gates secret delivery with the job's environment. This additional
  // job marker alone cannot authorize a release or grant access to Cloudflare.
  required(env.GITHUB_ACTIONS === "true" && (env.GITHUB_EVENT_NAME === "workflow_dispatch" ||
    (readOnly && env.GITHUB_EVENT_NAME === "push")) && /^[a-f0-9]{40}$/.test(env.GITHUB_SHA) &&
    env.GITHUB_REPOSITORY === repository && env.GITHUB_REF === "refs/heads/main" &&
    env.GITHUB_REF_PROTECTED === "true" && env.GITHUB_SHA === env.GITHUB_WORKFLOW_SHA &&
    env.GITHUB_WORKFLOW_REF === repository + "/.github/workflows/deploy.yml@refs/heads/main" &&
    env.LABYRINTH_ENVIRONMENT === "labyrinth-production", "Expected the protected main browser deployment");
  required(!Object.hasOwn(env, "LABYRINTH_ROOM") && hexId(env.CLOUDFLARE_ACCOUNT_ID) &&
    typeof env.CLOUDFLARE_API_TOKEN === "string" && /^\S+$/.test(env.CLOUDFLARE_API_TOKEN) &&
    /^[a-f0-9]{8}(-[a-f0-9]{4}){3}-[a-f0-9]{12}$/.test(env.LABYRINTH_D1_ID) &&
    env.LABYRINTH_D1_ID !== fixture, "Expected only the existing browser deployment credentials");
}

export function plan(mode, env, server, publicJson) {
  required(mode === "deploy" || mode === "dry-run", "Use browser-deploy.mjs dry-run|deploy");
  const live = mode === "deploy";
  if (live) authorize(env);
  const web = JSON.parse(publicJson);
  required(web?.public === "public" && /^[a-f0-9]{64}$/.test(web.packageSha256) &&
    /^[a-f0-9]{64}$/.test(server.packageSha256), "Missing verified Web player or server package");
  const player = stagedIdentity(publicJson);
  required(player.id > 0n && ["id", "revision", "content", "protocol", "generator", "schema"]
    .every(key => server.identity[key] === player[key]), "Expected matching positive Web and server release identities");
  if (live) required(player.revision === env.GITHUB_SHA && player.content === env.EXPECTED_CONTENT &&
    String(player.id) === env.BUILD, "This release differs from the approved browser pair");
  const { compatibility_date, durable_objects, exports, containers, ratelimits, d1_databases } = structuredClone(template);
  const [room] = containers;
  const [rate] = ratelimits;
  const [db] = d1_databases;
  required(room.class_name === "Room" && room.scheduling_policy === "durable_object" &&
    durable_objects.bindings.length === 1 && durable_objects.bindings[0].name === "ROOMS" &&
    durable_objects.bindings[0].class_name === "Room" && !durable_objects.bindings[0].script_name &&
    exports.Room.storage === "sqlite" && db.database_name === "labyrinth-trophies" && db.binding === "TROPHIES" &&
    rate.name === "CREATIONS" && rate.namespace_id !== "74932", "Unexpected room service template");
  // This scheduling mode selects Basic in Room.start, never via instance_type.
  room.name = "labyrinth-web-rooms";
  room.images.server.dockerfile = join(here, imagePath(server.context));
  rate.namespace_id = "74932";
  db.database_id = live ? env.LABYRINTH_D1_ID : fixture;
  const config = {
    name, main: join(here, "worker.ts"), compatibility_date, workers_dev: false, preview_urls: false,
    assets: { directory: join(here, "target/browser-public"), binding: "ASSETS",
      not_found_handling: "none", run_worker_first: true },
    vars: { BROWSER_ROOMS: "isolated" }, durable_objects, exports, containers: [room],
    d1_databases: [db], ratelimits: [rate],
  };
  return { config, route: { pattern, script: name }, version: web.packageSha256 };
}

// The usual public tree is independently re-derived by web_player.py. Bind
// the smaller upload tree to its exact bytes, including every part manifest.
export function verifyAssets(directory, version) {
  const staged = join(directory, "target/browser-public");
  const expected = join(directory, "public");
  required(realpathSync(staged) === staged && realpathSync(expected) === expected &&
    readdirSync(staged).sort().join("\n") === "_headers\nplay", "Unexpected browser asset root");
  const files = new Set();
  function compare(path) {
    const a = join(expected, path), b = join(staged, path);
    const x = lstatSync(a), y = lstatSync(b);
    if (x.isDirectory() && y.isDirectory()) {
      const entries = readdirSync(a).sort(), copy = readdirSync(b).sort();
      required(entries.length === copy.length && entries.every((v, i) => v === copy[i]),
        "Browser asset inventory differs");
      for (const file of entries) compare(path + "/" + file);
      return;
    }
    required(x.isFile() && y.isFile() && x.size === y.size && x.size <= 25 << 20 &&
      readFileSync(a).equals(readFileSync(b)), "Browser asset bytes differ");
    files.add(path);
  }
  compare("_headers");
  compare("play");
  const build = "play/" + version + "/Build/";
  required(files.has("_headers") && files.has("play/index.html") && files.has("play/rooms/index.html") &&
    [...files].filter(f => f.startsWith(build) && f.endsWith(".gz.parts.json")).length === 3 &&
    ![...files].some(f => f.startsWith("play/api/") ||
      (f.startsWith("play/rooms/") && !/^play\/rooms\/(index\.html|lobby\.js|invites\.js|style\.css|village\.webp)$/.test(f))),
  "Incomplete game, missing lobby or room API path in static assets");
}

const select = "SELECT name, sql FROM sqlite_master WHERE sql IS NOT NULL AND " +
  "(tbl_name COLLATE NOCASE IN ('rooms','trophies','web_rooms','web_trophies') " +
  "OR name COLLATE NOCASE IN ('rooms','trophies','web_rooms','web_trophies','rooms_by_owner','web_rooms_by_owner')) ORDER BY name";

function schemas() {
  const sql = readFileSync(join(here, "web-schema.sql"), "utf8");
  required(sha256(sql) === "95d84caf838f2037553e69d0342898450d7ebe774cc59b33e9e223a45a9d77a9",
    "Review the additive Web schema before deployment");
  const db = new DatabaseSync(":memory:");
  try {
    for (const file of ["0001_trophies", "0002_rooms", "0003_room_seed"])
      db.exec(readFileSync(join(here, "schema", file + ".sql"), "utf8"));
    const original = db.prepare(select).all();
    db.exec(sql);
    return { sql, original, complete: db.prepare(select).all() };
  } finally {
    db.close();
  }
}

// Remote bodies, headers and child-process output never become diagnostics.
class ApiError extends Error {}

function cloudflare(env, request) {
  return async (path, payload) => {
    const signal = AbortSignal.timeout(15000);
    let response, data;
    try {
      response = await request("https://api.cloudflare.com/client/v4/" + path, {
        method: payload ? "POST" : "GET", body: payload && JSON.stringify(payload),
        signal, redirect: "error",
        headers: { Authorization: "Bearer " + env.CLOUDFLARE_API_TOKEN, "Content-Type": "application/json" },
      });
      if (response.ok) data = await response.json();
    } catch {
      throw new ApiError(signal.aborted ? "timeout" : "request or response failed");
    }
    if (!response.ok) throw new ApiError(Number.isInteger(response.status) &&
      response.status >= 100 && response.status <= 599 ? "HTTP " + response.status : "request rejected");
    if (data?.success !== true || (data.result_info?.total_pages ?? 1) > 1 ||
        (Array.isArray(data.result) && data.result_info?.total_count > data.result.length))
      throw new ApiError("unsuccessful or incomplete response");
    return data.result;
  };
}

// Only a complete original schema with no browser objects can be extended.
// D1 runs the three fixed CREATE IF NOT EXISTS statements in a single batch.
async function ensureSchema(api, account, db, definitions, routed, readOnly, step) {
  const path = account + "/d1/database/" + db.database_id;
  step("D1 database identity");
  const found = await api(path);
  required(found?.name === db.database_name && found.uuid === db.database_id, "D1 identity mismatch");
  async function query(sql, count) {
    const results = await api(path + "/query", { sql });
    required(Array.isArray(results) && results.length === count && results.every(r => r?.success === true),
      "D1 did not confirm the schema operation");
    return results[0].results;
  }
  const matches = (actual, expected) => Array.isArray(actual) && actual.length === expected.length &&
    expected.every(({ name, sql }, i) => actual[i]?.name === name && actual[i].sql === sql);
  step("D1 schema inspection");
  const before = await query(select, 1);
  if (matches(before, definitions.complete)) return "ready";
  required(!routed && matches(before, definitions.original), "Conflicting, missing or partial D1 schema");
  if (readOnly) return "needs browser tables";
  step("additive D1 schema creation");
  await query(definitions.sql, 3);
  step("D1 schema confirmation");
  required(matches(await query(select, 1), definitions.complete), "D1 schema verification failed after creation");
  return "ready";
}

async function routing(api, account, step) {
  step("original Custom Domain inspection");
  const domains = await api(account + "/workers/domains?hostname=" + HOST);
  const domain = Array.isArray(domains) && domains.length === 1 && domains[0];
  required(domain?.hostname === HOST && domain.service === template.name && hexId(domain.zone_id) &&
    (domain.environment ?? "production") === "production" && (domain.enabled ?? true) === true &&
    (domain.previews_enabled ?? false) === false, "Expected the original production Custom Domain");
  const path = "zones/" + domain.zone_id + "/workers/routes";
  step("zone route inspection");
  const routes = await api(path);
  required(Array.isArray(routes), "Cannot inspect Worker routes");
  let routed = false;
  for (const item of routes) {
    required(typeof item?.pattern === "string", "Invalid Worker route");
    if (item.script === name) {
      required(item.pattern === pattern && !routed, "Unexpected browser Worker route");
      routed = true;
      continue;
    }
    const [host, ...parts] = item.pattern.replace(/^https?:\/\//i, "").split("/");
    const match = host.startsWith("*") ? HOST.endsWith(host.slice(1).toLowerCase()) : host.toLowerCase() === HOST;
    const prefix = "/" + parts.join("/");
    required(!match || !(prefix.startsWith("/play/") || (prefix.endsWith("*") &&
      "/play/".startsWith(prefix.slice(0, -1)))), "Another Worker route overlaps the browser game");
  }
  return { path, routed };
}

// Preflight intentionally has no publishing callback or package input. Main
// push events can check readiness without obtaining authority to deploy.
export async function preflight(env, request, step = () => {}) {
  authorize(env, true);
  step("local schema definitions");
  const definitions = schemas();
  const api = cloudflare(env, request);
  const account = "accounts/" + env.CLOUDFLARE_ACCOUNT_ID;
  const { routed } = await routing(api, account, step);
  const db = { ...template.d1_databases[0], database_id: env.LABYRINTH_D1_ID };
  const schema = await ensureSchema(api, account, db, definitions, routed, true, step);
  return { routed, schema };
}

// No Wrangler route list. Bulk provisioning could replace unrelated routes.
// Attach just this prefix after the Worker and image succeed. Retrying a
// confirmed deployment leaves its Durable Objects, D1 rows and route intact.
export async function release(mode, env, server, publicJson, request, wrangler, step = () => {}) {
  const { config, route } = plan(mode, env, server, publicJson);
  step("local schema definitions");
  const definitions = schemas();
  await wrangler(config, true);
  if (mode === "dry-run") return;
  const api = cloudflare(env, request);
  const account = "accounts/" + env.CLOUDFLARE_ACCOUNT_ID;
  const before = await routing(api, account, step);
  await ensureSchema(api, account, config.d1_databases[0], definitions, before.routed, false, step);
  await wrangler(config, false);
  const after = await routing(api, account, step);
  required(before.path === after.path && before.routed === after.routed, "Route changed during deployment");
  if (!after.routed) {
    step("browser route creation");
    const added = await api(after.path, route);
    required(added?.pattern === pattern && added.script === name, "Route creation was not confirmed");
    const final = await routing(api, account, step);
    required(final.path === after.path && final.routed, "Browser route verification failed");
  }
}

function runWrangler(config, dry) {
  const work = mkdtempSync(join(tmpdir(), "labyrinth-web-"));
  try {
    const path = join(work, "wrangler.json");
    writeFileSync(path, JSON.stringify(config), { mode: 0o600 });
    const installed = JSON.parse(readFileSync(join(here, "node_modules/wrangler/package.json")));
    const lock = JSON.parse(readFileSync(join(here, "package-lock.json")));
    required(installed.version === lock.packages["node_modules/wrangler"].version, "Wrangler differs from the lock");
    const env = { PATH: process.env.PATH, HOME: work, CI: "true", WRANGLER_SEND_METRICS: "false" };
    if (!dry) {
      env.CLOUDFLARE_ACCOUNT_ID = process.env.CLOUDFLARE_ACCOUNT_ID;
      env.CLOUDFLARE_API_TOKEN = process.env.CLOUDFLARE_API_TOKEN;
    }
    execFileSync(process.execPath, [join(here, "node_modules/wrangler/bin/wrangler.js"), "deploy",
      "--config", path, "--no-autoconfig", "--no-experimental-provision", "--no-experimental-auto-create",
      ...(dry ? ["--dry-run", "--containers-rollout=none", "--outdir", join(work, "dry")] : [])],
    { cwd: work, env, timeout: 900_000, stdio: "ignore" });
  } finally {
    rmSync(work, { recursive: true, force: true });
  }
}

async function main() {
  const [mode, ...extra] = process.argv.slice(2);
  let phase = "command selection";
  const step = label => { phase = label; };
  try {
    required(!extra.length && ["preflight", "dry-run", "deploy"].includes(mode), "Use preflight, dry-run or deploy");
    step("protected workflow authorization");
    if (mode === "preflight") {
      const { routed, schema } = await preflight(process.env, fetch, step);
      console.log("Read-only browser checks passed. Route " + (routed ? "present" : "available") +
        ". Database " + schema + ". Write permissions not tested.");
      return;
    }
    const env = mode === "deploy" ? process.env : {};
    if (mode === "deploy") authorize(env);
    step("dedicated server receipt and runtime");
    const server = stageServer();
    step("browser player receipt and verified public assets");
    const json = execFileSync("python3", ["-IB", "web_player.py", "--verify-public"], {
      cwd: here, encoding: "utf8", env: { PATH: process.env.PATH }, timeout: 120_000, stdio: ["ignore", "pipe", "pipe"],
    });
    step("matching release identities");
    const { version } = plan(mode, env, server, json);
    await release(mode, env, server, json, fetch, (config, dry) => {
      step("isolated static tree verification");
      verifyAssets(here, version);
      step(dry ? "Wrangler dry run" : "Worker and image deployment");
      runWrangler(config, dry);
      if (dry && mode === "deploy") {
        step("Linux container builder readiness");
        const info = execFileSync("docker", ["version", "--format", "{{.Server.Os}}/{{.Server.Arch}}"], {
          env: { PATH: process.env.PATH }, timeout: 15_000, encoding: "utf8", stdio: ["ignore", "pipe", "pipe"],
        });
        required(info.trim() === "linux/amd64", "Expected a Linux x64 Docker builder");
      }
    }, step);
    console.log(mode === "dry-run" ? "Verified the isolated browser package offline." :
      "Confirmed " + name + " on " + pattern);
  } catch (error) {
    // Neither child process diagnostics nor API responses are safe job output.
    const detail = error instanceof ApiError ? " (" + error.message + ")" : "";
    console.error("Browser deployment stopped during " + phase + detail + ".");
    process.exitCode = 1;
  }
}
if (import.meta.main) await main();

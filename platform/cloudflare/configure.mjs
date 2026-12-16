import { execFileSync } from "node:child_process";
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { DatabaseSync } from "node:sqlite";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { attachDomain, ensureWorker } from "./domain.mjs";
import { imagePath, stageServer } from "./server.mjs";
import { stagedIdentity } from "./room-probe.mjs";
import template from "./wrangler.example.json" with { type: "json" };

function bindings(env) {
  if (!env.LABYRINTH_ROOM || !/^[a-z0-9_-]{1,32}$/.test(env.LABYRINTH_ROOM)) {
    throw new Error("Invalid LABYRINTH_ROOM");
  }
  if (!/^[a-f\d]{8}(-[a-f\d]{4}){3}-[a-f\d]{12}$/i.test(env.LABYRINTH_D1_ID)) {
    throw new Error("Invalid LABYRINTH_D1_ID");
  }
  const config = structuredClone(template);
  config.d1_databases[0].database_id = env.LABYRINTH_D1_ID;
  return config;
}

export function configuration(env, staged, mode = "config") {
  const config = bindings(env);
  const { context, identity } = staged ?? stageServer();
  if (mode === "deploy" && !identity.id) throw new Error("Cannot publish a validation server");
  config.containers[0].images.server.dockerfile = imagePath(context);
  return config;
}

// A lobby-only release remains valid. A browser bundle must be exactly the
// protected Web package for this server, including its full 64-bit build ID.
export function verifyBrowser(server, json) {
  if (json.trim() === "null") return;
  const browser = stagedIdentity(json);
  if (browser.id <= 0n || ["id", "content", "revision", "generator", "schema", "protocol"]
    .some(key => browser[key] !== server[key])) throw new Error("Browser player and room authority differ");
}

export async function verifyDatabase(env, request) {
  const { database_id, database_name } = bindings(env).d1_databases[0];
  const url = "https://api.cloudflare.com/client/v4/accounts/" + env.CLOUDFLARE_ACCOUNT_ID;
  const response = await request(url + "/d1/database/" + database_id, {
    headers: { Authorization: "Bearer " + env.CLOUDFLARE_API_TOKEN },
    redirect: "error", signal: AbortSignal.timeout(15000),
  });
  const data = response.ok && await response.json();
  if (data?.success !== true || data.result?.name !== database_name || data.result.uuid !== database_id) {
    throw new Error("Cannot confirm D1 database identity. Run python3 tools/infra.py plan.");
  }
}

// Release jobs may compare table definitions but never rewrite the live ledger.
// Let SQLite apply the ordered files in memory so the column constraints and
// indexes are checked against the same definitions as the local room tests.
export async function verifySchema(env, request) {
  await verifyDatabase(env, request);
  const sql = "SELECT name, sql FROM sqlite_master WHERE tbl_name IN ('rooms','trophies') AND sql IS NOT NULL ORDER BY name";
  const db = new DatabaseSync(":memory:");
  let expected;
  try {
    for (const file of ["0001_trophies", "0002_rooms", "0003_room_seed"])
      db.exec(readFileSync(new URL("./schema/" + file + ".sql", import.meta.url), "utf8"));
    expected = db.prepare(sql).all();
  } finally {
    db.close();
  }
  const endpoint = "https://api.cloudflare.com/client/v4/accounts/" + env.CLOUDFLARE_ACCOUNT_ID;
  const response = await request(endpoint + "/d1/database/" + env.LABYRINTH_D1_ID + "/query", {
    method: "POST", body: JSON.stringify({ sql }), redirect: "error", signal: AbortSignal.timeout(15000),
    headers: { Authorization: "Bearer " + env.CLOUDFLARE_API_TOKEN, "Content-Type": "application/json" },
  });
  const data = response.ok && await response.json();
  const query = data?.success === true && data.result?.length === 1 && data.result[0];
  const rows = query?.results;
  if (query?.success !== true || !Array.isArray(rows) || rows.length !== expected.length ||
      expected.some(({ name, sql }, i) => rows[i]?.name !== name || rows[i]?.sql !== sql))
    throw new Error("D1 room or trophy schema differs. The deployment cannot update the database.");
}

if (import.meta.main) {
  const mode = process.argv[2] ?? "config";
  if (!["config", "dry-run", "deploy"].includes(mode)) throw new Error("Unknown configuration mode");
  const dry = mode === "dry-run";
  const env = dry ? { LABYRINTH_ROOM: "fixture", LABYRINTH_D1_ID: "00000000-0000-4000-a000-000000000000" } : process.env;
  const staged = stageServer();
  const config = configuration(env, staged, mode);
  if (mode !== "config") {
    verifyBrowser(staged.identity, execFileSync("python3", ["-IB", "web_player.py", "--verify-public"], {
      cwd: import.meta.dirname, env: { PATH: process.env.PATH }, encoding: "utf8", timeout: 120_000,
    }));
  }
  const file = "wrangler.generated.json";
  writeFileSync(file, JSON.stringify(config, null, 2) + "\n");
  if (mode === "config") process.exit(0);
  const { LABYRINTH_ROOM, ...childEnv } = env;
  const run = (...args) => execFileSync("node_modules/.bin/wrangler", [...args, "--config", file],
    { stdio: "inherit", env: dry ? { PATH: process.env.PATH, HOME: process.env.HOME, WRANGLER_SEND_METRICS: "false" } : childEnv });
  if (!dry) {
    await verifySchema(env, fetch);
    await ensureWorker(env, fetch);
  }
  // Keep the encrypted binding in the same Worker version as the lobby.
  const temp = mkdtempSync(join(tmpdir(), "labyrinth-"));
  try {
    const path = join(temp, "secrets.json");
    writeFileSync(path, JSON.stringify({ LABYRINTH_ROOM }), { mode: 0o600 });
    run("deploy", "--no-autoconfig", "--secrets-file", path,
      ...(dry ? ["--dry-run", "--containers-rollout=none", "--outdir", "target/dry"] : []));
  } finally {
    rmSync(temp, { recursive: true, force: true });
  }
  if (!dry) await attachDomain(env, fetch);
}

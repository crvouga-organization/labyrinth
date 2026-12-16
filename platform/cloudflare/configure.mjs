import { execFileSync } from "node:child_process";
import { mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { attachDomain, ensureWorker } from "./domain.mjs";
import { imagePath, stageServer } from "./server.mjs";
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

export async function verifyDatabase(env, request) {
  const { database_id, database_name } = bindings(env).d1_databases[0];
  const url = "https://api.cloudflare.com/client/v4/accounts/" + env.CLOUDFLARE_ACCOUNT_ID;
  const response = await request(url + "/d1/database/" + database_id, {
    headers: { Authorization: "Bearer " + env.CLOUDFLARE_API_TOKEN },
    redirect: "error", signal: AbortSignal.timeout(15000),
  });
  const data = response.ok && await response.json();
  if (!data.success || data.result?.name !== database_name || data.result.uuid !== database_id) {
    throw new Error("Cannot confirm D1 database identity. Run python3 tools/infra.py plan.");
  }
}

if (import.meta.main) {
  const mode = process.argv[2] ?? "config";
  if (!["config", "dry-run", "deploy"].includes(mode)) throw new Error("Unknown configuration mode");
  const dry = mode === "dry-run";
  const env = dry ? { LABYRINTH_ROOM: "fixture", LABYRINTH_D1_ID: "00000000-0000-4000-a000-000000000000" } : process.env;
  const config = configuration(env, undefined, mode);
  const file = "wrangler.generated.json";
  writeFileSync(file, JSON.stringify(config, null, 2) + "\n");
  if (mode === "config") process.exit(0);
  const { LABYRINTH_ROOM, ...childEnv } = env;
  const run = (...args) => execFileSync("node_modules/.bin/wrangler", [...args, "--config", file],
    { stdio: "inherit", env: dry ? { PATH: process.env.PATH, HOME: process.env.HOME, WRANGLER_SEND_METRICS: "false" } : childEnv });
  if (!dry) {
    await ensureWorker(env, fetch);
    await verifyDatabase(env, fetch);
    run("d1", "migrations", "apply", "TROPHIES", "--remote");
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

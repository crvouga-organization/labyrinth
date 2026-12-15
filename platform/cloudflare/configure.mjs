import { readFileSync, writeFileSync } from "node:fs";

export function configuration(env) {
  const config = JSON.parse(readFileSync(new URL("wrangler.example.json", import.meta.url)));
  const db = config.d1_databases[0];
  const value = (name, pattern, fallback) => {
    const input = env[name] ?? fallback;
    if (!input || !pattern.test(input)) throw new Error(`Set ${name} to match ${pattern}`);
    return input;
  };
  config.name = value("LABYRINTH_WORKER_NAME", /^[a-z][a-z0-9-]{0,62}$/, config.name);
  config.vars.LABYRINTH_ROOM = value("LABYRINTH_ROOM", /^[a-z0-9_-]{1,32}$/);
  db.database_id = value("LABYRINTH_D1_ID", /^[a-f\d]{8}(-[a-f\d]{4}){3}-[a-f\d]{12}$/i);
  db.database_name = value("LABYRINTH_D1_NAME", /^[a-zA-Z0-9_-]{1,63}$/, db.database_name);
  config.workers_dev = true;
  return config;
}

if (import.meta.main) {
  const config = configuration(process.env);
  writeFileSync("wrangler.generated.json", JSON.stringify(config, null, 2) + "\n");
}

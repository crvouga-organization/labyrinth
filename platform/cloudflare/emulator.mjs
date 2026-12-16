import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { stripTypeScriptTypes } from "node:module";

export const read = path => readFileSync(new URL(path, import.meta.url), "utf8");
export const config = JSON.parse(read("wrangler.example.json"));

export async function locally(t, server = "", allowed = "mill", beforeSeeds, assets, launch, session) {
  const { Miniflare } = await import("miniflare");
  // An explicit null means this Worker has no named expedition. The browser
  // deployment gets its own namespace and only the additive directory schema.
  const isolated = allowed === null;
  assert.ok(!isolated || (!session && !beforeSeeds));
  const name = isolated ? config.name + "-browser" : config.name;
  const mf = new Miniflare({
    cf: false,
    host: "127.0.0.1",
    telemetry: { enabled: false },
    enableDevRegistry: false,
    ...(session && { resourcePersistencePath: session.worker }),
    workers: [{ config: {
      name,
      compatibilityDate: config.compatibility_date,
      manifest: {
        mainModule: "fixture.mjs",
        modules: {
          "fixture.mjs": { type: "esm", contents: read("fixture.mjs") },
          "worker.js": { type: "esm", contents: stripTypeScriptTypes(read(config.main)) },
          "web.js": { type: "esm", contents: stripTypeScriptTypes(read("web.ts")) },
          "rooms.js": { type: "esm", contents: stripTypeScriptTypes(read("rooms.ts")) },
          "chart.js": { type: "esm", contents: stripTypeScriptTypes(read("chart.ts")) },
        },
      },
      exports: { LocalRoom: config.exports.Room },
      ...(assets && { assets: { directory: assets, hasUserWorker: true, notFoundHandling: "none", runWorkerFirst: isolated } }),
      env: {
        ...(launch && { AUTHORITY: { type: "fetcher", handler: launch } }),
        ...(assets && { ASSETS: { type: "assets" } }),
        ROOMS: { type: "durable-object", worker: name, exportName: "LocalRoom" },
        TROPHIES: { type: "d1", id: "local" },
        CREATIONS: { type: "rate-limit", namespace: "local", simple: config.ratelimits[0].simple },
        SERVER: { type: "text", value: server },
        ...(isolated ? { BROWSER_ROOMS: { type: "text", value: "isolated" } } :
          { LABYRINTH_ROOM: { type: "text", value: allowed } }),
      },
    } }],
  });
  t.after(() => mf.dispose());
  const rooms = await mf.getDurableObjectNamespace("ROOMS");
  const db = await mf.getD1Database("TROPHIES");
  if (isolated) {
    const statements = read("web-schema.sql").split(";").map(sql => sql.trim()).filter(Boolean);
    await db.batch(statements.map(sql => db.prepare(sql)));
  } else if (session?.reopen) {
    // Never initialize a replacement directory for an existing saved session.
    await db.prepare("SELECT id, owner, name, created_at, seed FROM rooms LIMIT 0").all();
    await db.prepare("SELECT room, run, player FROM trophies LIMIT 0").all();
  } else {
    await db.prepare(read("schema/0001_trophies.sql")).run();
    await db.exec(read("schema/0002_rooms.sql"));
    if (beforeSeeds) await beforeSeeds(db);
    await db.prepare(read("schema/0003_room_seed.sql")).run();
  }
  const room = name => rooms.get(rooms.idFromName(name));
  const join = (id = "mill") => isolated
    ? mf.dispatchFetch("https://local/play/rooms/" + id + "/join", { headers: { Upgrade: "websocket", Origin: "https://local" } })
    : mf.dispatchFetch("http://local/rooms/" + id + "/join", { headers: { Upgrade: "websocket" } });
  return { mf, db, room, join, name };
}

export function lobby(mf) {
  const origin = "https://local";
  const send = (method, cookie = "", id = "", name = "Westmill", from = origin, seed) =>
    mf.dispatchFetch(origin + "/api/rooms" + (id ? "/" + id : ""), {
      method, headers: { Cookie: cookie, Origin: from, "Content-Type": "application/json" },
      body: method === "POST" ? JSON.stringify({ name, seed }) : undefined,
    });
  const owner = async () => {
    const res = await send("GET");
    assert.equal(res.status, 200);
    assert.match(res.headers.get("cache-control"), /no-store/);
    const token = res.headers.get("set-cookie");
    assert.match(token, /HttpOnly; Secure; SameSite=Lax/);
    return token.split(";")[0];
  };
  const create = async (cookie, name, seed) => {
    const res = await send("POST", cookie, "", name, origin, seed);
    assert.equal(res.status, 201);
    const room = await res.json();
    assert.match(room.id, /^[a-f0-9]{32}$/);
    const keys = ["createdAt", "id", "name"];
    if (seed !== undefined) keys.push("seed");
    assert.deepEqual(Object.keys(room).sort(), keys);
    assert.equal(room.seed, seed);
    return room;
  };
  const list = async cookie => (await (await send("GET", cookie)).json()).rooms;
  return { owner, create, list, send };
}

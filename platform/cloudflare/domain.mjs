const hostname = "labyrinth.chrisvouga.dev";
const worker = "labyrinth";
const previous = "labyrinth-rooms";

export async function ensureWorker(env, request) {
  if (env.LABYRINTH_CUSTOM_DOMAIN !== hostname || (env.LABYRINTH_WORKER_NAME ?? worker) !== worker) {
    throw new Error(`Only LABYRINTH_CUSTOM_DOMAIN=${hostname} on ${worker} is supported`);
  }
  const account = env.CLOUDFLARE_ACCOUNT_ID;
  const token = env.CLOUDFLARE_API_TOKEN;
  if (!/^[a-f0-9]{32}$/i.test(account) || !token) throw new Error("Missing Cloudflare credentials");

  const api = async (path, options = { method: "GET" }, allowMissing = false) => {
    const response = await request(`https://api.cloudflare.com/client/v4/accounts/${account}/${path}`, {
      headers: { Authorization: `Bearer ${token}`, "Content-Type": "application/json" },
      redirect: "error",
      signal: AbortSignal.timeout(30_000),
      ...options,
    });
    if (allowMissing && response.status === 404) return null;
    const data = await response.json().catch(() => null);
    if (!response.ok || data?.success !== true) {
      const code = data?.errors?.[0]?.code;
      const reason = Number.isInteger(code) ? `, code ${code}` : "";
      throw new Error(`Cloudflare ${options.method} ${path.split("/")[1]} failed (HTTP ${response.status}${reason})`);
    }
    return data.result;
  };

  const domain = async () => {
    const rows = await api("workers/domains?hostname=" + hostname);
    const [record] = rows;
    if (rows.length !== 1 || record.hostname !== hostname || !record.id || record.enabled === false ||
        record.previews_enabled || (record.environment ?? "production") !== "production") {
      throw new Error("Expected the existing production domain");
    }
    return record;
  };

  const current = await domain();
  if (current.service === worker) return;
  if (current.service !== previous) throw new Error("Unexpected Worker on the production domain");

  // This is an in-place migration. A deploy by a new name alone creates a new room.
  async function identity(name) {
    const info = await api("workers/workers/" + name);
    if (info.name !== name || !/^[a-f0-9-]{32,36}$/i.test(info.id)) throw new Error("Unknown Worker identity");
    const namespaces = await api("workers/durable_objects/namespaces?per_page=1000");
    const rooms = namespaces.filter(n => n.script === name && n.class === "Room" && !n.preview && !n.dispatch_namespace);
    if (rooms.length !== 1 || !rooms[0].id) throw new Error("Expected one Room namespace");
    const room = rooms[0].id;
    const app = await api("containers/applications/" + room);
    if (app.name !== "labyrinth-rooms-room" || app.id !== room ||
        app.durable_objects?.namespace_id !== room || app.scheduling_policy !== "durable_object") {
      throw new Error("Unexpected Room Container");
    }
    return { workerId: info.id, room };
  }

  if (await api("workers/workers/" + worker, undefined, true)) throw new Error("Worker name already in use");
  const before = await identity(previous);
  await api("workers/workers/" + before.workerId, {
    method: "PATCH", body: JSON.stringify({ name: worker }),
  });
  const after = await identity(worker);
  const updated = await domain();
  if (before.workerId !== after.workerId || before.room !== after.room ||
      updated.id !== current.id || updated.service !== worker) throw new Error("Check the production bindings");
  if (import.meta.main) console.log("Renamed the same Worker. Room namespace, Container and domain IDs unchanged.");
}

if (import.meta.main) await ensureWorker(process.env, fetch);

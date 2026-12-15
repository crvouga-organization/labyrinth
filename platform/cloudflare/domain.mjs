import config from "./wrangler.example.json" with { type: "json" };

export const HOST = "labyrinth.chrisvouga.dev";

async function api(env, request, path, payload) {
  const account = env.CLOUDFLARE_ACCOUNT_ID;
  if (!/^[a-f0-9]{32}$/i.test(account) || !env.CLOUDFLARE_API_TOKEN ||
      (env.LABYRINTH_CUSTOM_DOMAIN ?? HOST) !== HOST ||
      (env.LABYRINTH_WORKER_NAME ?? config.name) !== config.name) {
    throw new Error("Missing production deployment settings");
  }
  const response = await request(`https://api.cloudflare.com/client/v4/accounts/${account}/workers/${path}`, {
    method: payload ? "PUT" : "GET",
    body: payload ? JSON.stringify(payload) : undefined,
    headers: { Authorization: "Bearer " + env.CLOUDFLARE_API_TOKEN, "Content-Type": "application/json" },
    redirect: "error",
    signal: AbortSignal.timeout(15_000),
  });
  const data = await response.json().catch(() => null);
  if (!response.ok || data?.success !== true) {
    throw new Error(`Cloudflare domain request failed (HTTP ${response.status})`);
  }
  return data.result;
}

// Preflight is read-only. Only a successful, empty lookup permits attachment.
export async function ensureWorker(env, request) {
  const records = await api(env, request, `domains?hostname=${HOST}`);
  if (!Array.isArray(records)) throw new Error("Invalid Worker domain list");
  if (records.length === 0) return false;
  const [domain] = records;
  if (records.length !== 1 || domain?.hostname !== HOST || domain.service !== config.name ||
      (domain.environment ?? "production") !== "production" ||
      (domain.enabled ?? true) !== true || (domain.previews_enabled ?? false) !== false) {
    throw new Error(`Conflicting Worker domain for ${HOST}`);
  }
  return true;
}

export async function attachDomain(env, request) {
  if (await ensureWorker(env, request)) return;
  // Pinned Wrangler's noninteractive publishCustomDomains enables every
  // override. Use its endpoint directly to protect concurrent claims and DNS.
  await api(env, request, `scripts/${config.name}/domains/records`, {
    override_scope: false,
    override_existing_origin: false,
    override_existing_dns_record: false,
    origins: [{ hostname: HOST, enabled: true, previews_enabled: false }],
  });
  if (!await ensureWorker(env, request)) throw new Error(`Attachment of ${HOST} was not confirmed`);
}

if (import.meta.main) {
  const action = process.argv[2];
  if (action === "check") {
    const exists = await ensureWorker(process.env, fetch);
    console.log(`${HOST} ${exists ? "is attached" : "needs attachment after deploy"}`);
  } else if (action === "apply") {
    await attachDomain(process.env, fetch);
    console.log(`${HOST} is attached to ${config.name}`);
  } else {
    throw new Error("Usage: node domain.mjs check|apply");
  }
}

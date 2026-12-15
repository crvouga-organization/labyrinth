// Before Wrangler can create a Worker, require the configured one to own the live domain.
export async function ensureWorker(env, request) {
  const host = "labyrinth.chrisvouga.dev";
  const account = env.CLOUDFLARE_ACCOUNT_ID;
  if (env.LABYRINTH_CUSTOM_DOMAIN !== host || !/^[a-f0-9]{32}$/i.test(account) || !env.CLOUDFLARE_API_TOKEN) {
    throw new Error("Missing production deployment settings");
  }
  const url = "https://api.cloudflare.com/client/v4/accounts/" + account + "/workers/domains?hostname=" + host;
  const response = await request(url, {
    headers: { Authorization: "Bearer " + env.CLOUDFLARE_API_TOKEN },
    redirect: "error",
    signal: AbortSignal.timeout(15_000),
  });
  if (!response.ok) throw new Error("Worker domain lookup failed with HTTP " + response.status);
  const { success, result } = await response.json();
  const [domain] = result ?? [];
  if (!success || result?.length !== 1 || domain.hostname !== host || domain.service !== "labyrinth" ||
      (env.LABYRINTH_WORKER_NAME ?? "labyrinth") !== domain.service ||
      (domain.environment ?? "production") !== "production" || domain.enabled === false || domain.previews_enabled) {
    throw new Error("Expected the existing labyrinth Worker on " + host);
  }
}

if (import.meta.main) await ensureWorker(process.env, fetch);

const hostname = "labyrinth.chrisvouga.dev";
const worker = "labyrinth-rooms";

export async function attachDomain(env, request) {
  if (env.LABYRINTH_CUSTOM_DOMAIN !== hostname || (env.LABYRINTH_WORKER_NAME ?? worker) !== worker) {
    throw new Error(`Only LABYRINTH_CUSTOM_DOMAIN=${hostname} on ${worker} is supported`);
  }
  const account = env.CLOUDFLARE_ACCOUNT_ID;
  const token = env.CLOUDFLARE_API_TOKEN;
  if (!/^[a-f0-9]{32}$/i.test(account) || !token) throw new Error("Missing Cloudflare credentials");

  const api = async (path, options) => {
    const response = await request(`https://api.cloudflare.com/client/v4/accounts/${account}/workers/${path}`, {
      headers: { Authorization: `Bearer ${token}`, "Content-Type": "application/json" },
      redirect: "error",
      signal: AbortSignal.timeout(30_000),
      ...options,
    });
    const data = await response.json().catch(() => null);
    if (!response.ok || data?.success !== true) {
      const code = data?.errors?.[0]?.code;
      const reason = Number.isInteger(code) ? `, code ${code}` : "";
      throw new Error(`Cloudflare domain request failed (HTTP ${response.status}${reason})`);
    }
    return data.result;
  };

  const records = await api(`domains?hostname=${hostname}`, { method: "GET" });
  if (!Array.isArray(records)) throw new Error("Invalid Cloudflare domain list");
  if (records.length) {
    const [domain] = records;
    if (records.length === 1 && domain.hostname === hostname && domain.service === worker &&
        (domain.environment ?? "production") === "production" &&
        domain.enabled !== false && !domain.previews_enabled) return;
    throw new Error(`Conflicting Worker domain for ${hostname}`);
  }

  // Wrangler's noninteractive custom_domain deploy sets all three overrides
  // to true. Use its endpoint directly so even a concurrent claim is protected.
  await api(`scripts/${worker}/domains/records`, {
    method: "PUT",
    body: JSON.stringify({
      override_scope: false,
      override_existing_origin: false,
      override_existing_dns_record: false,
      origins: [{ hostname, enabled: true, previews_enabled: false }],
    }),
  });
}

if (import.meta.main) {
  await attachDomain(process.env, fetch);
  console.log(`${hostname} is attached to ${worker}`);
}

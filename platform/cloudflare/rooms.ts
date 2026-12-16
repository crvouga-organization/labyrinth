// The invitation grants play. Only the separate browser cookie grants management.
// https://developer.mozilla.org/en-US/docs/Web/HTTP/Reference/Headers/Set-Cookie
interface Directory {
  TROPHIES: D1Database;
  ROOMS: { getByName(id: string): Pick<Fetcher, "fetch"> };
  BROWSER_ROOMS?: string;
}

// Only the deployment binding selects SQL identifiers. The two Workers
// share D1 but have independent owner cookies and ROOMS namespaces.
const ordinary = { rooms: "rooms", trophies: "trophies", cookie: "__Host-labyrinth" };
const browser = { rooms: "web_rooms", trophies: "web_trophies", cookie: "__Host-labyrinth-web" };
export function directory(env: Directory) {
  if (env.BROWSER_ROOMS === undefined) return ordinary;
  if (env.BROWSER_ROOMS === "isolated") return browser;
  throw new Error("Unknown room directory");
}

const headers = { "Cache-Control": "private, no-store", "X-Content-Type-Options": "nosniff" };
const empty = (status: number) => new Response(null, { status, headers });
const random = (length: number) => Array.from(crypto.getRandomValues(new Uint8Array(length)),
  byte => byte.toString(16).padStart(2, "0")).join("");

export async function lookup(env: Directory, id: string) {
  if (!/^[0-9a-f]{32}$/.test(id)) return null;
  return env.TROPHIES.prepare(`SELECT seed FROM ${directory(env).rooms} WHERE id = ?`)
    .bind(id).first<{ seed: string | null }>();
}

export function validSeed(value: unknown): value is string {
  return typeof value === "string" && /^(0|[1-9][0-9]{0,19})$/.test(value) &&
    BigInt(value) <= 0xffffffffffffffffn;
}

async function roomDetails(request: Request) {
  // Also bound chunked requests with no Content-Length.
  if (!request.body) return null;
  const bytes = new Uint8Array(1024);
  let size = 0;
  for await (const part of request.body) {
    if (size + part.byteLength > bytes.length) return null;
    bytes.set(part, size);
    size += part.byteLength;
  }
  const decoder = new TextDecoder("utf-8", { fatal: true, ignoreBOM: false });
  const value = JSON.parse(decoder.decode(bytes.subarray(0, size)));
  if (typeof value?.name !== "string") return null;
  const name = value.name.trim();
  if (!name || [...name].length > 48 || /\p{Cc}/u.test(name)) return null;
  const seed: unknown = value.seed;
  if (seed !== undefined && !validSeed(seed)) return null;
  return { name, seed };
}

export async function manage(request: Request, env: Directory, path: string): Promise<Response> {
  const url = new URL(request.url);
  const remove = /^\/api\/rooms\/([a-f0-9]{32})$/.exec(path);
  if (url.search || (!remove && path !== "/api/rooms")) return empty(404);
  const method = request.method;
  if (remove ? method !== "DELETE" : method !== "GET" && method !== "POST") return empty(405);
  const site = request.headers.get("Sec-Fetch-Site");
  if (site && site !== "same-origin" && site !== "none") return empty(403);
  const origin = request.headers.get("Origin");
  if ((method !== "GET" || (env.BROWSER_ROOMS && origin !== null)) && origin !== url.origin) return empty(403);

  const { rooms, cookie } = directory(env);
  const tokenPattern = new RegExp(`(?:^|;\\s*)${cookie}=([a-f0-9]{64})(?:;|$)`);
  const existing = request.headers.get("Cookie")?.match(tokenPattern)?.[1];
  if (remove && !existing) return empty(404);
  // Refuse an orphaned save if the browser did not retain the lobby cookie.
  if (method === "POST" && !existing) return empty(409);
  const token = existing ?? random(32);
  const owner = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(token));
  const reply = (data: unknown, status = 200) => Response.json(data, {
    status,
    headers: { ...headers, "Set-Cookie": cookie + "=" + token +
      "; Path=/; HttpOnly; Secure; SameSite=Lax; Max-Age=34560000" },
  });

  const db = env.TROPHIES;
  if (remove) {
    const id = remove[1];
    const match = await db.prepare(`SELECT 1 FROM ${rooms} WHERE id = ? AND owner = ?`).bind(id, owner).first();
    if (!match) return empty(404);
    // The DO fences old writers first. A partial failure leaves the owner
    // able to retry the same deletion without resurrecting a checkpoint.
    const result = await env.ROOMS.getByName(id).fetch("http://room/delete", { method: "DELETE" });
    if (!result.ok) return empty(503);
    await db.prepare(`DELETE FROM ${rooms} WHERE id = ? AND owner = ?`).bind(id, owner).run();
    return empty(204);
  }
  if (method === "GET") {
    if (!existing) return reply({ rooms: [] });
    const { results } = await db.prepare(
      `SELECT id, name, created_at AS createdAt, seed FROM ${rooms} WHERE owner = ? ORDER BY created_at DESC, rowid DESC`,
    ).bind(owner).all<{ id: string; name: string; createdAt: number; seed: string | null }>();
    return reply({ rooms: results.map(({ seed, ...room }) => seed === null ? room : { ...room, seed }) });
  }
  if (request.headers.get("Content-Type")?.split(";")[0].trim().toLowerCase() !== "application/json") {
    return empty(415);
  }
  const details = await roomDetails(request).catch(() => null);
  if (!details) return empty(400);
  const { name, seed } = details;
  const id = random(16);
  const createdAt = Date.now();
  await db.prepare(`INSERT INTO ${rooms} (id, owner, name, created_at, seed) VALUES (?, ?, ?, ?, ?)`)
    .bind(id, owner, name, createdAt, seed ?? null).run();
  return reply({ id, name, createdAt, seed }, 201);
}

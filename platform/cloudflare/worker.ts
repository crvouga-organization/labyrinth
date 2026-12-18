import { DurableObject, WorkerEntrypoint } from "cloudflare:workers";
import { directory, lookup, manage, validSeed } from "./rooms.js";
import { Chart } from "./chart.js";
import { player } from "./web.js";

interface Env {
  ASSETS?: Fetcher;
  ROOMS: DurableObjectNamespace<Room>;
  TROPHIES: D1Database;
  LABYRINTH_ROOM?: string;
  CREATIONS: RateLimit;
}

declare global {
  namespace Cloudflare {
    interface GlobalProps { mainModule: typeof import("./worker") }
  }
}

const upgrade = { headers: { Upgrade: "websocket" } };
const maxSaveBytes = 1024 * 1024;
const idleMs = 60_000;
// A bundled room can accept its first connection after the separate
// 12 s performance target. Keep that join alive through a cold launch.
const bundledPortWaitMs = 30_000;
const seededPortWaitMs = 120_000;
const seedHeader = "X-Labyrinth-Seed";
const tierHeader = "X-Labyrinth-Tier";
const status = (code: number) => new Response(null, { status: code });

// /play is the public browser directory. Unprefixed paths serve the original
// named room and private validation clients.
function playPath(pathname: string) {
  if (pathname === "/play") return "/";
  if (pathname.startsWith("/play/")) return pathname.slice("/play".length);
  return null;
}

// Private HTTP can also be chunked. Reject a short declared body and stop at
// the first byte beyond the limit, before buffering an entire request.
async function bounded(request: Request, limit: number, overflow: number) {
  const header = request.headers.get("Content-Length");
  if (header !== null && !/^(0|[1-9][0-9]*)$/.test(header)) return status(400);
  const length = header === null ? limit : Number(header);
  if (length > limit) return status(overflow);
  if (!request.body) return status(400);
  const bytes = new Uint8Array(length);
  let at = 0;
  for await (const chunk of request.body) {
    if (chunk.byteLength > length - at) return status(overflow);
    bytes.set(chunk, at);
    at += chunk.byteLength;
  }
  if (header !== null && at !== length) return status(400);
  return at === length ? bytes.buffer : bytes.buffer.slice(0, at);
}

function generationOf(save: ArrayBuffer) {
  if (save.byteLength <= 8 || save.byteLength > maxSaveBytes) return 0;
  const generation = Number(new DataView(save).getBigUint64(0, true));
  return Number.isSafeInteger(generation) ? generation : 0;
}

// Static /play files can also reach the Worker. Only the published shell,
// the door into the player, and the files the staged Unity player itself requests (its loader
// and the streaming indexes and ingredients, under the package digest) are
// eligible. The large compressed parts go through player() instead.
// A guessed name must not touch the asset binding.
// Keep cookies and upgrade headers away from the store, including on a recheck.
const shell = /^\/(?:|index\.html|play\.(?:js|css)|rooms\/(?:|index\.html|lobby\.js|invites\.js|style\.css|village\.webp))$/;
const packaged = /^\/[a-f0-9]{64}\/(?:Build\/[A-Za-z0-9_-]{1,64}\.loader\.js|StreamingAssets\/(?:Labyrinth\/islands\.index|Ingredients\/(?:ingredients\.index|[a-f0-9]{64}\.ingredient)))$/;
function browserAsset(request: Request, path: string, assets?: Fetcher) {
  if (!assets || !(shell.test(path) || packaged.test(path))) return status(404);
  if (request.method !== "GET" && request.method !== "HEAD") return status(405);
  const headers = new Headers();
  for (const name of ["If-None-Match", "If-Modified-Since", "Range", "If-Range"]) {
    const value = request.headers.get(name);
    if (value !== null) headers.set(name, value);
  }
  return assets.fetch(request.url, { method: request.method, headers });
}

async function join(request: Request, env: Env, id: string, url: URL, play: boolean) {
  const origin = request.headers.get("Origin");
  if (play && origin !== url.origin) return status(403);
  // Only an unprefixed join can open the named expedition. Browser joins
  // must identify a room that already exists in the /play directory.
  const entry = !play && id === env.LABYRINTH_ROOM ? { seed: null } : await lookup(env, id, play);
  if (!entry) return status(404);
  if (request.method !== "GET") return status(405);
  if (origin && origin !== url.origin) return status(403);
  if (request.headers.get("Upgrade")?.toLowerCase() !== "websocket") return status(426);
  // Never forward incoming headers or allow an invitation to choose a world.
  const headers = new Headers(upgrade.headers);
  if (entry.seed !== null) headers.set(seedHeader, entry.seed);
  headers.set(tierHeader, play ? "basic" : "lite");
  return env.ROOMS.getByName(id).fetch("http://room/join", { headers, signal: request.signal });
}

export default {
  async fetch(request, env) {
    const url = new URL(request.url);
    if (url.search) return status(404);
    const stripped = playPath(url.pathname);
    const play = stripped !== null;
    const path = stripped ?? url.pathname;
    if (path === "/api/rooms" || path.startsWith("/api/rooms/")) {
      if (request.method === "POST") {
        const key = request.headers.get("CF-Connecting-IP");
        if (key && !(await env.CREATIONS.limit({ key })).success) return status(429);
      }
      return manage(request, env, path, play);
    }
    const room = (play ? /^\/rooms\/([a-f0-9]{32})\/join$/ : /^\/rooms\/([a-z0-9_-]{1,32})\/join$/).exec(path);
    if (room) return join(request, env, room[1], url, play);
    if (play && !path.endsWith(".gz")) return browserAsset(request, path, env.ASSETS);
    if (play) return player(request, url.pathname, env.ASSETS);
    return status(404);
  },
} satisfies ExportedHandler<Env>;

// Only the Container's outbound intercept gets this binding. Neither the URL
// nor client-supplied headers select the room or the writer's lifetime.
type Writer = { id: string; epoch: number };
export class Store extends WorkerEntrypoint<Env, Writer> {
  fetch(request: Request): Response | Promise<Response> {
    if (new URL(request.url).origin !== "http://store.internal") return status(403);
    const { id, epoch } = this.ctx.props;
    const room = this.env.ROOMS.get(this.env.ROOMS.idFromString(id));
    return room.control(epoch, request.method === "GET" ? new Request(request.url) : request);
  }
}

export class Room extends DurableObject<Env> {
  protected readonly container = this.ctx.container!;
  private readonly sql = this.ctx.storage.sql;
  private readonly chart = new Chart(this.sql);
  private starting?: Set<(ready: boolean) => void>;
  private readonly connections = new Map<string, () => void>();

  constructor(ctx: DurableObjectState, env: Env) {
    super(ctx, env);
    // Ordinary (non-hibernating) socket pairs cannot survive object restart.
    this.sql.exec("CREATE TABLE IF NOT EXISTS seats (id TEXT PRIMARY KEY)");
    this.sql.exec("DELETE FROM seats");
    this.sql.exec(`CREATE TABLE IF NOT EXISTS state (
      id INTEGER PRIMARY KEY, epoch INTEGER, generation INTEGER, save BLOB, browser INTEGER)`);
    // Rooms created before this column keep their row. A second start finds it.
    try {
      this.sql.exec("ALTER TABLE state ADD COLUMN browser INTEGER");
    } catch (error) {
      if (!String(error).includes("duplicate column")) throw error;
    }
    this.sql.exec("INSERT OR IGNORE INTO state (id, epoch, generation, save) VALUES (1, 0, 0, NULL)");
    // A DO can restart independently of its container and loses this setting.
    if (this.container?.running) {
      void ctx.blockConcurrencyWhile(() => this.container.setInactivityTimeout(idleMs));
    }
  }

  private notePlay(play: boolean) {
    this.sql.exec("UPDATE state SET browser = ? WHERE browser IS NULL", play ? 1 : 0);
  }

  private ledger() {
    const { browser } = this.sql.exec<{ browser: number | null }>("SELECT browser FROM state").one();
    return directory(browser === 1);
  }

  private async start(seed: string | null, tier: "basic" | "lite") {
    const { epoch } = this.sql.exec<{ epoch: number }>(
      "UPDATE state SET epoch = epoch + 1 RETURNING epoch",
    ).one();
    const store = this.ctx.exports.Store({ props: { id: this.ctx.id.toString(), epoch } });
    await this.container.interceptOutboundHttp("store.internal", store);
    if (this.deleted() || !this.starting?.size) return;
    this.container.start({
      image: this.container.images.server,
      instance: tier,
      enableInternet: false,
      env: {
        LABYRINTH_STORE: "http://store.internal",
        ...(seed === null ? {} : { LABYRINTH_SEED: seed }),
      },
    });
    await this.container.setInactivityTimeout(idleMs);
  }

  // Share one launch, but retain only live waiters. A slow intercept cannot
  // hold a guest's seat past its deadline or cancel another guest's startup.
  private waitForStart(seed: string | null, pending: AbortSignal, deadline: number, tier: "basic" | "lite") {
    if (!this.starting) {
      const group = this.starting = new Set<(ready: boolean) => void>();
      const finish = (ready: boolean) => {
        this.starting = undefined;
        for (const notify of group) notify(ready);
      };
      void this.start(seed, tier).then(() => finish(true), () => finish(false));
    }
    const group = this.starting;
    return new Promise<boolean>(resolve => {
      const notify = (ready: boolean) => {
        clearTimeout(timer);
        pending.removeEventListener("abort", cancel);
        group.delete(notify);
        resolve(ready);
      };
      const cancel = () => notify(false);
      const timer = setTimeout(cancel, Math.max(0, deadline - Date.now()));
      group.add(notify);
      pending.addEventListener("abort", cancel, { once: true });
    });
  }

  private async openSocket(seed: string | null, pending: AbortSignal, tier: "basic" | "lite") {
    // The previous listener may still be reported as running at the instant
    // its idle exit begins. A waiting group may start one new writer only.
    const observed = this.starting ? null : this.epoch();
    const deadline = Date.now() + (seed === null ? bundledPortWaitMs : seededPortWaitMs);
    let interval = 200;
    let last = "no listener";
    while (!pending.aborted && Date.now() < deadline) {
      if (this.starting || !this.container.running) {
        if (!this.starting && observed !== this.epoch()) break;
        if (!await this.waitForStart(seed, pending, deadline, tier)) return null;
      }
      if (pending.aborted) return null;
      const remaining = deadline - Date.now();
      if (!this.container.running || remaining <= 0) break;
      // A fetch signal stays attached to the upgraded socket. Cancel the timer
      // once the HTTP handshake completes so it cannot disconnect a player.
      const controller = new AbortController();
      const abort = () => controller.abort();
      pending.addEventListener("abort", abort, { once: true });
      const timer = setTimeout(abort, Math.min(2000, remaining));
      try {
        const response = await this.container.getTcpPort(8080).fetch("http://server/room", {
          ...upgrade, signal: controller.signal,
        });
        if (response.webSocket) return response.webSocket;
        await response.body?.cancel();
        last = `port HTTP ${response.status}`;
        if (response.status !== 502 && response.status !== 503) break;
      } catch (error) {
        last = String(error);
      } finally {
        clearTimeout(timer);
        pending.removeEventListener("abort", abort);
      }
      if (pending.aborted) return null;
      const pause = Math.min(interval, deadline - Date.now());
      if (pause <= 0) break;
      await scheduler.wait(pause, { signal: pending });
      interval = Math.min(seed === null ? 1000 : 2000, interval * 2);
    }
    console.warn("Authority unavailable", this.container.running, last);
    return null;
  }

  private empty() {
    return !this.sql.exec("SELECT 1 FROM seats LIMIT 1").toArray().length;
  }

  // Inactivity is counted from object eviction. Bound the actual time without
  // players even if the object stays in memory or receives another request.
  async alarm() {
    await this.ctx.blockConcurrencyWhile(async () => {
      if (this.empty() && this.container.running) await this.container.destroy();
    });
  }

  private epoch() {
    return this.sql.exec<{ epoch: number }>("SELECT epoch FROM state").one().epoch;
  }

  private deleted() {
    return this.epoch() === -1;
  }

  // Only the owner-checked API can reach this internal request. A tombstone
  // fences stale lookups, delayed writes and pending upgrades across eviction.
  private async erase() {
    this.ctx.storage.transactionSync(() => {
      this.sql.exec("UPDATE state SET epoch = -1, generation = 0, save = NULL");
      this.chart.clear();
    });
    for (const close of this.connections.values()) close();
    this.sql.exec("DELETE FROM seats");
    await this.ctx.storage.deleteAlarm();
    if (this.container.running) await this.container.destroy();
    return status(204);
  }

  async fetch(request: Request) {
    const path = new URL(request.url).pathname;
    if (request.method === "DELETE" && path === "/delete") return this.erase();
    if (path !== "/join" || this.deleted()) return status(404);
    if (request.signal.aborted) return status(503);
    const seed = request.headers.get(seedHeader);
    if ((seed !== null && !validSeed(seed)) || !this.chart.admit(seed)) return status(409);
    const tier = request.headers.get(tierHeader) === "basic" ? "basic" : "lite";
    this.notePlay(tier === "basic");
    const id = crypto.randomUUID();
    const seat = this.sql.exec(
      "INSERT INTO seats SELECT ? WHERE (SELECT count(*) FROM seats) < 4", id,
    );
    if (!seat.rowsWritten) return status(409);
    const release = () => {
      this.connections.delete(id);
      if (!this.sql.exec("DELETE FROM seats WHERE id = ?", id).rowsWritten) return;
      if (!this.deleted() && this.empty()) this.ctx.waitUntil(this.ctx.storage.setAlarm(Date.now() + idleMs));
    };
    // Only this pending guest owns the reservation. Startup is shared,
    // and an established relay owns its own close and error handling.
    request.signal.addEventListener("abort", release, { once: true });
    try {
      const server = await this.openSocket(seed, request.signal, tier);
      if (server) {
        const { response, close } = relay(server, release);
        if (this.deleted() || request.signal.aborted) {
          close();
          return status(request.signal.aborted ? 503 : 404);
        }
        this.connections.set(id, close);
        return response;
      }
    } catch (error) {
      if (!request.signal.aborted) console.error("Authority launch failed", String(error));
    } finally {
      request.signal.removeEventListener("abort", release);
    }
    release();
    return status(503);
  }

  async control(epoch: number, request: Request): Promise<Response> {
    const path = new URL(request.url).pathname;
    const current = () => epoch > 0 && this.container.running && this.epoch() === epoch;
    if (!current()) return status(409);
    if (path === "/chart" && request.method === "GET") return this.chart.read(current);
    if (path === "/chart" && request.method === "PUT") return this.chart.write(epoch, request, current);
    if (path === "/checkpoint" && request.method === "GET") {
      const { generation, save } = this.sql.exec<{ generation: number; save: ArrayBuffer | null }>(
        "SELECT generation, save FROM state",
      ).one();
      if (save === null) return status(generation === 0 ? 204 : 500);
      if (generation < 1 || generationOf(save) !== generation || this.chart.pending()) return status(500);
      return new Response(save, {
        headers: { "Content-Type": "application/octet-stream", "Content-Length": String(save.byteLength) },
      });
    }
    if (path === "/checkpoint" && request.method === "PUT") {
      if (this.chart.pending()) return status(409);
      const save = await bounded(request, maxSaveBytes, 413);
      if (save instanceof Response) return save;
      const generation = generationOf(save);
      if (!generation) return status(400);
      // Check the writer again after awaiting the body. Equal generations may
      // acknowledge a lost response only when the full bytes match.
      if (!current()) return status(409);
      const write = this.sql.exec(
        "UPDATE state SET generation = ?, save = ? WHERE generation < ?",
        generation, save, generation,
      );
      if (write.rowsWritten) return status(204);
      const { same } = this.sql.exec(
        "SELECT generation = ? AND save = ? AS same FROM state", generation, save,
      ).one();
      return status(same ? 204 : 409);
    }
    const claim = /^\/claim\/(0|[1-9][0-9]{0,9})$/.exec(path);
    if (!claim || request.method !== "POST") return status(404);
    const run = Number(claim[1]);
    if (run > 0xffffffff) return status(400);
    const ticket = await bounded(request, 16, 400);
    if (ticket instanceof Response) return ticket;
    if (ticket.byteLength !== 16 || !new Uint8Array(ticket).some(Boolean)) return status(400);
    const player = await crypto.subtle.digest("SHA-256", ticket);
    if (!current()) return status(409);
    await this.env.TROPHIES.prepare(
      `INSERT INTO ${this.ledger().trophies} (room, run, player) VALUES (?, ?, ?) ON CONFLICT DO NOTHING`,
    ).bind(this.ctx.id.toString(), run, player).run();
    return status(204);
  }
}

function relay(server: WebSocket, release: () => void) {
  const { 0: client, 1: edge } = new WebSocketPair();
  let closed = false;
  const close = (code: number) => {
    if (closed) return;
    closed = true;
    release();
    edge.close(code);
    server.close(code);
  };
  for (const [from, to] of [[edge, server], [server, edge]]) {
    from.binaryType = "arraybuffer";
    from.addEventListener("close", () => close(1000));
    from.addEventListener("error", () => close(1011));
    from.addEventListener("message", ({ data }) => {
      if (!(data instanceof ArrayBuffer)) return close(1003);
      if (from === edge && data.byteLength > 256) return close(1009);
      try { to.send(data); } catch { close(1011); }
    });
    from.accept();
  }
  return { response: new Response(null, { status: 101, webSocket: client }), close: () => close(1000) };
}

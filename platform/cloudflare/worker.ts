import { DurableObject, WorkerEntrypoint } from "cloudflare:workers";
import { lookup, manage, validSeed } from "./rooms.js";
import { Chart } from "./chart.js";

interface Env {
  ROOMS: DurableObjectNamespace<Room>;
  TROPHIES: D1Database;
  LABYRINTH_ROOM: string;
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
const portWaitMs = 12_000;
const seededPortWaitMs = 120_000;
const seedHeader = "X-Labyrinth-Seed";
const status = (code: number) => new Response(null, { status: code });

export default {
  async fetch(request, env) {
    const url = new URL(request.url);
    if (url.search) return status(404);
    if (url.pathname === "/api/rooms" || url.pathname.startsWith("/api/rooms/")) {
      if (request.method === "POST") {
        const key = request.headers.get("CF-Connecting-IP");
        if (key && !(await env.CREATIONS.limit({ key })).success) return status(429);
      }
      return manage(request, env);
    }
    // Invitations can select an existing room, never allocate arbitrary Containers.
    // Preserve the original named expedition and its checkpoints.
    const room = /^\/rooms\/([a-z0-9_-]{1,32})\/join$/.exec(url.pathname);
    if (!room) return status(404);
    const entry = room[1] === env.LABYRINTH_ROOM ? { seed: null } : await lookup(env.TROPHIES, room[1]);
    if (!entry) return status(404);
    if (request.method !== "GET") return status(405);
    const origin = request.headers.get("Origin");
    if (origin && origin !== url.origin) return status(403);
    if (request.headers.get("Upgrade")?.toLowerCase() !== "websocket") return status(426);
    // Never forward incoming headers or allow an invitation to choose a world.
    const headers = new Headers(upgrade.headers);
    if (entry.seed !== null) headers.set(seedHeader, entry.seed);
    return env.ROOMS.getByName(room[1]).fetch("http://room/join", { headers });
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
  private starting?: Promise<void>;
  private readonly connections = new Map<string, () => void>();

  constructor(ctx: DurableObjectState, env: Env) {
    super(ctx, env);
    // Ordinary (non-hibernating) socket pairs cannot survive object restart.
    this.sql.exec("CREATE TABLE IF NOT EXISTS seats (id TEXT PRIMARY KEY)");
    this.sql.exec("DELETE FROM seats");
    this.sql.exec(`CREATE TABLE IF NOT EXISTS state (
      id INTEGER PRIMARY KEY, epoch INTEGER, generation INTEGER, save BLOB)`);
    this.sql.exec("INSERT OR IGNORE INTO state VALUES (1, 0, 0, NULL)");
    // A DO can restart independently of its container and loses this setting.
    if (this.container?.running) {
      void ctx.blockConcurrencyWhile(() => this.container.setInactivityTimeout(idleMs));
    }
  }

  private async start(seed: string | null) {
    const { epoch } = this.sql.exec<{ epoch: number }>(
      "UPDATE state SET epoch = epoch + 1 RETURNING epoch",
    ).one();
    const store = this.ctx.exports.Store({ props: { id: this.ctx.id.toString(), epoch } });
    await this.container.interceptOutboundHttp("store.internal", store);
    if (this.deleted()) return;
    this.container.start({
      image: this.container.images.server,
      instance: "lite",
      enableInternet: false,
      env: {
        LABYRINTH_STORE: "http://store.internal",
        ...(seed === null ? {} : { LABYRINTH_SEED: seed }),
      },
    });
    await this.container.setInactivityTimeout(idleMs);
  }

  private async openSocket(seed: string | null) {
    if (!this.container.running) {
      this.starting ??= this.start(seed).finally(() => { this.starting = undefined; });
    }
    await this.starting;
    // Let Rust restore before the first upgrade. Keep incoming store RPCs unblocked.
    const port = this.container.getTcpPort(8080);
    const deadline = Date.now() + (seed === null ? portWaitMs : seededPortWaitMs);
    let interval = 200;
    let last = "no listener";
    while (this.container.running && Date.now() < deadline) {
      // A fetch signal stays attached to the upgraded socket. Cancel the timer
      // once the HTTP handshake completes so it cannot disconnect a player.
      const controller = new AbortController();
      const timer = setTimeout(() => controller.abort(), 2000);
      try {
        const response = await port.fetch("http://server/room", {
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
      }
      await scheduler.wait(interval);
      if (seed !== null) interval = Math.min(2000, interval * 2);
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

  private deleted() {
    return this.sql.exec("SELECT epoch FROM state").one().epoch === -1;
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
    const seed = request.headers.get(seedHeader);
    if ((seed !== null && !validSeed(seed)) || !this.chart.admit(seed)) return status(409);
    const id = crypto.randomUUID();
    const seat = this.sql.exec(
      "INSERT INTO seats SELECT ? WHERE (SELECT count(*) FROM seats) < 4", id,
    );
    if (!seat.rowsWritten) return status(409);
    const release = () => {
      this.connections.delete(id);
      this.sql.exec("DELETE FROM seats WHERE id = ?", id);
      if (!this.deleted() && this.empty()) this.ctx.waitUntil(this.ctx.storage.setAlarm(Date.now() + idleMs));
    };
    try {
      const server = await this.openSocket(seed);
      if (server) {
        const { response, close } = relay(server, release);
        if (this.deleted()) {
          close();
          return status(404);
        }
        this.connections.set(id, close);
        return response;
      }
    } catch (error) {
      console.error("Authority launch failed", String(error));
    }
    release();
    return status(503);
  }

  async control(epoch: number, request: Request): Promise<Response> {
    const path = new URL(request.url).pathname;
    const current = () => epoch > 0 && this.container.running &&
      this.sql.exec("SELECT epoch FROM state").one().epoch === epoch;
    if (!current()) return status(409);
    if (path === "/chart" && request.method === "GET") return this.chart.read(current);
    if (path === "/chart" && request.method === "PUT") return this.chart.write(epoch, request, current);
    if (path === "/checkpoint" && request.method === "GET") {
      const { save } = this.sql.exec<{ save: ArrayBuffer | null }>("SELECT save FROM state").one();
      console.info("Checkpoint read", save?.byteLength ?? 0);
      return save ? new Response(save) : status(204);
    }
    const size = Number(request.headers.get("Content-Length"));
    if (path === "/checkpoint" && request.method === "PUT") {
      if (this.chart.pending()) return status(409);
      if (size > maxSaveBytes) return status(413);
      const save = await request.arrayBuffer();
      if (save.byteLength > maxSaveBytes) return status(413);
      if (save.byteLength <= 8) return status(400);
      const generation = Number(new DataView(save).getBigUint64(0, true));
      if (!Number.isSafeInteger(generation) || generation < 1) return status(400);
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
    if (run > 0xffffffff || size > 16) return status(400);
    const ticket = await request.arrayBuffer();
    if (ticket.byteLength !== 16 || !new Uint8Array(ticket).some(Boolean)) return status(400);
    const player = await crypto.subtle.digest("SHA-256", ticket);
    if (!current()) return status(409);
    await this.env.TROPHIES.prepare(
      "INSERT INTO trophies (room, run, player) VALUES (?, ?, ?) ON CONFLICT DO NOTHING",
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

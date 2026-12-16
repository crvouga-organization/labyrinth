import { Room } from "./worker.js";
export { default, Store } from "./worker.js";

// Substitute just the Container API in workerd. Keep old intercepts so a
// delayed request from a dead process can be replayed after replacement.
export class LocalRoom extends Room {
  stores = [];
  // Only the local browser fixture has this private launcher binding.
  localProcess(action, signal) {
    return this.env.AUTHORITY.fetch("http://authority/" + action, {
      method: "POST", signal,
      body: JSON.stringify({ id: this.ctx.id.toString(), writer: this.writer, seed: this.seed ?? null }),
    });
  }
  // The private launcher runs before the port fetch. Its binding may
  // still be busy after a tab closes or the readiness probe expires.
  async probe(signal) {
    if (signal.aborted) throw signal.reason;
    let stop;
    const cancelled = new Promise((_, reject) => {
      stop = () => reject(signal.reason);
      signal.addEventListener("abort", stop, { once: true });
    });
    try { return await Promise.race([this.localProcess("start", signal), cancelled]); }
    finally { signal.removeEventListener("abort", stop); }
  }
  container = {
    running: false,
    destroy: async () => {
      this.container.running = false;
      if (this.env.AUTHORITY) await this.localProcess("stop");
    },
    images: { server: "test-image" },
    setInactivityTimeout: async ms => {
      if (!this.container.running || ms !== 60_000) throw new Error("bad idle limit");
      this.timeout = ms;
    },
    interceptOutboundHttp: async (host, store) => {
      if (host !== "store.internal") throw new Error(host);
      this.stores.push(store);
    },
    start: ({ image, env, enableInternet, instance }) => {
      const expected = this.env.BROWSER_ROOMS === "isolated" ? "basic" : "lite";
      if (image !== "test-image" || instance !== expected || env.LABYRINTH_STORE !== "http://store.internal" ||
          enableInternet !== false || this.container.running) throw new Error("bad start");
      this.seed = env.LABYRINTH_SEED;
      if (this.env.AUTHORITY) this.writer = this.ctx.storage.sql.exec("SELECT epoch FROM state").one().epoch - 1;
      this.container.running = true;
    },
    getTcpPort: port => ({
      fetch: async (url, init) => {
        if (port !== 8080 || url !== "http://server/room" || !init.signal || !this.timeout)
          throw new Error("bad readiness probe");
        if (this.warming > 0) {
          this.warming--;
          if (this.warming) throw new Error("connection refused");
          return new Response(null, { status: 503 });
        }
        if (this.fail) {
          this.fail = false;
          return new Response(null, { status: 500 });
        }
        if (this.env.AUTHORITY) {
          const ready = await this.probe(init.signal);
          if (!ready.ok) return ready;
          if (this.env.SERVER === "browser") {
            const localPort = await ready.text();
            if (!/^18[0-9]{3}$/.test(localPort)) return new Response(null, { status: 500 });
            return fetch("http://127.0.0.1:" + localPort + "/room", init);
          }
        }
        if (this.env.SERVER === "hosted") return fetch("http://127.0.0.1:8080/room", init);
        if (this.env.SERVER) throw new Error("Unknown private server");
        const [client, echo] = Object.values(new WebSocketPair());
        echo.binaryType = "arraybuffer";
        echo.accept();
        if (this.authority) this.authority(echo);
        else echo.addEventListener("message", ({ data }) => {
          echo.send(this.largeFrame ? new Uint8Array(32 * 1024 + 32).fill(89) : data);
        });
        return new Response(null, { status: 101, webSocket: client });
      },
    }),
  };

  fetch(request) {
    const url = new URL(request.url);
    if (url.pathname === "/join" || url.pathname === "/delete") return super.fetch(request);
    if (url.pathname === "/expire") {
      return this.alarm().then(() => new Response(String(this.container.running)));
    }
    if (url.pathname === "/warm") {
      this.warming = 2;
      return new Response(null);
    }
    if (url.pathname === "/timeout") return new Response(String(this.timeout));
    if (url.pathname === "/seed") return Response.json(this.seed ?? null);
    if (url.pathname === "/large") {
      this.largeFrame = true;
      return new Response(null);
    }
    // The local launcher loses its JS intercept if the last socket closes
    // and workerd evicts the object. Inspect committed SQLite data without
    // reviving a writer, making a new admission or advancing the simulation.
    if (url.pathname === "/published" && request.method === "GET") {
      const sql = this.ctx.storage.sql;
      const { epoch, generation, save } = sql.exec("SELECT epoch, generation, save FROM state").one();
      const chart = sql.exec("SELECT seed, bytes FROM chart WHERE id = 1").toArray()[0];
      if (epoch < 1 || !save || generation < 1 || !chart?.bytes ||
          generation !== Number(new DataView(save).getBigUint64(0, true))) return new Response(null, { status: 500 });
      const pieces = [save];
      let length = 0;
      for (const { offset, body } of sql.exec("SELECT offset, body FROM chart_parts ORDER BY offset")) {
        if (offset !== length) return new Response(null, { status: 500 });
        pieces.push(body);
        length += body.byteLength;
      }
      if (length !== chart.bytes) return new Response(null, { status: 500 });
      return new Response(new Blob(pieces), { headers: { "X-Seed": chart.seed, "X-Epoch": String(epoch) } });
    }
    if (url.pathname === "/parts") {
      return Response.json(this.ctx.storage.sql.exec(
        "SELECT count(*) AS parts, max(length(body)) AS largest FROM chart_parts",
      ).one());
    }
    if (url.pathname === "/interrupted") {
      // Create a mismatched stream behind the fixture's HTTP transport,
      // which itself refuses to send incorrect Content-Length headers.
      const { epoch } = this.ctx.storage.sql.exec("SELECT epoch FROM state").one();
      return this.control(epoch, new Request("http://store.internal/chart", {
        method: "PUT", body: request.body, headers: { "Content-Length": url.searchParams.get("expected") },
      }));
    }
    if (url.pathname === "/fail") {
      this.fail = true;
      return new Response(null);
    }
    if (url.pathname === "/stop") {
      this.container.running = false;
      this.timeout = undefined;
      return new Response(null);
    }
    if (url.pathname === "/reservations") {
      return new Response(String(this.ctx.storage.sql.exec("SELECT count(*) AS n FROM seats").one().n));
    }
    if (url.pathname === "/starts") return new Response(String(this.stores.length));
    const store = this.stores[Number(url.searchParams.get("writer"))];
    // A rejected upload can close Miniflare's HTTP connection before the
    // test client finishes sending it. Replay those complete bodies here
    // so the test observes the real store's response to the original bytes.
    if (url.pathname === "/chart" && request.method === "PUT" && url.searchParams.has("replay")) {
      return request.arrayBuffer().then(body => store.fetch("http://store.internal/chart", {
        method: "PUT", headers: request.headers, body,
      }));
    }
    return store.fetch("http://store.internal" + url.pathname, request);
  }
}

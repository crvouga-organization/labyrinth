import { Room } from "./worker.js";
export { default, Store } from "./worker.js";

// Substitute just the Container API in workerd. Keep old intercepts so a
// delayed request from a dead process can be replayed after replacement.
export class LocalRoom extends Room {
  stores = [];
  container = {
    running: false,
    destroy: async () => { this.container.running = false; },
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
      if (image !== "test-image" || instance !== "lite" || env.LABYRINTH_STORE !== "http://store.internal" ||
          enableInternet !== false || this.container.running) throw new Error("bad start");
      this.container.running = true;
    },
    getTcpPort: port => ({
      fetch: (url, init) => {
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
        if (this.env.SERVER) {
          // Start the actual Rust process only after the private intercept exists.
          return fetch(this.env.SERVER + "/start")
            .then(r => r.text()).then(server => fetch(server + "/room", init));
        }
        const [client, echo] = Object.values(new WebSocketPair());
        echo.binaryType = "arraybuffer";
        echo.accept();
        echo.addEventListener("message", ({ data }) => echo.send(data));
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
    if (url.pathname === "/fail") {
      this.fail = true;
      return new Response(null);
    }
    if (url.pathname === "/stop") {
      this.container.running = false;
      this.timeout = undefined;
      return new Response(null);
    }
    if (url.pathname === "/starts") return new Response(String(this.stores.length));
    const store = this.stores[Number(url.searchParams.get("writer"))];
    return store.fetch("http://store.internal" + url.pathname, request);
  }
}

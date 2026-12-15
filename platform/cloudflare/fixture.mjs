import { Room } from "./worker.js";
export { default, Store } from "./worker.js";

// Substitute just the Container API in workerd. Keep old intercepts so a
// delayed request from a dead process can be replayed after replacement.
export class LocalRoom extends Room {
  stores = [];
  container = {
    running: false,
    images: { server: "local" },
    interceptOutboundHttp: async (host, store) => {
      if (host !== "store.internal") throw new Error(host);
      this.stores.push(store);
    },
    start: ({ image, env, enableInternet }) => {
      if (image !== "local" || env.LABYRINTH_STORE !== "http://store.internal" ||
          enableInternet !== false || this.container.running) throw new Error("bad start");
      this.container.running = true;
    },
    getTcpPort: port => ({
      fetch: (url, init) => {
        if (port !== 8080 || url !== "http://server/room") throw new Error(url);
        if (this.fail) {
          this.fail = false;
          return new Response(null, { status: 500 });
        }
        if (this.env.SERVER) return fetch(this.env.SERVER + "/room", init);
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
    if (url.pathname === "/join") return super.fetch();
    if (url.pathname === "/fail") {
      this.fail = true;
      return new Response(null);
    }
    if (url.pathname === "/stop") {
      this.container.running = false;
      return new Response(null);
    }
    if (url.pathname === "/starts") return new Response(String(this.stores.length));
    const store = this.stores[Number(url.searchParams.get("writer"))];
    return store.fetch("http://store.internal" + url.pathname, request);
  }
}

import assert from "node:assert/strict";
import { once } from "node:events";
import { mkdtempSync, rmSync } from "node:fs";
import { connect } from "node:net";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { bridge, frontend } from "./web-local.mjs";

// A raw upgrade can exit without ever receiving a handshake. The other
// guests use normal WebSockets through the very same front end.
export async function pendingTab(t, mf, id) {
  const home = mkdtempSync(join(tmpdir(), "tab-"));
  const path = join(home, "relay.sock");
  const tunnel = bridge(path, await mf.ready);
  const server = frontend(path, 0);
  let tab;
  t.after(() => {
    tab?.destroy();
    server.close();
    tunnel.close();
    rmSync(home, { recursive: true, force: true });
  });
  await Promise.all([once(tunnel, "listening"), once(server, "listening")]);
  const { port } = server.address();
  const host = "127.0.0.1:" + port, route = "/rooms/" + id + "/join";
  tab = connect(port, "127.0.0.1");
  await once(tab, "connect");
  tab.write("GET " + route + " HTTP/1.1\r\nHost: " + host + "\r\nOrigin: http://" + host +
    "\r\nConnection: Upgrade\r\nUpgrade: websocket\r\nSec-WebSocket-Version: 13\r\n" +
    "Sec-WebSocket-Key: " + Buffer.alloc(16).toString("base64") + "\r\n\r\n");
  tab.resume();
  return {
    async cancel(reset = false) {
      assert.ok(!tab.destroyed && !tab.bytesRead, "The tab already left or upgraded before cancellation");
      const closed = once(tab, "close", { signal: AbortSignal.timeout(5000) });
      if (reset) tab.resetAndDestroy();
      else tab.end();
      await closed;
      assert.equal(tab.bytesRead, 0, "An abandoned tab received a late upgrade");
    },
    async join() {
      const peer = new WebSocket("ws://" + host + route);
      try {
        await once(peer, "open", { signal: AbortSignal.timeout(5000) });
        return peer;
      } catch (error) { peer.close(); throw error; }
    },
  };
}

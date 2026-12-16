// Run beside the unmodified image entrypoint in its loopback-only network.
// Only Node's socket adapter and container host API stand in for workerd.
import assert from "node:assert/strict";
import { once } from "node:events";
import { test } from "node:test";
import { setTimeout as wait } from "node:timers/promises";
import { offline } from "./offline.mjs";
import { privateStore } from "./private-store.mjs";
import { probeCrew } from "./probe.mjs";
import { stagedIdentity } from "./room-probe.mjs";

test("the Linux image admits a crew through the Worker and persists their departure", {
  timeout: 60_000,
}, async t => {
  const identity = stagedIdentity(process.argv[2]);
  const host = offline(t);
  const room = host.room("mill");
  const store = await privateStore((path, init) => room.stores[0].fetch("http://store.internal" + path, init));
  t.after(() => store.close());
  room.container.getTcpPort = port => {
    assert.equal(port, 8080);
    return { async fetch(url, { signal }) {
      assert.equal(url, "http://server/room");
      const socket = new WebSocket("ws://127.0.0.1:8080/room");
      try {
        await once(socket, "open", { signal });
        socket.accept = () => {};
        return { webSocket: socket };
      } catch (error) {
        socket.close();
        throw error;
      }
    } };
  };
  const connect = async () => {
    const response = await host.join("mill");
    assert.equal(response.status, 101);
    response.webSocket.accept();
    return response.webSocket;
  };
  console.log("Private store " + store.origin);
  const guests = await probeCrew(connect, async crew => {
    store.admitted(crew);
    assert.equal((await host.join("mill")).status, 409);
  }, identity);
  const deadline = performance.now() + 5000;
  while (!store.departed(guests)) {
    assert.ok(performance.now() < deadline, "No final checkpoint from the Linux image");
    await wait(25);
  }
  assert.equal(room.stores.length, 1);
  assert.deepEqual(store.calls.slice(0, 2), [["GET", "/checkpoint", 204], ["PUT", "/checkpoint", 204]]);
  assert.ok(store.calls.every(([, path]) => path === "/checkpoint"));
});

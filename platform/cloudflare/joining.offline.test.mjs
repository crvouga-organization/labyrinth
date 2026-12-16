import assert from "node:assert/strict";
import { test } from "node:test";
import { offline } from "./offline.mjs";

for (const seed of [null, "16387963718682120241"]) {
  const kind = seed === null ? "bundled" : "surveyed";
  test(kind + " room waits through a Lite start and releases an expired seat for retry", async t => {
    const host = offline(t);
    const cookie = (await host.api("GET")).headers.get("Set-Cookie").split(";")[0];
    const { id } = await (await host.api("POST", cookie, seed === null ? { name: kind } : { name: kind, seed })).json();
    const room = host.room(id);
    const seats = () => host.sql(id).prepare("SELECT count(*) AS n FROM seats").get().n;
    const port = room.container.getTcpPort(8080);
    const budget = seed === null ? 30_000 : 120_000;
    let now = 0, ready = seed === null ? 21_000 : 96_000, probes = 0;
    t.mock.method(Date, "now", () => now);
    t.mock.method(scheduler, "wait", async ms => { now += ms; });
    t.mock.method(console, "warn", () => {});
    t.mock.method(room.container, "getTcpPort", () => ({
      fetch: (...args) => {
        probes++;
        return now < ready ? new Response(null, { status: 503 }) : port.fetch(...args);
      },
    }));

    const first = await host.join(id);
    assert.equal(first.status, 101);
    assert.equal(room.seed ?? null, seed);
    assert.ok(now >= ready && now <= ready + 2000);
    assert.ok(probes < 60);
    assert.equal(seats(), 1);
    first.webSocket.close();
    await room.alarm();

    now = 0;
    ready = Infinity;
    assert.equal((await host.join(id)).status, 503);
    assert.equal(now, budget);
    assert.equal(seats(), 0);
    ready = now;
    const retry = await host.join(id);
    assert.equal(retry.status, 101);
    assert.equal(room.stores.length, 2);
    retry.webSocket.close();
    assert.equal(seats(), 0);
  });
}

test("each guest can leave or expire while a single writer is starting", async t => {
  const host = offline(t);
  const room = host.room("mill");
  const seats = () => host.sql("mill").prepare("SELECT count(*) AS n FROM seats").get().n;
  const setup = Promise.withResolvers();
  const intercept = room.container.interceptOutboundHttp;
  const launches = t.mock.method(room.container, "interceptOutboundHttp", async (...args) => {
    await setup.promise;
    await intercept(...args);
  });
  t.mock.timers.enable({ apis: ["Date", "setTimeout"] });
  const cancel = new AbortController();
  const abandoned = host.request("/rooms/mill/join", { headers: { Upgrade: "websocket" }, signal: cancel.signal });
  const early = Array.from({ length: 3 }, () => host.join("mill"));
  assert.equal((await host.join("mill")).status, 409);
  cancel.abort();
  assert.equal(seats(), 3);
  t.mock.timers.tick(29_999);
  const late = host.join("mill");
  assert.equal(seats(), 4);
  t.mock.timers.tick(1);
  await new Promise(resolve => setImmediate(resolve));
  assert.equal(seats(), 1);
  for (const reply of await Promise.all([abandoned, ...early])) assert.equal(reply.status, 503);
  const retry = host.join("mill");
  setup.resolve();
  const joined = await Promise.all([late, retry]);
  assert.equal(launches.mock.callCount(), 1);
  assert.equal(room.stores.length, 1);
  t.mock.timers.tick(30_000);
  assert.equal(seats(), 2);
  for (const reply of joined) {
    assert.equal(reply.status, 101);
    reply.webSocket.close();
  }
  assert.equal(seats(), 0);
});

test("a late intercept cannot launch an empty room after the last guest expires", async t => {
  const host = offline(t);
  const room = host.room("mill");
  const setup = Promise.withResolvers();
  const intercept = room.container.interceptOutboundHttp;
  t.mock.method(room.container, "interceptOutboundHttp", async (...args) => {
    await setup.promise;
    await intercept(...args);
  });
  const launches = t.mock.method(room.container, "start");
  t.mock.timers.enable({ apis: ["Date", "setTimeout"] });
  const attempt = host.join("mill");
  t.mock.timers.tick(30_000);
  assert.equal((await attempt).status, 503);
  setup.resolve();
  await new Promise(resolve => setImmediate(resolve));
  assert.equal(launches.mock.callCount(), 0);
  assert.equal(host.sql("mill").prepare("SELECT count(*) AS n FROM seats").get().n, 0);
  const retry = await host.join("mill");
  assert.equal(retry.status, 101);
  assert.equal(launches.mock.callCount(), 1);
  retry.webSocket.close();
});

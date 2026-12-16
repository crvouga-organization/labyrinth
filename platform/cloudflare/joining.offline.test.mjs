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

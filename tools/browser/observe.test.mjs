import assert from "node:assert/strict";
import { resolve } from "node:path";
import test from "node:test";
import { decoderFor, observations } from "./observe.mjs";
import room from "../checks/Fixtures/room-v1.json" with { type: "json" };

test("recordings read the sealed chart with the paired game decoder", () => {
  const binary = "tools/checks/bin/Release/net10.0/Checks.dll";
  assert.equal(decoderFor(), resolve(import.meta.dirname, "../..", binary));
  assert.equal(decoderFor("separate/Source"), resolve("separate/Source", binary));
});

test("one layered chart drains in front of the bounded observation queue", () => {
  const writes = [];
  // Hold every write, including the chart, until the queue is full.
  const input = observations({ write: (data, done) => { writes.push({ data, done }); return false; } });
  const chart = Buffer.alloc(19 * 1024 * 1024);
  const welcome = Buffer.from([1, 2, 3]);
  assert.throws(() => input.frame(welcome), /before chart/);
  assert.throws(() => input.chart(Buffer.alloc(0)), /chart size/);
  assert.throws(() => input.chart({ length: room.host.chartBytes + 1 }), /chart size/);
  input.chart(chart);
  input.frame(welcome);
  assert.equal(writes[0].data.readUInt32LE(), chart.length);
  assert.equal(writes[1].data, chart);
  assert.equal(writes[2].data.readUInt32LE(), welcome.length);
  assert.equal(writes[3].data, welcome);
  assert.throws(() => input.chart(chart), /second chart/);
  input.frame(Buffer.alloc(8 * 1024 * 1024 - welcome.length - 8));
  assert.throws(() => input.frame(welcome), /stalled/);
  assert.equal(writes.length, 6);
  writes[3].done();
  input.frame(welcome);
  assert.throws(() => input.frame(welcome), /stalled/);
  writes[5].done();
  input.frame(welcome);
});

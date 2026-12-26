import assert from "node:assert/strict";
import { resolve } from "node:path";
import test from "node:test";
import { decoderFor, observations, saveSurvey } from "./observe.mjs";
import { clearDeck, outsideAisle } from "./home.mjs";
import { checkWalking } from "./market.mjs";
import room from "../checks/Fixtures/room-v1.json" with { type: "json" };

test("a fall ends the unassisted walk with its cause, separate from a blocked street", () => {
  assert.throws(() => checkWalking({ tick: 42, state: { life: "Down", hit: "fever" } }), /Down on tick 42 from fever/);
  assert.throws(() => checkWalking({ tick: 51, state: { life: "Dead" } }), /Dead on tick 51/);
  checkWalking({ state: { life: "Awake" } });
  checkWalking({ state: null });
});

test("a crew member already beside the anchor need not step through a rail", async () => {
  const trip = { through: [{ x: -1.79, z: .64 }, { x: -1.39, z: 2.42 }],
    ship: { x: .58, z: 4 }, cradle: { x: 1.62, z: 3.05 } };
  const anchor = { x: 1.762, z: 6.423 };
  const last = { state: { players: [{}, anchor, {}, {}] } };
  await clearDeck(null, { seat: 1 }, { first: { trip }, last, until: async (_, check) => assert.ok(check(last)) });
  assert.equal(outsideAisle({ x: .68, z: 5.6 }, trip), false);
  assert.equal(outsideAisle({ x: .9, z: 5.6 }, trip), true);
  const middle = { x: -.405, z: 3.21 };
  assert.equal(outsideAisle(middle, { ...trip, clearance: .2 }), false);
  assert.equal(outsideAisle(anchor, { ...trip, clearance: 3 }), false);
});

test("recordings read the sealed chart with the paired game decoder", () => {
  const binary = "tools/checks/bin/Release/net10.0/Checks.dll";
  assert.equal(decoderFor(), resolve(import.meta.dirname, "../..", binary));
  assert.equal(decoderFor("separate/Source"), resolve("separate/Source", binary));
});

test("the digest in the report describes the exact retained survey", () => {
  const files = new Map();
  const save = (name, body) => files.set(name, Buffer.from(body));
  assert.throws(() => saveSurvey(Buffer.alloc(0), save), /chart size/);
  assert.equal(files.size, 0);
  const digest = saveSurvey(Buffer.from([0, 1, 2, 3]), save);
  assert.deepEqual([...files.keys()], ["survey.chart"]);
  assert.deepEqual(files.get("survey.chart"), Buffer.from([0, 1, 2, 3]));
  assert.equal(digest, "054edec1d0211f624fed0cbca9d4f9400b0e491c43742af2c5b0abebf0c990d8");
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

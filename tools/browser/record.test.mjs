import { test } from "node:test";
import assert from "node:assert/strict";
import { EventEmitter } from "node:events";
import { existsSync, mkdtempSync, readFileSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { coverage, offscreenAudio, record, stereo } from "./record.mjs";

test("the offscreen rig clocks the live graph without selecting a speaker", t => {
  const device = class {
    constructor(options) { Object.assign(this, options); }
  };
  const saved = globalThis.window;
  globalThis.window = { AudioContext: device };
  t.after(() => { if (saved === undefined) delete globalThis.window; else globalThis.window = saved; });
  offscreenAudio();
  const options = Object.freeze({ sampleRate: 48000, latencyHint: "interactive" });
  const output = new window.AudioContext(options);
  assert.ok(output instanceof device);
  assert.deepEqual(output.sinkId, { type: "none" });
  assert.equal(output.sampleRate, 48000);
  assert.equal(output.latencyHint, "interactive");
  assert.deepEqual(new window.AudioContext().sinkId, { type: "none" });
});

test("a requested still uses the first new timestamped picture, without pausing the page", async t => {
  const dir = mkdtempSync(join(tmpdir(), "labyrinth-capture-"));
  t.after(() => rmSync(dir, { recursive: true, force: true }));
  const cdp = new EventEmitter();
  cdp.send = async () => {};
  const emit = (timestamp, label) => cdp.emit("Page.screencastFrame", {
    metadata: { timestamp }, data: Buffer.from(label).toString("base64")
  });
  let send;
  const times = [1000, undefined, { startMs: 0, endMs: 1000, origin: 0, rate: 48000, scheduled: [[0, 1]] }];
  const tap = await record({
    exposeFunction: async (_, fn) => { send = fn; },
    evaluate: async () => times.shift()
  }, cdp, dir);
  send(0, 0, Buffer.alloc(48000 * 4, 1).toString("base64"));
  emit(1, "earlier");
  const pending = tap.still(320);
  emit(undefined, "no time");
  emit(1.375, "wanted");
  emit(1.375, "repeat");
  emit(1.5, "later");
  const { ms, jpeg } = await pending;
  assert.equal(ms, 375);
  assert.equal(jpeg.toString(), "wanted");
  await tap.finish();
  assert.equal(cdp.listenerCount("Page.screencastFrame"), 0);
  const cuts = readFileSync(join(dir, "pictures", "capture.txt"), "utf8");
  assert.deepEqual(cuts.match(/duration .+/g), ["duration 0.375000", "duration 0.125000", "duration 0.500000"]);
});

test("a missed waypoint saves synchronised evidence without claiming a successful run", async t => {
  for (const audio of [true, false]) {
    const dir = mkdtempSync(join(tmpdir(), "labyrinth-missed-"));
    t.after(() => rmSync(dir, { recursive: true, force: true }));
    const cdp = new EventEmitter();
    const events = [];
    cdp.send = async method => events.push(method);
    let send, reads = 0;
    const tap = await record({
      exposeFunction: async (_, fn) => { send = fn; },
      evaluate: async () => {
        if (++reads === 1) return 1000;
        if (reads === 2) return;
        if (!audio) throw new Error("Audio suspended");
        return { startMs: 0, endMs: 500, origin: 0, rate: 48000, scheduled: [[0, .5]] };
      }
    }, cdp, dir, 2);
    for (const timestamp of [1, 1.25]) cdp.emit("Page.screencastFrame", {
      metadata: { timestamp }, data: Buffer.from("picture").toString("base64")
    });
    send(0, 0, Buffer.alloc(24000 * 4, 1).toString("base64"));
    const shots = { pier: { tick: 4133, ms: 250 } };
    await tap.failed(shots);
    const evidence = JSON.parse(readFileSync(join(dir, "failure-capture.json")));
    assert.equal(evidence.failed, true);
    assert.deepEqual(evidence.shots, shots);
    assert.equal(existsSync(join(dir, "report.json")), false);
    assert.equal(existsSync(join(dir, "pictures", "capture.txt")), audio);
    assert.deepEqual(JSON.parse(readFileSync(join(dir, "pictures.json"))).map(f => f.ms), [0, 250]);
    if (audio) {
      assert.equal(evidence.mix.samples, 24000);
      assert.equal(evidence.mix.everyNthFrame, 2);
      assert.deepEqual(await tap.finish(), evidence.mix);
    } else {
      assert.equal(evidence.mix, null);
      await assert.rejects(tap.finish(), /Audio suspended/);
    }
    assert.equal(reads, 3);
    assert.equal(events.filter(method => method === "Page.stopScreencast").length, 1);
    assert.equal(cdp.listenerCount("Page.screencastFrame"), 0);
  }
});

test("when clips overlap only their union covers the context clock", () => {
  const plain = { sourcesWithOffset: 0, maxOffsetMs: 0 };
  assert.deepEqual(coverage([[1.5, 0.5], [0, 1.25], [1, 0.125], [2, 1]], 1, 2),
    { unscheduledMs: 250, longestUnscheduledMs: 250, ...plain });
  assert.deepEqual(coverage([[1, 2, 0.125], [0, 2], [3, 5, 0.5]], 0, 3),
    { unscheduledMs: 0, longestUnscheduledMs: 0, sourcesWithOffset: 1, maxOffsetMs: 125 });
  assert.deepEqual(coverage([], 1, 2), { unscheduledMs: 1000, longestUnscheduledMs: 1000, ...plain });
});

test("a slow context can deliver every scheduled sample and still miss wall time", () => {
  const audio = stereo(() => {});
  audio.push(0, 48_000, Buffer.alloc(4800 * 4));
  const stats = audio.summary({ startMs: 10_000, endMs: 10_550, origin: .95, until: 1.1,
    rate: 48_000, scheduled: [[1, .1]] });
  assert.equal(stats.startMs, 10_050);
  assert.equal(Math.round(stats.contextMs), 100);
  assert.equal(Math.round(stats.contextShortfallMs), 400);
  assert.equal(stats.unscheduledMs, 0);
  assert.equal(stats.shortfallMs, 400);
  assert.equal(stats.durationMismatch, true);
});

test("a browser clock correction does not delete or repeat captured samples", () => {
  const audio = stereo(() => {});
  const block = Buffer.alloc(128 * 4, 1);
  for (const [i, frame] of [0, 0, 256].entries()) audio.push(i * 128, frame, block);
  const stats = audio.summary({ startMs: 0, endMs: 8, origin: 0, rate: 48000, scheduled: [[0, 1]] });
  assert.equal(stats.clockForwardFrames, 128);
  assert.equal(stats.clockBackwardFrames, 128);
  assert.equal(stats.maxClockStepMs, 128000 / 48000);
  assert.equal(stats.shortfallMs, 0);
  assert.equal(stats.samples, 384);
  assert.equal(stats.longestSilentMs, 0);
});

test("many small clock errors are visible even if they cancel by the end", () => {
  const audio = stereo(() => {});
  const block = Buffer.alloc(4800 * 4, 1);
  for (let i = 0; i <= 120; ++i)
    audio.push(i * 4800, 4800 + i * 4800 + 480 * Math.min(i, 120 - i), block);
  const stats = audio.summary({ startMs: 0, endMs: 12200, origin: 0, rate: 48000, scheduled: [[0, 13]] });
  assert.equal(stats.startMs, 100);
  assert.equal(stats.shortfallMs, 0);
  assert.equal(stats.maxClockStepMs, 10);
  assert.equal(stats.maxClockDriftMs, 600);
});

test("a silent run across contiguous packets is distinct from missing frames", () => {
  const blocks = [];
  const audio = stereo(bytes => blocks.push(bytes));
  const left = Buffer.alloc(2400 * 4);
  left.writeInt16LE(32767, 0);
  const right = Buffer.alloc(2400 * 4);
  right.writeInt16LE(-32767, right.length - 2);
  audio.push(0, 0, left);
  audio.push(2400, 2400, right);
  assert.throws(() => audio.push(2400, 2400, right), /repeated/);
  assert.throws(() => audio.push(4801, 4801, right), /Missing/);
  assert.equal(blocks.length, 2);
  const stats = audio.summary({ startMs: 0, endMs: 100, origin: 0, rate: 48000, scheduled: [[0, 0.1]] });
  assert.equal(stats.peak, 1);
  assert.equal(stats.samples, 4800);
  assert.equal(stats.unscheduledMs, 0);
  assert.equal(stats.longestSilentMs, 1000 * 4798 / 48000);
  assert.equal(stats.durationMismatch, false);
});

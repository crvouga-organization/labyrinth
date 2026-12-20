import { test } from "node:test";
import assert from "node:assert/strict";
import { mixTiming, summarize } from "./metrics.mjs";

test("audible samples can still leave large parts of the capture unrecorded", () => {
  assert.deepEqual(mixTiming(39_165, 414_151, 220_920), {
    elapsedMs: 374_986, decodedMs: 220_920, shortfallMs: 154_066, durationMismatch: true
  });
  assert.equal(mixTiming(100, 60_100, 59_940).durationMismatch, false);
  assert.equal(mixTiming(100, 60_100, 61_000).durationMismatch, true);
  assert.throws(() => mixTiming(100, 100, 0), /Invalid audio duration/);
});

test("nearest ranks count actual intervals, with a complete five second window", () => {
  const result = summarize([0, 10, 26, 48, 1000, 5000].map((ms, draws) => ({ ms, draws })));
  assert.equal(result.frames, 5);
  assert.equal(result.fps, 1);
  assert.equal(result.p50Ms, 22);
  assert.equal(result.p95Ms, 4000);
  assert.equal(result.p99Ms, 4000);
  assert.equal(result.drawCallsP50, 3);
  assert.equal(result.overBudget, 3);
  assert.equal(result.stalls, 2);
  assert.deepEqual(result.slowestFiveSeconds, { startMs: 0, frames: 5 });
});

test("short runs cannot establish sustained frame rate", () => {
  assert.throws(() => summarize([]), /No measurable/);
  assert.equal(summarize([{ ms: 0, draws: 2 }, { ms: 16, draws: 3 }]).slowestFiveSeconds, null);
});

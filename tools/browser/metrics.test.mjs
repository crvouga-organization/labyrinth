import { test } from "node:test";
import assert from "node:assert/strict";
import { summarize } from "./metrics.mjs";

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

import { test } from "node:test";
import assert from "node:assert/strict";
import { coverage, stereo } from "./record.mjs";

test("when clips overlap only their union covers the context clock", () => {
  const plain = { sourcesWithOffset: 0, maxOffsetMs: 0 };
  assert.deepEqual(coverage([[1.5, 0.5], [0, 1.25], [1, 0.125], [2, 1]], 1, 2),
    { unscheduledMs: 250, longestUnscheduledMs: 250, ...plain });
  assert.deepEqual(coverage([[1, 2, 0.125], [0, 2], [3, 5, 0.5]], 0, 3),
    { unscheduledMs: 0, longestUnscheduledMs: 0, sourcesWithOffset: 1, maxOffsetMs: 125 });
  assert.deepEqual(coverage([], 1, 2), { unscheduledMs: 1000, longestUnscheduledMs: 1000, ...plain });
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

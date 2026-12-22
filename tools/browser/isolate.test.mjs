import assert from "node:assert/strict";
import { test } from "node:test";
import { block, compareTurns } from "./isolate.mjs";

test("a faster version is found although the machine slows throughout the run", () => {
  const names = ["original", "same", "fast"], rows = [], turns = [];
  let ms = 0;
  for (let turn = 0; turn < 36; ++turn) {
    const arm = [0, 1, 2, 2, 0, 1, 1, 2, 0][turn % 9];
    turns.push({ ms, arm });
    for (let i = 0; i < block; ++i) {
      rows.push({ ms });
      // Frames early in a turn still show the previous version.
      ms += (8 + turn * .02) - (arm === 2 && i > 4 ? 1 : 0);
    }
  }
  const [, same, fast] = compareTurns(rows, { names, turns });
  assert.ok(Math.abs(same.savedMs) < .05, "Drift counted as a saving");
  assert.ok(Math.abs(fast.savedMs - 1) < .05, "Missed the saving");
});

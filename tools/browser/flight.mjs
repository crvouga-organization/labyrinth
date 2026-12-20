import assert from "node:assert/strict";
import { setTimeout as delay } from "node:timers/promises";

export const pages = ["land", "plants", "animals", "ancients", "ruins", "regrowth", "wildlife", "town"];
export const chapterOf = name => /^flight0[1-6]$/.test(name) ? Number(name.at(-1)) : 0;

// Installed only on the private controller page. These notifications are
// outputs of the validation player, never a way to set the lens or the seat.
export function observeReview() {
  const marks = [];
  window.addEventListener("labyrinth-review", ({ detail }) => {
    const [chapter, mark, seconds, x, y, z, yaw, pitch] = detail;
    const ms = performance.now();
    marks.push(chapter ? { ms, chapter, mark, seconds, x, y, z, yaw, pitch }
      : { ms, chapter, mark, regional: !!seconds });
  });
  window.readReview = () => marks;
}

async function observed(page, chapter, mark) {
  const ready = await page.waitForFunction(([chapter, mark]) =>
    window.readReview().find(m => m.chapter === chapter && (m.mark === -2 || m.mark >= mark)),
    [chapter, mark], { timeout: 15_000 });
  try {
    const event = await ready.jsonValue();
    assert.notEqual(event.mark, -2, "Flight rejected. Check for a layered chart and supported subject.");
    assert.equal(event.mark, mark, "Missed a requested camera or atlas marker");
    return event;
  } finally { await ready.dispose(); }
}

export async function prepareFlight(page, chapter, seat) {
  if (!chapter) return seat();
  // Admission has begun. The menu no longer consumes digits and the key
  // edge precedes the first input on deck. Let the player discard the mesh.
  await page.keyboard.down("j");
  try {
    await page.keyboard.down(String(chapter));
    try {
      await seat();
      await observed(page, chapter, -1);
    } finally { await page.keyboard.up(String(chapter)); }
  } finally { await page.keyboard.up("j"); }
}

export async function review(page, peer, chapter, afterVoyage, menuKey, mark, hold = delay, inspect = null) {
  const before = peer.last;
  if (afterVoyage) assert.ok(before.state.won, "Survey detail requires actual stow");
  if (chapter) {
    await menuKey(page, "j");
    for (const second of [0, 6, 12, 18, 24, 29, 32]) {
      await observed(page, chapter, second);
      await mark("flight0" + chapter + "-" + String(second).padStart(2, "0"));
    }
    await hold(500);
  } else {
    await page.keyboard.down("Shift");
    try { await menuKey(page, "i"); }
    finally { await page.keyboard.up("Shift"); }
    for (const [i, name] of pages.entries()) {
      if (i) await menuKey(page, String(i + 1));
      const seen = await observed(page, 0, i);
      assert.equal(seen.regional, !afterVoyage && i >= 3, "Unexpected hosted survey detail on " + name);
      await mark("atlas-" + (i + 1) + "-" + name);
      await hold(2000);
    }
    if (inspect) await inspect();
  }
  for (const sample of peer.samples.values()) {
    if (sample.tick <= before.tick) continue;
    for (const key of ["x", "z", "yaw", "pitch", "run", "phase", "selected"])
      assert.equal(sample[key], before[key], "Review changed the sailor's " + key + " at tick " + sample.tick);
  }
  assert.ok(peer.last.ack > before.ack, "Room stopped advancing during review");
  return page.evaluate(() => window.readReview());
}

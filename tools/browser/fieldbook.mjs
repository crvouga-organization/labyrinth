import assert from "node:assert/strict";
import { execFile } from "node:child_process";
import { pages } from "./flight.mjs";

const width = 1280, height = 720;

// Read the recorder's next picture while filming. A synchronous PNG capture
// on the same browser can stall the Web player long enough to drain audio.
export function pixels(buffer) {
  const size = width * height * 3;
  return new Promise((resolve, reject) => {
    const child = execFile("ffmpeg", ["-loglevel", "error", "-threads", "1", "-i", "-",
      "-threads", "1", "-frames:v", "1", "-f", "rawvideo", "-pix_fmt", "rgb24", "-"],
      { maxBuffer: size, encoding: "buffer" }, (error, frame) => {
        if (error) return reject(error);
        if (frame.length !== size) return reject(Error("Fieldbook requires 1280x720 at 1x"));
        resolve((x, y) => frame.readUIntBE((width * y + x) * 3, 3));
      });
    child.stdin.on("error", reject);
    child.stdin.end(buffer);
  });
}

// JPEG changes colour at edges and around type. Require a patch of
// matching ink to tolerate a few noisy pixels.
function near(a, b, radius = 12) {
  return Math.abs((a & 255) - (b & 255)) <= radius &&
    Math.abs(((a >> 8) & 255) - ((b >> 8) & 255)) <= radius &&
    Math.abs((a >> 16) - (b >> 16)) <= radius;
}

export function changed(before, after, x, y, w, h) {
  let count = 0;
  for (let j = y; j < y + h; j++)
    for (let i = x; i < x + w; i++)
      if (!near(before(i, j), after(i, j), 30) && ++count > 80) return true;
  return false;
}

// Only use the swatches and map visible to this player. Legend coordinates
// refer to the 1280x720 review layout. No hidden chart or object positions.
export function pickMapPoint({ pixel, skip, page }) {
  const first = [1, 2, 5, 6].includes(page) ? 270 : 182;
  const count = [8, 6, 6, 6, 7, 6, 6, 7][page];
  const legend = Array.from({ length: count }, (_, i) => {
    const y = first + i * 35, ink = pixel(35, y);
    if (!near(ink, pixel(35, y - 3), 22) || !near(ink, pixel(35, y + 3), 22) ||
        !near(ink, pixel(38, y), 22) || (i >= 2 && near(ink, pixel(24, y), 6)))
      throw Error("Missing survey swatch " + i + " on page " + page);
    return ink;
  });
  if (new Set(legend).size !== count) throw Error("Missing survey legend on page " + page);
  let best = -1, point;
  // Prefer distinct features, then the interior of a recognisable patch.
  for (let y = 167; y < 647; y++) {
    for (let x = 328; x < 808; x++) {
      const ink = pixel(x, y);
      let band = legend.length - 1;
      while (band >= 2 && !near(ink, legend[band])) band--;
      if (band < 2) continue;
      const dx = x - 568, dy = y - 407;
      // A protected 64 m district spans up to 24 px per axis. Two
      // selections inside it legitimately return the identical note.
      if (skip && Math.abs(x - skip.x) < 25 && Math.abs(y - skip.y) < 25) continue;
      let score = band * 16 - (dx * dx + dy * dy) / 128000;
      for (let d = 1; d <= 4; d *= 2) {
        if (near(ink, pixel(x - d, y))) score++;
        if (near(ink, pixel(x + d, y))) score++;
        if (near(ink, pixel(x, y - d))) score++;
        if (near(ink, pixel(x, y + d))) score++;
      }
      if (score > best) { point = { x, y, band, ink }; best = score; }
    }
  }
  if (!point) throw Error("No classified patch on the visible map");
  return point;
}

export async function fieldbook(page, menuKey, mark, hold, picture) {
  const header = await pixels(await picture());
  const sceneOpen = frame => changed(header, frame, 1006, 23, 125, 25);
  const trace = [];
  async function click(x, y) {
    await page.mouse.click(x, y, { delay: 95 });
    await page.mouse.move(860, 122);
    await hold(420);
    return pixels(await picture());
  }
  let previous;
  for (const [i, name] of pages.entries()) {
    await menuKey(page, String(i + 1));
    await hold(240);
    const before = await pixels(await picture());
    const at = pickMapPoint({ pixel: before, skip: previous, page: i });
    console.log("Survey selection", name, at);
    const after = await click(at.x, at.y);
    assert.ok(changed(before, after, 878, 170, 341, 385), "Field notes did not change on " + name);
    await mark("why-" + (i + 1) + "-" + name);
    trace.push({ page: name, ...at });
    previous = at;
    await hold(2400);
  }
  assert.ok(sceneOpen(await click(1072, 39)), "Scene inspection did not open");
  await mark("why-view");
  await hold(1100);
  const hit = { x: 639, y: 530 };
  assert.ok(!sceneOpen(await click(hit.x, hit.y)), "The visible surface returned no note");
  await mark("why-surface");
  await hold(3000);
  trace.push({ scene: true, ...hit });
  return trace;
}

import assert from "node:assert/strict";
import { buyWeapon } from "./hunt-market.mjs";
import { menuKey, moveMouse } from "./sail.mjs";

const distance = (a, b) => Math.hypot(a.x - b.x, a.z - b.z);

export async function face(page, peer, target, pitch = -0.08) {
  const { x, z, yaw, pitch: before } = peer.last;
  const goal = Math.atan2(target.x - x, target.z - z);
  const delta = goal - yaw;
  const dx = Math.round(Math.atan2(Math.sin(delta), Math.cos(delta)) / 0.0024);
  const dy = Math.round((before - pitch) / 0.0024);
  await moveMouse(page, dx, dy);
  await peer.until("turn along the street", s =>
    Math.cos(goal - s.yaw) > 0.99999 && Math.abs(pitch - s.pitch) < 0.004);
}

// A frame can take eight commands. Another frame can pass while waiting
// for its reply. Brake early and use brief taps for the last step.
// A blockage fails the capture. No relocation or substitute route.
export function checkWalking({ state, tick }) {
  if (state?.life === "Down" || state?.life === "Dead")
    throw new Error(`Captain ${state.life} on tick ${tick}` + (state.hit ? " from " + state.hit : ""));
}

export async function walk(page, peer, target, tolerance = 0.58, backwards = false) {
  checkWalking(peer.last);
  const key = backwards ? "s" : "w";
  for (let attempt = 0; attempt < 14 && distance(peer.last, target) > tolerance; ++attempt) {
    const { x, z } = peer.last;
    await face(page, peer, backwards ? { x: 2 * x - target.x, z: 2 * z - target.z } : target);
    const start = peer.last;
    const length = distance(start, target);
    const ahead = s => ((target.x - s.x) * (target.x - start.x) +
      (target.z - s.z) * (target.z - start.z)) / length;
    await page.keyboard.down(key);
    try {
      if (length < 1.25) {
        // Very slow displays may sample both edges of a quick tap at once.
        // Let one repaint pass before releasing on a retry.
        if (tolerance < 0.58) await page.waitForTimeout(length < 0.4 ? 40 : 84);
        else if (attempt >= 2) await page.evaluate(() => new Promise(done => requestAnimationFrame(() => done())));
        else await page.waitForTimeout(65);
      } else await peer.until("walking to the next waypoint", s =>
        s.state?.life === "Down" || s.state?.life === "Dead" || ahead(s) < 0.85 ||
        s.ack - start.ack > 45 + 10 * length, 30_000 + 2500 * length);
    } finally { await page.keyboard.up(key); }
    const ack = peer.last.ack;
    await peer.until("stopped walking", s => s.ack > ack + 8);
    checkWalking(peer.last);
    console.log("Walked %s m, missed waypoint by %s m",
      distance(start, peer.last).toFixed(2), distance(peer.last, target).toFixed(2));
  }
  assert.ok(distance(peer.last, target) <= tolerance, "Obstructed walking to " + JSON.stringify(target));
}

export async function visitMarket(page, peer, snap, watch) {
  const hunt = peer.first.huntMarket != null;
  const { path, seller, spot } = hunt ? peer.first.huntCourse : peer.first.course;
  // A diagonal on the quarter-metre street grid can have as little
  // as .25 / sqrt(2) to spare beside a steep bank.
  for (const target of path) await walk(page, peer, target, hunt ? .17 : .58);
  await face(page, peer, seller, -0.23);
  const turned = peer.last.ack;
  await peer.until("provisions", s => s.ack > turned + 16 && (hunt
    ? s.huntMarket.hint === "Talk" && s.huntMarket.target === spot
    : s.offer === "Buy"));
  await snap("counter");
  if (watch) {
    const start = performance.now();
    let tick = peer.last.tick;
    for (let minute = 1; minute <= 5; ++minute) {
      await page.waitForTimeout(Math.max(0, start + minute * 60_000 - performance.now()));
      assert.ok(peer.last.tick > tick, "Village clock stopped");
      tick = peer.last.tick;
      await snap("minute-" + minute);
    }
    return;
  }
  if (hunt) return buyWeapon(peer, key => menuKey(page, key), snap);
  await menuKey(page, "4");
  await peer.until("local work", s => s.selected === 3 && s.offer === "Talk");
  await snap("work");
  await menuKey(page, "e");
  await peer.until("accepted commission", s => s.job === 1 && s.offer === "Working");
  await snap("accepted");
  const purse = peer.last.purse;
  await menuKey(page, "2");
  await peer.until("spear offer", s => s.selected === 1 && s.offer === "BuySpear");
  const price = peer.last.price;
  assert.ok(price > 0 && price <= purse, "Invalid price for a new sailor");
  await snap("hire");
  await menuKey(page, "e");
  await peer.until("paid hire", s => s.gear === 1 && s.offer === "Equipped" && s.job === 1);
  assert.equal(peer.last.purse, purse - price, "Charge disagrees with the confirmed quote");
  await snap("equipped");
  console.log("Accepted work and hired a spear for %d coins", purse - peer.last.purse);
}

// Stay on the published road, enter through the opening and approach
// the ballast on foot. A collision is a failed study, even late in the walk.
export async function visitRuins(page, peer, snap) {
  const { country, inside, court, ballast, pan, gate } = peer.first.course;
  const street = peer.first.huntCourse?.street ?? peer.first.course.street;
  for (const target of street)
    await walk(page, peer, target, peer.first.huntCourse ? .17 : .58);
  await face(page, peer, country[0]);
  await snap("outskirts");
  const lengths = country.map((target, i) => distance(i ? country[i - 1] : peer.last, target));
  let halfway = lengths.reduce((sum, length) => sum + length, 0) / 2;
  for (const [i, target] of country.entries()) {
    await walk(page, peer, target);
    halfway -= lengths[i];
    if (halfway <= 0 && halfway + lengths[i] > 0) {
      await face(page, peer, country[i + 1] ?? inside);
      await snap("country");
    }
  }
  await face(page, peer, inside);
  await snap("entrance");
  await walk(page, peer, inside);
  await snap("inside");
  for (const target of court) await walk(page, peer, target);
  await face(page, peer, ballast, -0.28);
  await snap("ballast");
  assert.ok(!peer.last.open && peer.last.toPan > 0.48, "Lock already open or weight moved");
  await face(page, peer, pan, -0.28);
  await page.keyboard.down("w");
  try {
    await peer.until("weight over the pan", s => s.toPan <= 0.48 || s.open, 45_000);
  } finally { await page.keyboard.up("w"); }
  try {
    await peer.until("lock and shortcut open", s => s.open && s.overPan, 20_000);
  } catch (error) {
    await snap("lock-failure");
    throw error;
  }
  await face(page, peer, gate);
  await snap("opened");
}

// Both builds walk to the same point on their common road. A reference
// build can show the old wall tops but cannot certify the new geometry.
export async function approach(page, peer, snap, reference) {
  const { path, street, country, look, pitch, station, beyond } = peer.first.course;
  for (const target of [...path, ...street]) await walk(page, peer, target);
  await snap("outskirts");
  for (const target of country.slice(0, -1)) await walk(page, peer, target);
  await face(page, peer, look, pitch);
  await snap("rise");
  await walk(page, peer, station);
  await face(page, peer, look, pitch);
  await snap("view");
  const { x, z, yaw, sight } = peer.last;
  assert.ok(distance({ x, z }, station) <= 0.58, "Drifted off the survey station");
  console.log("Walking view", { x, z, yaw, sight });
  if (reference) assert.equal(sight, null);
  else assert.ok(sight?.open, "Three distinct courses did not clear the horizon");
  await walk(page, peer, beyond);
  await face(page, peer, look, pitch);
  await snap("beyond");
  return { x, z, yaw, sight, station };
}

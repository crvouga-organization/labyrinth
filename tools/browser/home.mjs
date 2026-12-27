import assert from "node:assert/strict";
import { menuKey } from "./sail.mjs";
import { walk, face } from "./market.mjs";

// Keep the loaded aisle clear, even on a hull where the anchor hand
// already starts beside the rail. Older paired decoders omit the radii.
export function outsideAisle(guest, trip) {
  const through = [...(trip.through ?? []), trip.ship, trip.cradle];
  const clearance = trip.clearance ?? 1.30 + .31;
  for (let i = 1; i < through.length; ++i) {
    const a = through[i - 1], b = through[i];
    const x = b.x - a.x, z = b.z - a.z, dx = guest.x - a.x, dz = guest.z - a.z;
    const t = Math.min(1, Math.max(0, (dx * x + dz * z) / (x * x + z * z || 1)));
    if (Math.hypot(dx - x * t, dz - z * t) < clearance) return false;
  }
  return true;
}

export async function clearDeck(guest, peer, captain) {
  const seat = peer.seat;
  assert.ok(seat > 0 && seat < 4);
  const side = seat === 2 ? -1 : 1;
  const key = side < 0 ? "a" : "d";
  await captain.until("crew on deck", s => s.state.players.length === 4);
  const clear = s => outsideAisle(s.state.players[seat], captain.first.trip);
  if (clear(captain.last)) return;
  await guest.locator("#unity-canvas").click();
  await guest.waitForFunction(() => document.pointerLockElement === document.getElementById("unity-canvas"));
  await guest.keyboard.down(key);
  try {
    await captain.until("clearing the loaded aisle", clear);
  } finally { await guest.keyboard.up(key); }
}

export function checkBank(before, after, first) {
  assert.equal(after.won, true, "Tideglass was not secured");
  assert.equal(after.players.length, before.length);
  // Both modes bank a trophy. Only the outfitter pays voyage credit.
  const reward = first.huntMarket == null ? first.trip.reward : 0;
  for (let i = 0; i < before.length; i++) {
    assert.equal(after.players[i].credit, before[i].credit + reward, "Wrong payout to crew " + i);
    assert.equal(after.players[i].trophies, before[i].trophies + 1, "Wrong trophy count for crew " + i);
  }
}

// The lever strike is a short public event. Several frames can be decoded
// while the key is down or between two reads of the browser. Require the
// strike after this approach, then the raised gate and retired latch offer.
export function caught(samples, prior, latest) {
  if (!latest.state.sluice || latest.offer === "Latch") return false;
  for (let tick = latest.tick; tick > prior; --tick) {
    const strike = samples.get(tick)?.state?.leverTick;
    if (strike > prior && strike <= latest.tick) return true;
  }
  return false;
}

// Trace a real expedition through the far waterworks. Everything below is
// an observation or an ordinary keyboard/mouse action at the player's canvas.
export async function bringHome(page, peer, mark) {
  const trip = peer.first.trip;
  const state = () => peer.last.state;
  const wait = (label, condition, timeout) => peer.until(label, s => condition(s.state), timeout);
  const rest = async ticks => {
    const t = peer.last.tick;
    await peer.until("settled after use", s => s.tick >= t + ticks);
  };
  const use = async kind => {
    await peer.until("an offer for " + kind, s => s.offer === kind);
    console.log("Using", kind, "at", peer.last.tick);
    await menuKey(page, "e");
  };
  const carried = () => {
    assert.equal(state().held, true, "Lost the Tideglass");
    assert.equal(state().won, false, "Awarded an unsecured Tideglass");
    assert.equal(state().life, "Awake");
  };
  const path = async (waypoints, loaded = false) => {
    for (const [i, point] of waypoints.entries()) {
      await walk(page, peer, point, i === waypoints.length - 1 ? 0.145 : 0.36);
      if (loaded) carried();
    }
  };
  await path(trip.lockWalk);
  await walk(page, peer, trip.lockExit, 0.24);
  await mark("beyond-lock");
  await path(trip.barrelWalk);
  await face(page, peer, trip.barrel, -0.45);
  await mark("cask");
  await use("GripWeight");
  await wait("grip on the cask", s => s.weight === 0);
  await walk(page, peer, trip.place, 0.145);
  await face(page, peer, trip.plate, -0.45);
  await rest(16);
  await wait("cask over plate", s => s.plate < 0.42);
  await use("ReleaseWeight");
  await wait("cask released", s => s.weight < 0);
  await path(trip.sluiceWalk);
  await face(page, peer, trip.sluiceExit);
  await wait("sluice lifted", s => s.sluice);
  await mark("sluice");
  await walk(page, peer, trip.sluiceExit, 0.15);
  await face(page, peer, trip.lever, -0.25);
  const prior = peer.last.tick;
  await use("Latch");
  // A fully raised, caught sluice no longer offers another pump stroke.
  // Observe the same lever contact that drives the handle and sound.
  await peer.until("catch on the far side", s => caught(peer.samples, prior, s));
  await path(trip.chestWalk);
  await face(page, peer, trip.chest, -0.64);
  await mark("coffer");
  await use("OpenChest");
  await wait("chest opened", s => s.lid);
  await walk(page, peer, trip.reach, 0.09);
  await face(page, peer, trip.chest, -0.64);
  await mark("tideglass");
  await use("Lift");
  await wait("hold on the Tideglass", s => s.held);
  await rest(30);
  await walk(page, peer, trip.withdraw, 0.24, true);
  carried();
  await mark("lifted");
  await path(trip.inner, true);
  await walk(page, peer, trip.returnSluice, 0.24);
  await path(trip.middle, true);
  await face(page, peer, trip.shortcut);
  await mark("shortcut");
  await walk(page, peer, trip.shortcut, 0.24);
  await path(trip.outer, true);
  await walk(page, peer, trip.outside, 0.24);
  carried();
  await face(page, peer, trip.road[0]);
  await mark("return");
  await path(trip.road, true);
  await walk(page, peer, trip.berth, 0.26);
  carried();
  await mark("return-launch");
  await use("Home");
  await peer.until("homeward sailing", s => s.phase > trip.passage);
  await peer.until("ship alongside", s => s.phase === 0, 60_000);
  carried();
  await mark("alongside");
  if (trip.through) {
    // Swing the Tideglass between the jambs before walking off the boat.
    await face(page, peer, trip.through[0]);
    await rest(16);
    for (const point of trip.through) {
      await walk(page, peer, point, .14);
      carried();
    }
  }
  await walk(page, peer, trip.ship, 0.15);
  await face(page, peer, trip.cradle, -0.62);
  await rest(16);
  carried();
  await mark("cradle");
  const before = state().players;
  await use("Stow");
  await wait("physical transfer", s => s.carrying === "Stowing" && !s.won);
  await wait("bank on board", s => s.won);
  checkBank(before, state(), peer.first);
  await mark("secured");
  // Follow-up checks after the quiet tail are part of the run.
  return () => checkBank(before, state(), peer.first);
}

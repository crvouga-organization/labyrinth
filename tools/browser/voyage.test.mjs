// A real WebGL build talking to the matching dedicated player in an isolated
// network namespace. The Unity menu creates and rejoins rooms. A guest opens
// the address the game writes into the page.
import assert from "node:assert/strict";
import { test } from "node:test";
import { browserHost } from "../../platform/cloudflare/browser-host.mjs";
import { origin, menu, menuKey, openSavedRoom, launch, look, board, seated } from "./sail.mjs";
import { observe } from "./observe.mjs";

const seed = "7";
const roomName = "Lantern crossing";

// Watch the combined driver state for two frames on the deck. The sun
// draws into square cascades. The eye and the sky both draw rectangles.
async function shadowOffsets() {
  const gl = document.getElementById("unity-canvas").getContext("webgl2");
  const original = gl.polygonOffset;
  const samples = [];
  gl.polygonOffset = function (factor, units) {
    const [, , width, height] = gl.getParameter(gl.VIEWPORT);
    if (width === height && width >= 512 && (factor || units)) samples.push({ factor, units });
    return original.call(this, factor, units);
  };
  try {
    for (let i = 0; i < 2; ++i) await new Promise(requestAnimationFrame);
    return samples;
  } finally {
    gl.polygonOffset = original;
  }
}

// No real device is moving in this test. The shell can deliver one
// pointermove per frame while coalescing thousands of cursor warps.
async function idlePointer() {
  let samples = 0;
  const movement = event => {
    if (event.isTrusted && samples < 512) samples += event.getCoalescedEvents().length;
  };
  document.addEventListener("pointermove", movement);
  try {
    for (let i = 0; i < 6; ++i) await new Promise(done => requestAnimationFrame(done));
    return samples;
  } finally { document.removeEventListener("pointermove", movement); }
}

async function open(page, host, peers, invite) {
  const peer = observe(page, host, seed);
  peers.push(peer);
  // A shared link starts Unity immediately. Observe before navigating so
  // the visitor's first public frame cannot race listener registration.
  await page.goto(invite.href);
  return seated(page, peer);
}

function crossing(peer, departure) {
  // A reply is produced for each input. Two displays need not request any
  // particular tick together. Check the underlying motion on both timelines.
  const moving = [...peer.samples.values()].filter(s => s.phase > 0 && !s.landed);
  const start = moving[0]?.tick - moving[0]?.phase;
  assert.ok(Number.isSafeInteger(start) && start >= departure.tick, "Missing departure");
  const thirds = new Set();
  for (const s of moving) {
    assert.equal(s.tick - s.phase, start, "Launch departed twice or lost a step");
    assert.ok(s.captain && s.guest && s.aboard, "Lost crew during the crossing");
    assert.ok(Math.hypot(s.ahead - departure.ahead, s.across - departure.across) < 0.05, "Captain slipped on the moving launch");
    thirds.add(Math.floor(3 * s.phase / peer.last.phase));
  }
  console.log("Seat %d saw %d launch updates across %d thirds. Largest gap %d ticks.", peer.seat,
    moving.length, thirds.size, Math.max(...moving.map((s, i) => s.phase - (moving[i - 1]?.phase ?? 0)),
      peer.last.phase - moving.at(-1).phase));
  assert.equal(thirds.size, 3, "Did not observe the entire crossing");
  const tender = peer.first.tender;
  const dx = tender ? tender.view.x - tender.boat.x : 0;
  const dz = tender ? tender.view.z - tender.boat.z : 27;
  assert.ok(Math.hypot(peer.last.x - departure.x - dx, peer.last.z - departure.z - dz) < 0.05,
    "Launch stopped away from the pier");
  return start;
}

// Five seatings can each take up to 120 s on a software renderer. The
// 600 s total expired on the final return after four successful seatings
// took 56–87 s each. Budget five more minutes for menus, turns and travel.
// Each operation still has its own deadline within the 30-minute CI job.
test("Two browser profiles share the launch crossing and recover a saved seat", { timeout: 900_000 }, async t => {
  // browserHost verifies the network namespace and package pair first. Only
  // this headless test browser maps the site to the disposable TLS listener.
  const host = await browserHost(t);
  // Unity can report hundreds of these per second while the WebGL
  // context still looks healthy. Count only this fixed diagnostic.
  let invalidUnits = 0;
  function checkBinding(message) {
    if (message.type() === "error" && message.text().startsWith("OpenGL Error: Invalid texture unit!")) invalidUnits++;
  }
  // Each player gets a separate GPU process. A large scene upload in one
  // WebGL context must not starve the other player's event loop.
  const browsers = [], peers = [];
  try {
    const options = { viewport: { width: 480, height: 300 } };
    browsers.push(await launch(host, true));
    const owner = await browsers[0].newContext(options);
    owner.on("console", checkBinding);
    const captain = await owner.newPage();
    const created = await menu(captain);
    assert.ok(Array.isArray(created.rooms));
    for (const key of roomName) await menuKey(captain, key);
    await menuKey(captain, "Tab");
    await menuKey(captain, seed);
    await menuKey(captain, "Tab");
    const captainPeer = observe(captain, host, seed);
    peers.push(captainPeer);
    const creation = captain.waitForResponse(response =>
      response.request().method() === "POST" && new URL(response.url()).pathname === "/play/api/rooms");
    await menuKey(captain, "Enter");
    const room = await (await creation).json();
    assert.equal(room.name, roomName);
    assert.equal(room.seed, seed);
    const a = await seated(captain, captainPeer);
    const invite = new URL(captain.url());
    assert.ok(invite.origin === origin && invite.pathname === "/play/" && !invite.search && /^#[a-f0-9]{32}$/.test(invite.hash));
    assert.equal(a.seat, 0);
    assert.equal(a.first.phase, 0);
    const shadows = await captain.evaluate(shadowOffsets);
    assert.ok(shadows.length, "No slope bias on the sun's cascades");
    for (const { factor, units } of shadows) {
      assert.equal(units, 0, "A constant depth offset can erase the whole shadow map");
      assert.ok(factor > 0 && factor < 5, "Sun inherited the pipeline's steep shadow bias");
    }
    await look(captain, a);
    const idle = await captain.evaluate(idlePointer);
    assert.ok(idle < 512, "Stationary pointer produced " + idle + " samples in six frames");

    browsers.push(await launch(host, true));
    const visitor = await browsers[1].newContext(options);
    visitor.on("console", checkBinding);
    const guest = await visitor.newPage();
    const b = await open(guest, host, peers, invite);
    assert.equal(b.seat, 1);
    await a.until("second browser", s => s.guest);
    await captain.bringToFront();
    await board(captain, a);
    const departure = a.last;
    await captain.keyboard.down("e");
    try {
      await a.until("departure", s => s.phase > 0);
    } finally {
      await captain.keyboard.up("e");
    }
    await Promise.all([a, b].map(p => p.until("arrival at the pier", s => s.landed, 40_000)));
    assert.equal(crossing(b, departure), crossing(a, departure), "Browsers disagree on departure");
    let shared = 0;
    for (const [tick, s] of a.samples) {
      if (!s.guest || !b.samples.has(tick)) continue;
      assert.equal(s.digest, b.samples.get(tick).digest, "Conflicting public views on a shared tick");
      shared++;
    }
    assert.ok(shared > 0, "No simultaneous public snapshots");
    console.log("%d shared public snapshot hashes matched. Both players saw the same departure and arrival.", shared);

    const left = a.last;
    await captain.close();
    await b.until("captain leaving", s => !s.captain);
    const returning = await owner.newPage();
    const saved = await menu(returning);
    assert.ok(saved.rooms.some(room => room.name === roomName), "Saved room was not in the Unity list");
    const returnPeer = observe(returning, host, seed);
    peers.push(returnPeer);
    await openSavedRoom(returning);
    const c = await seated(returning, returnPeer);
    assert.equal(c.seat, a.seat);
    assert.ok(c.first.landed && c.first.ack >= left.ack && c.first.tick > left.tick);
    assert.ok(Math.hypot(c.first.x - left.x, c.first.z - left.z) < 0.05, "Lost the saved position");
    await b.until("same captain returning", s => s.captain && s.guest && s.landed && s.tick >= c.first.tick);
    await host.checkPlaying();
    console.log("Guest observed the captain return to the same position at the pier");

    // Force the next join to use a new process and a fresh working directory.
    // Return the visitor first, so issuing seats by arrival order cannot pass.
    const before = [c.last, b.last];
    await host.evict();
    await Promise.all([returning.close(), guest.close()]);
    const visitorAgain = await visitor.newPage();
    const d = await open(visitorAgain, host, peers, invite);
    assert.equal(d.seat, b.seat);
    assert.ok(d.first.periodic, "First restored tick must be a periodic save");
    assert.equal(d.first.run, before[1].run);
    assert.ok(Math.hypot(d.first.guestX - before[1].guestX, d.first.guestZ - before[1].guestZ) < 0.05,
      "Lost the guest position on restart");
    assert.ok(d.first.landed && d.first.guest && !d.first.captain);
    assert.ok(d.first.ack >= before[1].ack && d.first.tick >= before[1].tick);
    const ownerAgain = await owner.newPage();
    const again = await menu(ownerAgain);
    assert.ok(again.rooms.some(room => room.name === roomName), "Saved room was missing after the restart");
    const ownerPeer = observe(ownerAgain, host, seed);
    peers.push(ownerPeer);
    await openSavedRoom(ownerAgain);
    const e = await seated(ownerAgain, ownerPeer);
    assert.equal(e.seat, c.seat);
    assert.equal(e.first.run, before[0].run);
    assert.ok(e.first.landed && e.first.ack >= before[0].ack && e.first.tick >= before[0].tick);
    assert.ok(Math.hypot(e.first.x - before[0].x, e.first.z - before[0].z) < 0.05, "Lost the pier position on restart");
    await d.until("both seats restored at the pier", s => s.landed && s.captain && s.guest && s.tick >= e.first.tick);
    await host.checkPlaying();
    assert.equal(invalidUnits, 0, "Unity tried to bind an inactive WebGL sampler during the voyage");
    console.log("After server loss both browsers recovered their seats, command progress and positions from periodic tick %d", d.first.tick);
  } finally {
    await Promise.all(browsers.map(browser => browser.close()));
    await Promise.all(peers.map(p => p.stop()));
  }
});

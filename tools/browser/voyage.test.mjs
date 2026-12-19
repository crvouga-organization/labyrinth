// A real WebGL build talking to the matching dedicated player in an isolated
// network namespace. The Unity menu creates and rejoins rooms. A guest opens
// the address the game writes into the page.
import assert from "node:assert/strict";
import { test } from "node:test";
import { chromium } from "playwright-core";
import { browserHost } from "../../platform/cloudflare/browser-host.mjs";
import { HOST } from "../../platform/cloudflare/domain.mjs";
import { observe } from "./observe.mjs";

const origin = "https://" + HOST;
const seed = "7";
const roomName = "Lantern crossing";

async function seated(page, peer) {
  const start = performance.now();
  await page.waitForURL(url => url.origin === origin && url.pathname === "/play/" && /^#[a-f0-9]{32}$/.test(url.hash));
  await peer.until("seat and advancing replies", frame => frame.ack > peer.first.ack, 120_000);
  const ms = Math.round(performance.now() - start);
  console.log("Seat %d received a command acknowledgement after %d ms", peer.seat, ms);
  return peer;
}

async function open(page, host, peers, invite) {
  const peer = observe(page, host, seed);
  peers.push(peer);
  // A shared link starts Unity immediately. Observe before navigating so
  // the visitor's first public frame cannot race listener registration.
  await page.goto(invite.href);
  return seated(page, peer);
}

// UI Toolkit consumes focus changes during the frame. Keep key transitions
// on separate frames even when software rendering is slow.
async function menuKey(page, key) {
  const frame = () => page.evaluate(() => new Promise(done =>
    requestAnimationFrame(() => requestAnimationFrame(() => done()))));
  await page.keyboard.down(key);
  try { await frame(); } finally { await page.keyboard.up(key); }
  await frame();
}

// BrowserHome focuses the room name. The directory reply enables Create room
// on a later frame, then saved rooms follow it: room, Copy invite, Delete.
async function menu(page) {
  const listed = page.waitForResponse(response => {
    const url = new URL(response.url());
    return response.ok() && response.request().method() === "GET" &&
      url.origin === origin && url.pathname === "/play/api/rooms";
  });
  await page.goto(origin + "/play/");
  await page.locator("#voyage").waitFor({ state: "hidden", timeout: 180_000 });
  const response = await listed;
  await response.finished();
  const body = await response.json();
  await page.locator("#unity-canvas").focus();
  await page.evaluate(() => new Promise(done => {
    let frames = 0;
    const step = () => { if (++frames === 3) done(); else requestAnimationFrame(step); };
    requestAnimationFrame(step);
  }));
  return body;
}

// Acknowledged turns can still leave the player staring at an empty sky.
// Sample the composited browser image below the horizon, above the controls.
// A rail, horizon reflection or deck has many edges even as daylight changes.
async function deckDetail(page, png) {
  return page.evaluate(async encoded => {
    const bytes = Uint8Array.from(atob(encoded), c => c.charCodeAt(0));
    const image = await createImageBitmap(new Blob([bytes], { type: "image/png" }));
    const context = new OffscreenCanvas(160, 100).getContext("2d");
    context.drawImage(image, 0, 0, 160, 100);
    image.close();
    const width = 144, height = 28;
    const pixels = context.getImageData(8, 60, width, height).data;
    let edges = 0;
    for (let y = 0; y < height; ++y) {
      for (let x = 1; x < width; ++x) {
        const i = (y * width + x) * 4;
        for (let c = i; c < i + 3; ++c) {
          if (Math.abs(pixels[c] - pixels[c - 4]) >= 15) {
            ++edges;
            break;
          }
        }
      }
    }
    return edges / ((width - 1) * height);
  }, png.toString("base64"));
}

async function turnOnDeck(page, peer) {
  const start = peer.last;
  const coverage = [];
  for (let quarter = 1; quarter <= 4; quarter++) {
    const yaw = start.yaw + quarter * Math.PI / 2;
    const delta = yaw - peer.last.yaw;
    const dx = Math.round(Math.atan2(Math.sin(delta), Math.cos(delta)) / 0.0024);
    await page.locator("#unity-canvas").evaluate((canvas, movementX) => {
      canvas.dispatchEvent(new MouseEvent("mousemove", { bubbles: true, movementX }));
    }, dx);
    const seen = await peer.until("quarter turn " + quarter,
      s => Math.cos(s.yaw - yaw) > 0.9999 && s.pitch === start.pitch);
    assert.equal(seen.x, start.x);
    assert.equal(seen.z, start.z);
    // The socket can acknowledge a turn before Unity presents that view.
    await page.evaluate(() => new Promise(done => requestAnimationFrame(() => requestAnimationFrame(done))));
    const detail = await deckDetail(page, await page.screenshot());
    assert.ok(detail > 0.03, "Deck disappeared after " + quarter * 90 + " degrees");
    coverage.push(Math.round(100 * detail));
  }
  console.log("Deck detail after four quarter turns (percent): %s", coverage.join(", "));
}

async function look(page, peer) {
  await page.bringToFront();
  const old = peer.last;
  await page.mouse.move(420, 260, { steps: 4 });
  const hover = await peer.until("idle camera", s => s.ack > old.ack + 8);
  assert.equal(hover.yaw, old.yaw);
  assert.equal(hover.pitch, old.pitch);
  assert.equal(await page.evaluate(() => !!document.pointerLockElement), false);
  await page.locator("#unity-canvas").click();
  await page.waitForFunction(() => document.pointerLockElement === document.getElementById("unity-canvas"));
  // Entering pointer lock consumes one frame to discard any cursor warp.
  // Replies already queued before the click can span the full command window.
  // Let the canvas draw and wait for fresh input after lock is confirmed.
  const locked = peer.last.ack;
  await page.evaluate(() => new Promise(done => requestAnimationFrame(() => requestAnimationFrame(() => done()))));
  await peer.until("mouse activation", s => s.ack > locked + 16);
  // A relative mouse delta is the browser's input when the cursor is locked.
  // The trusted click above must succeed. Do not invoke a Unity method or
  // change a player's position, camera, tick rate or room state directly.
  await turnOnDeck(page, peer);
  const start = peer.last;
  const dx = Math.round((start.bearing - start.yaw) / 0.0024);
  await page.locator("#unity-canvas").evaluate((canvas, movementX) => {
    canvas.dispatchEvent(new MouseEvent("mousemove", { bubbles: true, movementX, movementY: 65 }));
  }, dx);
  await peer.until("turn toward the launch",
    s => Math.abs(s.yaw - start.bearing) < 0.04 && s.pitch < -0.05);
}

async function board(page, peer) {
  // The two software renderers can run at very different frame rates.
  // Use the same boarding prompt a player gets, not a timed input macro.
  await page.keyboard.down("w");
  try {
    await peer.until("permission to cast off", s => s.aboard && s.canSail, 90_000);
  } finally {
    await page.keyboard.up("w");
  }
  const ack = peer.last.ack;
  await peer.until("walk command acknowledgement", frame => frame.ack > ack + 8);
  assert.ok(peer.last.aboard && peer.last.canSail, "The captain could not board the launch");
  assert.ok(peer.last.z - peer.first.z > 6, "The captain did not walk off the ship");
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
    assert.ok(Math.abs(s.ahead - departure.ahead) < 0.05, "Captain slipped on the moving launch");
    thirds.add(Math.floor(3 * s.phase / peer.last.phase));
  }
  assert.equal(thirds.size, 3, "Did not observe the entire crossing");
  assert.ok(Math.abs(peer.last.z - departure.z - 27) < 0.05, "Launch stopped away from the pier");
  return start;
}

test("Two browser profiles share the launch crossing and recover a saved seat", { timeout: 390_000 }, async t => {
  // browserHost verifies the network namespace and package pair first. Only
  // this headless test browser maps the site to the disposable TLS listener.
  const host = await browserHost(t);
  const launch = () => chromium.launch({
    headless: true,
    args: [
      "--host-resolver-rules=MAP " + HOST + " 127.0.0.1:" + host.port,
      "--ignore-certificate-errors-spki-list=" + host.spki,
      "--use-gl=angle", "--use-angle=swiftshader", "--enable-unsafe-swiftshader",
      "--disable-renderer-backgrounding", "--disable-background-timer-throttling"
    ]
  });
  // Each player gets a separate GPU process. A large scene upload in one
  // WebGL context must not starve the other player's event loop.
  const browsers = [], peers = [];
  try {
    const options = { viewport: { width: 480, height: 300 } };
    browsers.push(await launch());
    const owner = await browsers[0].newContext(options);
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
    await look(captain, a);

    browsers.push(await launch());
    const visitor = await browsers[1].newContext(options);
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
    await menuKey(returning, "Tab");
    await menuKey(returning, "Tab");
    await menuKey(returning, "Tab");
    await menuKey(returning, "Enter");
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
    await menuKey(ownerAgain, "Tab");
    await menuKey(ownerAgain, "Tab");
    await menuKey(ownerAgain, "Tab");
    await menuKey(ownerAgain, "Enter");
    const e = await seated(ownerAgain, ownerPeer);
    assert.equal(e.seat, c.seat);
    assert.equal(e.first.run, before[0].run);
    assert.ok(e.first.landed && e.first.ack >= before[0].ack && e.first.tick >= before[0].tick);
    assert.ok(Math.hypot(e.first.x - before[0].x, e.first.z - before[0].z) < 0.05, "Lost the pier position on restart");
    await d.until("both seats restored at the pier", s => s.landed && s.captain && s.guest && s.tick >= e.first.tick);
    await host.checkPlaying();
    console.log("After server loss both browsers recovered their seats, command progress and positions from periodic tick %d", d.first.tick);
  } finally {
    await Promise.all(browsers.map(browser => browser.close()));
    await Promise.all(peers.map(p => p.stop()));
  }
});

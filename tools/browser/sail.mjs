import assert from "node:assert/strict";
import { chromium } from "playwright-core";
import { HOST } from "../../platform/cloudflare/domain.mjs";

export const origin = "https://" + HOST;

// LABYRINTH_GPU draws on the host's GPU. The release voyage needs it: the
// software renderers cannot keep a player in its seat through the crossing.
const gpu = !!process.env.LABYRINTH_GPU;

export const launch = (host, mesa = false) => chromium.launch({
  headless: true,
  ...((mesa || gpu) && { env: { ...process.env, EGL_PLATFORM: "surfaceless",
    ...(!gpu && { LP_NUM_THREADS: "4", LIBGL_ALWAYS_SOFTWARE: "true", GALLIUM_DRIVER: "llvmpipe" }) } }),
  args: [
    "--host-resolver-rules=MAP " + HOST + " 127.0.0.1:" + host.port,
    "--ignore-certificate-errors-spki-list=" + host.spki,
    "--use-gl=angle", ...(mesa || gpu
      ? ["--use-angle=gl-egl", "--ignore-gpu-blocklist"]
      : ["--use-angle=swiftshader", "--enable-unsafe-swiftshader"]),
    "--disable-renderer-backgrounding", "--disable-background-timer-throttling"
  ]
});

export async function seated(page, peer) {
  const start = performance.now();
  await page.waitForURL(url => url.origin === origin && url.pathname === "/play/" && /^#[a-f0-9]{32}$/.test(url.hash));
  await peer.until("seat and advancing replies", frame => frame.ack > peer.first.ack, 120_000);
  const ms = Math.round(performance.now() - start);
  console.log("Seat %d received a command acknowledgement after %d ms", peer.seat, ms);
  return peer;
}

// UI Toolkit consumes focus changes during the frame. Keep key transitions
// on separate frames even when software rendering is slow.
export async function menuKey(page, key) {
  const frame = () => page.evaluate(() => new Promise(done =>
    requestAnimationFrame(() => requestAnimationFrame(() => done()))));
  await page.keyboard.down(key);
  try { await frame(); } finally { await page.keyboard.up(key); }
  await frame();
}

// BrowserHome focuses the room name. The directory reply enables Create room
// on a later frame. Join with a code and Settings follow it, then the saved
// rooms, each as room, Copy invite, Delete.
export async function openSavedRoom(page) {
  // Seed, Create room, Join with a code, Settings, first saved room.
  for (let i = 0; i < 5; ++i) await menuKey(page, "Tab");
  await menuKey(page, "Enter");
}

export async function menu(page) {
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
    // Keep these pixels in the page's memory. Reading them back from the GPU
    // process waits for every frame the game has queued there. On a software
    // renderer that silenced the player for longer than the room allows.
    const context = new OffscreenCanvas(160, 100).getContext("2d", { willReadFrequently: true });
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

// The motion study splits large mouse movements across repaints. Keep the
// timing and still-image trials on the same discrete inputs as the control.
const paced = new WeakSet();
export function paceLook(page) { paced.add(page); }

// DOM movement is in CSS pixels. Unity's web input reports the corresponding
// drawing-buffer distance, including on a high-density laptop display.
export async function moveMouse(page, dx, dy = 0) {
  await page.locator("#unity-canvas").evaluate(async (canvas, [x, y, smooth]) => {
    const ratio = canvas.width / canvas.getBoundingClientRect().width;
    const duration = smooth ? 1000 * Math.hypot(x, y) * .0024 / 2.75 : 0;
    const start = performance.now();
    let t = 0, lastX = 0, lastY = 0;
    do {
      if (duration > 25) await new Promise(done => requestAnimationFrame(done));
      t = duration <= 25 ? 1 : Math.min(1, (performance.now() - start) / duration);
      const f = t * t * (3 - 2 * t);
      const nextX = Math.round(x * f / ratio), nextY = Math.round(y * f / ratio);
      canvas.dispatchEvent(new MouseEvent("mousemove", { bubbles: true,
        movementX: nextX - lastX, movementY: nextY - lastY }));
      lastX = nextX; lastY = nextY;
    } while (t < 1);
  }, [dx, dy, paced.has(page)]);
}

async function turnOnDeck(page, peer) {
  const start = peer.last;
  const coverage = [];
  for (let quarter = 1; quarter <= 4; quarter++) {
    const yaw = start.yaw + quarter * Math.PI / 2;
    const delta = yaw - peer.last.yaw;
    const dx = Math.round(Math.atan2(Math.sin(delta), Math.cos(delta)) / 0.0024);
    await moveMouse(page, dx);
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

// The profiler can drive a Mac from Linux. Use the browser's platform.
// A tap updates the Linux shell's window cursor before the page locks it.
// A renderer-only click can leave the window trying to recenter forever.
export async function captureLook(page) {
  const canvas = page.locator("#unity-canvas");
  if (await page.evaluate(() => navigator.platform.startsWith("Linux"))) {
    await canvas.click({ trial: true });
    const box = await canvas.boundingBox();
    assert.ok(box, "No canvas for mouse capture");
    const session = await page.context().newCDPSession(page);
    try {
      await session.send("Input.synthesizeTapGesture", {
        x: Math.floor(box.x + box.width / 2), y: Math.floor(box.y + box.height / 2),
        gestureSourceType: "mouse", duration: 60
      });
    } finally { await session.detach(); }
  } else await canvas.click();
  await page.waitForFunction(() => document.pointerLockElement === document.getElementById("unity-canvas"));
}

export async function look(page, peer, inspect = turnOnDeck, faceLaunch = true) {
  await page.bringToFront();
  const old = peer.last;
  await page.mouse.move(420, 260, { steps: 4 });
  const hover = await peer.until("idle camera", s => s.ack > old.ack + 8);
  assert.equal(hover.yaw, old.yaw);
  assert.equal(hover.pitch, old.pitch);
  assert.equal(await page.evaluate(() => !!document.pointerLockElement), false);
  await captureLook(page);
  // Entering pointer lock consumes one frame to discard any cursor warp.
  // Replies already queued before the click can span the full command window.
  // Let the canvas draw and wait for fresh input after lock is confirmed.
  const locked = peer.last.ack;
  await page.evaluate(() => new Promise(done => requestAnimationFrame(() => requestAnimationFrame(() => done()))));
  await peer.until("mouse activation", s => s.ack > locked + 16);
  // A relative mouse delta is the browser's input when the cursor is locked.
  // The trusted click above must succeed. Do not invoke a Unity method or
  // change a player's position, camera, tick rate or room state directly.
  await inspect(page, peer);
  if (!faceLaunch) return;
  const start = peer.last;
  const dx = Math.round((start.bearing - start.yaw) / 0.0024);
  await moveMouse(page, dx, 65);
  await peer.until("turn toward the launch",
    s => Math.abs(s.yaw - start.bearing) < 0.04 && s.pitch < -0.05);
}

export async function board(page, peer) {
  const tender = peer.first.tender;
  if (tender) {
    const { face, walk } = await import("./market.mjs");
    await walk(page, peer, tender.approach, .19);
    await walk(page, peer, tender.entry, .17);
    await walk(page, peer, tender.boat, .26);
    await face(page, peer, tender.view, -.14);
    await peer.until("standing in the tender", s => s.aboard && s.canSail);
    assert.ok(peer.first.x - peer.last.x > 3, "Did not cross the port rail");
    return;
  }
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

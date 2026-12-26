// A fresh private room in the verified pair. Only public views and pictures
// leave the browser. Never record requests, URLs, the lobby or storage.
import assert from "node:assert/strict";
import { mkdirSync, writeFileSync } from "node:fs";
import { cpus, release } from "node:os";
import { join, resolve } from "node:path";
import { pathToFileURL } from "node:url";
import { setTimeout as delay } from "node:timers/promises";
import { islandSeed } from "../../platform/lobby/invites.js";
import { observe, saveSurvey } from "./observe.mjs";
import { origin, menu, menuKey, launch, look, board, seated } from "./sail.mjs";
import { approach, visitMarket, visitRuins } from "./market.mjs";
import { instrumentMix, record, encode } from "./record.mjs";
import { instrument, summarize } from "./metrics.mjs";

const [source, digits, scenario, output, stills] = process.argv.slice(2);
const seed = islandSeed(digits);
const market = ["market", "watch", "ruins"].includes(scenario);
const sight = scenario === "sight" || scenario === "sight-plan";
const sound = market || scenario === "listen" || scenario === "sight";
const streamStills = stills === "--stream-stills";
assert.ok(!stills || (streamStills && sound), "Stream stills require a scenario with sound");
assert.ok(seed && (sight || sound || ["deck", "crossing"].includes(scenario)), "Invalid seed or capture scenario");
const dir = resolve(output);
mkdirSync(dir, { mode: 0o700 });
const { browserHost } = await import(pathToFileURL(resolve(source, "platform/cloudflare/browser-host.mjs")));
const shots = {};
let cleanup, browser, peer, report, recording;
const viewport = { width: 800, height: 500 };
const save = (file, bytes) => writeFileSync(join(dir, file), bytes, { flag: "wx", mode: 0o600 });
try {
  const host = await browserHost({ after(f) { cleanup = f; } });
  assert.equal(host.identity.id, 0n);
  const mesa = process.env.LABYRINTH_CAPTURE_RENDERER === "llvmpipe";
  browser = await launch(host, mesa);
  const context = await browser.newContext({ viewport });
  await context.addInitScript(instrument);
  if (sound) await context.addInitScript(instrumentMix);
  const page = await context.newPage();
  const cdp = await context.newCDPSession(page);
  const clock = () => page.evaluate(() => performance.now());
  const frame = () => page.evaluate(() => new Promise(done =>
    requestAnimationFrame(() => requestAnimationFrame(() => done()))));
  const snap = async (name, streamed = streamStills) => {
    await frame();
    const mark = shots[name] = { ms: await clock(), tick: peer.last.tick };
    if (streamed && recording) {
      const { ms, jpeg } = await recording.still(mark.ms);
      mark.imageMs = ms;
      save(name + ".jpg", jpeg);
    } else save(name + ".png", await page.screenshot({ timeout: 30_000 }));
  };
  await menu(page);
  const menuMs = await clock();
  const name = "Voyage";
  for (const key of [...name, "Tab", ...seed, "Tab"]) await menuKey(page, key);
  peer = observe(page, host, seed, sight || scenario === "ruins" ? scenario : market ? "market" : undefined, source);
  const created = page.waitForResponse(r => r.request().method() === "POST" &&
    new URL(r.url()).pathname === "/play/api/rooms");
  const start = await clock();
  await menuKey(page, "Enter");
  const room = await (await created).json();
  assert.ok(room.seed === seed && room.name === name, "Unexpected room selection");
  await seated(page, peer);
  assert.equal(peer.seat, 0);
  await frame();
  const ready = await clock();
  const memory = async () => {
    const { usedSize, backingStorageSize } = await cdp.send("Runtime.getHeapUsage");
    return { jsHeapBytes: usedSize, backingStorageBytes: backingStorageSize };
  };
  const startupMemory = await memory();
  await look(page, peer, async () => {});
  if (sound) await page.evaluate(() => window.prepareMix());
  await delay(5000);
  const renderer = await page.locator("#unity-canvas").evaluate(canvas => {
    const gl = canvas.getContext("webgl2");
    const ext = gl.getExtension("WEBGL_debug_renderer_info");
    return ext ? gl.getParameter(ext.UNMASKED_RENDERER_WEBGL) : gl.getParameter(gl.RENDERER);
  });
  const startMs = await clock();
  if (mesa) assert.match(renderer, /llvmpipe/i, "Requested software renderer unavailable");
  // Record only the seated game. The screencast can be slower than rendering.
  if (sound) recording = await record(page, cdp, dir);
  if (!sound) await page.screencast.start({ path: join(dir, "game.webm"), size: viewport });
  let view;
  await snap("deck");
  if (scenario !== "deck" && scenario !== "listen") {
    await board(page, peer);
    await snap("launch");
    await page.keyboard.down("e");
    try { await peer.until("departure", s => s.phase > 0); }
    finally { await page.keyboard.up("e"); }
    await peer.until("arrival", s => s.landed, 60_000);
    assert.ok(Math.abs(peer.last.z - peer.first.z) > 27);
    await snap("pier");
    if (sight) view = await approach(page, peer, snap, scenario === "sight-plan");
    if (market) await visitMarket(page, peer, snap, scenario === "watch");
    if (scenario === "ruins") await visitRuins(page, peer, snap);
  } else {
    await delay(12_000);
    await snap("watch");
  }
  await delay(2000);
  const endMs = await clock();
  const endMemory = await memory();
  const mix = await recording?.finish();
  if (!sound) await page.screencast.stop();
  if (market) {
    await page.setViewportSize({ width: 480, height: 300 });
    await snap("small", false);
  }
  const frames = await page.evaluate(() => window.readDraws());
  const measured = frames.filter(row => row.ms >= startMs && row.ms <= endMs);
  const { revision, content, generator, protocol, schema } = host.identity;
  report = { seed, scenario, streamStills, revision, content, generator, protocol, schema,
    chart: saveSurvey(host.chart(), save), viewport,
    browser: browser.version(), cpu: cpus()[0].model, os: release(), renderer,
    seats: 1, warmupMs: startMs - ready, menuMs, creationToSeatMs: ready - start,
    loadMs: menuMs + ready - start, startupMemory, endMemory,
    startMs, endMs, shots, mix, view, ...summarize(measured) };
  save("frames.json", JSON.stringify(frames));
  await context.close();
} catch (error) {
  await recording?.failed(shots).catch(() => console.error("Could not finish the failed capture"));
  throw error;
} finally {
  try { await browser?.close(); }
  finally {
    try { await peer?.stop(); }
    finally { await cleanup?.(); }
  }
}
if (report.mix) {
  const mix = report.mix;
  save("measurement.json", JSON.stringify(report, null, 2) + "\n");
  save("mix.json", JSON.stringify(mix, null, 2));
  encode(dir, mix);
  console.log(mix);
  assert.ok(mix.peak > 0.0001 && mix.rms > 0.00001, "Missing or silent game audio");
  assert.ok(!mix.durationMismatch && mix.longestSilentMs < 50 && mix.longestUnscheduledMs < 50 &&
    mix.maxClockStepMs < 50 && mix.maxClockDriftMs < 50,
    "Audio continuity failed. Inspect mix.json and the retained recording.");
}
save("report.json", JSON.stringify(report, null, 2) + "\n");
console.log(report);

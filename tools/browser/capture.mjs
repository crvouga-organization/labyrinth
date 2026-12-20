// A fresh private room in the verified pair. Only public views and pictures
// leave the browser. Never record requests, URLs, the lobby or storage.
import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { mkdirSync, writeFileSync } from "node:fs";
import { cpus, release } from "node:os";
import { join, resolve } from "node:path";
import { pathToFileURL } from "node:url";
import { setTimeout as delay } from "node:timers/promises";
import { islandSeed } from "../../platform/lobby/invites.js";
import { observe } from "./observe.mjs";
import { origin, menu, menuKey, launch, look, board, seated } from "./sail.mjs";
import { visitMarket, visitRuins, instrumentMix } from "./market.mjs";
import { instrument, mixTiming, summarize } from "./metrics.mjs";

const [source, digits, scenario, output] = process.argv.slice(2);
const seed = islandSeed(digits);
const market = ["market", "watch", "ruins"].includes(scenario);
assert.ok(seed && (market || ["deck", "crossing"].includes(scenario)), "Invalid seed or capture scenario");
const dir = resolve(output);
mkdirSync(dir, { mode: 0o700 });
const { browserHost } = await import(pathToFileURL(resolve(source, "platform/cloudflare/browser-host.mjs")));
let cleanup, browser, peer, report;
const viewport = { width: 800, height: 500 };
const save = (file, bytes) => writeFileSync(join(dir, file), bytes, { flag: "wx", mode: 0o600 });
try {
  const host = await browserHost({ after(f) { cleanup = f; } });
  assert.equal(host.identity.id, 0n);
  browser = await launch(host);
  const context = await browser.newContext({ viewport });
  await context.addInitScript(instrument);
  if (market) await context.addInitScript(instrumentMix);
  const page = await context.newPage();
  const cdp = await context.newCDPSession(page);
  const clock = () => page.evaluate(() => performance.now());
  const frame = () => page.evaluate(() => new Promise(done =>
    requestAnimationFrame(() => requestAnimationFrame(() => done()))));
  const shots = {};
  const snap = async name => {
    await frame();
    shots[name] = { ms: await clock(), tick: peer.last.tick };
    save(name + ".png", await page.screenshot({ timeout: 30_000 }));
  };
  await menu(page);
  const menuMs = await clock();
  const name = "Voyage";
  for (const key of [...name, "Tab", ...seed, "Tab"]) await menuKey(page, key);
  peer = observe(page, host, seed, scenario === "ruins" ? "ruins" : market ? "market" : undefined);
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
  await delay(5000);
  const startMs = await clock();
  // Record only the seated game. The screencast can be slower than rendering.
  await page.screencast.start({ path: join(dir, "game.webm"), size: viewport });
  const mix = {};
  if (market) mix.startMs = await page.evaluate(() => window.startMix());
  await snap("deck");
  if (scenario !== "deck") {
    await board(page, peer);
    await snap("launch");
    await page.keyboard.down("e");
    try { await peer.until("departure", s => s.phase > 0); }
    finally { await page.keyboard.up("e"); }
    await peer.until("arrival", s => s.landed, 60_000);
    assert.ok(Math.abs(peer.last.z - peer.first.z) > 27);
    await snap("pier");
    if (market) await visitMarket(page, peer, snap, scenario === "watch");
    if (scenario === "ruins") await visitRuins(page, peer, snap);
  } else {
    await delay(12_000);
    await snap("watch");
  }
  await delay(2000);
  const endMs = await clock();
  const endMemory = await memory();
  await page.screencast.stop();
  if (market) {
    const { data, end, decodedMs, peak, rms } = await page.evaluate(() => window.endMix());
    assert.ok(peak > 0.0001 && rms > 0.00001, "Missing or silent game audio");
    save("mix.webm", Buffer.from(data, "base64"));
    Object.assign(mix, { endMs: end, peak, rms }, mixTiming(mix.startMs, end, decodedMs));
    if (mix.durationMismatch)
      console.warn("Audio duration differs from the recording clock by %d ms. Check for gaps before review.",
        Math.round(Math.abs(mix.shortfallMs)));
  }
  if (market) {
    await page.setViewportSize({ width: 480, height: 300 });
    await snap("small");
  }
  const frames = await page.evaluate(() => window.readDraws());
  const measured = frames.filter(row => row.ms >= startMs && row.ms <= endMs);
  const { revision, content, generator, protocol, schema } = host.identity;
  report = { seed, scenario, revision, content, generator, protocol, schema,
    chart: createHash("sha256").update(host.chart()).digest("hex"), viewport,
    browser: browser.version(), cpu: cpus()[0].model, os: release(), renderer: "SwiftShader",
    seats: 1, warmupMs: startMs - ready, menuMs, creationToSeatMs: ready - start,
    loadMs: menuMs + ready - start, startupMemory, endMemory,
    startMs, endMs, shots, mix: market ? mix : undefined, ...summarize(measured) };
  save("frames.json", JSON.stringify(frames));
  await context.close();
} finally {
  try { await browser?.close(); }
  finally {
    try { await peer?.stop(); }
    finally { await cleanup?.(); }
  }
}
save("report.json", JSON.stringify(report, null, 2) + "\n");
console.log(report);

// Offscreen measurement with a remote hardware renderer. All browser-side
// timestamps come from the measured page. The player receives ordinary keys.
import assert from "node:assert/strict";
import { chromium } from "playwright-core";
import { once } from "node:events";
import { connect, createServer } from "node:net";
import { existsSync, mkdirSync, writeFileSync, readFileSync, renameSync } from "node:fs";
import { join, resolve } from "node:path";
import { pathToFileURL } from "node:url";
import { setTimeout as delay } from "node:timers/promises";
import { islandSeed } from "../../platform/lobby/invites.js";
import { observe, saveSurvey } from "./observe.mjs";
import { origin, menu, menuKey, launch, look, board, seated, paceLook } from "./sail.mjs";
import { approach, visitMarket, visitRuins } from "./market.mjs";
import { bringHome, clearDeck } from "./home.mjs";
import { instrument, summarize } from "./metrics.mjs";
import { instrumentDetail, detail, legs } from "./probe.mjs";
import { instrumentMix, offscreenAudio, record, encode } from "./record.mjs";
import { chapterOf, observeReview, prepareFlight, review } from "./flight.mjs";
import { fieldbook } from "./fieldbook.mjs";
import { isolate, omissions, block, compareShaders, compareTurns } from "./isolate.mjs";

const [work, source, digits, scenario, dir, count, mode, width, height, scale, omit, uncapped, patchFile, crowd, minutes, quality] = process.argv.slice(2);
// Allow the same probe to drive both members of a before/after pair.
// The project in Source is the exact revision that built the player.
const grades = existsSync(join(source, "Assets/Labyrinth/Rendering/AutoResolution.cs"))
  ? ["low", "medium", "auto", "high", "ultra"] : ["low", "medium", "high", "ultra"];
assert.ok(!quality || grades.includes(quality), "Picture quality is unavailable in this player");
const dpr = Number(scale);
const movie = mode === "movie";
assert.ok(!omit || omissions.includes(omit), "Unknown omission");
assert.ok(dpr === 1 || dpr === 2);
const seed = islandSeed(digits);
const chapter = chapterOf(scenario);
const notes = scenario === "fieldbook" || scenario === "voyage-fieldbook";
const survey = notes || !!chapter || scenario === "timeline" || scenario === "voyage-timeline";
const voyage = scenario === "voyage" || scenario === "voyage-timeline" || scenario === "voyage-fieldbook";
const berth = scenario === "berth";
const inland = voyage || scenario === "ruins";
const market = inland || ["market", "watch"].includes(scenario);
const course = voyage ? "voyage" : scenario === "sight" || inland ? scenario : market ? "market" : undefined;
assert.ok(seed && (survey || course || berth || scenario === "deck" || scenario === "crossing"));
const seats = Number(count);
const viewport = { width: Number(width), height: Number(height) };
if (notes) assert.ok(viewport.width === 1280 && viewport.height === 720 && dpr === 1, "Fieldbook requires 1280x720 at 1x");
assert.ok(seats === 1 || seats === 4);
for (const size of Object.values(viewport)) assert.ok(Number.isInteger(size) && size >= 300 && size <= 4096);
mkdirSync(dir, { mode: 0o700 });
const save = (file, bytes) => writeFileSync(join(dir, file), bytes, { flag: "wx", mode: 0o600 });
const { browserHost } = await import(pathToFileURL(resolve(source, "platform/cloudflare/browser-host.mjs")));
const control = createServer(), site = createServer();
const peers = [], guests = [], channels = new Set();
const shots = {};
let cleanup, viewer, report, pipe, game, checkReturn, recording;

async function attach(host) {
  site.on("connection", client => {
    const test = connect(host.port, "127.0.0.1");
    for (const [from, to] of [[test, client], [client, test]]) {
      channels.add(from);
      from.on("error", () => to.destroy());
      from.on("close", () => {
        channels.delete(from);
        if (to.destroyed) return;
        if (from.readableEnded) to.destroySoon();
        else to.destroy();
      });
      from.pipe(to);
    }
  });
  for (const [server, name] of [[site, "site"], [control, "control"]]) {
    server.listen(join(work, name));
    await once(server, "listening");
  }
  const ready = once(control, "connection", { signal: AbortSignal.timeout(60_000) });
  writeFileSync(join(work, "config"), JSON.stringify([new URL(origin).hostname, host.spki]));
  renameSync(join(work, "config"), join(work, "ready"));
  [pipe] = await ready;
  control.close();
  // Chrome's debugging pipe uses NUL-delimited UTF-8. This pipe ends at a
  // disposable profile, has one client and never binds a debugging TCP port.
  const transport = {
    listen() {
      let tail = "";
      pipe.setEncoding("utf8").on("data", chunk => {
        const parts = (tail + chunk).split("\0");
        tail = parts.pop();
        for (const part of parts) if (part) this.onmessage?.(JSON.parse(part));
      });
      pipe.on("close", () => this.onclose?.());
      pipe.on("error", () => pipe.destroy());
    },
    send(message) { pipe.write(JSON.stringify(message) + "\0"); },
    close() { pipe.end(); }
  };
  transport.listen();
  return chromium.connectOverCDP(transport, { timeout: 45_000 });
}

try {
  const host = await browserHost({ after(f) { cleanup = f; } });
  assert.equal(host.identity.id, 0n);
  viewer = await attach(host);
  console.log("Connected to clean browser", viewer.version());
  const context = await viewer.newContext({ viewport, deviceScaleFactor: dpr });
  await context.addInitScript(mode === "detail" ? instrumentDetail : instrument);
  // The wrapper installed last runs first. An omitted draw is never counted.
  if (omit) await context.addInitScript(isolate, omit);
  let versions;
  const soak = [];
  const patches = patchFile ? JSON.parse(readFileSync(patchFile, "utf8")) : null;
  if (patches) await context.addInitScript(compareShaders, { patches, block });
  if (movie) {
    await context.addInitScript(offscreenAudio);
    await context.addInitScript(instrumentMix);
  }
  if (survey) await context.addInitScript(observeReview);
  // Unity's own heap is a WebAssembly memory, which the page heap figures
  // leave out.
  await context.addInitScript(() => {
    for (const key of ["instantiate", "instantiateStreaming"]) {
      const load = WebAssembly[key];
      WebAssembly[key] = async (...args) => {
        const result = await load.apply(WebAssembly, args);
        for (const value of [...Object.values((result.instance ?? result).exports), ...Object.values(args[1]?.env ?? {})])
          if (value instanceof WebAssembly.Memory) window.gameHeap = value;
        return result;
      };
    }
  });
  const page = game = await context.newPage();
  // Read only the aggregate counters printed by the player. Never
  // forward arbitrary console output, room URLs or ticket diagnostics.
  page.on("console", entry => {
    const line = entry.text().split("\n", 1)[0].trim();
    if (/^(?:Island opened: \d+ ms of work|Page memory: \d+ MB before the island)/.test(line) ||
        /^Camera spans us mean\/max over 300 frames(?: [A-Za-z]+ \d+\/\d+){9,14}$/.test(line) ||
        /^Web intervals over 300 frames: collected \d+, stalls \d+\/\d+, max us \d+\/\d+, managed KiB \d+$/.test(line))
      console.log(line);
  });
  page.on("requestfailed", r => console.log("Request failed", r.resourceType(), r.failure()?.errorText));
  page.on("crash", () => console.error("Browser renderer crashed"));
  page.on("pageerror", e => console.error("Page exception", e.message.startsWith("Patch ") ? e.message : e.name));
  const cdp = await context.newCDPSession(page);
  const clock = () => page.evaluate(() => performance.now());
  const frame = () => page.evaluate(() => new Promise(done =>
    requestAnimationFrame(() => requestAnimationFrame(() => done()))));
  const memory = async () => {
    const { usedSize, backingStorageSize } = await cdp.send("Runtime.getHeapUsage");
    const gameHeapBytes = await page.evaluate(() => window.gameHeap?.buffer.byteLength ?? null);
    return { gameHeapBytes, jsHeapBytes: usedSize, backingStorageBytes: backingStorageSize };
  };
  await menu(page);
  console.log("Unity menu ready");
  const menuMs = await clock();
  if (quality) {
    // From the room name: seed, Create room, Join with a code, Settings. The
    // quality slider starts at the third stop in a fresh profile.
    for (const key of ["Tab", "Tab", "Tab", "Tab", "Enter", "Tab"]) await menuKey(page, key);
    const steps = grades.indexOf(quality) - 2;
    for (let i = 0; i < Math.abs(steps); ++i) await menuKey(page, steps < 0 ? "ArrowLeft" : "ArrowRight");
    save("settings.png", await page.screenshot());
    // Four more sliders and two switches come before Done.
    for (let i = 0; i < 7; ++i) await menuKey(page, "Tab");
    await menuKey(page, "Enter");
  }
  const name = "Voyage";
  for (const key of [...name, "Tab", ...seed, "Tab"]) await menuKey(page, key);
  const peer = observe(page, host, seed, course, source);
  peers.push(peer);
  const created = page.waitForResponse(r => r.request().method() === "POST" &&
    new URL(r.url()).pathname === "/play/api/rooms");
  const start = await clock();
  await menuKey(page, "Enter");
  const room = await (await created).json();
  assert.ok(room.seed === seed && room.name === name);
  // The private build repeats the scenery and cast when K is down as the
  // island is mounted.
  if (crowd) await page.keyboard.down("k");
  try { await prepareFlight(page, chapter, () => seated(page, peer)); }
  finally { if (crowd) await page.keyboard.up("k"); }
  assert.equal(peer.seat, 0);
  await frame();
  const ready = await clock();
  const startupMemory = await memory();
  const device = await page.locator("#unity-canvas").evaluate(canvas => {
    const gl = canvas.getContext("webgl2");
    const ext = gl.getExtension("WEBGL_debug_renderer_info");
    const renderer = ext ? gl.getParameter(ext.UNMASKED_RENDERER_WEBGL) : gl.getParameter(gl.RENDERER);
    return { renderer, width: gl.drawingBufferWidth, height: gl.drawingBufferHeight, dpr: devicePixelRatio,
      attributes: gl.getContextAttributes(), timers: gl.getSupportedExtensions().includes("EXT_disjoint_timer_query_webgl2") };
  });
  console.log("Actual device", device);
  assert.match(device.renderer, /Metal.*Apple M5/i, "Expected the M5 hardware renderer");
  assert.equal(device.width, viewport.width * dpr);
  assert.equal(device.height, viewport.height * dpr);
  if (seats > 1) {
    const admissions = await Promise.all(Array.from({ length: seats - 1 }, async () => {
      const browser = await launch(host, true);
      guests.push(browser);
      const guest = await browser.newPage({ viewport: { width: 400, height: 300 } });
      const observer = observe(guest, host, seed, undefined, source);
      peers.push(observer);
      await guest.goto(page.url());
      await seated(guest, observer);
      return { guest, observer };
    }));
    assert.deepEqual(peers.map(p => p.seat).sort(), [0, 1, 2, 3]);
    if (voyage) await Promise.all(admissions.map(({ guest, observer }) => clearDeck(guest, observer, peer)));
  }
  await look(page, peer, async () => {}, !berth);
  if (movie) {
    paceLook(page);
    await page.evaluate(() => window.prepareMix());
  }
  await delay(5000);
  if (movie) recording = await record(page, cdp, dir, 2);
  // Walk the deck and look all round, noting memory once a minute.
  const walk = async () => {
    for (let i = 0; i <= +minutes; ++i) {
      await cdp.send("HeapProfiler.collectGarbage");
      soak.push({ minute: i, ms: await clock(), ...await memory() });
      console.log("Memory", soak.at(-1));
      for (const until = Date.now() + 60_000; i < +minutes && Date.now() < until;)
        for (const key of ["w", "ArrowRight", "s", "ArrowRight"]) await page.keyboard.press(key, { delay: 900 });
    }
  };
  // Ahead of a flight the walk only passes the time, so night can be timed.
  if (survey && +minutes) await walk();
  const startMs = await clock();
  const mark = async name => {
    await frame();
    const { tick, x, z, yaw, pitch } = peer.last;
    shots[name] = { ms: await clock(), tick, x, z, yaw, pitch };
    if (voyage) {
      const { state, phase } = peer.last;
      assert.equal(state.players.length, seats, "Crew missing at " + name);
      shots[name].transfer = { phase, clock: state.clock, grip: state.carrying, won: state.won,
        crew: state.players.map(({ credit, trophies }) => ({ credit, trophies })) };
    }
    if (mode === "stills") save(name + ".png", await page.screenshot());
    if (recording) {
      const { ms, jpeg } = await recording.still(shots[name].ms);
      shots[name].imageMs = ms;
      save(name + ".jpg", jpeg);
      // Allow time to read the offer and hear the reply at a real stall.
      if (["counter", "work", "accepted", "hire", "equipped"].includes(name)) await delay(1200);
      if (["deck", "entrance", "coffer", "tideglass", "cradle"].includes(name)) await delay(850);
    }
    const heap = await page.evaluate(() => window.gameHeap?.buffer.byteLength ?? 0);
    console.log("Observed", name, tick, Math.round(heap / 1e6) + " MB game heap");
  };
  await mark("deck");
  if (berth) {
    // The first view the player gets, before the turn towards the launch.
    // No input or forced collections between these marks. Include the
    // final six-second tail in the requested number of minutes.
    for (let i = 1; i < +minutes; ++i) {
      await delay(60_000);
      await mark("minute-" + i);
    }
    await delay(54_000);
    assert.equal(peer.last.yaw, peer.first.yaw);
    assert.equal(peer.last.pitch, peer.first.pitch);
    if (mode === "stills" || movie) await mark("settled");
  } else if (scenario !== "deck" && (!survey || voyage)) {
    await board(page, peer);
    await mark("launch");
    await page.keyboard.down("e");
    try { await peer.until("departure", s => s.phase > 0); }
    finally { await page.keyboard.up("e"); }
    await peer.until("arrival", s => s.landed, 60_000);
    assert.ok(Math.abs(peer.last.z - peer.first.z) > 27);
    await mark("pier");
    if (scenario === "sight") await approach(page, peer, mark, false);
    if (market) await visitMarket(page, peer, mark, scenario === "watch");
    if (inland) await visitRuins(page, peer, mark);
    if (voyage) checkReturn = await bringHome(page, peer, mark);
  } else if (scenario === "deck" && +minutes) await walk();
  else if (scenario === "deck") await delay(24_000);
  if (!survey || voyage) await delay(6000);
  checkReturn?.();
  if (survey) {
    const inspect = notes && (async () => {
      const picture = recording ? async () => (await recording.still(await clock())).jpeg
                                : () => page.screenshot();
      const picks = await fieldbook(page, menuKey, mark, delay, picture);
      save("inspector.json", JSON.stringify(picks, null, 2) + "\n");
    });
    const trace = await review(page, peer, chapter, voyage, menuKey, mark, delay, inspect);
    save("review.json", JSON.stringify(trace, null, 2) + "\n");
    checkReturn?.();
  }
  const endMs = await clock();
  const mix = await recording?.finish();
  const endMemory = await memory();
  const frames = await page.evaluate(() => window.readDraws());
  const measured = frames.filter(row => row.ms >= startMs && row.ms <= endMs);
  save("frames.json", JSON.stringify(frames));
  if (patches) {
    const shaders = await page.evaluate(() => window.readShaders());
    save("shaders.json", JSON.stringify(shaders));
    console.log("Patched shaders", shaders.hits);
    assert.ok(shaders.hits.flat().every(n => n > 0), "A shader patch matched nothing");
    assert.equal(shaders.idle.length, 0, "Left no draws out: " + shaders.idle);
    versions = compareTurns(measured, shaders);
    console.table(versions);
  }
  const finalTick = peer.last.tick;
  await Promise.all(peers.map(p => p.until("connected until finish", s => s.tick >= finalTick && s.captain)));
  const { revision, content, generator, protocol, schema } = host.identity;
  report = { seed, scenario, revision, content, generator, protocol, schema,
    chart: saveSurvey(host.chart(), save), survey: host.survey, viewport, mode,
    omit: omit || null, uncapped: uncapped === "1", crowd: crowd === "1", quality: quality || grades[2], soak, versions,
    browser: viewer.version(), machine: readFileSync(join(work, "machine"), "utf8").trim().split("\n"), device,
    seats, finalTick, mix, warmupMs: startMs - ready, menuMs, creationToSeatMs: ready - start,
    loadMs: menuMs + ready - start, startupMemory, endMemory, startMs, endMs, shots,
    ...summarize(measured), ...detail(measured), through: legs(measured, shots) };
  save("measurement.json", JSON.stringify(report, null, 2) + "\n");
  await context.close();
} catch (error) {
  // Preserve the failure without logging URLs, browser storage or tickets.
  await recording?.failed(shots).catch(() => console.error("Could not finish the failed capture"));
  const last = peers[0]?.last;
  if (last) {
    const { tick, ack, x, z, yaw, pitch, bearing, offer, state } = last;
    console.error("Last public observation", { tick, ack, x, z, yaw, pitch, bearing, offer, state });
    const recent = [...peers[0].samples.values()].slice(-900)
      .map(({ tick, ack, x, z, offer, state }) => ({ tick, ack, x, z, offer, strike: state?.leverTick,
        raised: state?.sluice, life: state?.life, health: state?.health, fever: state?.fever,
        hit: state?.hit, crew: state?.players?.map(({ x, z, life }) => ({ x, z, life })) }));
    save("failure-actions.json", JSON.stringify(recent));
    save("failure-stages.json", JSON.stringify(shots));
    const frames = await game.evaluate(() => window.readDraws()).catch(() => []);
    save("failure-frames.json", JSON.stringify(frames));
    if (patchFile) {
      const shaders = await game.evaluate(() => window.readShaders()).catch(() => null);
      if (shaders) save("failure-shaders.json", JSON.stringify(shaders));
    }
    if (survey) {
      const trace = await game.evaluate(() => window.readReview()).catch(() => []);
      save("failure-review.json", JSON.stringify(trace));
    }
    if (mode === "stills") await game.screenshot().then(png => save("failure.png", png)).catch(() => {});
  }
  throw error;
} finally {
  try {
    await Promise.all(guests.map(browser => browser.close()));
    await viewer?.close();
  } finally {
    pipe?.end();
    for (const socket of channels) socket.destroy();
    site.close();
    if (control.listening) control.close();
    try { await Promise.all(peers.map(p => p.stop())); }
    finally { await cleanup?.(); }
  }
}
save("report.json", JSON.stringify(report, null, 2) + "\n");
console.log("Render intervals", report.fps, report.p50Ms, report.p95Ms, report.p99Ms, report.maxMs);
if (movie) {
  const { mix } = report;
  save("mix.json", JSON.stringify(mix, null, 2) + "\n");
  encode(dir, mix);
  console.log("Captured", mix.pictures, "images and", mix.samples, "stereo samples");
  assert.ok(mix.peak > 0.0001 && mix.rms > 0.00001, "Missing or silent game audio");
  assert.ok(!mix.durationMismatch && mix.longestSilentMs < 50 && mix.longestUnscheduledMs < 50 &&
    mix.maxClockStepMs < 50 && mix.maxClockDriftMs < 50, "Audio continuity failed. Inspect mix.json.");
}

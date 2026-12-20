import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import { createHash } from "node:crypto";
import { once } from "node:events";
import { resolve } from "node:path";
import room from "../checks/Fixtures/room-v1.json" with { type: "json" };
import { createInterface } from "node:readline";
import { setTimeout as delay } from "node:timers/promises";

// Paired builds can have a newer chart recipe than the capture tools.
export const decoderFor = (source = resolve(import.meta.dirname, "../..")) =>
  resolve(source, "tools/checks/bin/Release/net10.0/Checks.dll");

// Retain the exact survey supplied by the local rehearsal authority.
// A second build with the same seed is an independent control.
export function saveSurvey(chart, save) {
  assert.ok(Buffer.isBuffer(chart) && chart.length > 0 && chart.length <= room.host.chartBytes,
    "Invalid chart size");
  save("survey.chart", chart);
  return createHash("sha256").update(chart).digest("hex");
}

// The authority already bounds the single sealed chart. It is commonly
// larger than the entire reply queue and can still be draining when the
// welcome arrives. Count only framed observations against that queue.
export function observations(input) {
  let pending = 0, started = false;
  function send(body, done) {
    const length = Buffer.alloc(4);
    length.writeUInt32LE(body.length);
    input.write(length);
    input.write(body, done);
  }
  return {
    chart(body) {
      assert.ok(!started, "Unexpected second chart");
      assert.ok(body.length > 0 && body.length <= room.host.chartBytes, "Invalid chart size");
      started = true;
      send(body);
    },
    frame(body) {
      assert.ok(started, "Observation before chart");
      const bytes = 4 + body.length;
      assert.ok(pending + bytes <= 8 * 1024 * 1024, "Browser frame observer stalled");
      pending += bytes;
      send(body, () => { pending -= bytes; });
    }
  };
}

// Playwright sees only ordinary game traffic. Do not trace the handshake,
// cookies, storage or URLs. Pass the public part of the welcome and the same
// update packets the browser receives through the game's normal C# decoder.
export function observe(page, host, seed, course, source) {
  const child = spawn("dotnet", [decoderFor(source), "browser-frames", seed, ...(course ? [course] : [])], { stdio: ["pipe", "pipe", "inherit"] });
  const samples = new Map();
  let error, seat, first, last, closed = false, disposed = false;
  function fail(e) { error ??= e; }
  const exit = once(child, "exit").catch(e => { fail(e); return [1]; });
  child.stdin.on("error", fail);
  child.on("exit", code => {
    if (!disposed || code !== 0) fail(new Error("Public browser frame decoder exited early"));
  });
  createInterface({ input: child.stdout }).on("line", line => {
    try {
      const state = JSON.parse(line);
      first ??= state;
      last = state;
      samples.set(state.tick, state);
      if (samples.size > 5400) samples.delete(samples.keys().next().value);
    } catch (e) { fail(e); }
  });
  const input = observations(child.stdin);
  page.on("websocket", socket => {
    if (!/^\/play\/rooms\/[0-9a-f]{32}\/join$/.test(new URL(socket.url()).pathname)) return;
    let ready = false, confirmed = false;
    socket.on("close", () => { closed = true; });
    socket.on("framesent", ({ payload }) => {
      if (payload.length === 49) ready = true;
      if (ready && payload.length === 16) confirmed = true;
    });
    socket.on("framereceived", ({ payload }) => {
      if (!confirmed || disposed || error) return;
      try {
        assert.ok(Buffer.isBuffer(payload));
        if (seat === undefined) {
          assert.ok(payload.length > 41 && payload.readUInt32LE() === 0 && payload[4] < 4, "Expected a seat welcome");
          seat = payload[4];
          input.chart(host.chart());
          input.frame(payload.subarray(21));
        } else input.frame(payload);
      } catch (e) { fail(e); }
    });
  });
  return {
    samples,
    get seat() { return seat; },
    get first() { return first; },
    get last() { return last; },
    async until(label, condition, ms = 20_000) {
      const end = performance.now() + ms;
      for (;;) {
        if (error) throw error;
        assert.ok(!closed, "Browser disconnected before " + label);
        if (last && condition(last)) return last;
        assert.ok(performance.now() < end, "Timed out waiting for " + label);
        await delay(25);
      }
    },
    async stop() {
      if (disposed) return;
      disposed = true;
      if (seat === undefined || error) {
        const failure = error;
        child.kill();
        await exit;
        if (failure) throw failure;
        return;
      }
      child.stdin.end(Buffer.alloc(4));
      const [code] = await exit;
      assert.equal(code, 0, "Browser frame validation failed");
      if (error) throw error;
    }
  };
}

import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import { once } from "node:events";
import { fileURLToPath } from "node:url";
import { createInterface } from "node:readline";
import { setTimeout as delay } from "node:timers/promises";

const decoder = fileURLToPath(new URL("../checks/bin/Release/net10.0/Checks.dll", import.meta.url));

// Playwright sees only ordinary game traffic. Do not trace the handshake,
// cookies, storage or URLs. Pass the public part of the welcome and the same
// update packets the browser receives through the game's normal C# decoder.
export function observe(page, host, seed, market = false) {
  const child = spawn("dotnet", [decoder, "browser-frames", seed, ...(market ? ["market"] : [])], { stdio: ["pipe", "pipe", "inherit"] });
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
  function packet(body) {
    assert.ok(child.stdin.writableLength < 8 * 1024 * 1024, "Browser frame observer stalled");
    const length = Buffer.alloc(4);
    length.writeUInt32LE(body.length);
    child.stdin.write(length);
    child.stdin.write(body);
  }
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
          packet(host.chart());
          packet(payload.subarray(21));
        } else packet(payload);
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

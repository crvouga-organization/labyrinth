import assert from "node:assert/strict";
import { appendFileSync, mkdirSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { execFileSync } from "node:child_process";
import { setTimeout as delay } from "node:timers/promises";
import { mixTiming } from "./metrics.mjs";

// A remote Mac can report "running" while its physical device has
// stopped requesting audio buffers. Let Chromium clock the graph itself.
// This is installed before page load only for the offscreen movie rig.
export function offscreenAudio() {
  window.AudioContext = class Offscreen extends window.AudioContext {
    constructor(options = {}) {
      super({ ...options, sinkId: { type: "none" } });
      if (this.sinkId?.type !== "none") throw new Error("No silent Web Audio output");
    }
  };
}

// This module is installed in the private test page only. The worklet is a
// second connection on the final gain, with silent output. No microphone,
// rescheduling, replayed samples or modifications to the running game.
export function instrumentMix() {
  const outputs = new Set();
  const connect = GainNode.prototype.connect;
  GainNode.prototype.connect = function (target, ...args) {
    const result = connect.call(this, target, ...args);
    if (target === this.context.destination) outputs.add(this);
    return result;
  };
  const scheduled = new WeakMap();
  const ranges = new WeakMap();
  const stop = AudioBufferSourceNode.prototype.stop;
  AudioBufferSourceNode.prototype.stop = function (...args) {
    const result = stop.apply(this, args);
    const range = ranges.get(this);
    if (range) range[1] = Math.max(0, Math.min(range[1], (args[0] || this.context.currentTime) - range[0]));
    return result;
  };
  const start = AudioBufferSourceNode.prototype.start;
  AudioBufferSourceNode.prototype.start = function (...args) {
    const result = start.apply(this, args);
    if (this.buffer && [...outputs].some(node => node.context === this.context)) {
      const offset = args[1] ?? 0, length = this.buffer.duration - offset;
      const range = [args[0] ?? this.context.currentTime, Math.min(length, args[2] ?? length), offset];
      ranges.set(this, range);
      if (!scheduled.has(this.context)) scheduled.set(this.context, []);
      scheduled.get(this.context).push(range);
    }
    return result;
  };
  window.prepareMix = async () => {
    const active = [...outputs].filter(node => node.context.state === "running");
    if (active.length !== 1) throw new Error("Expected one active game gain bus, found " + active.length);
    const bus = active[0], ctx = bus.context;
    const source = `
      class Monitor extends AudioWorkletProcessor {
        constructor() {
          super();
          this.samples = new Int16Array(32768);
          this.sent = 0;
          this.used = 0;
          this.port.onmessage = ({ data }) => {
            if (data === "start") { this.armed = true; return; }
            this.done = true;
            this.flush();
            this.port.postMessage(null);
          };
        }
        flush() {
          if (!this.used) return;
          const block = this.samples.slice(0, this.used);
          this.port.postMessage({ frame: this.first, offset: this.sent, block }, [block.buffer]);
          this.sent += this.used / 2;
          this.used = 0;
        }
        process([input], [output]) {
          if (this.done) return false;
          if (!this.armed) return true;
          if (this.used && this.first + this.used / 2 !== currentFrame) this.flush();
          for (let i = 0; i < output[0].length; ++i) {
            if (!this.used) this.first = currentFrame + i;
            for (let c = 0; c < 2; ++c) {
              const value = input[c] ? input[c][i] : 0;
              this.samples[this.used++] = Math.round(Math.min(1, Math.max(-1, value)) * 32767);
            }
            if (this.used === this.samples.length) this.flush();
          }
          return true;
        }
      }
      registerProcessor("stereo-monitor", Monitor);
    `;
    const url = URL.createObjectURL(new Blob([source], { type: "text/javascript" }));
    try { await ctx.audioWorklet.addModule(url); } finally { URL.revokeObjectURL(url); }
    const tap = new AudioWorkletNode(ctx, "stereo-monitor", { channelCount: 2, channelCountMode: "explicit" });
    let sent = Promise.resolve();
    const finished = new Promise((resolve, reject) => {
      tap.onprocessorerror = () => reject(new Error("Audio capture worklet failed"));
      tap.port.onmessage = ({ data }) => {
        if (!data) return resolve(sent);
        const bytes = new Uint8Array(data.block.buffer);
        const encoded = btoa(String.fromCharCode(...bytes));
        sent = sent.then(() => window.saveBlock(data.offset, data.frame, encoded));
      };
    });
    let startMs, origin;
    window.startMix = () => {
      startMs = performance.now();
      origin = ctx.currentTime;
      tap.port.postMessage("start");
    };
    connect.call(bus, tap);
    tap.connect(ctx.destination);
    window.endMix = async () => {
      const endMs = performance.now(), until = ctx.currentTime;
      let deadline;
      try {
        if (ctx.state !== "running") throw new Error("Game sound stopped during recording");
        tap.port.postMessage("finish");
        const timeout = new Promise((_, reject) => {
          deadline = setTimeout(() => reject(new Error("Timed out draining game audio")), 30_000);
        });
        await Promise.race([finished, timeout]);
        return { startMs, endMs, origin, until, rate: ctx.sampleRate, scheduled: scheduled.get(ctx) ?? [],
          silentOutput: ctx.sinkId?.type === "none" };
      } finally {
        clearTimeout(deadline);
        tap.port.close();
        tap.disconnect();
        bus.disconnect(tap);
      }
    };
  };
}

// Scheduled source coverage and rendered stereo silence are independent.
// A full-length recording of a starving mixer must not pass the audio check.
export function coverage(scheduled, start, end) {
  let until = start, missing = 0, longest = 0, offsets = 0, maxOffset = 0;
  for (const [time, duration, offset] of [...scheduled].sort((a, b) => a[0] - b[0]).concat([[end, 0]])) {
    if (time < end && time + duration > start && offset > 0) {
      ++offsets;
      maxOffset = Math.max(maxOffset, offset);
    }
    const gap = Math.max(0, Math.min(time, end) - until);
    missing += gap;
    longest = Math.max(longest, gap);
    until = Math.max(until, time + duration);
  }
  return { unscheduledMs: 1000 * missing, longestUnscheduledMs: 1000 * longest,
    sourcesWithOffset: offsets, maxOffsetMs: 1000 * maxOffset };
}

export function stereo(write) {
  let first, next, samples = 0, peak = 0, energy = 0, quiet = 0, longest = 0;
  let ahead = 0, behind = 0, maxStep = 0, maxDrift = 0;
  return {
    push(offset, frame, bytes) {
      assert.ok(Number.isSafeInteger(frame) && frame >= 0 && bytes.length && bytes.length % 4 === 0);
      first ??= frame;
      assert.equal(offset, samples, "Missing or repeated audio packet");
      const step = frame - (next ?? first);
      maxStep = Math.max(maxStep, Math.abs(step));
      maxDrift = Math.max(maxDrift, Math.abs(frame - first - offset));
      if (step > 0) ahead += step;
      if (step < 0) behind -= step;
      samples += bytes.length / 4;
      next = frame + bytes.length / 4;
      for (let i = 0; i < bytes.length; i += 4) {
        const l = bytes.readInt16LE(i), r = bytes.readInt16LE(i + 2);
        energy += l * l + r * r;
        peak = Math.max(peak, Math.abs(l), Math.abs(r));
        quiet = l || r ? 0 : quiet + 1;
        longest = Math.max(longest, quiet);
      }
      write(bytes);
    },
    summary({ startMs, endMs, origin, until, rate, scheduled, silentOutput = false }) {
      assert.ok(next > first, "No stereo samples");
      const firstMs = startMs + 1000 * (first / rate - origin);
      const timing = mixTiming(firstMs, endMs, 1000 * samples / rate);
      // A throttled output clock can lose wall time even if every sample
      // on that clock was scheduled and recorded. Compare all three spans.
      const contextMs = Number.isFinite(until) ? 1000 * (until - first / rate) : null;
      const gaps = coverage(scheduled, first / rate, next / rate);
      return { startMs: firstMs, endMs, rate, samples, silentOutput,
        contextMs, contextShortfallMs: contextMs == null ? null : timing.elapsedMs - contextMs,
        peak: peak / 32767, rms: Math.sqrt(energy / (2 * samples)) / 32767,
        longestSilentMs: 1000 * longest / rate, ...timing, ...gaps,
        clockForwardFrames: ahead, clockBackwardFrames: behind, maxClockStepMs: 1000 * maxStep / rate,
        maxClockDriftMs: 1000 * maxDrift / rate };
    }
  };
}

// Chromium timestamps each delivered image even at very low frame rates.
// Hold it until the next timestamp. An optional stride limits the bandwidth
// used to ship pictures from a high-refresh display, never the game clock.
export async function record(page, cdp, dir, everyNthFrame = 1) {
  const frames = [];
  const folder = join(dir, "pictures");
  mkdirSync(folder, { mode: 0o700 });
  const pcm = join(dir, "mix.s16le");
  const monitor = stereo(bytes => appendFileSync(pcm, bytes));
  await page.exposeFunction("saveBlock", (offset, frame, data) => monitor.push(offset, frame, Buffer.from(data, "base64")));
  const epoch = await page.evaluate(() => performance.timeOrigin);
  const receive = ({ sessionId, metadata, data }) => {
    cdp.send("Page.screencastFrameAck", { sessionId }).catch(() => {});
    const ms = metadata.timestamp * 1000 - epoch;
    if (!Number.isFinite(ms) || (frames.length && ms <= frames.at(-1).ms)) return;
    const file = frames.length + ".jpg";
    writeFileSync(join(folder, file), Buffer.from(data, "base64"));
    frames.push({ ms, file });
  };
  cdp.on("Page.screencastFrame", receive);
  await cdp.send("Page.startScreencast", { format: "jpeg", quality: 95, everyNthFrame });
  await page.evaluate(() => window.startMix());
  // A synchronous PNG readback can itself stall a software renderer.
  // Keep the game running and use the next timestamped picture instead.
  async function still(mark) {
    const deadline = performance.now() + 30_000;
    while (!frames.length || frames.at(-1).ms < mark) {
      assert.ok(performance.now() < deadline, "Timed out waiting for a screencast picture");
      await delay(25);
    }
    const { ms, file } = frames.find(f => f.ms >= mark);
    return { ms, jpeg: readFileSync(join(folder, file)) };
  }
  async function drain() {
    let mix;
    try {
      mix = monitor.summary(await page.evaluate(() => window.endMix()));
    } finally {
      try { await cdp.send("Page.stopScreencast"); }
      finally {
        cdp.off("Page.screencastFrame", receive);
        writeFileSync(join(dir, "pictures.json"), JSON.stringify(frames));
      }
    }
    assert.ok(frames.length > 1 && Number.isFinite(frames[0].ms), "No timed pictures");
    const start = mix.startMs, end = start + mix.decodedMs;
    const take = frames.filter(f => f.ms < end);
    assert.ok(take.length, "No screencast pictures during the recorded audio");
    while (take.length > 1 && take[1].ms <= start) take.shift();
    const cuts = take.map((f, i) => {
      const duration = (take[i + 1]?.ms ?? end) - (i ? f.ms : start);
      return "file " + f.file + "\nduration " + (duration / 1000).toFixed(6) + "\n";
    });
    writeFileSync(join(folder, "capture.txt"), cuts.join("") + "file " + take.at(-1).file + "\n");
    return { ...mix, pictures: frames.length, everyNthFrame };
  }
  // A missed waypoint still has a real sound track. Drain it while the page
  // is alive, even when a later assertion fails after a normal drain.
  let result;
  const finish = () => result ??= drain();
  async function failed(shots) {
    const mix = await finish().catch(() => null);
    writeFileSync(join(dir, "failure-capture.json"), JSON.stringify({ failed: true, shots, mix }, null, 2) + "\n",
      { flag: "wx", mode: 0o600 });
  }
  return { still, finish, failed };
}

export function encode(dir, mix) {
  // Encode after shutdown so FFmpeg never competes with the game for CPU.
  execFileSync("ffmpeg", ["-nostdin", "-n", "-loglevel", "error", "-threads", "2",
    "-f", "concat", "-i", "pictures/capture.txt", "-f", "s16le", "-ar", String(mix.rate),
    "-ac", "2", "-i", "mix.s16le", "-t", (mix.samples / mix.rate).toFixed(6),
    "-vf", "fps=25", "-c:v", "libx264", "-pix_fmt", "yuv420p",
    "-threads", "3", "-preset", "fast", "-crf", "19", "-c:a", "aac", "-b:a", "160k",
    "-movflags", "+faststart", "game.mp4"], { cwd: dir });
  rmSync(join(dir, "pictures"), { recursive: true });
}

import { test } from "node:test";
import assert from "node:assert/strict";
import { runInNewContext } from "node:vm";
import { detail, distribution, instrumentDetail, legs, travel } from "./probe.mjs";
import { caught, checkBank } from "./home.mjs";
import { moveMouse, paceLook } from "./sail.mjs";

test("a short lever sound can arrive between reads, but a stale sound cannot prove the catch", () => {
  const latest = { tick: 74, offer: null, state: { sluice: true, leverTick: 0 } };
  const samples = new Map([[69, { state: { leverTick: 68 } }], [74, latest]]);
  assert.equal(caught(samples, 68, latest), false);
  samples.set(70, { state: { leverTick: 70 } });
  assert.equal(caught(samples, 68, latest), true);
  assert.equal(caught(samples, 68, { ...latest, offer: "Latch" }), false);
  assert.equal(caught(samples, 68, { ...latest, state: { sluice: false } }), false);
});

test("paced turns preserve the total CSS motion even if the display misses a repaint", async () => {
  const events = [];
  let now = 0;
  const page = { locator: () => ({ evaluate: (fn, args) =>
    runInNewContext("(" + fn.toString() + ")(canvas,args)", {
      args, canvas: { width: 5120, getBoundingClientRect: () => ({ width: 2560 }),
        dispatchEvent: event => events.push(event) },
      performance: { now: () => now }, requestAnimationFrame: cb => { now += now === 17 ? 50 : 17; cb(); },
      MouseEvent: class { constructor(key, params) { Object.assign(this, params); } }
    }) }) };
  await moveMouse(page, -511, 61);
  const simple = events.pop();
  paceLook(page);
  await moveMouse(page, -511, 61);
  assert.ok(events.length > 10);
  for (const k of ["movementX", "movementY"]) assert.equal(events.reduce((n, e) => n + e[k], 0), simple[k]);
});

test("a stall overlapping two observed actions stays in the next rendered interval", () => {
  const frames = [0, 16.67, 33.33, 100, 116.67].map(ms => ({ ms, stamp: ms, draws: 20 }));
  const marks = { deck: { ms: 1 }, lock: { ms: 36 }, open: { ms: 42 }, exit: { ms: 101 } };
  const parts = legs(frames, marks);
  assert.equal(parts.lock.frames, 2);
  assert.equal(parts.exit.stalls, 1);
  assert.equal(parts.finish.frames, 1);
  assert.equal(Object.values(parts).reduce((sum, p) => sum + p.frames, 0), frames.length - 1);
  assert.equal(Object.values(parts).reduce((sum, p) => sum + p.missedRefreshes, 0), detail(frames).missedRefreshes);
  assert.throws(() => legs(frames, { ...marks, later: { ms: 32 } }), /marker/);
});

test("missing counters stay unmeasured, and missed refreshes are distinct from callback jitter", () => {
  assert.equal(distribution([undefined, NaN, Infinity]), null);
  assert.deepEqual(distribution([16, 7, 8, null, 20]), { n: 4, p50: 8, p95: 20, p99: 20, max: 20 });
  assert.equal(detail([]).missedRefreshes, null);
  assert.equal(detail([{ ms: 3 }, { ms: 19 }]).missedRefreshes, null);
  const report = detail([0, 16.67, 50, 66.67, 116.67].map(stamp => ({ stamp })));
  assert.equal(report.missedRefreshes, 3);
  assert.equal(report.animationIntervals.n, 4);
  assert.equal(report.gpu, null);
  assert.equal(report.rgbaBytes, null);
  assert.deepEqual(report.trianglesByViewport, {});
});

test("a missing eye breaks a walk and rising on the swell is not forward travel", () => {
  assert.equal(travel([{}, { eye: [2, 3, 4] }]), null);
  const rows = [[0, 1, 0], [3, 2, 4], [3, 3, 4], null, [9, 0, 9], [9, 1, 9]]
    .map((eye, i) => ({ eye, ms: i * 16, draws: 1 }));
  assert.deepEqual(legs(rows, {}).finish.travel, {
    metres: 5, perFrame: { n: 3, p50: 0, p95: 5, p99: 5, max: 5 }, repeats: 2, longest: 1, sameEye: 0
  });
  rows[2].eye[1] = rows[1].eye[1];
  const stopped = travel(rows);
  assert.equal(stopped.sameEye, 1);
  assert.equal(stopped.repeats, 2);
  assert.equal(stopped.metres, 5);
});

test("the davits lower on the spot but an actual pause at sea counts", () => {
  const rows = [0, 0, 0, 0, .5, 1, 2, 2, 3, 3.5, 4, 4].map((z, i) =>
    ({ eye: [7, 9 - i, z], ms: i * 16, stamp: i * 16, draws: 1 }));
  const shots = { launch: { ms: 16 }, pier: { ms: 176 } };
  const { pier } = legs(rows, shots);
  assert.equal(pier.frames, 10);
  assert.equal(pier.travel.repeats, 4);
  assert.equal(pier.underway.perFrame.n, 3);
  assert.equal(pier.underway.repeats, 1);
  assert.equal(pier.underway.metres, 2);
  assert.equal(legs(rows.map(({ eye, ...row }) => row), shots).pier.underway, null);
});

test("main callbacks and delayed timer results stay paired across disjoint periods", () => {
  let now = 10, n = 0, current, disjoint = false;
  const callbacks = [], disposed = [];
  class Context {
    TEXTURE_2D = 3553;
    RGBA = 6408;
    FLOAT = 5126;
    HALF_FLOAT = 5131;
    UNSIGNED_BYTE = 5121;
    texSubImage2D(...args) { return args.at(-1); }
    TRIANGLES = 4;
    TRIANGLE_STRIP = 5;
    TRIANGLE_FAN = 6;
    QUERY_RESULT_AVAILABLE = 11;
    QUERY_RESULT = 12;
    getExtension() { return { TIME_ELAPSED_EXT: 1, GPU_DISJOINT_EXT: 2 }; }
    getParameter(key) { assert.equal(key, 2); return disjoint; }
    createQuery() { return ++n; }
    beginQuery(type, id) { assert.equal(type, 1); assert.ok(!current); current = id; }
    endQuery(type) { assert.equal(type, 1); assert.ok(current); current = null; }
    getQueryParameter(id, param) { return param === this.QUERY_RESULT_AVAILABLE ? true : id * 2e6; }
    deleteQuery(id) { disposed.push(id); }
    viewport() {}
    colorMask() {}
    useProgram() {}
    getUniformLocation() { return {}; }
    uniform3fv(location, values, offset, length) { assert.equal(length, 3); assert.equal(offset, 2); }
    uniform3f() {}
    shaderSource() {}
    attachShader() {}
    linkProgram(program) { assert.equal(program.id, 7); now += 6; }
    getProgramParameter(program, key) { assert.equal(program.id + key, 11); now += 3; return 1; }
    drawArrays() { now += 1; }
    drawRangeElements() { now += 1; }
    drawElementsInstanced() { now += 2; }
  }
  const gl = new Context();
  const window = { requestAnimationFrame(fn) { callbacks.push(fn); return callbacks.length; } };
  class Canvas {
    id = "unity-canvas";
    getContext() { return gl; }
  }
  runInNewContext("(" + instrumentDetail.toString() + ")()", {
    window, HTMLCanvasElement: Canvas, WebGL2RenderingContext: Context, performance: { now: () => now },
  });
  new Canvas().getContext("webgl2");
  const scene = {}, overlay = {};
  const eye = gl.getUniformLocation(scene, "_WorldSpaceCameraPos");
  const other = gl.getUniformLocation(scene, "_SomeLight");
  const heap = new Float32Array([0, 0, 4, 2, 6, 0]);
  const memory = new ArrayBuffer(512 * 1024);
  const bones = new Float32Array(memory);
  const contact = new Uint8Array(memory);
  const terrain = new Uint16Array(memory);
  function frame(stamp) {
    window.requestAnimationFrame(() => {
      if (stamp === 0) {
        assert.equal(gl.texSubImage2D(gl.TEXTURE_2D, 0, 0, 0, 194, 32, gl.RGBA, gl.FLOAT, bones, 32), 32);
        // Different context, other format, and a pixel buffer offset.
        new Context().texSubImage2D(gl.TEXTURE_2D, 0, 0, 0, 1, 1, gl.RGBA, gl.FLOAT, bones);
        gl.texSubImage2D(gl.TEXTURE_2D, 0, 0, 0, 1, 1, 6407, gl.FLOAT, bones);
        gl.texSubImage2D(gl.TEXTURE_2D, 0, 0, 0, 1, 1, gl.RGBA, gl.FLOAT, 0);
      } else if (stamp === 16.67) {
        gl.texSubImage2D(gl.TEXTURE_2D, 0, 0, 0, 192, 192, gl.RGBA, gl.HALF_FLOAT, terrain);
        for (let i = 0; i < 2; ++i)
          gl.texSubImage2D(gl.TEXTURE_2D, 0, 0, 17, 192, 1, gl.RGBA, gl.UNSIGNED_BYTE, contact);
      }
      gl.useProgram(scene);
      gl.uniform3f(other, 0, 0, 0);
      if (stamp === 0) gl.uniform3fv(eye, heap, 2, 3);
      if (stamp === 16.67) gl.uniform3f(eye, 7, 8, 9);
      if (stamp === 16.67) {
        const program = { id: 7 }, shader = {};
        gl.shaderSource(shader, "test");
        const copy = {};
        gl.shaderSource(copy, "_BlitTexture _LabResolve");
        gl.attachShader(program, copy);
        gl.attachShader(program, shader);
        gl.linkProgram(program);
        assert.equal(gl.getProgramParameter(program, 4), 1);
      }
      gl.viewport(0, 0, 512, 512);
      gl.colorMask(false, false, false, false);
      if (stamp === 50) gl.useProgram(overlay);
      gl.drawArrays(gl.TRIANGLE_STRIP, 0, 4);
      gl.viewport(0, 0, 2560, 1440);
      gl.drawRangeElements(gl.TRIANGLES, 0, 6, 6);
      gl.colorMask(true, true, true, false);
      gl.drawElementsInstanced(gl.TRIANGLES, 9, 0, 0, 7);
    });
    callbacks.shift()(stamp);
  }
  frame(0);
  frame(16.67);
  disjoint = true;
  frame(33.33);
  const rows = window.readDraws();
  assert.equal(rows.length, 3);
  heap.fill(0);
  assert.deepEqual(Array.from(rows[0].eye), [4, 2, 6]);
  assert.deepEqual(Array.from(rows[1].eye), [7, 8, 9]);
  assert.deepEqual(Array.from(rows[2].eye), [7, 8, 9]);
  assert.equal(rows[0].gpuMs, 2);
  assert.equal(rows[1].gpuMs, undefined);
  assert.equal(rows[2].gpuMs, undefined);
  assert.equal(rows[0].mainMs, 4);
  assert.deepEqual(disposed, [1, 2]);
  const report = detail(rows);
  assert.deepEqual({ ...rows[0].rgbaUpdates }, { "194x32x16": 1 });
  assert.deepEqual({ ...rows[1].rgbaUpdates }, { "192x192x8": 1, "192x1x4": 2 });
  assert.equal(rows[2].rgbaBytes, 0);
  assert.equal(report.rgbaBytes.p50, 97 * 1024);
  assert.equal(report.rgbaBytes.max, 192 * 192 * 8 + 192 * 4 * 2);
  assert.equal(report.beforeDraw.max, 9);
  assert.equal(report.programs.n, 2);
  assert.equal(report.programs.max, 6);
  assert.equal(rows[1].programCalls[1].key, "getProgramParameter");
  assert.deepEqual(Array.from(rows[1].programCalls[1].lengths), ["_BlitTexture _LabResolve".length, 4]);
  assert.ok(rows[1].programCalls.every(call => call.sceneCopy));
  assert.equal(rows[1].mainMs, 13);
  assert.equal(rows[1].draws, 3);
  assert.deepEqual({ ...rows[1].maskedDraws }, { "512x512": 1, "2560x1440": 1 });
  assert.deepEqual({ ...rows[1].colourDraws }, { "2560x1440": 1 });
  assert.equal(report.triangles.p95, 25);
  assert.equal(report.trianglesByViewport["512x512"].p50, 2);
  assert.equal(report.trianglesByViewport["2560x1440"].p50, 23);
  frame(50);
  assert.equal(rows[3].eye, undefined);
});

for (const hunt of [false, true]) test(`one trophy per sailor and the correct credit with Hunt=${hunt}`, () => {
  const first = { huntMarket: hunt ? {} : null, trip: { reward: 3 } };
  const before = Array.from({ length: 4 }, (_, i) => ({ credit: i, trophies: 2 }));
  const players = before.map(({ credit }) => ({ credit: hunt ? credit : credit + 3, trophies: 3 }));
  const after = { won: true, players };
  checkBank(before, after, first);
  assert.throws(() => checkBank(before, { ...after, won: false }, first), /secured/);
  assert.throws(() => checkBank(before, { ...after, players: players.slice(1) }, first));
  players[3].credit += 3;
  assert.throws(() => checkBank(before, after, first), /payout/);
  players[3].credit -= 3;
  players[2].trophies--;
  assert.throws(() => checkBank(before, after, first), /trophy/);
  players[2].trophies += 2;
  assert.throws(() => checkBank(before, after, first), /trophy/);
});

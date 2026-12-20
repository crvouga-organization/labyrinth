import { summarize } from "./metrics.mjs";

// Keep this out of the normal timing run. Driver and GPU measurements add
// overhead. Correlate results by the animation callback that submitted them.
export function instrumentDetail() {
  const rows = [];
  const pending = [];
  const request = window.requestAnimationFrame.bind(window);
  const getContext = HTMLCanvasElement.prototype.getContext;
  let gl, timer, active, inFrame;
  let area = "";
  HTMLCanvasElement.prototype.getContext = function (...args) {
    const result = getContext.apply(this, args);
    if (args[0] === "webgl2" && result && this.id === "unity-canvas" && result !== gl) {
      gl = result;
      timer = gl.getExtension("EXT_disjoint_timer_query_webgl2");
    }
    return result;
  };

  // Associate triangles with the viewport that actually submitted them.
  // The drawing buffer also includes UI, so its size alone can hide an
  // internal resolution change or a differently sized shadow pass.
  const viewport = WebGL2RenderingContext.prototype.viewport;
  WebGL2RenderingContext.prototype.viewport = function (x, y, width, height) {
    if (this === gl) area = width + "x" + height;
    return viewport.call(this, x, y, width, height);
  };

  // A missing shadow pass can ask the driver for a new shader long
  // after launch. Time only the game's calls. Never force a compilation
  // status read or a flush to attribute the delay.
  for (const key of ["compileShader", "linkProgram", "getShaderParameter", "getProgramParameter"]) {
    const method = WebGL2RenderingContext.prototype[key];
    if (!method) continue;
    WebGL2RenderingContext.prototype[key] = function (...args) {
      if (!inFrame || this !== gl) return method.apply(this, args);
      const begin = performance.now();
      const result = method.apply(this, args);
      (inFrame.programCalls ??= []).push({ key, ms: performance.now() - begin });
      return result;
    };
  }

  function collect() {
    if (!pending.length) return;
    const invalid = gl.getParameter(timer.GPU_DISJOINT_EXT);
    while (pending.length) {
      const { query, row } = pending[0];
      if (!invalid && !gl.getQueryParameter(query, gl.QUERY_RESULT_AVAILABLE)) break;
      if (!invalid) {
        const ns = gl.getQueryParameter(query, gl.QUERY_RESULT);
        if (ns > 0) row.gpuMs = ns / 1e6;
      }
      gl.deleteQuery(query);
      pending.shift();
    }
  }

  for (const [key, index, instances] of [
    ["drawArrays", 2], ["drawElements", 1], ["drawRangeElements", 3],
    ["drawArraysInstanced", 2, 3], ["drawElementsInstanced", 1, 4],
  ]) {
    const draw = WebGL2RenderingContext.prototype[key];
    WebGL2RenderingContext.prototype[key] = function (...args) {
      if (inFrame && this === gl) {
        if (!inFrame.draws) {
          inFrame.firstMs = performance.now();
          collect();
          if (timer && pending.length < 16) {
            active = gl.createQuery();
            if (active) gl.beginQuery(timer.TIME_ELAPSED_EXT, active);
          }
        }
        ++inFrame.draws;
        const count = args[index];
        const n = args[0] === gl.TRIANGLES ? Math.floor(count / 3)
          : (args[0] === gl.TRIANGLE_STRIP || args[0] === gl.TRIANGLE_FAN) ? Math.max(0, count - 2) : 0;
        const triangles = n * (instances === undefined ? 1 : args[instances]);
        inFrame.triangles += triangles;
        const target = area || gl.drawingBufferWidth + "x" + gl.drawingBufferHeight;
        inFrame.viewports[target] = (inFrame.viewports[target] ?? 0) + triangles;
      }
      return draw.apply(this, args);
    };
  }
  window.requestAnimationFrame = callback => request(stamp => {
    const row = inFrame = { stamp, ms: performance.now(), draws: 0, triangles: 0, viewports: {} };
    try { callback(stamp); }
    finally {
      inFrame = null;
      if (active) {
        gl.endQuery(timer.TIME_ELAPSED_EXT);
        pending.push({ query: active, row });
        active = null;
      }
      if (row.draws) {
        row.mainMs = performance.now() - row.ms;
        rows.push(row);
      }
    }
  });
  window.readDraws = () => rows;
}

export function distribution(values) {
  const all = values.filter(Number.isFinite).sort((a, b) => a - b);
  if (!all.length) return null;
  const rank = q => all[Math.ceil(q * all.length) - 1];
  return { n: all.length, p50: rank(.50), p95: rank(.95), p99: rank(.99), max: all.at(-1) };
}

// 16.67 ms exceedances include phase jitter on a synchronized display.
// Keep those alongside missed refresh slots inferred from callback timestamps.
export function detail(rows) {
  const refresh = 1000 / 60;
  const stamps = rows.slice(1).map((row, i) => row.stamp - rows[i].stamp);
  const views = new Map();
  for (const { viewports } of rows) {
    if (!viewports) continue;
    for (const [name, count] of Object.entries(viewports)) {
      if (!views.has(name)) views.set(name, []);
      views.get(name).push(count);
    }
  }
  return {
    mainThread: distribution(rows.map(r => r.mainMs)),
    beforeDraw: distribution(rows.map(r => r.firstMs - r.ms)),
    programs: distribution(rows.flatMap(r => (r.programCalls ?? []).map(call => call.ms))),
    gpu: distribution(rows.map(r => r.gpuMs)),
    triangles: distribution(rows.map(r => r.triangles)),
    trianglesByViewport: Object.fromEntries([...views].map(([name, values]) => [name, distribution(values)])),
    animationIntervals: distribution(stamps),
    missedRefreshes: stamps.length && stamps.every(Number.isFinite)
      ? stamps.reduce((sum, dt) => sum + Math.max(0, Math.round(dt / refresh) - 1), 0) : null,
  };
}

// Grade the interval that crossed a marker too, even if the next marker
// was reached before a single new frame. A slow transition must stay in
// the report. The frame at rest immediately before each cut is the anchor.
export function legs(rows, shots) {
  if (rows.length < 2) throw new Error("No render intervals to grade");
  const parts = {};
  let start = 0, last = -Infinity;
  for (const [name, { ms }] of [...Object.entries(shots), ["finish", { ms: rows.at(-1).ms }]]) {
    if (!Number.isFinite(ms) || ms < last && name !== "finish") throw new Error("Invalid marker time");
    last = ms;
    let end = start;
    while (end + 1 < rows.length && rows[end + 1].ms <= ms) ++end;
    if (end === start) continue;
    const span = rows.slice(start, end + 1);
    const { missedRefreshes, gpu, mainThread } = detail(span);
    parts[name] = { fromMs: span[0].ms, throughMs: span.at(-1).ms,
      ...summarize(span), missedRefreshes, gpu, mainThread };
    start = end;
  }
  return parts;
}

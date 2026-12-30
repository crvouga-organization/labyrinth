import { summarize } from "./metrics.mjs";

// Keep this out of the normal timing run. Driver and GPU measurements add
// overhead. Correlate results by the animation callback that submitted them.
export function instrumentDetail() {
  const rows = [];
  const pending = [];
  const request = window.requestAnimationFrame.bind(window);
  const getContext = HTMLCanvasElement.prototype.getContext;
  let gl, timer, active, inFrame;
  let area = "", masked = false;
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

  // A steady callback rate can still show a stop-start walk. Observe the
  // eye sent to the scene, without a readback or another call to the driver.
  // Keep only three numbers, never a view of the player's WebAssembly heap.
  // Uniforms persist between draws. A held pose commonly skips the
  // upload entirely. Attribute it only to a program actually drawn.
  const eyes = new WeakMap(), positions = new WeakMap();
  let used;
  const api = WebGL2RenderingContext.prototype;
  // Count the rectangles issued from the heap. The source view often
  // spans all of WebAssembly memory, even for a one-row update.
  const update = api.texSubImage2D;
  api.texSubImage2D = function (target, level, x, y, w, h, format, type, data) {
    if (inFrame && this === gl && target === gl.TEXTURE_2D && format === gl.RGBA && ArrayBuffer.isView(data)) {
      const bytes = type === gl.FLOAT ? 16 : type === gl.HALF_FLOAT ? 8 : type === gl.UNSIGNED_BYTE ? 4 : 0;
      if (bytes) {
        const key = w + "x" + h + "x" + bytes;
        const sizes = inFrame.rgbaUpdates ??= {};
        sizes[key] = (sizes[key] ?? 0) + 1;
        inFrame.rgbaBytes += w * h * bytes;
      }
    }
    return update.apply(this, arguments);
  };
  const mask = api.colorMask;
  api.colorMask = function (r, g, b, a) {
    if (this === gl) masked = !(r || g || b || a);
    return mask.apply(this, arguments);
  };
  const use = api.useProgram;
  api.useProgram = function (program) {
    if (this === gl) used = program;
    return use.call(this, program);
  };
  const locate = api.getUniformLocation;
  api.getUniformLocation = function (program, name) {
    const location = locate.call(this, program, name);
    if (location && name === "_WorldSpaceCameraPos") eyes.set(location, program);
    return location;
  };
  const vector = api.uniform3fv, scalar = api.uniform3f;
  api.uniform3fv = function (location, values, offset = 0) {
    if (this === gl && eyes.has(location))
      positions.set(eyes.get(location), [values[offset], values[offset + 1], values[offset + 2]]);
    return vector.apply(this, arguments);
  };
  api.uniform3f = function (location, x, y, z) {
    if (this === gl && eyes.has(location)) positions.set(eyes.get(location), [x, y, z]);
    return scalar.apply(this, arguments);
  };

  // A missing shadow pass can ask the driver for a new shader long
  // after launch. Time only the game's calls. Never force a compilation
  // status read or a flush to attribute the delay.
  const sources = new WeakMap(), stages = new WeakMap(), sceneCopy = new WeakSet();
  const source = api.shaderSource, attach = api.attachShader;
  api.shaderSource = function (shader, text) {
    if (this === gl) {
      sources.set(shader, text.length);
      if (text.includes("_LabResolve") && text.includes("_BlitTexture")) sceneCopy.add(shader);
      else sceneCopy.delete(shader);
    }
    return source.apply(this, arguments);
  };
  api.attachShader = function (program, shader) {
    if (this === gl) {
      if (!stages.has(program)) stages.set(program, []);
      stages.get(program).push(sources.get(shader));
      if (sceneCopy.has(shader)) sceneCopy.add(program);
    }
    return attach.apply(this, arguments);
  };
  for (const key of ["compileShader", "linkProgram", "getShaderParameter", "getProgramParameter"]) {
    const method = WebGL2RenderingContext.prototype[key];
    if (!method) continue;
    WebGL2RenderingContext.prototype[key] = function (...args) {
      if (key === "linkProgram") positions.delete(args[0]);
      if (!inFrame || this !== gl) return method.apply(this, args);
      const begin = performance.now();
      const result = method.apply(this, args);
      const call = { key, ms: performance.now() - begin, lengths: stages.get(args[0]) ?? sources.get(args[0]) };
      if (sceneCopy.has(args[0])) call.sceneCopy = true;
      (inFrame.programCalls ??= []).push(call);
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
        if (!inFrame.eye && positions.has(used)) inFrame.eye = positions.get(used);
        const count = args[index];
        const n = args[0] === gl.TRIANGLES ? Math.floor(count / 3)
          : (args[0] === gl.TRIANGLE_STRIP || args[0] === gl.TRIANGLE_FAN) ? Math.max(0, count - 2) : 0;
        const triangles = n * (instances === undefined ? 1 : args[instances]);
        inFrame.triangles += triangles;
        const target = area || gl.drawingBufferWidth + "x" + gl.drawingBufferHeight;
        inFrame.viewports[target] = (inFrame.viewports[target] ?? 0) + triangles;
        const batches = masked ? inFrame.maskedDraws : inFrame.colourDraws;
        batches[target] = (batches[target] ?? 0) + 1;
      }
      return draw.apply(this, args);
    };
  }
  window.requestAnimationFrame = callback => request(stamp => {
    const row = inFrame = { stamp, ms: performance.now(), draws: 0, triangles: 0, rgbaBytes: 0,
      viewports: {}, maskedDraws: {}, colourDraws: {} };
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

// Horizontal displacement across adjacent submitted frames. Stationary
// frames are expected at a counter. Compare the same continuous crossing or
// walk between runs. Never bridge a missing sample or count it as a stop.
export function travel(rows) {
  const steps = [];
  let held = 0, longest = 0, distance = 0, sameEye = 0;
  for (let i = 1; i < rows.length; ++i) {
    const a = rows[i - 1].eye, b = rows[i].eye;
    const step = a && b ? Math.hypot(b[0] - a[0], b[2] - a[2]) : NaN;
    if (!Number.isFinite(step)) { held = 0; continue; }
    steps.push(step);
    distance += step;
    held = step === 0 ? held + 1 : 0;
    if (held && Number.isFinite(a[1]) && a[1] === b[1]) ++sameEye;
    longest = Math.max(longest, held);
  }
  return steps.length ? { metres: distance, perFrame: distribution(steps),
    repeats: steps.filter(d => d === 0).length, longest, sameEye } : null;
}

// The launch spends the first seconds lowering straight down on the
// davits. A time trim counts some of that as a frozen camera. Only
// score travel once the eye clears a metre at both ends. Keep every
// interior pause and all the original samples in the frame timing.
function underway(rows) {
  const first = rows.find(r => r.eye), last = rows.findLast(r => r.eye);
  if (!first || first === last) return null;
  const clear = (a, b) => a.eye && Math.hypot(a.eye[0] - b.eye[0], a.eye[2] - b.eye[2]) >= 1;
  const begin = rows.findIndex(r => clear(r, first));
  const end = rows.findLastIndex(r => clear(r, last));
  if (begin < 0 || end <= begin) return null;
  return travel(rows.slice(begin, end + 1));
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
    rgbaBytes: distribution(rows.map(r => r.rgbaBytes)),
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
      ...summarize(span), missedRefreshes, gpu, mainThread, travel: travel(span) };
    if (name === "pier" && shots.launch) parts[name].underway = underway(span);
    start = end;
  }
  return parts;
}

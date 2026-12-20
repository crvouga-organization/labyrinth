// Install before Unity obtains the WebGL context. Count submitted WebGL calls
// between animation callbacks, including instancing. Skip idle callbacks.
export function instrument() {
  let draws = 0;
  const rows = [];
  for (const gl of [WebGLRenderingContext, WebGL2RenderingContext]) {
    for (const key of ["drawArrays", "drawElements", "drawArraysInstanced",
      "drawElementsInstanced", "drawRangeElements"]) {
      const fn = gl.prototype[key];
      if (!fn) continue;
      gl.prototype[key] = function (...args) {
        ++draws;
        return fn.apply(this, args);
      };
    }
  }
  function sample(stamp) {
    if (draws) rows.push({ ms: performance.now(), stamp, draws });
    draws = 0;
    requestAnimationFrame(sample);
  }
  requestAnimationFrame(sample);
  window.readDraws = () => rows.slice();
}

// A throttled audio thread can produce a shorter recording even with a
// strong signal. Measure the shortfall against the independent page clock.
// A matching duration alone cannot prove continuity or synchronization.
export function mixTiming(startMs, endMs, decodedMs) {
  const elapsedMs = endMs - startMs;
  if (!(elapsedMs > 0 && decodedMs > 0 && Number.isFinite(elapsedMs) && Number.isFinite(decodedMs)))
    throw new Error("Invalid audio duration");
  const shortfallMs = elapsedMs - decodedMs;
  return { elapsedMs, decodedMs, shortfallMs, durationMismatch: Math.abs(shortfallMs) > 250 };
}

export function summarize(rows) {
  if (rows.length < 2) throw new Error("No measurable WebGL intervals");
  const deltas = rows.slice(1).map((row, i) => row.ms - rows[i].ms);
  const elapsed = rows.at(-1).ms - rows[0].ms;
  const rank = (sorted, q) => sorted[Math.ceil(q * sorted.length) - 1];
  const sorted = deltas.toSorted((a, b) => a - b);
  const calls = rows.slice(1).map(r => r.draws).sort((a, b) => a - b);
  let slowest = null;
  for (let i = 0, j = 0; i < rows.length && rows[i].ms + 5000 <= rows.at(-1).ms; i++) {
    while (j + 1 < rows.length && rows[j + 1].ms <= rows[i].ms + 5000) ++j;
    if (!slowest || j - i < slowest.frames) slowest = { startMs: rows[i].ms, frames: j - i };
  }
  return { frames: deltas.length, durationMs: elapsed, fps: deltas.length * 1000 / elapsed,
    meanMs: elapsed / deltas.length, p50Ms: rank(sorted, .5), p95Ms: rank(sorted, .95),
    p99Ms: rank(sorted, .99), maxMs: sorted.at(-1), overBudget: deltas.filter(t => t > 16.67).length,
    stalls: deltas.filter(t => t >= 50).length, slowestFiveSeconds: slowest,
    drawCallsP50: rank(calls, .5), drawCallsP95: rank(calls, .95) };
}

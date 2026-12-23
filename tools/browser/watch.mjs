// What a finished build says and does while it starts: the console, what it
// loads, every growth of its heap and, when asked, each exception and the state
// of every draw. The build keeps no names and prints no managed exception, so
// both are read from the game's own memory. Nothing here goes into the player.

// Runs in the page before the game. Costs nothing between growths.
export function watchHeap() {
  const grow = WebAssembly.Memory.prototype.grow;
  window.growths = [];
  WebAssembly.Memory.prototype.grow = function (pages) {
    const from = this.buffer.byteLength, result = grow.call(this, pages);
    window.growths.push({
      ms: Math.round(performance.now()), from, to: this.buffer.byteLength,
      callers: [...(new Error().stack ?? "").matchAll(/wasm-function\[(\d+)\]/g)].map(m => +m[1]),
    });
    return result;
  };
}

// Runs in the page before the game. window.recordStates() then notes one frame:
// a pass may ask for a state that Unity leaves out, such as coverage without colour.
export function watchStates() {
  const P = WebGL2RenderingContext.prototype, made = new Map(), seen = new Map(), names = new Map();
  let on = false;
  for (const key of ["renderbufferStorageMultisample", "renderbufferStorage", "texStorage2D"]) {
    const plain = P[key];
    P[key] = function (...a) {
      const size = key + " " + a.slice(1).join(",");
      made.set(size, (made.get(size) ?? 0) + 1);
      return plain.apply(this, a);
    };
  }
  const named = (gl, program) => {
    if (!names.has(program)) {
      const found = [];
      for (let i = gl.getProgramParameter(program, gl.ACTIVE_UNIFORMS) - 1; i >= 0; --i) {
        const name = gl.getActiveUniform(program, i).name;
        if (name.startsWith("_Lab") && gl.getUniformLocation(program, name)) found.push(name);
      }
      const length = gl.getAttachedShaders(program).reduce((n, s) => n + gl.getShaderSource(s).length, 0);
      names.set(program, found.sort().join(" ") + " (" + length + ")");
    }
    return names.get(program);
  };
  for (const key of ["drawArrays", "drawElements", "drawArraysInstanced", "drawElementsInstanced"]) {
    const plain = P[key];
    P[key] = function (...a) {
      if (on) {
        const get = name => this.getParameter(this[name]);
        const state = JSON.stringify({
          program: named(this, get("CURRENT_PROGRAM")), size: [...get("VIEWPORT")].slice(2), samples: get("SAMPLES"),
          coverage: this.isEnabled(this.SAMPLE_ALPHA_TO_COVERAGE), colour: get("COLOR_WRITEMASK").some(Boolean),
          depth: this.isEnabled(this.DEPTH_TEST) ? get("DEPTH_FUNC") : 0, writes: get("DEPTH_WRITEMASK"),
          offset: this.isEnabled(this.POLYGON_OFFSET_FILL), blend: this.isEnabled(this.BLEND),
        });
        seen.set(state, (seen.get(state) ?? 0) + 1);
      }
      return plain.apply(this, a);
    };
  }
  window.recordStates = () => new Promise(done => requestAnimationFrame(() => {
    on = true;
    requestAnimationFrame(() => {
      on = false;
      done({ targets: [...made], draws: [...seen].map(([state, count]) => ({ count, ...JSON.parse(state) })) });
      seen.clear();
    });
  }));
}

// Each different error or warning once, with its count at the end.
export function listen(page) {
  const said = new Map();
  page.on("console", message => {
    // What the game says about its own loading, whole.
    if (/^(Island opened|Page memory|Programs)/.test(message.text())) return console.log(message.text());
    if (!["error", "warning"].includes(message.type())) return;
    const text = message.text().replace(/https?:\/\/\S+/g, "URL").slice(0, 700), count = (said.get(text) ?? 0) + 1;
    said.set(text, count);
    if (count === 1) console.log("Console", message.type(), text);
  });
  return said;
}

export async function loading(cdp) {
  const paths = new Map(), files = [];
  await cdp.send("Network.enable");
  cdp.on("Network.responseReceived", e => paths.set(e.requestId, new URL(e.response.url, "https://x").pathname));
  cdp.on("Network.loadingFinished", e => files.push({ path: paths.get(e.requestId), bytes: e.encodedDataLength }));
  return (draws, times) => ({
    ...times,
    longest: draws.slice(1).map((d, i) => ({ from: Math.round(draws[i].ms), ms: Math.round(d.ms - draws[i].ms) }))
      .toSorted((a, b) => b.ms - a.ms).slice(0, 6),
    megabytes: files.reduce((sum, f) => sum + f.bytes, 0) / 1e6,
    files: files.toSorted((a, b) => b.bytes - a.bytes).slice(0, 8),
  });
}

// Stops wherever the build throws, reads the exception out of the paused frame
// and lets it go on. Far too slow for any timing.
export async function exceptions(cdp, most = 80) {
  const seen = new Map();
  cdp.on("Debugger.paused", async event => {
    try {
      const values = new Set();
      for (const { callFrameId } of event.callFrames.slice(0, 4)) {
        const { result } = await cdp.send("Debugger.evaluateOnCallFrame", { callFrameId, returnByValue: true, expression: `(() => {
          const out = [];
          for (const set of [locals, stack]) for (let i = 0; i < 40 && set[i] !== undefined; ++i) {
            const n = Number(typeof set[i] === "object" && set[i] ? set[i].value : set[i]);
            if (Number.isFinite(n)) out.push(n >>> 0);
          }
          return out; })()` });
        for (const n of Array.isArray(result?.value) ? result.value : []) if (n > 1024) values.add(n);
      }
      const { result } = await cdp.send("Runtime.evaluate", { returnByValue: true, expression: `(${thrown})(${JSON.stringify([...values])})` });
      const callers = event.callFrames.slice(0, 32).map(f => (f.functionName || "?") + "@" + (f.location.columnNumber ?? 0));
      const key = JSON.stringify([event.reason, result?.value, callers]), count = (seen.get(key) ?? 0) + 1;
      seen.set(key, count);
      if (count === 1 && seen.size <= most) console.log("Thrown", key.slice(0, 3500));
    } catch (error) {
      console.log("An exception could not be read:", error.message.slice(0, 200));
    } finally {
      await cdp.send("Debugger.resume").catch(() => {});
    }
  });
  await cdp.send("Debugger.enable");
  await cdp.send("Debugger.setPauseOnExceptions", { state: "all" });
  return seen;
}

// In the page: which of these numbers are managed exceptions, or point to one.
// An object starts with its class, a class holds its name at 8 and its
// namespace at 12, an exception its message at 12, a string its length at 8.
export function thrown(values) {
  const heap = window.gameHeap;
  if (!heap) return null;
  const view = new DataView(heap.buffer), word = p => p > 0 && p + 4 <= view.byteLength ? view.getUint32(p, true) : 0;
  const name = p => {
    let text = "";
    for (let c; p > 0 && p < view.byteLength && text.length < 80 && (c = view.getUint8(p)); ++p) text += String.fromCharCode(c);
    return text;
  };
  const string = p => {
    const length = word(p + 8);
    if (!p || length > 600 || p + 12 + 2 * length > view.byteLength) return null;
    let text = "";
    for (let i = 0; i < length; ++i) text += String.fromCharCode(view.getUint16(p + 12 + 2 * i, true));
    return text;
  };
  const found = new Map();
  for (const value of values) for (const at of [value, word(value)]) {
    const type = word(at), kind = name(word(type + 8));
    if (/^[A-Z][A-Za-z]*(Exception|Error)$/.test(kind)) found.set(at, [name(word(type + 12)) + "." + kind, string(word(at + 12))]);
  }
  return [...found.values()];
}

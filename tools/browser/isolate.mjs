// Install after a frame recorder and before Unity obtains its context. Leave
// one kind of GPU work out of an unmodified build, so the change in frame
// time measures what that work costs. The picture is wrong on purpose.
// Never use a run with an omission as evidence of the game's performance.
export const omissions = ["shadows", "foliage", "opaque", "pixels", "scene"];

export function isolate(omit) {
  const gl2 = WebGL2RenderingContext.prototype;
  const kinds = new WeakMap();
  let square = false, scene = false, foliage = false;
  const viewport = gl2.viewport, use = gl2.useProgram;
  gl2.viewport = function (x, y, width, height) {
    // The sun map is the only square target drawn with triangles. UI and
    // the scene share the canvas dimensions.
    square = width === height;
    // Keep every vertex, cull and clip but leave almost nothing to shade.
    if (omit === "pixels" && !square) return viewport.call(this, x, y, 8, 8);
    return viewport.call(this, x, y, width, height);
  };
  gl2.useProgram = function (program) {
    if (program) {
      if (!kinds.has(program)) kinds.set(program, {
        foliage: this.getUniformLocation(program, "_LabPage") !== null,
        // The district transforms are in a uniform block on WebGL. Their
        // locations are null even when the program samples the contact map.
        scene: this.getUniformLocation(program, "_Contacts") !== null ||
               this.getUniformLocation(program, "_ContactMap") !== null,
      });
      ({ foliage, scene } = kinds.get(program));
    }
    return use.call(this, program);
  };
  const skip = () => omit === "shadows" ? square :
    omit === "foliage" ? foliage : omit === "opaque" ? scene && !foliage && !square :
    omit === "scene" ? square || scene || foliage : false;
  for (const key of ["drawArrays", "drawElements", "drawRangeElements", "drawArraysInstanced", "drawElementsInstanced"]) {
    const draw = gl2[key];
    gl2[key] = function (...args) { if (!skip()) return draw.apply(this, args); };
  }
}

// Try shading changes on an existing build. Each named patch is a list of
// [from, to] pairs of exact text in the translated shaders. Every version is
// linked beside the original and the run switches between them every few
// frames. A fanless machine slows as it warms, so versions measured in
// separate runs cannot be compared. Install before Unity obtains its context.
// A version can also be an object that leaves draws out, to find what each
// kind costs: { pass: "sun" | "eye", foliage, depth: true | false, min, max } with
// index counts. "shader" matches text in either linked shader. Every field
// is optional. { first: "other" } draws the solid
// scene twice: depth alone with the version called other, then colour. A name starting with ! stays on
// throughout, for a still picture.
export const block = 48, settle = 12;

export function compareShaders({ patches, block }) {
  const gl2 = WebGL2RenderingContext.prototype;
  const names = ["original", ...Object.keys(patches)];
  const lists = names.slice(1).map(name => Array.isArray(patches[name]) ? patches[name] : []);
  const omit = [null, ...names.slice(1).map(name => Array.isArray(patches[name]) ? null : patches[name])];
  const hits = lists.map(list => list.map(() => 0));
  const skipped = names.map(() => 0), kinds = new WeakMap(), matches = new WeakMap();
  let square = false, colour = true, program = null, draws = [];
  const seen = [], turns = [];
  const texts = new WeakMap(), programs = new WeakMap(), places = new WeakMap();
  const pinned = names.findIndex(name => name.startsWith("!"));
  let arm = Math.max(0, pinned), order = [], random = 7, count = 0, last = -1, current = null, bound = null;
  const real = {};
  for (const key of ["shaderSource", "linkProgram", "useProgram", "bindAttribLocation",
    "getUniformLocation", "uniformBlockBinding"]) real[key] = gl2[key];

  gl2.shaderSource = function (shader, text) {
    texts.set(shader, text);
    if (text.includes("_Lab") || text.includes("_ContactMap")) seen.push(text);
    return real.shaderSource.call(this, shader, text);
  };
  const attributes = new WeakMap();
  gl2.bindAttribLocation = function (program, index, name) {
    if (!attributes.has(program)) attributes.set(program, []);
    attributes.get(program).push([index, name]);
    return real.bindAttribLocation.call(this, program, index, name);
  };
  gl2.linkProgram = function (program) {
    const shaders = this.getAttachedShaders(program);
    // WebGL may detach shaders after linking. Resolve the filters once, while
    // both sources are available, outside the timed draw loop.
    matches.set(program, omit.map(rule => !rule?.shader ||
      shaders.some(shader => texts.get(shader).includes(rule.shader))));
    const versions = [program];
    names.slice(1).forEach((name, i) => {
      let changed = false;
      const next = shaders.map(shader => {
        let text = texts.get(shader);
        lists[i].forEach(([from, to], j) => {
          if (!text.includes(from)) return;
          ++hits[i][j];
          changed = true;
          text = text.replaceAll(from, to);
        });
        return text;
      });
      if (!changed) return void versions.push(program);
      const twin = this.createProgram();
      shaders.forEach((shader, j) => {
        const copy = this.createShader(this.getShaderParameter(shader, this.SHADER_TYPE));
        real.shaderSource.call(this, copy, next[j]);
        this.compileShader(copy);
        this.attachShader(twin, copy);
      });
      for (const [index, name] of attributes.get(program) ?? [])
        real.bindAttribLocation.call(this, twin, index, name);
      real.linkProgram.call(this, twin);
      if (!this.getProgramParameter(twin, this.LINK_STATUS))
        throw new Error("Patch " + name + " does not link: " + this.getProgramInfoLog(twin) +
          this.getAttachedShaders(twin).map(s => this.getShaderInfoLog(s)).join());
      versions.push(twin);
    });
    if (versions.some(p => p !== program))
      programs.set(program, { versions, log: new Map(), stamp: 0, done: versions.map(() => 0),
        at: versions.map(() => new Map()) });
    return real.linkProgram.call(this, program);
  };
  gl2.uniformBlockBinding = function (program, index, binding) {
    const set = programs.get(program);
    if (set) {
      const name = this.getActiveUniformBlockName(program, index);
      for (const twin of set.versions.slice(1)) {
        const place = this.getUniformBlockIndex(twin, name);
        if (twin !== program && place !== this.INVALID_INDEX) real.uniformBlockBinding.call(this, twin, place, binding);
      }
    }
    return real.uniformBlockBinding.call(this, program, index, binding);
  };
  gl2.getUniformLocation = function (program, name) {
    const place = real.getUniformLocation.call(this, program, name);
    if (place && programs.has(program)) places.set(place, name);
    return place;
  };
  gl2.useProgram = function (next) {
    program = next;
    current = program ? programs.get(program) : null;
    bound = current ? null : program;
    if (!current) return real.useProgram.call(this, program);
  };
  // Keep the latest value of each uniform and hand it to whichever version
  // draws next. Every version, the original included, pays the same cost.
  for (const key of Object.getOwnPropertyNames(gl2)) {
    if (!/^uniform(\d|Matrix)/.test(key)) continue;
    const set = real[key] = gl2[key];
    gl2[key] = function (place, ...args) {
      const name = current && place && places.get(place);
      if (!name) return set.call(this, place, ...args);
      // Unity passes its entire heap with an offset and a length. Keep
      // only the values. A plain array comes without either.
      const i = args.findIndex(a => ArrayBuffer.isView(a));
      const values = i < 0 ? args : args.slice(0, i);
      if (i >= 0) {
        const from = args[i + 1] ?? 0, length = args[i + 2] || args[i].length - from;
        values.push(args[i].slice(from, from + length));
      }
      current.log.set(name, { key, values, stamp: ++current.stamp });
    };
  }
  function prepare(gl) {
    if (!current) return;
    const program = current.versions[arm];
    if (bound !== program) real.useProgram.call(gl, bound = program);
    if (current.done[arm] === current.stamp) return;
    const at = current.at[arm];
    for (const [name, { key, values, stamp }] of current.log) {
      if (stamp <= current.done[arm]) continue;
      if (!at.has(name)) at.set(name, real.getUniformLocation.call(gl, program, name));
      if (at.get(name)) real[key].call(gl, at.get(name), ...values);
    }
    current.done[arm] = current.stamp;
  }
  for (const key of ["drawArrays", "drawElements", "drawRangeElements", "drawArraysInstanced", "drawElementsInstanced"]) {
    const draw = real[key] = gl2[key];
    gl2[key] = function (...args) {
      if (!kinds.has(program)) kinds.set(program, this.getUniformLocation(program, "_LabPage") !== null);
      const kind = { pass: square ? "sun" : "eye", foliage: kinds.get(program), depth: !colour,
        count: key === "drawArrays" || key === "drawArraysInstanced" ? args[2] : key === "drawRangeElements" ? args[3] : args[1] };
      if (!arm) draws.push(kind);
      const rule = omit[arm];
      if (rule && !rule.first && matches.get(program)[arm] && (!rule.pass || rule.pass === kind.pass) && kind.count >= (rule.min ?? 0) &&
          kind.count <= (rule.max ?? Infinity) && (rule.foliage === undefined || rule.foliage === kind.foliage) &&
          (rule.depth === undefined || rule.depth === kind.depth))
        return void ++skipped[arm];
      prepare(this);
      return draw.apply(this, args);
    };
  }
  // Hold solid draws back, lay down all their depth, then colour them. Only
  // the state tracked here may differ between held draws. Any other change
  // draws them first.
  const first = omit.map(rule => rule?.first ? names.indexOf(rule.first) : -1);
  const flushes = {};
  if (first.some(i => i > 0)) {
    let held = [], vao = null, cull = true, face = 1029;
    const blocks = new Map(), range = gl2.bindBufferRange, base = gl2.bindBufferBase;
    const vertex = gl2.bindVertexArray, use = gl2.useProgram, enable = gl2.enable, disable = gl2.disable, side = gl2.cullFace;
    const depth = gl2.depthFunc, mask = gl2.colorMask, offset = gl2.polygonOffset;
    const flush = (gl, why) => {
      if (!held.length) return;
      const list = held, now = { program, vao, cull, face, blocks: new Map(blocks) }, turn = arm;
      held = [];
      flushes[why] = (flushes[why] ?? 0) + 1;
      const play = d => {
        use.call(gl, d.program);
        vertex.call(gl, d.vao);
        (d.cull ? enable : disable).call(gl, gl.CULL_FACE);
        side.call(gl, d.face);
        for (const [i, args] of d.blocks) range.call(gl, gl.UNIFORM_BUFFER, i, ...args);
      };
      mask.call(gl, false, false, false, false);
      enable.call(gl, gl.POLYGON_OFFSET_FILL);
      offset.call(gl, 1, 1);
      arm = first[turn];
      for (const d of list) { play(d); prepare(gl); real[d.key].apply(gl, d.args); }
      mask.call(gl, true, true, true, true);
      disable.call(gl, gl.POLYGON_OFFSET_FILL);
      arm = 0;
      for (const d of list) { play(d); prepare(gl); real[d.key].apply(gl, d.args); }
      arm = turn;
      play(now);
    };
    gl2.bindVertexArray = function (next) { return vertex.call(this, vao = next); };
    gl2.cullFace = function (next) { return side.call(this, face = next); };
    gl2.enable = function (what) {
      if (what === this.CULL_FACE) cull = true; else flush(this, "enable");
      return enable.call(this, what);
    };
    gl2.disable = function (what) {
      if (what === this.CULL_FACE) cull = false; else flush(this, "disable");
      return disable.call(this, what);
    };
    gl2.bindBufferRange = function (target, index, ...args) {
      if (target === this.UNIFORM_BUFFER) blocks.set(index, args);
      return range.call(this, target, index, ...args);
    };
    gl2.bindBufferBase = function (target, index, buffer) {
      if (target === this.UNIFORM_BUFFER) { flush(this, "base"); blocks.delete(index); }
      return base.call(this, target, index, buffer);
    };
    for (const key of Object.getOwnPropertyNames(gl2)) {
      if (!/^(uniform(\d|Matrix)|bufferSubData|bufferData|bindFramebuffer|clear|invalidate|blit|bindTexture|bindSampler|depth|stencil|blend|colorMask|polygonOffset|scissor|viewport|vertexAttrib|enableVertex|texSub|copy|flush|finish|fenceSync)/.test(key)) continue;
      const call = gl2[key];
      gl2[key] = function (...args) { flush(this, key); return call.apply(this, args); };
    }
    for (const key of ["drawArrays", "drawElements", "drawRangeElements", "drawArraysInstanced", "drawElementsInstanced"]) {
      const draw = gl2[key];
      gl2[key] = function (...args) {
        if (first[arm] > 0 && !square && current && current.versions[first[arm]] !== program) {
          ++skipped[arm];
          return void held.push({ key, args, program, vao, cull, face, blocks: new Map(blocks) });
        }
        flush(this, "draw");
        return draw.apply(this, args);
      };
    }
  }
  // The sun map is the only square target.
  const viewport = gl2.viewport;
  gl2.viewport = function (x, y, width, height) {
    square = width === height;
    return viewport.call(this, x, y, width, height);
  };
  const mask = gl2.colorMask;
  gl2.colorMask = function (...channels) {
    colour = channels.some(Boolean);
    return mask.apply(this, channels);
  };
  let sample = [];
  const request = window.requestAnimationFrame.bind(window);
  window.requestAnimationFrame = callback => request(stamp => {
    // Take every version once a cycle in a fresh order. In a fixed order a
    // cheap version changes the clock speed its neighbour starts with.
    // The recorder and the game each ask for the same frame.
    if (stamp !== last && count++ % block === 0) {
      if (!order.length) {
        order = names.map((_, i) => i);
        for (let i = order.length - 1; i > 0; --i) {
          random = (Math.imul(random, 1664525) + 1013904223) >>> 0;
          const j = Math.floor(random / 2 ** 32 * (i + 1));
          [order[i], order[j]] = [order[j], order[i]];
        }
      }
      arm = pinned < 0 ? order.pop() : pinned;
      turns.push({ ms: performance.now(), arm });
    }
    if (stamp !== last && draws.length) { sample = draws; draws = []; }
    last = stamp;
    callback(stamp);
  });
  window.readShaders = () => ({ seen, hits, names, turns, sample, flushes,
    idle: names.filter((_, i) => omit[i] && !skipped[i]) });
}

// Compare versions within each cycle of the list. Leave out the frames at
// the start of a turn, still draining the last version.
export function compareTurns(rows, { names, turns }) {
  const mean = values => values.reduce((a, b) => a + b, 0) / values.length;
  const cycles = new Map();
  turns.forEach(({ ms, arm }, i) => {
    const end = turns[i + 1]?.ms ?? 0;
    const own = rows.filter(row => row.ms >= ms && row.ms < end).slice(settle);
    if (own.length < 12) return;
    const cycle = Math.floor(i / names.length);
    if (!cycles.has(cycle)) cycles.set(cycle, []);
    cycles.get(cycle)[arm] = (own.at(-1).ms - own[0].ms) / (own.length - 1);
  });
  // A partly recorded cycle would compare different moments.
  const whole = [...cycles.values()].filter(c => Object.keys(c).length === names.length);
  return names.map((name, arm) => {
    if (!whole.length) return { name, cycles: 0, frameMs: null, savedMs: null, errorMs: null };
    const saved = whole.map(c => c[0] - c[arm]), savedMs = mean(saved);
    const error = Math.sqrt(mean(saved.map(v => (v - savedMs) ** 2)) / Math.max(1, whole.length - 1));
    const round = v => Math.round(v * 1000) / 1000;
    return { name, cycles: whole.length, frameMs: round(mean(whole.map(c => c[arm]))),
      savedMs: round(savedMs), errorMs: round(error) };
  });
}

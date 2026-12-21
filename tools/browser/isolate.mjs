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
        foliage: this.getUniformLocation(program, "_Cutouts") !== null,
        scene: this.getUniformLocation(program, "_Glazes") !== null,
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

// Try a shading change on an existing build. Each patch replaces exact text
// in every translated fragment shader that holds it. Record the originals
// so a patch can be written, and count matches so a miss cannot pass as a
// measurement. Install before Unity obtains its context.
export function patchShaders(patches) {
  const gl2 = WebGL2RenderingContext.prototype;
  const source = gl2.shaderSource;
  const seen = [], hits = patches.map(() => 0);
  gl2.shaderSource = function (shader, text) {
    if (text.includes("_Glazes") || text.includes("_Cutouts")) {
      seen.push(text);
      patches.forEach(([from, to], i) => {
        if (!text.includes(from)) return;
        ++hits[i];
        text = text.replaceAll(from, to);
      });
    }
    return source.call(this, shader, text);
  };
  window.readShaders = () => ({ seen, hits });
}

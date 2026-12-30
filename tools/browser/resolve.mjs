// Run the Web player's translated final copy over a moving pattern.
// Use linear values here, before the browser converts the canvas to sRGB.
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { chromium } from "playwright-core";

function measure({ source, scale }) {
  const canvas = document.createElement("canvas");
  const w = canvas.width = 384, h = canvas.height = 256;
  const width = w * scale, height = h * scale;
  const gl = canvas.getContext("webgl2", { antialias: false, premultipliedAlpha: false });
  const program = gl.createProgram();
  function attach(type, text) {
    const shader = gl.createShader(type);
    gl.shaderSource(shader, text);
    gl.compileShader(shader);
    if (!gl.getShaderParameter(shader, gl.COMPILE_STATUS)) throw Error(gl.getShaderInfoLog(shader));
    gl.attachShader(program, shader);
  }
  attach(gl.VERTEX_SHADER, `#version 300 es
    out highp vec2 vs_TEXCOORD0;
    void main() {
      vs_TEXCOORD0 = vec2((gl_VertexID << 1) & 2, gl_VertexID & 2);
      gl_Position = vec4(2. * vs_TEXCOORD0 - 1., 0., 1.);
    }`);
  attach(gl.FRAGMENT_SHADER, source);
  gl.linkProgram(program);
  if (!gl.getProgramParameter(program, gl.LINK_STATUS)) throw Error(gl.getProgramInfoLog(program));
  gl.useProgram(program);
  gl.bindTexture(gl.TEXTURE_2D, gl.createTexture());
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR);
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.LINEAR);
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE);
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
  gl.disable(gl.DITHER);
  const scene = new Uint8Array(width * height * 4), pixels = new Uint8Array(w * h * 4);
  const reduction = gl.getUniformLocation(program, "_LabResolve");
  let plain = 0, sharp = 0, samples = 0, low = 255, high = 0, drift = 0;
  for (let step = 0; step < 8; step++) {
    // Sample the same ridges, high-contrast edge, flat colour and
    // transparency at native size and at the centres of four quadrants per scene pixel.
    function ridge(x, y) {
      x += .25 * step;
      return 112 + 49 * Math.sin(.48 * x + .13 * y) + 28 * Math.cos(.52 * y - .47 * x);
    }
    const d = .5 / scale;
    for (let j = 0, i = 0; j < height; ++j) {
      const y = (j + .25) / scale - .5;
      for (let k = 0; k < width; ++k) {
        const x = (k + .25) / scale - .5;
        scene[i++] = Math.round((ridge(x, y) + ridge(x + d, y) + ridge(x, y + d) + ridge(x + d, y + d)) / 4);
        scene[i++] = k < width / 2 ? 24 : 204;
        scene[i++] = 75;
        scene[i++] = 161;
      }
    }
    gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, width, height, 0, gl.RGBA, gl.UNSIGNED_BYTE, scene);
    // Match SceneResolve.Fit, including the two steps below half size.
    for (const amount of [0, Math.min(1.25, 2 * (1 - scale))]) {
      gl.uniform1f(reduction, amount);
      gl.drawArrays(gl.TRIANGLES, 0, 3);
      gl.readPixels(0, 0, w, h, gl.RGBA, gl.UNSIGNED_BYTE, pixels);
      if (gl.getError()) throw Error("Could not draw the scene copy");
      for (let y = 0, i = 0; y < h; y++) {
        for (let x = 0; x < w; x++, i += 4) {
          const error = (ridge(x, y) - pixels[i]) ** 2;
          if (amount) { sharp += error; samples++; }
          else plain += error;
          low = Math.min(low, pixels[i + 1]);
          high = Math.max(high, pixels[i + 1]);
          drift = Math.max(drift, Math.abs(pixels[i + 2] - 75), Math.abs(pixels[i + 3] - 161));
        }
      }
    }
  }
  return { plain: Math.sqrt(plain / samples), sharp: Math.sqrt(sharp / samples), low, high, drift };
}

const { seen } = JSON.parse(readFileSync(process.argv[2], "utf8"));
const programs = [...new Set(seen)].filter(s => s.includes("_LabResolve") && s.includes("_BlitTexture"));
assert.equal(programs.length, 1, "Expected the compiled scene copy");
if (process.argv[3]) {
  // The first square depth pass is the sun atlas, before the first
  // view of the deck. A five-second settling wait can hide a late link.
  const frames = JSON.parse(readFileSync(process.argv[3], "utf8"));
  const scene = frames.findIndex(row => Object.entries(row.maskedDraws ?? {}).some(([size, draws]) => {
    const [w, h] = size.split("x");
    return w === h && draws > 0;
  }));
  assert.ok(scene >= 0, "No shadow atlas in the detailed run");
  const links = frames.flatMap((row, i) => (row.programCalls ?? [])
    .filter(call => call.sceneCopy && call.key === "linkProgram").map(() => i));
  assert.ok(links.length > 0, "Missing the link of the scene copy");
  assert.ok(links.every(i => i < scene), "The first Auto reduction can still link a shader in play");
}
const browser = await chromium.launch({ args: ["--use-angle=swiftshader", "--enable-unsafe-swiftshader"] });
try {
  const page = await browser.newPage();
  for (let step = 14; step >= 6; --step) {
    const scale = step / 16;
    const result = await page.evaluate(measure, { source: programs[0], scale });
    console.log({ scale, ...result });
    const limit = scale >= .5 ? .67 : .8;
    assert.ok(result.sharp < limit * result.plain, "Lost the detail in the moving ridges");
    assert.ok(result.low >= 21 && result.high <= 215, "An edge gained a halo");
    assert.ok(result.drift <= 1, "Changed a flat surface or its opacity");
  }
} finally {
  await browser.close();
}

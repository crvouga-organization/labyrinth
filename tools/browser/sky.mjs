// Measure the actual lookup coordinates in the translated Web player.
// For the longitude fit, interpolate atan(sqrt(t))/(2*pi*sqrt(t)) at
// t = (1-cos(i*pi/5))/2 for i=0..5. Its limit at zero is 1/(2*pi).
// For latitude use the same nodes of degree 6 in q, y = 1-q*q, and
// sqrt(2*asin(y)/(pi*y)), with limit sqrt(2/pi) at y = 0.
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { chromium } from "playwright-core";

function measure(source) {
  const gl = document.createElement("canvas").getContext("webgl2", { antialias: false });
  if (!gl.getExtension("EXT_color_buffer_float")) throw Error("Need float lookup coordinates");
  const program = gl.createProgram();
  function attach(type, text) {
    const shader = gl.createShader(type);
    gl.shaderSource(shader, text);
    gl.compileShader(shader);
    if (!gl.getShaderParameter(shader, gl.COMPILE_STATUS)) throw Error(gl.getShaderInfoLog(shader));
    gl.attachShader(program, shader);
  }
  const w = 512, h = 128;
  // One ray per pixel, no wind drift. The first rows straddle the
  // horizon. Cover all four quadrants, the wrap and both verticals.
  const rays = new Float32Array(w * h * 3);
  for (let i = 0; i < w * h; i++) {
    const j = Math.floor(i / w);
    const turn = (i % w) * 2 * Math.PI / w;
    const rise = j < 3 ? (j - 1) * 1e-8 : Math.PI * ((j - 3) / (h - 4) - .5);
    const span = j === 3 || j === h - 1 ? 0 : Math.cos(rise);
    rays.set([span * Math.cos(turn), Math.sin(rise), span * Math.sin(turn)], 3 * i);
  }
  attach(gl.VERTEX_SHADER, `#version 300 es
    layout(location=0) in vec3 ray;
    out highp vec3 vs_TEXCOORD0;
    void main() {
      vec2 p = vec2(gl_VertexID % ${w}, gl_VertexID / ${w});
      gl_Position = vec4((p + .5) * 2.0 / vec2(${w}, ${h}) - 1.0, 0., 1.);
      gl_PointSize = 1.;
      vs_TEXCOORD0 = ray;
    }`);
  attach(gl.FRAGMENT_SHADER, source);
  gl.linkProgram(program);
  if (!gl.getProgramParameter(program, gl.LINK_STATUS)) throw Error(gl.getProgramInfoLog(program));
  gl.useProgram(program);
  gl.bindBuffer(gl.ARRAY_BUFFER, gl.createBuffer());
  gl.bufferData(gl.ARRAY_BUFFER, rays, gl.STATIC_DRAW);
  gl.enableVertexAttribArray(0);
  gl.vertexAttribPointer(0, 3, gl.FLOAT, false, 0, 0);

  const texture = gl.createTexture();
  gl.bindTexture(gl.TEXTURE_2D, texture);
  gl.texStorage2D(gl.TEXTURE_2D, 1, gl.RGBA32F, w, h);
  gl.bindFramebuffer(gl.FRAMEBUFFER, gl.createFramebuffer());
  gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.TEXTURE_2D,
    texture, 0);
  gl.viewport(0, 0, w, h);
  gl.drawArrays(gl.POINTS, 0, w * h);
  const uv = new Float32Array(w * h * 4);
  gl.readPixels(0, 0, w, h, gl.RGBA, gl.FLOAT, uv);
  if (gl.getError()) throw Error("Sky probe failed");
  let column = 0, row = 0, horizon = 0;
  for (let i = 0; i < w * h; i++) {
    const x = rays[3 * i], y = rays[3 * i + 1], z = rays[3 * i + 2];
    const angle = Math.atan2(y, Math.hypot(x, z));
    const expected = .125 + (y >= 0 ? .875 : -.125) * Math.sqrt(Math.abs(angle) * 2 / Math.PI);
    const error = uv[4 * i] - Math.atan2(z, x) / (2 * Math.PI);
    if (uv[4 * i + 3] !== 1 || !Number.isFinite(error)) throw Error("Missing sky ray " + i);
    if (x || z) column = Math.max(column, 2048 * Math.abs(error - Math.round(error)));
    row = Math.max(row, 768 * Math.abs(uv[4 * i + 1] - expected));
    if (y === 0) horizon = Math.max(horizon, 768 * Math.abs(uv[4 * i + 1] - .125));
  }
  return { column, row, horizon };
}

const { seen } = JSON.parse(readFileSync(process.argv[2], "utf8"));
// A literal LOD of zero in the nested light march can put bright lines
// through the clouds on hardware even when the software renderer is clean.
// Check that the two broad noise reads survived translation, one on each
// path. The body still chooses a mip by distance and the curls use mip 1.
const clouds = [...new Set(seen)].filter(s => s.includes("sampler3D _LabNoise;"));
assert.equal(clouds.length, 1, "Expected the cloud march in the deck capture");
const levels = [...clouds[0].matchAll(/textureLod\(_LabNoise, [^,]+, ([^)]+)\)/g)].map(m => Number(m[1]));
assert.equal(levels.filter(l => l < 0).length, 2, "Both broad reads must request magnification");
assert.ok(levels.includes(1) && levels.some(Number.isNaN), "Cloud curl and body filtering");

// Stop at the texture lookup, before the lighting and tone curve.
const sample = /^\s*\w+ = textureLod\(_LabDome, (.+?), 0\.0\);/m;
const programs = [...new Set(seen)].filter(s => sample.test(s) && !s.includes("vs_TEXCOORD1"));
assert.equal(programs.length, 1);
const fragment = programs[0].replace(sample, "  SV_Target0 = vec4($1, 0., 1.); return;");
const browser = await chromium.launch({ args: ["--use-angle=swiftshader", "--enable-unsafe-swiftshader"] });
try {
  const page = await browser.newPage();
  const peak = await page.evaluate(measure, fragment);
  console.log("Sky error at 2048 x 768 in texels", peak);
  assert.ok(peak.column < .005 && peak.row < .01 && peak.horizon === 0);
} finally {
  await browser.close();
}

// Exercise the translated Web player programs in isolation. The studio's
// HLSL translator can get the material predicates right when Unity doesn't.
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { chromium } from "playwright-core";

function measure(source) {
  const gl = document.createElement("canvas").getContext("webgl2");
  const program = gl.createProgram();
  function attach(type, text) {
    const shader = gl.createShader(type);
    gl.shaderSource(shader, text);
    gl.compileShader(shader);
    if (!gl.getShaderParameter(shader, gl.COMPILE_STATUS)) throw Error(gl.getShaderInfoLog(shader));
    gl.attachShader(program, shader);
  }
  attach(gl.VERTEX_SHADER, source);
  attach(gl.FRAGMENT_SHADER, "#version 300 es\nprecision highp float; out vec4 c; void main(){ c=vec4(1.); }");
  gl.transformFeedbackVaryings(program, ["gl_Position"], gl.INTERLEAVED_ATTRIBS);
  gl.linkProgram(program);
  if (!gl.getProgramParameter(program, gl.LINK_STATUS)) throw Error(gl.getProgramInfoLog(program));
  gl.useProgram(program);

  // Identity world, inverse and projection. No shadow bias. The output
  // position is in metres in all three passes, including the shadow pass.
  const identity = [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1];
  const block = gl.getUniformBlockIndex(program, "UnityPerDraw");
  const data = new Float32Array(gl.getActiveUniformBlockParameter(program, block, gl.UNIFORM_BLOCK_DATA_SIZE) / 4);
  data.set(identity);
  data.set(identity, 16);
  const buffer = gl.createBuffer();
  gl.bindBuffer(gl.UNIFORM_BUFFER, buffer);
  gl.bufferData(gl.UNIFORM_BUFFER, data, gl.STATIC_DRAW);
  gl.uniformBlockBinding(program, block, 0);
  gl.bindBufferBase(gl.UNIFORM_BUFFER, 0, buffer);
  const uniform = name => gl.getUniformLocation(program, name);
  gl.uniform4fv(uniform("hlslcc_mtx4x4unity_MatrixVP"), identity);
  gl.uniform4f(uniform("_LabBed"), 0, 0, .5, .5);
  gl.uniform4f(uniform("_LabSlide"), 0, 0, 0, .1);
  gl.uniform3f(uniform("_WorldSpaceCameraPos"), 0, .3, 2);
  gl.uniform4f(uniform("_LabWind"), 5, 9, Math.hypot(5, 9), 3);
  gl.uniform3f(uniform("_LightDirection"), 0, 1, 0);
  function tile(unit, name, value) {
    gl.activeTexture(gl.TEXTURE0 + unit);
    gl.bindTexture(gl.TEXTURE_2D, gl.createTexture());
    gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA8, 1, 1, 0, gl.RGBA, gl.UNSIGNED_BYTE, new Uint8Array([value, 0, 0, 255]));
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.NEAREST);
    gl.uniform1i(uniform(name), unit);
  }
  tile(0, "_LabGround", 0);
  tile(1, "_LabWorks", 5); // halls
  function attribute(name, ...values) {
    const index = gl.getAttribLocation(program, "in_" + name + "0");
    if (index >= 0) gl.vertexAttrib4f(index, ...values);
  }
  attribute("NORMAL", 1, 0, 0, 0);
  const output = gl.createBuffer();
  gl.bindTransformFeedback(gl.TRANSFORM_FEEDBACK, gl.createTransformFeedback());
  gl.bindBuffer(gl.TRANSFORM_FEEDBACK_BUFFER, output);
  gl.bufferData(gl.TRANSFORM_FEEDBACK_BUFFER, 16, gl.STREAM_READ);
  gl.bindBufferBase(gl.TRANSFORM_FEEDBACK_BUFFER, 0, output);
  gl.enable(gl.RASTERIZER_DISCARD);
  function point(family, cut, body = 0, detail = 0, height = .1) {
    attribute("POSITION", .1, height, .05, 1);
    attribute("COLOR", .5, .5, .5, family / 255);
    attribute("TEXCOORD", cut / 255, 0, body, detail / 255);
    gl.beginTransformFeedback(gl.POINTS);
    gl.drawArrays(gl.POINTS, 0, 1);
    gl.endTransformFeedback();
    const position = new Float32Array(4);
    gl.getBufferSubData(gl.TRANSFORM_FEEDBACK_BUFFER, 0, position);
    const error = gl.getError();
    if (error) throw Error("WebGL error " + error);
    return Array.from(position);
  }
  const samples = {
    hall: point(0, 32), wall: point(0, 32, 0, 0, .3), stone: point(0, 0), wood: point(1, 32),
    cloth: point(3, 128), body: point(3, 128, -1), cord: point(3, 0, 0, 4), leaf: point(4, 200)
  };
  tile(1, "_LabWorks", 6);
  samples.path = point(0, 32);
  tile(1, "_LabWorks", 0);
  samples.open = point(0, 32);
  return samples;
}

const { seen } = JSON.parse(readFileSync(process.argv[2], "utf8"));
const programs = [...new Set(seen)].filter(s => ["in_POSITION0", "_LabGround", "_LabWorks", "_LabSlide",
  "in_COLOR0"].every(name => s.includes(name)) && !s.includes("_LabPage"));
const browser = await chromium.launch({ args: ["--use-angle=swiftshader", "--enable-unsafe-swiftshader"] });
try {
  const page = await browser.newPage();
  const passes = new Set();
  const still = [.1, .1, .05, 1];
  let first;
  for (const source of programs) {
    const pass = source.includes("_ShadowBias") ? "shadow" : source.includes("vs_TEXCOORD3") ? "colour" : "depth";
    const points = await page.evaluate(measure, source);
    const same = (a, b) => a.every((x, i) => Math.abs(x - b[i]) < .0001);
    const expected = { hall: [.1, -.12, .05, 1], path: [.1, -.06, .05, 1], wall: [.1, .3, .05, 1] };
    first ??= points;
    for (const [name, at] of Object.entries(points)) {
      if (["cloth", "leaf", "cord"].includes(name)) assert.ok(!same(at, still), pass + " froze " + name);
      else assert.ok(same(at, expected[name] ?? still), pass + " misplaced " + name + " at " + at);
      assert.ok(same(at, first[name]), pass + " disagreed on " + name);
    }
    passes.add(pass);
  }
  assert.deepEqual(passes, new Set(["colour", "depth", "shadow"]));
  console.log(programs.length, "district programs agreed on paving, rigid surfaces, cloth, cord and leaves");
} finally {
  await browser.close();
}

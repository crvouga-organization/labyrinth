import assert from "node:assert/strict";
import { test } from "node:test";
import { block, compareShaders, compareTurns, isolate } from "./isolate.mjs";
import { runInNewContext } from "node:vm";

test("opaque omission recognises a block-backed district without dropping plants, UI or shadows", () => {
  const draws = [];
  class WebGL2RenderingContext {
    getUniformLocation(program, name) { return program.includes(name) ? {} : null; }
    useProgram() {}
    viewport() {}
    drawElements(label) { draws.push(label); }
  }
  runInNewContext(`(${isolate})("opaque")`, { WebGL2RenderingContext });
  const gl = new WebGL2RenderingContext();
  gl.viewport(0, 0, 1280, 720);
  const district = ["_Contacts"];
  gl.useProgram(district);
  gl.drawElements("district");
  gl.useProgram(["_ContactMap"]);
  gl.drawElements("older district");
  gl.useProgram(["_Contacts", "_LabPage"]);
  gl.drawElements("leaves");
  gl.useProgram([]);
  gl.drawElements("menu");
  gl.viewport(0, 0, 1024, 1024);
  gl.useProgram(district);
  gl.drawElements("sun");
  assert.deepEqual(draws, ["leaves", "menu", "sun"]);
});

test("shader omissions use the linked sources and respect the pass and depth mask", () => {
  const draws = [], window = { requestAnimationFrame() {} };
  class WebGL2RenderingContext {
    getUniformLocation() { return null; }
    getAttachedShaders(program) { return program.shaders; }
    shaderSource() {}
    linkProgram() {}
    useProgram() {}
    viewport() {}
    colorMask() {}
    drawElements(label) { draws.push(label); }
  }
  runInNewContext(`(${compareShaders})({ patches: { "!water": {
    shader: "_LabRipple", pass: "eye", depth: false
  } }, block: 48 })`, { WebGL2RenderingContext, window });
  const gl = new WebGL2RenderingContext();
  for (const [vs, fs] of [["wind", "_LabRipple"], ["_LabRipple", "foam"], ["wind", "stones"]]) {
    const program = { shaders: [{}, {}] };
    gl.shaderSource(program.shaders[0], vs);
    gl.shaderSource(program.shaders[1], fs);
    gl.linkProgram(program);
    program.shaders = [];
    gl.useProgram(program);
    gl.viewport(0, 0, 1024, 1024);
    gl.drawElements("shadow", 12);
    gl.viewport(0, 0, 1280, 720);
    gl.colorMask(false, false, false, false);
    gl.drawElements("depth", 12);
    gl.colorMask(true, true, true, true);
    gl.drawElements(fs, 12);
  }
  assert.deepEqual(draws, ["shadow", "depth", "shadow", "depth", "shadow", "depth", "stones"]);
  assert.equal(window.readShaders().idle.length, 0);
});

test("a faster version is found although the machine slows throughout the run", () => {
  const names = ["original", "same", "fast"], rows = [], turns = [];
  let ms = 0;
  for (let turn = 0; turn < 36; ++turn) {
    const arm = [0, 1, 2, 2, 0, 1, 1, 2, 0][turn % 9];
    turns.push({ ms, arm });
    for (let i = 0; i < block; ++i) {
      rows.push({ ms });
      // Frames early in a turn still show the previous version.
      ms += (8 + turn * .02) - (arm === 2 && i > 4 ? 1 : 0);
    }
  }
  const [, same, fast] = compareTurns(rows, { names, turns });
  assert.ok(Math.abs(same.savedMs) < .05, "Drift counted as a saving");
  assert.ok(Math.abs(fast.savedMs - 1) < .05, "Missed the saving");
});

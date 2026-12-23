import test from "node:test";
import assert from "node:assert/strict";
import { thrown, watchHeap } from "./watch.mjs";

test("every growth of the heap is noted with its size and moment", t => {
  const plain = WebAssembly.Memory.prototype.grow;
  globalThis.window = {};
  t.after(() => { WebAssembly.Memory.prototype.grow = plain; delete globalThis.window; });
  watchHeap();
  const memory = new WebAssembly.Memory({ initial: 1, maximum: 8 });
  assert.equal(memory.grow(2), 1);
  assert.equal(memory.grow(1), 3);
  assert.deepEqual(window.growths.map(g => [g.from / 65536, g.to / 65536]), [[1, 3], [3, 4]]);
  assert.ok(window.growths.every(g => Number.isInteger(g.ms) && Array.isArray(g.callers)));
});

test("a managed exception is read from the game's memory", t => {
  const memory = new WebAssembly.Memory({ initial: 1 }), view = new DataView(memory.buffer);
  globalThis.window = { gameHeap: memory };
  t.after(() => { delete globalThis.window; });
  const bytes = (at, text) => [...text, "\0"].forEach((c, i) => view.setUint8(at + i, c.charCodeAt(0)));
  const exception = 2048, type = 4096, message = 8192, text = "Incomplete piece 1880";
  view.setUint32(exception, type, true);
  view.setUint32(exception + 12, message, true);
  view.setUint32(type + 8, 12288, true);
  view.setUint32(type + 12, 12416, true);
  bytes(12288, "ArgumentException");
  bytes(12416, "System");
  view.setUint32(message + 8, text.length, true);
  [...text].forEach((c, i) => view.setUint16(message + 12 + 2 * i, c.charCodeAt(0), true));
  view.setUint32(1500, exception, true);
  assert.deepEqual(thrown([exception]), [["System.ArgumentException", text]]);
  assert.deepEqual(thrown([1500]), [["System.ArgumentException", text]], "through a pointer to it");
  assert.deepEqual(thrown([message, 0, 65535, 4294967295]), []);
});

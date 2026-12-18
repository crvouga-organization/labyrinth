import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { test } from "node:test";

test("the site opens the Unity player and does not keep a room form", () => {
  const html = readFileSync(new URL("../lobby/index.html", import.meta.url), "utf8");
  assert.match(html, /content="0;url=\/play\/"/);
  assert.match(html, /location\.replace\("\/play\/" \+ location\.hash\)/);
  assert.doesNotMatch(html, /location\.search|visibility:\s*hidden|<form\b|roomName|id="play"|<canvas|lobby\.js|<input\b|<button\b|<dialog\b/i);
  assert.match(html, /<body>\s*<\/body>/);
});

test("the published lobby file is not a second room client", () => {
  const code = readFileSync(new URL("../lobby/lobby.js", import.meta.url), "utf8");
  assert.doesNotMatch(code, /document|fetch|createElement|WebSocket|navigator|HTMLElement/);
});

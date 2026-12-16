import assert from "node:assert/strict";
import child from "node:child_process";
import fs from "node:fs";
import { syncBuiltinESMExports } from "node:module";
import os from "node:os";
import { test } from "node:test";
import contract from "./room-contract.json" with { type: "json" };
import { imagePath, stageLoopback, stageServer } from "./server.mjs";

test("only an isolated local Worker can request a native server copy", t => {
  const env = process.env;
  process.env = { PATH: "/fixture", CI: "true" };
  t.after(() => {
    process.env = env;
    t.mock.restoreAll();
    syncBuiltinESMExports();
  });
  const interfaces = { lo: [{ internal: true, address: "127.0.0.1" }], eth0: [{ internal: false }] };
  const context = "target/loopback-" + "1".repeat(64);
  const identity = { ...contract, revision: "a".repeat(40), content: "b".repeat(64), id: 0 };
  const calls = [];
  t.mock.method(os, "networkInterfaces", () => interfaces);
  t.mock.method(fs, "realpathSync", path => path);
  t.mock.method(child, "execFileSync", (program, args, options) => {
    assert.equal(program, "python3");
    calls.push([args, options.env]);
    return JSON.stringify({ context, identity });
  });
  syncBuiltinESMExports();

  assert.throws(stageLoopback, /only loopback/);
  assert.equal(calls.length, 0);
  delete interfaces.eth0;
  const local = stageLoopback();
  assert.deepEqual(calls.pop(), [["-B", "server_image.py", "--loopback"], { PATH: "/fixture" }]);
  assert.equal(local.runOptions, undefined);
  assert.deepEqual(local.args, ["-batchmode", "-nographics", "-noaudio", "-logFile", "-"]);
  assert.throws(() => imagePath(local.context), /context/);
  assert.throws(stageServer, /Only local/);
  assert.deepEqual(calls.pop(), [["-B", "server_image.py"], { PATH: "/fixture" }]);
  process.env.GITHUB_ACTIONS = "true";
  assert.throws(stageLoopback, /Only local/);
  assert.deepEqual(calls.pop(), [["-B", "server_image.py"], { PATH: "/fixture", GITHUB_ACTIONS: "true" }]);
});

import assert from "node:assert/strict";
import child from "node:child_process";
import fs from "node:fs";
import { syncBuiltinESMExports } from "node:module";
import os from "node:os";
import { test } from "node:test";
import contract from "./room-contract.json" with { type: "json" };
import { imagePath, stageLoopback, stageServer } from "./server.mjs";

test("hosted placement uses the allowed CPU list, preserves input and execs the child",
  { skip: process.platform !== "linux" }, () => {
    const allowed = fs.readFileSync("/proc/self/status", "utf8").match(/^Cpus_allowed_list:\s*(\d+)/m)[1];
    const launch = import.meta.dirname + "/room.sh";
    const check = `
      const fs = require("node:fs");
      const list = fs.readFileSync("/proc/self/status", "utf8").split("Cpus_allowed_list:")[1].trim().split("\\n")[0];
      console.log(JSON.stringify([process.pid, list, process.argv.slice(1), fs.readFileSync(0, "utf8")]));
    `;
    // Also cover an already narrow mask as on a single-CPU instance.
    for (const prefix of [[], ["/usr/bin/taskset", "--cpu-list", allowed]]) {
      const [command, ...args] = [...prefix, "/bin/sh", launch, process.execPath, "-e", check, "--", "a b", "-batchmode"];
      const result = child.spawnSync(command, args, { input: "test input", encoding: "utf8", timeout: 5000 });
      assert.equal(result.status, 0, result.stderr);
      assert.deepEqual(JSON.parse(result.stdout), [result.pid, allowed, ["a b", "-batchmode"], "test input"]);
    }
  });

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
  assert.deepEqual(local.args, ["-batchmode", "-nographics", "-noaudio", "-job-worker-count", "1", "-logFile", "-"]);
  assert.equal(local.hosted.executable, "/bin/sh");
  assert.deepEqual(local.hosted.args, [import.meta.dirname + "/room.sh", local.executable, ...local.args]);
  assert.throws(() => imagePath(local.context), /context/);
  assert.throws(stageServer, /Only local/);
  assert.deepEqual(calls.pop(), [["-B", "server_image.py"], { PATH: "/fixture" }]);
  process.env.GITHUB_ACTIONS = "true";
  assert.throws(stageLoopback, /Only local/);
  assert.deepEqual(calls.pop(), [["-B", "server_image.py"], { PATH: "/fixture", GITHUB_ACTIONS: "true" }]);
});

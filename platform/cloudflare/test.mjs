import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import { once } from "node:events";
import { mkdtempSync, rmSync } from "node:fs";
import { networkInterfaces } from "node:os";
import { join as pathJoin } from "node:path";
import { test } from "node:test";
import { setTimeout as wait } from "node:timers/promises";
import { config, lobby, locally } from "./emulator.mjs";
import { privateStore } from "./private-store.mjs";
import { checkDenial, probeCrew } from "./probe.mjs";
import { stageServer } from "./server.mjs";

async function until(ready, message) {
  const limit = performance.now() + 5000;
  while (!await ready()) {
    assert.ok(performance.now() < limit, message);
    await wait(25);
  }
}

async function hosted(staged, store, seed, connect) {
  const home = mkdtempSync(pathJoin(import.meta.dirname, "target/room-"));
  const env = {
    HOME: home, TMPDIR: home, XDG_CONFIG_HOME: pathJoin(home, "config"),
    XDG_CACHE_HOME: pathJoin(home, "cache"), XDG_DATA_HOME: pathJoin(home, "data"),
    LABYRINTH_STORE: store.origin,
  };
  if (seed !== null) env.LABYRINTH_SEED = seed;
  const proc = spawn(staged.executable, staged.args, { cwd: home, env, stdio: "ignore" });
  const exit = once(proc, "exit");
  try {
    await Promise.race([connect(), exit.then(([code, signal]) => {
      throw new Error("Dedicated server exited early (" + (signal ?? code) + ")");
    })]);
  } finally {
    if (proc.pid && proc.exitCode === null && proc.signalCode === null) {
      // Replace the process only after observing the complete disconnect save.
      proc.kill("SIGKILL");
      await exit;
    }
    rmSync(home, { recursive: true, force: true });
  }
}

async function restartRoom(t, seed) {
  const staged = stageServer();
  // The hosted C# listener owns 8080 on all interfaces. Never expose a test
  // room on a workstation network, or fall back to the local file store.
  const interfaces = Object.values(networkInterfaces()).flat();
  assert.ok(interfaces.some(i => i.address === "127.0.0.1") && interfaces.every(i => i.internal),
    "Run the hosted test in a Linux network namespace with only loopback up");
  const { mf, join, room } = await locally(t, "hosted");
  const { owner, create, send } = lobby(mf);
  const cookie = await owner();
  const { id } = await create(cookie, "Persistence", seed);
  const connect = async (pending = join(id)) => {
    const response = await pending;
    assert.equal(response.status, 101);
    response.webSocket.accept();
    return response.webSocket;
  };
  let guests, saved;
  for (let round = 0; round < 2; ++round) {
    if (round) assert.equal(stageServer().context, staged.context, "Server changed before restart");
    const local = room(id);
    const call = (path, init) => local.fetch("http://local" + path + "?writer=0", init);
    const store = await privateStore(call);
    try {
      // The Worker installs the intercept and starts the container before its
      // first readiness attempt. Keep storage RPCs available during startup.
      const pending = join(id);
      await until(async () => (await (await call("/starts")).text()) === "1", "Missing private intercept");
      const supplied = await (await call("/seed")).json();
      assert.equal(supplied, seed ?? null);
      await hosted(staged, store, supplied, async () => {
        const first = await connect(pending);
        const status = round ? 200 : 204;
        const expected = [["GET", "/checkpoint", status]];
        if (seed !== undefined) {
          expected.push(["GET", "/chart", status]);
          if (!round) expected.push(["PUT", "/chart", 204]);
        }
        if (!round) expected.push(["PUT", "/checkpoint", 204]);
        assert.deepEqual(store.calls, expected, "Wrong publication order before admission");
        if (round) {
          assert.ok(store.restored.equals(saved), "The replacement received a different checkpoint");
          if (seed !== undefined) assert.ok(store.loadedChart.equals(guests[0].bytes));
        }
        await checkDenial(first, staged.identity);
        guests = await probeCrew(connect, async crew => {
          store.admitted(crew, seed);
          assert.equal((await join(id)).status, 409);
        }, staged.identity, seed, guests);
        if (!round && seed !== undefined) assert.ok(store.chart.equals(guests[0].bytes));
        await until(() => store.departed(guests, seed), "Missing final crew checkpoint");
        if (saved) assert.ok(store.checkpoint.readBigUInt64LE() > saved.readBigUInt64LE());
        saved = store.checkpoint;
        assert.equal(await (await call("/expire")).text(), "false");
      });
      assert.equal((await call("/checkpoint", { method: "PUT", body: saved })).status, 409);
    } finally {
      try { await local.fetch("http://local/stop"); }
      finally { await store.close(); }
    }
    await mf.unsafeEvictDurableObject(config.name, "LocalRoom", { name: id });
  }
  assert.equal((await send("DELETE", await owner(), id)).status, 404);
  assert.equal((await send("DELETE", cookie, id)).status, 204);
  assert.equal((await join(id)).status, 404);
}

test("The packaged authority restores the installed island and four tickets after eviction",
  { timeout: 90_000 }, t => restartRoom(t));
test("The packaged authority publishes the exact seeded chart and restores four guests",
  { timeout: 320_000 }, t => restartRoom(t, "18446744073709551615"));

// No Web player, browser, room, origin or SSH connection in these dry runs.
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { test } from "node:test";
import { runInNewContext } from "node:vm";
import { chapterOf, observeReview, pages, prepareFlight, review } from "./flight.mjs";

function rig(chapter = 0, won = false) {
  const keys = new Set(), frames = [], names = [];
  const seat = { tick: 10, ack: 5, x: 4, z: -6, yaw: .2, pitch: .1, run: 0, phase: 0,
    selected: 0, state: { won } };
  const peer = { last: seat, samples: new Map([[10, seat]]) };
  let listener;
  const api = {}, context = {
    LibraryManager: { library: api }, mergeInto: Object.assign,
    CustomEvent: class { constructor(type, { detail }) { this.type = type; this.detail = detail; } },
    window: {
      addEventListener(type, fn) { assert.equal(type, "labyrinth-review"); listener = fn; },
      dispatchEvent(event) { assert.equal(event.type, "labyrinth-review"); listener(event); }
    },
    performance: { now: () => frames.length * 1000 }
  };
  const web = new URL("../../Assets/Labyrinth/Player/Engine/WebControls.jslib", import.meta.url);
  runInNewContext(readFileSync(web, "utf8"), context);
  runInNewContext("(" + observeReview.toString() + ")()", context);
  const frame = (mark, value = mark) => {
    api.LabyrinthReviewMark(chapter, mark, value, mark + 1, 4, 9, .9, -.45);
    frames.push(mark);
  };
  const page = {
    keyboard: { down: async key => keys.add(key), up: async key => keys.delete(key) },
    async waitForFunction(fn, args) {
      const event = runInNewContext("(" + fn.toString() + ")(args)", { ...context, args });
      assert.ok(event, "Client did not acknowledge the requested view");
      return { async jsonValue() { return event; }, async dispose() {} };
    },
    async evaluate(fn) { return runInNewContext("(" + fn.toString() + ")()", context); }
  };
  const press = async (target, key) => {
    assert.equal(page, target);
    assert.equal(keys.has("Shift"), key === "i");
    if (key === "j") {
      for (let i = 0; i <= 32; i++) frame(i);
    } else {
      const index = key === "i" ? 0 : Number(key) - 1;
      frame(index, !won && index >= 3 ? 1 : 0);
    }
  };
  const mark = async name => {
    names.push(name);
    const { tick, ack } = peer.last;
    peer.last = { ...seat, tick: tick + 1, ack: ack + 1 };
    peer.samples.set(peer.last.tick, peer.last);
  };
  const shoot = () => review(page, peer, chapter, won, press, mark, async () => {});
  return { page, keys, peer, names, frame, shoot };
}

test("six chapter controls stay on deck and record timestamped observations", async () => {
  for (let i = 1; i <= 6; i++) {
    const route = "flight0" + i;
    assert.equal(chapterOf(route), i);
    const rigging = rig(i);
    await prepareFlight(rigging.page, i, async () => {
      assert.deepEqual([...rigging.keys], ["j", String(i)]);
      rigging.frame(-1);
    });
    assert.equal(rigging.keys.size, 0);
    const trace = await rigging.shoot();
    assert.equal(trace.length, 34);
    assert.equal(trace.at(-1).seconds, 32);
    assert.equal(trace.at(-1).ms, 33000);
    assert.equal(rigging.names[0], route + "-00");
    assert.equal(rigging.names.at(-1), route + "-32");
    assert.equal(rigging.keys.size, 0);
  }
  for (const other of ["flight00", "flight07", "flight1", "deck", "voyage", "timeline"])
    assert.equal(chapterOf(other), 0);
});

test("eight pages before and after a real bank retain hosted protections", async () => {
  for (const won of [false, true]) {
    const book = rig(0, won);
    const trace = await book.shoot();
    assert.deepEqual(book.names, pages.map((page, i) => "atlas-" + (i + 1) + "-" + page));
    for (let i = 0; i < pages.length; i++) assert.equal(trace[i].regional, !won && i >= 3);
    assert.equal(book.keys.size, 0);
  }
  const stillAtSea = rig(0, true);
  stillAtSea.peer.last.state.won = false;
  await assert.rejects(stillAtSea.shoot, /actual stow/);
});

test("reject a missing pilot, a displaced sailor or a leaked key", async () => {
  const bad = rig(3);
  await assert.rejects(prepareFlight(bad.page, 3, async () => bad.frame(-2)), /Flight rejected/);
  assert.equal(bad.keys.size, 0);
  await assert.rejects(prepareFlight(bad.page, 3, async () => { throw Error("dropped"); }), /dropped/);
  assert.equal(bad.keys.size, 0);
  for (const key of ["x", "z", "yaw", "pitch", "run", "phase", "selected"]) {
    const moved = rig(5);
    moved.peer.samples.set(500, { ...moved.peer.last, tick: 500, [key]: 12 });
    await assert.rejects(moved.shoot, new RegExp("sailor's " + key));
  }
});

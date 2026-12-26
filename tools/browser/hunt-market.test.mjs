import assert from "node:assert/strict";
import { test } from "node:test";
import { buyWeapon } from "./hunt-market.mjs";

function counter({ target = 37, coins = 12, charge = 9, received = "Axe" } = {}) {
  const keys = [];
  const h = { page: "None", speaker: -1, coins, weapon: "Knife", target, hint: "Talk" };
  const seat = { ack: 1, selected: 0, huntMarket: h };
  const peer = {
    first: { huntCourse: { spot: 37 } }, last: seat,
    async until(label, check) { assert.ok(check(seat), label); }
  };
  const key = async k => {
    keys.push(k);
    seat.ack++;
    if (k !== "e") seat.selected = Number(k) - 1;
    else if (h.page === "None") {
      h.speaker = target;
      h.page = "Smith";
      h.hint = "Choose";
      h.choices = [{ slot: 0, next: "SmithArms", price: 0 }];
    } else if (h.page === "Smith") {
      h.page = "SmithArms";
      h.choices = [{ slot: 0, weapon: "Maul", price: 14 }, { slot: 1, weapon: "Axe", price: 9 }];
      h.hint = "Broke";
    } else {
      h.coins -= charge;
      h.weapon = received;
    }
    if (k === "2") h.hint = "Choose";
  };
  return { keys, run: () => buyWeapon(peer, key, async () => {}) };
}

test("confirm the affordable weapon in its displayed slot", async () => {
  const { keys, run } = counter();
  await run();
  assert.deepEqual(keys, ["e", "1", "e", "2", "e"]);
});

test("never interact with another person or pay an unaffordable quote", async () => {
  const other = counter({ target: 36 });
  await assert.rejects(other.run(), /Not facing/);
  assert.deepEqual(other.keys, []);
  const poor = counter({ coins: 8 });
  await assert.rejects(poor.run(), /No affordable/);
  assert.deepEqual(poor.keys, ["e", "1", "e"]);
});

test("require both the quoted debit and the actual equipment change", async () => {
  await assert.rejects(counter({ charge: 8 }).run(), /Crew charge/);
  await assert.rejects(counter({ received: "Knife" }).run(), /weapon received/);
});

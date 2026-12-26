import assert from "node:assert/strict";

// Read the captain's displayed replies in their current order. Selecting a
// slot and confirming it are separate commands on the room authority.
export async function buyWeapon(peer, key, snap) {
  const { spot } = peer.first.huntCourse;
  const current = () => peer.last.huntMarket;
  const at = (s, page) => s.huntMarket.speaker === spot && s.huntMarket.page === page;
  async function select(page, reply) {
    const before = peer.last.ack;
    await key(String(reply.slot + 1));
    await peer.until("selected " + page, s => s.ack > before && at(s, page) &&
      s.selected === reply.slot && s.huntMarket.hint === "Choose");
    assert.deepEqual(current().choices[reply.slot], reply, "The selected offer changed");
  }

  assert.ok(current().hint === "Talk" && current().target === spot, "Not facing the smith");
  await key("e");
  await peer.until("smith dialogue", s => at(s, "Smith"));
  const arms = current().choices.find(c => c.next === "SmithArms" && !c.price);
  assert.ok(arms, "Smith has no weapons menu");
  await select("Smith", arms);
  await snap("smith");
  await key("e");
  await peer.until("weapons on sale", s => at(s, "SmithArms"));
  const { coins, weapon, choices } = current();
  const available = choices.filter(c => c.weapon && c.weapon !== weapon && c.price > 0 && c.price <= coins);
  const offer = available.find(c => c.weapon === "Axe") ?? available[0];
  assert.ok(offer, "No affordable weapon in " + JSON.stringify(current()));
  await select("SmithArms", offer);
  await snap("hire");
  await key("e");
  await peer.until("weapon received", s => at(s, "SmithArms") && s.huntMarket.weapon === offer.weapon);
  assert.equal(current().coins, coins - offer.price, "Crew charge disagrees with the selected weapon");
  await snap("equipped");
  console.log("Bought %s for %d crew coins, %d left", offer.weapon, offer.price, current().coins);
}

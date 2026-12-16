// Hosted checks use the same v14 guest as the standalone server gate.
import assert from "node:assert/strict";
import { once } from "node:events";
import { setTimeout as wait } from "node:timers/promises";
import { hello, probeRoom } from "./room-probe.mjs";

async function exchange(socket, packet) {
  const reply = once(socket, "message", { signal: AbortSignal.timeout(5000) });
  socket.send(packet);
  const [{ data }] = await reply;
  assert.ok(data instanceof ArrayBuffer && data.byteLength <= 65536, "Expected a bounded binary reply");
  return Buffer.from(data);
}

// A changed content identity must be rejected before any chart or ticket.
export async function checkDenial(socket, identity) {
  try {
    socket.binaryType = "arraybuffer";
    const greeting = hello(identity);
    greeting[10] ^= 1;
    const denial = await exchange(socket, greeting);
    assert.equal(denial.readUInt32LE(), 1);
    assert.equal(denial.readBigUInt64LE(4), BigInt(denial.length - 12));
    assert.ok(denial.subarray(12).equals(Buffer.from("incompatible protocol")));
  } finally {
    socket.close();
  }
}

async function advance(socket, guest) {
  const input = Buffer.alloc(30);
  const ack = guest.ack + 1n;
  input.writeBigUInt64LE(ack);
  const update = await exchange(socket, input);
  assert.ok(update.length > (update[20] === 1 ? 41 : 29) && update[20] <= 1);
  assert.equal(update.readBigUInt64LE(8), ack);
  assert.equal(update.readUInt32LE(16), guest.run);
  const tick = update.readBigUInt64LE();
  assert.ok(tick > guest.tick, "The authority clock did not advance");
  // Ask for the latest full snapshot without repeating the input. The public
  // header and snapshot fingerprint must agree with the delivered update.
  const repair = await exchange(socket, Buffer.of(0x52));
  assert.ok(repair.length > 29 && repair[20] === 0);
  assert.ok(repair.subarray(0, 20).equals(update.subarray(0, 20)));
  assert.ok(repair.subarray(21, 29).equals(update.subarray(21, 29)));
  return { ...guest, tick, ack };
}

// Keep all four sockets connected through the capacity check and beyond the
// Worker's upgrade deadline. Keep private guest data in memory across restart.
export async function probeCrew(connect, checkFull, identity, seed, prior = []) {
  const sockets = [], guests = [];
  try {
    for (let i = 0; i < 4; ++i) {
      const socket = await connect();
      sockets.push(socket);
      const cached = prior[i] ?? { seed, history: guests[0]?.history, bytes: guests[0]?.bytes };
      const guest = await probeRoom(socket, identity, cached);
      assert.equal(guest.seat, i);
      if (cached.bytes) assert.ok(guest.bytes === cached.bytes, "The cached chart changed");
      if (i) assert.ok(guest.history.equals(guests[0].history) && guest.seed === guests[0].seed);
      assert.ok(!guests.some(other => other.ticket.equals(guest.ticket)), "Repeated return ticket");
      guests.push(guest);
    }
    await checkFull(guests);
    await wait(2200);
    return await Promise.all(guests.map((guest, i) => advance(sockets[i], guest)));
  } finally {
    for (const socket of sockets) socket.close();
  }
}

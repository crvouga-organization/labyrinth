import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { test } from "node:test";
import { deflateRawSync } from "node:zlib";
import { offline } from "./offline.mjs";
import { hello, probeRoom, stagedIdentity } from "./room-probe.mjs";

const identity = { id: 9007199254740993n, revision: "a2".repeat(20), content: "e3".repeat(32),
  protocol: 14, generator: 2, schema: 1 };
const seed = "18446744073709551615";
const history = Buffer.alloc(16, 73);
const greeting = Buffer.from("0e000000010002000000" + identity.content, "hex");
const sha = bytes => createHash("sha256").update(bytes).digest();
const number = n => { const packet = Buffer.alloc(4); packet.writeInt32LE(n); return packet; };
const wide = n => { const packet = Buffer.alloc(8); packet.writeBigUInt64LE(BigInt(n)); return packet; };

test("the staged build ID survives JSON and the signed wire field without rounding", () => {
  const record = n => JSON.stringify({ identity: { ...identity, id: 42 } }).replace('"id":42', '"id":' + n);
  assert.deepEqual(stagedIdentity(record(identity.id)), identity);
  assert.equal(stagedIdentity(record(9223372036854775807n)).id, 9223372036854775807n);
  for (const bad of [-1, 9223372036854775808n, '"7"', "7e3", "7.1"]) assert.throws(() => stagedIdentity(record(bad)));
  assert.throws(() => hello({ ...identity, id: Number(identity.id) }), /receipt/);
});

// Independent wire transcript, with arbitrary bytes in place of a game chart
// and snapshots. It cannot generate, load or advance an island.
function offer(bytes, id = identity.id) {
  const prefix = [number(2), sha(bytes), number(2), wide(seed), number(bytes.length), history, greeting, wide(id)];
  if (id) prefix.push(Buffer.from(identity.revision), number(14), Buffer.from(identity.content), number(2), number(1));
  return Buffer.concat(prefix);
}

function transfer(bytes) {
  const compressed = deflateRawSync(bytes);
  const steps = [[Buffer.of(1), number(compressed.length)]];
  let count = 0;
  for (let offset = 0; offset < compressed.length; offset += 32768) {
    const chunk = compressed.subarray(offset, offset + 32768);
    steps.at(-1).push(Buffer.concat([wide(chunk.length), chunk]));
    if (++count % 32 === 0) steps.push([number(count)]);
  }
  return steps;
}

function admission(bytes, seat, tick, ack, returning) {
  const ticket = Buffer.alloc(16, seat + 12);
  const ready = Buffer.concat([sha(bytes), returning ? ticket : Buffer.alloc(16), Buffer.of(0)]);
  const position = Buffer.concat([Buffer.of(seat), ticket]);
  const frame = Buffer.concat([wide(tick), wide(ack), number(0), Buffer.of(1)]);
  const update = Buffer.concat([wide(tick + 1), wide(ack + 1), number(0), Buffer.alloc(10)]);
  return [
    [ready, Buffer.concat([number(3), position])],
    [ticket, Buffer.concat([number(0), position, frame])],
    [Buffer.concat([wide(ack + 1), Buffer.alloc(22)]), update],
  ];
}

async function transcript(host, id, steps) {
  const received = [];
  host.room(id).authority = socket => socket.addEventListener("message", ({ data }) => {
    const [, ...replies] = steps[received.length] ?? [];
    received.push(Buffer.from(data));
    for (const reply of replies) socket.send(reply);
  });
  const response = await host.join(id);
  assert.equal(response.status, 101);
  response.webSocket.accept();
  return {
    socket: response.webSocket,
    verify() {
      assert.equal(received.length, steps.length);
      for (const [i, [expected]] of steps.entries())
        assert.ok(received[i].equals(expected), "unexpected guest packet at index " + i);
    },
  };
}

test("protocol 14 transfers an exact chart, restores one ticket and admits four cached guests", async t => {
  const host = offline(t);
  const owner = (await host.api("GET")).headers.get("Set-Cookie").split(";")[0];
  const { id } = await (await host.api("POST", owner, { name: "Harbor", seed })).json();
  // Enough incompressible bytes for a 32-packet acknowledgement and a short final part.
  const bytes = createHash("shake256", { outputLength: 1048607 }).update("chart fixture").digest();
  const cold = transfer(bytes);
  assert.equal(cold.length, 2);
  const first = await transcript(host, id, [[greeting, offer(bytes)], ...cold, ...admission(bytes, 0, 89, 5, false)]);
  const store = host.room(id).stores[0];
  assert.equal((await store.fetch("http://store.internal/chart", {
    method: "PUT", body: bytes, headers: { "Content-Length": String(bytes.length) },
  })).status, 204);
  const guest = await probeRoom(first.socket, identity, { seed });
  first.verify();
  assert.ok(guest.bytes.equals(bytes));
  assert.equal(guest.ack, 6n);
  first.socket.close();
  await host.room(id).alarm();
  host.evict(id);
  const seats = [];
  for (let seat = 0; seat < 4; seat++) {
    const actor = await transcript(host, id, [
      [greeting, offer(bytes)], [Buffer.of(0)], ...admission(bytes, seat, 90, 6, seat === 0),
    ]);
    const prior = seat === 0 ? guest : { bytes, seed };
    const next = await probeRoom(actor.socket, identity, prior);
    actor.verify();
    assert.equal(next.seat, seat);
    assert.equal(next.ack, 7n);
    assert.equal(next.tick, 91n);
    assert.ok(next.history.equals(history));
    seats.push(actor.socket);
  }
  assert.equal((await host.join(id)).status, 409);
  assert.equal(host.room(id).stores.length, 1);
  const restored = await host.room(id).stores[0].fetch("http://store.internal/chart");
  assert.ok(Buffer.from(await restored.arrayBuffer()).equals(guest.bytes));
  for (const socket of seats) socket.close();
  await host.room(id).alarm();
  assert.equal(host.room(id).container.running, false);
});

test("a changed offer, receipt or saved history fails before private ticket exchange", async t => {
  const host = offline(t);
  const bytes = Buffer.from("installed collection");
  const prior = { seed, bytes, history, ticket: Buffer.alloc(16, 7) };
  assert.deepEqual(hello(identity), greeting);
  for (const change of [{ protocol: 13 }, { schema: 2 }, { generator: 3 }, { content: "00" }, { id: -1 }])
    assert.throws(() => hello({ ...identity, ...change }), /receipt/);
  for (const offset of [36, 40, 52, 68, 72, 74, 78, 110, 118, 158, 162, 226, 230]) {
    const packet = offer(bytes);
    packet[offset] ^= 1;
    const actor = await transcript(host, "mill", [[greeting, packet]]);
    await assert.rejects(probeRoom(actor.socket, identity, prior), /offer|build|chart/);
    actor.verify();
    actor.socket.close();
  }
  const actor = await transcript(host, "mill", [[greeting, offer(bytes, 0n)], ...transfer(Buffer.alloc(bytes.length))]);
  await assert.rejects(probeRoom(actor.socket, { ...identity, id: 0 }), /digest/);
  actor.verify();
  actor.socket.close();
});

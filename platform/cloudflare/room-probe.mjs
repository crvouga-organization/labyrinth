// A diagnostic guest for the packaged authority. Only inspect public framing.
// Labyrinth.Session owns admission, chart decoding and game snapshots.
import { createHash } from "node:crypto";
import { on } from "node:events";
import { inflateRawSync } from "node:zlib";
import contract from "./room-contract.json" with { type: "json" };

const chartLimit = 64 * 1024 * 1024;
const sha = data => createHash("sha256").update(data).digest();
function check(ok, message) {
  if (!ok) throw new Error(message);
}

// Keep the signed 64-bit build number intact when reading server_image.py output.
export function stagedIdentity(json) {
  const { identity } = JSON.parse(json, (key, value, context) => {
    if (key !== "id") return value;
    check(typeof value === "number" && /^(0|[1-9][0-9]{0,18})$/.test(context.source), "Invalid build number");
    return BigInt(context.source);
  });
  hello(identity);
  return identity;
}

export function hello(identity) {
  check(identity && Object.entries(contract).every(([k, v]) => identity[k] === v) &&
    (Number.isSafeInteger(identity.id) || typeof identity.id === "bigint") &&
    identity.id >= 0 && identity.id < 1n << 63n &&
    typeof identity.revision === "string" && /^[a-f0-9]{40}$/.test(identity.revision) &&
    typeof identity.content === "string" && /^[a-f0-9]{64}$/.test(identity.content),
    "Incompatible server receipt");
  const packet = Buffer.alloc(42);
  packet.writeUInt32LE(identity.protocol);
  packet.writeUInt16LE(identity.schema, 4);
  packet.writeUInt32LE(identity.generator, 6);
  packet.write(identity.content, 10, "hex");
  return packet;
}

function offer(packet, identity, seed, history) {
  const id = BigInt(identity.id);
  check(packet.length === (id ? 234 : 118) && packet.readUInt32LE() === 2 &&
    packet.readUInt32LE(36) === contract.generator && packet.subarray(68, 110).equals(hello(identity)) &&
    packet.readBigInt64LE(110) === id, "Incompatible chart offer");
  if (id) {
    check(packet.subarray(118, 158).equals(Buffer.from(identity.revision)) &&
      packet.readInt32LE(158) === identity.protocol && packet.subarray(162, 226).equals(Buffer.from(identity.content)) &&
      packet.readInt32LE(226) === identity.generator && packet.readInt32LE(230) === identity.schema,
      "Different authority build");
  }
  const selected = packet.readBigUInt64LE(40).toString();
  const key = packet.subarray(52, 68);
  const length = packet.readInt32LE(48);
  check((seed == null || seed === selected) && length > 0 && length <= chartLimit &&
    key.some(Boolean) && (!history || key.equals(history)), "Different room or chart");
  return { seed: selected, history: key, length, digest: packet.subarray(4, 36) };
}

async function receiveChart(socket, receive, chart, cache) {
  if (cache?.length === chart.length && sha(cache).equals(chart.digest)) {
    socket.send(Buffer.of(0));
    return cache;
  }
  socket.send(Buffer.of(1));
  const header = await receive();
  check(header.length === 4, "Invalid chart transfer");
  const size = header.readInt32LE();
  check(size > 0 && size <= chartLimit + 1024 * 1024, "Invalid compressed chart length");
  const compressed = Buffer.alloc(size);
  const chunk = 32 * 1024;
  let count = 0;
  for (let offset = 0; offset < size; offset += chunk) {
    const packet = await receive();
    const take = Math.min(chunk, size - offset);
    check(packet.length === take + 8 && packet.readBigUInt64LE() === BigInt(take), "Invalid chart chunk");
    packet.copy(compressed, offset, 8);
    if (++count % 32 === 0) {
      const ack = Buffer.alloc(4);
      ack.writeInt32LE(count);
      socket.send(ack);
    }
  }
  const result = inflateRawSync(compressed, { info: true, maxOutputLength: chart.length });
  check(result.engine.bytesWritten === size && result.buffer.length === chart.length &&
    sha(result.buffer).equals(chart.digest), "Chart digest mismatch");
  return result.buffer;
}

// The caller owns this already-open socket and private in-memory return data.
// Listen before sending Hello so a complete window can arrive in one turn.
export async function probeRoom(socket, identity, prior = {}, signal = AbortSignal.timeout(30_000)) {
  const messages = on(socket, "message", { close: ["close"], signal });
  const receive = async () => {
    const { done, value } = await messages.next();
    check(!done && value[0].data instanceof ArrayBuffer && value[0].data.byteLength <= 65536,
      "Missing or invalid binary reply");
    return Buffer.from(value[0].data);
  };
  try {
    socket.binaryType = "arraybuffer";
    socket.send(hello(identity));
    const chart = offer(await receive(), identity, prior.seed, prior.history);
    const bytes = await receiveChart(socket, receive, chart, prior.bytes);
    const ready = Buffer.alloc(49);
    chart.digest.copy(ready);
    if (prior.ticket) {
      check(prior.history && prior.ticket.length === 16 && prior.ticket.some(Boolean), "Invalid return ticket");
      prior.ticket.copy(ready, 32);
    }
    socket.send(ready);
    const proposed = await receive();
    const ticket = proposed.subarray(5);
    check(proposed.length === 21 && proposed.readUInt32LE() === 3 && proposed[4] < 4 &&
      ticket.some(Boolean) && (!prior.ticket || prior.ticket.equals(ticket)), "Invalid seat proposal");
    socket.send(ticket);
    const welcome = await receive();
    check(welcome.length > 41 && welcome.readUInt32LE() === 0 &&
      welcome.subarray(4, 21).equals(proposed.subarray(4)), "Unconfirmed seat");
    const tick = welcome.readBigUInt64LE(21), ack = welcome.readBigUInt64LE(29), run = welcome.readUInt32LE(37);
    check((prior.run == null || run > prior.run || (run === prior.run && tick >= prior.tick)) &&
      (prior.ack == null || ack >= prior.ack),
      "Room progress moved backwards");
    const input = Buffer.alloc(30);
    input.writeBigUInt64LE(ack + 1n);
    socket.send(input);
    const update = await receive();
    check(update.length > 29 && update[20] <= 1, "Invalid snapshot header");
    const nextRun = update.readUInt32LE(16), nextTick = update.readBigUInt64LE();
    check((nextRun > run || (nextRun === run && nextTick >= tick)) &&
      update.readBigUInt64LE(8) === ack + 1n, "Invalid command acknowledgement");
    return { seed: chart.seed, history: chart.history, bytes, ticket, seat: proposed[4],
      run: nextRun, tick: nextTick, ack: ack + 1n };
  } finally {
    await messages.return();
  }
}

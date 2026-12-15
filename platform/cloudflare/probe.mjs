import { closeSync, fstatSync, openSync, readSync } from "node:fs";

// Fixed-width bincode v12. Mirror wire::worlds::signature from the same tree.
const banks = ["worlds", "inlet", "town", "basin", "haven", "valley", "tracks",
  "grove", "regrowth", "lanes", "millrace"];
export function hello(ticket) {
  const packet = Buffer.alloc(20 + 8 * banks.length);
  packet.writeUInt32LE(12);
  ticket?.copy(packet, 4);
  banks.forEach((name, i) => {
    const fd = openSync(new URL(`../../content/current/${name}.pack`, import.meta.url), "r");
    try {
      if (readSync(fd, packet, 20 + 8*i, 8, fstatSync(fd).size - 32) !== 8) {
        throw new Error(`Missing ${name} checksum`);
      }
    } finally {
      closeSync(fd);
    }
  });
  return packet;
}

export function input(sequence) {
  const packet = Buffer.alloc(30);
  packet.writeBigUInt64LE(BigInt(sequence));
  return packet;
}

export function tick(update) {
  // Update starts with seven packed flight samples and twelve residents.
  return update.readBigUInt64LE(7 * 12 + 12 * 11);
}

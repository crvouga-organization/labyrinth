import { closeSync, fstatSync, openSync, readSync } from "node:fs";

// Fixed-width bincode v13. Mirror wire::worlds::signature from the same tree.
const banks = ["worlds", "inlet", "town", "basin", "haven", "valley", "tracks",
  "grove", "regrowth", "lanes", "millrace"];
export function hello(ticket) {
  const packet = Buffer.alloc(20 + 8 * banks.length);
  packet.writeUInt32LE(13);
  ticket?.copy(packet, 4);
  const include = (name, i) => {
    const fd = openSync(new URL(`../../content/current/${name}.pack`, import.meta.url), "r");
    try {
      const tag = Buffer.alloc(8);
      if (readSync(fd, tag, 0, 8, fstatSync(fd).size - 32) !== 8) {
        throw new Error(`Missing ${name} checksum`);
      }
      for (let j = 0; j < tag.length; j++) packet[20 + i * 8 + j] ^= tag[j];
    } finally {
      closeSync(fd);
    }
  };
  banks.forEach(include);
  include("commerce", banks.indexOf("town"));
  include("biome", banks.indexOf("inlet"));
  include("husbandry", banks.indexOf("lanes"));
  return packet;
}

export function input(sequence) {
  const packet = Buffer.alloc(30);
  packet.writeBigUInt64LE(BigInt(sequence));
  return packet;
}

export function tick(update) {
  // Update starts with seven packed flight samples and twelve residents.
  return update.readBigUInt64LE(7 * 12 + 12 * 10);
}

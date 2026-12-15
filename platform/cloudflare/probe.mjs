// Fixed-width bincode v7. Keep the small subset used by both live probes here.
export function hello(ticket) {
  const packet = Buffer.alloc(20);
  packet.writeUInt32LE(7);
  ticket?.copy(packet, 4);
  return packet;
}

export function input(sequence) {
  const packet = Buffer.alloc(30);
  packet.writeBigUInt64LE(BigInt(sequence));
  return packet;
}

export function tick(update) {
  // Update starts with seven packed flight samples and four residents.
  return update.readBigUInt64LE(7 * 12 + 4 * 27);
}

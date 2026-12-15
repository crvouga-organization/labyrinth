// Fixed-width bincode v9. Keep the small subset used by both live probes here.
export function hello(ticket) {
  const packet = Buffer.alloc(20);
  packet.writeUInt32LE(9);
  ticket?.copy(packet, 4);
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

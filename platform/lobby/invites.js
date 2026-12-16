const site = "https://labyrinth.chrisvouga.dev";
const desktop = "labyrinth://join/";
const valid = id => typeof id === "string" && /^[a-z0-9_-]{1,32}$/.test(id);

// Omit a blank selection from the creation request. Never round a seed
// through a numeric input or a JSON number.
export function islandSeed(text) {
  if (typeof text !== "string") return null;
  const value = text.trim();
  if (!value) return undefined;
  if (!/^[0-9]{1,20}$/.test(value)) return null;
  const seed = BigInt(value);
  return seed < (1n << 64n) ? seed.toString() : null;
}

// Accept old room codes and WebSocket invitations. Never navigate a pasted URL.
export function invitation(text, origin = location.origin) {
  const value = text.trim();
  const prefixes = ["#", desktop, site + "/#", origin + "/#"];
  for (const prefix of prefixes) {
    if (value.startsWith(prefix)) {
      const id = value.slice(prefix.length);
      return valid(id) ? id : "";
    }
  }
  for (const host of [site, origin]) {
    const prefix = host.replace(/^http/, "ws") + "/rooms/";
    if (value.startsWith(prefix) && value.endsWith("/join")) {
      const id = value.slice(prefix.length, -5);
      return valid(id) ? id : "";
    }
  }
  return valid(value) ? value : "";
}

export function links(id) {
  if (!valid(id)) throw new Error("Invalid room");
  return { invite: site + "/#" + id, launch: desktop + id };
}

// The former client keyed a decimal u128 by the exact socket path. Only this
// browser's own seat can be exported. Preserve every digit and leave it intact.
export async function returnFile(room, storage = localStorage) {
  if (!valid(room)) throw new Error("Invalid room");
  const path = new TextEncoder().encode("/rooms/" + room + "/join");
  const digest = await crypto.subtle.digest("SHA-256", path);
  const key = "labyrinth:" + btoa(String.fromCharCode(...new Uint8Array(digest)));
  const ticket = storage.getItem(key);
  if (ticket === null) return null;
  if (!/^[1-9][0-9]{0,38}$/.test(ticket) || BigInt(ticket) >= 1n << 128n) {
    throw new Error("Unreadable return ticket");
  }
  return new Blob([JSON.stringify({ room, ticket })], { type: "application/octet-stream" });
}

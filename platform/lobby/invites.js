const site = "https://labyrinth.chrisvouga.dev";
const desktop = "labyrinth://join/";
export const validationPorts = Object.freeze(["8787", "8788", "8789", "8790", "8791"]);
const validationOrigins = validationPorts.flatMap(port => ["http://127.0.0.1:" + port, "http://localhost:" + port]);
const lobbyOrigin = value => validationOrigins.find(origin => origin === value) ?? site;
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

// Accept named rooms and WebSocket invitations. Never navigate a pasted URL.
export function invitation(text, origin = location.origin) {
  const value = text.trim();
  const here = lobbyOrigin(origin);
  if (here !== origin) return "";
  // Never interpret a hosted room URL as a room in a private session.
  const prefixes = ["#", desktop, here + "/#", here + "/play/#"];
  for (const prefix of prefixes) {
    if (value.startsWith(prefix)) {
      const id = value.slice(prefix.length);
      return valid(id) ? id : "";
    }
  }
  const prefix = here.replace(/^http/, "ws") + "/rooms/";
  if (value.startsWith(prefix) && value.endsWith("/join")) {
    const id = value.slice(prefix.length, -5);
    return valid(id) ? id : "";
  }
  return valid(value) ? value : "";
}

export function browserRoom({ hash, search }) {
  return !search && hash.startsWith("#") && valid(hash.slice(1)) ? hash.slice(1) : "";
}

export function links(id, origin = site) {
  if (!valid(id)) throw new Error("Invalid room");
  return { invite: lobbyOrigin(origin) + "/#" + id, launch: desktop + id, browser: "/play/#" + id };
}

// Browser seats use the hash of the exact socket path. Export only this
// browser's own decimal u128 ticket, preserving every digit and the original.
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

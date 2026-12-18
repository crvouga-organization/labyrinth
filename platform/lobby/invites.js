const site = "https://labyrinth.chrisvouga.dev";
const desktop = "labyrinth://join/";
export const validationPorts = Object.freeze(["8787", "8788", "8789", "8790", "8791"]);
const validationOrigins = validationPorts.flatMap(port => ["http://127.0.0.1:" + port, "http://localhost:" + port]);
const lobbyOrigin = value => validationOrigins.find(origin => origin === value) ?? site;
// The browser directory issues only random 128-bit identifiers. Named
// rooms are supported by the original lobby and local validation.
const valid = (id, isolated = false) => typeof id === "string" &&
  (isolated ? /^[a-f0-9]{32}$/ : /^[a-z0-9_-]{1,32}$/).test(id);
// The public site is browser-only: every page on it manages /play rooms.
export const publicPlay = ({ origin }) => origin === site;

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
export function invitation(text, origin = location.origin, pathname = "") {
  const value = text.trim();
  const here = lobbyOrigin(origin);
  if (here !== origin) return "";
  // Browser rooms and desktop rooms have separate authorities on the same host.
  const isolated = publicPlay({ origin, pathname });
  const prefixes = isolated ? ["#", here + "/#", here + "/play/#"] : ["#", desktop, here + "/#", here + "/play/#"];
  for (const prefix of prefixes) {
    if (value.startsWith(prefix)) {
      const id = value.slice(prefix.length);
      return valid(id, isolated) ? id : "";
    }
  }
  const prefix = here.replace(/^http/, "ws") + (isolated ? "/play/rooms/" : "/rooms/");
  if (value.startsWith(prefix) && value.endsWith("/join")) {
    const id = value.slice(prefix.length, -5);
    return valid(id, isolated) ? id : "";
  }
  return valid(value, isolated) ? value : "";
}

export function browserRoom(page) {
  const { hash, search } = page;
  return !search && hash.startsWith("#") && valid(hash.slice(1), publicPlay(page)) ? hash.slice(1) : "";
}

export function links(id, origin = site, pathname = "") {
  const isolated = publicPlay({ origin, pathname });
  if (!valid(id, isolated)) throw new Error("Invalid room");
  const browser = "/play/#" + id;
  if (isolated) return { invite: site + browser, browser };
  return { invite: lobbyOrigin(origin) + "/#" + id, launch: desktop + id, browser };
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

import { invitation, islandSeed, links, publicPlay, returnFile } from "./invites.js";

const el = id => document.getElementById(id);
const isolated = publicPlay(location);
const roomLinks = id => links(id, location.origin, location.pathname);
const lobby = el("lobby");
const roomName = el("roomName");
const seedInput = el("islandSeed");
const room = el("room");
const saved = el("saved");
const confirmDelete = document.querySelector("dialog");
const transfer = el("transfer");
let rooms = [];
let selected;

if (isolated) {
  const play = el("play");
  play.classList.remove("secondary");
  el("launch").replaceWith(play);
  el("join-help").textContent = "Share the invitation to play together in a browser. Return with this browser to keep your seat.";
  document.querySelector(".downloads").hidden = true;
}

function message(text = "") {
  el("manual").hidden = true;
  el("invite").value = "";
  el("status").textContent = text;
}

async function copyInvite(id) {
  const link = roomLinks(id).invite;
  message();
  try {
    await navigator.clipboard.writeText(link);
    message("Invitation copied.");
  } catch {
    el("invite").value = link;
    el("manual").hidden = false;
    el("invite").focus();
    el("invite").select();
  }
}

function downloadTicket(file) {
  // A temporary local blob handle keeps the credential out of navigable URLs.
  // https://developer.mozilla.org/en-US/docs/Web/API/URL/revokeObjectURL_static
  const download = document.createElement("a");
  const handle = URL.createObjectURL(file);
  download.download = "return.labyrinth";
  download.href = handle;
  download.click();
  setTimeout(() => URL.revokeObjectURL(handle), 10_000);
}

async function choose(id, from, title = "Join an expedition") {
  const selection = { from };
  selected = selection;
  message();
  lobby.hidden = true;
  el("departure").hidden = false;
  el("destination").textContent = title;
  const seed = rooms.find(entry => entry.id === id)?.seed;
  el("selectedSeed").hidden = seed === undefined;
  el("selectedSeed").textContent = seed === undefined ? "" :
    "Island seed " + seed + ". The first visit can take up to two minutes while the island forms.";
  el("destination").focus();
  const destination = roomLinks(id);
  if (!isolated) el("launch").href = destination.launch;
  const play = el("play");
  if (play) play.href = destination.browser;
  el("share").onclick = () => copyInvite(id);
  if (isolated) return;
  el("return-seat").hidden = true;
  transfer.onclick = null;
  try {
    const file = await returnFile(id);
    if (selection !== selected || !file) return;
    el("return-seat").hidden = false;
    transfer.onclick = () => downloadTicket(file);
  } catch {
    if (selection === selected) {
      message("Couldn’t read a previous seat. If you played here before, check this site’s storage before joining.");
    }
  }
}

el("back").onclick = () => {
  const from = selected.from;
  selected = null;
  transfer.onclick = null;
  el("departure").hidden = true;
  lobby.hidden = false;
  message();
  (from.isConnected ? from : roomName).focus();
};

function renderRooms() {
  el("library").hidden = !rooms.length;
  saved.replaceChildren();
  const names = new Set(rooms.map(entry => entry.name));
  roomName.placeholder = "Saltwater Bay";
  let number = 1;
  while (names.has(roomName.placeholder)) roomName.placeholder = "Saltwater Bay " + ++number;
  for (const entry of rooms) {
    const row = document.createElement("li");
    const name = document.createElement("strong");
    name.textContent = entry.name;
    if (entry.seed !== undefined) {
      const seed = document.createElement("small");
      seed.textContent = "Island seed " + entry.seed;
      name.append(seed);
    }
    const description = entry.name + (entry.seed === undefined ? "" : " · Island seed " + entry.seed);
    row.append(name);
    function action(label, handler) {
      const button = document.createElement("button");
      button.type = "button";
      button.className = "text";
      button.textContent = label;
      button.setAttribute("aria-label", label + " · " + description);
      button.onclick = () => handler(button);
      row.append(button);
    }
    action("Open", button => choose(entry.id, button, entry.name));
    action("Copy invite", () => copyInvite(entry.id));
    action("Delete", () => {
      el("deleting").textContent = description;
      confirmDelete.returnValue = "cancel";
      confirmDelete.onclose = () => {
        if (confirmDelete.returnValue === "delete") return removeRoom(entry.id);
      };
      confirmDelete.showModal();
    });
    saved.append(row);
  }
}

const validRoom = entry => typeof entry?.id === "string" &&
  /^[0-9a-f]{32}$/.test(entry.id) && typeof entry.name === "string" &&
  (entry.seed === undefined || (typeof entry.seed === "string" && islandSeed(entry.seed) === entry.seed));

// Send only the origin to the same-origin management API. Keep the page's
// no-referrer policy for links and never follow a redirect with a write.
function manage(path, options = {}) {
  return fetch(isolated ? "/play" + path : path, { ...options, mode: "same-origin", credentials: "same-origin",
    redirect: "error", referrerPolicy: "strict-origin", cache: "no-store" });
}

async function loadRooms() {
  try {
    const response = await manage("/api/rooms");
    if (!response.ok) throw new Error();
    const result = await response.json();
    if (!Array.isArray(result.rooms) || !result.rooms.every(validRoom)) throw new Error();
    rooms = result.rooms;
    renderRooms();
    return true;
  } catch {
    if (!selected) message("Couldn’t load saved rooms. You can still join by invitation.");
    return false;
  }
}

async function removeRoom(id) {
  lobby.disabled = true;
  message("Deleting room…");
  try {
    const response = await manage("/api/rooms/" + id, { method: "DELETE" });
    if (response.status !== 204) throw new Error();
    rooms = rooms.filter(entry => entry.id !== id);
    renderRooms();
    message("Room deleted.");
  } catch {
    message("Couldn’t delete this room. Refresh your saved rooms and try again.");
  } finally {
    lobby.disabled = false;
    roomName.focus();
  }
}

// The first GET establishes the owner's HttpOnly cookie before any creation.
let session = loadRooms();
el("create").onsubmit = async event => {
  event.preventDefault();
  if (lobby.disabled) return;
  const seed = islandSeed(seedInput.value);
  if (seed === null) {
    seedInput.focus();
    return message("Use a whole number from 0 to 18446744073709551615 or leave the island seed blank.");
  }
  lobby.disabled = true;
  message("Creating room…");
  try {
    if (!await session) {
      session = loadRooms();
      if (!await session) return;
    }
    const name = roomName.value.trim() || roomName.placeholder;
    const response = await manage("/api/rooms", {
      method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify({ name, seed }),
    });
    if (response.status === 409) {
      // The Worker never creates an ownerless room. Retry the cookie GET
      // only on the next explicit attempt. Never replay a creation POST.
      session = null;
      return message("This browser didn’t keep the room cookie. Allow site data for this address and try again.");
    }
    if (response.status === 403) return message("Open the lobby at its original address to create a room.");
    if (response.status === 400) return message("Check the room name and island seed, then try again.");
    if (response.status === 429) return message("Please wait a minute before creating another room.");
    if (!response.ok) throw new Error();
    const entry = await response.json();
    if (!validRoom(entry) || entry.seed !== seed) throw new Error();
    rooms.unshift(entry);
    roomName.value = "";
    seedInput.value = "";
    renderRooms();
    choose(entry.id, roomName, entry.name);
  } catch {
    message("Couldn’t confirm room creation. Refresh your saved rooms before trying again.");
  } finally {
    lobby.disabled = false;
  }
};

function accept(value) {
  const id = invitation(value, location.origin, location.pathname);
  if (!id) {
    room.focus();
    return message("Paste a room code or an invitation from this lobby.");
  }
  room.value = "";
  choose(id, room);
}

el("join").onsubmit = event => {
  event.preventDefault();
  accept(room.value);
};

function readInvitation() {
  if (!location.hash) return;
  const hash = location.hash;
  history.replaceState(null, "", location.pathname);
  accept(hash);
}

lobby.hidden = false;
readInvitation();
window.addEventListener("hashchange", readInvitation);

import { invitation, links, returnFile } from "./invites.js";

const el = id => document.getElementById(id);
const lobby = el("lobby");
const roomName = el("roomName");
const room = el("room");
const saved = el("saved");
const confirmDelete = document.querySelector("dialog");
const transfer = el("transfer");
let rooms = [];
let selected;

function message(text = "") {
  el("manual").hidden = true;
  el("invite").value = "";
  el("status").textContent = text;
}

async function copyInvite(id) {
  const link = links(id).invite;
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
  el("destination").focus();
  el("launch").href = links(id).launch;
  el("share").onclick = () => copyInvite(id);
  el("migration").hidden = true;
  transfer.onclick = null;
  try {
    const file = await returnFile(id);
    if (selection !== selected || !file) return;
    el("migration").hidden = false;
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
    row.append(name);
    function action(label, handler) {
      const button = document.createElement("button");
      button.type = "button";
      button.className = "text";
      button.textContent = label;
      button.setAttribute("aria-label", label + " · " + entry.name);
      button.onclick = () => handler(button);
      row.append(button);
    }
    action("Open", button => choose(entry.id, button, entry.name));
    action("Copy invite", () => copyInvite(entry.id));
    action("Delete", () => {
      el("deleting").textContent = entry.name;
      confirmDelete.returnValue = "cancel";
      confirmDelete.onclose = () => {
        if (confirmDelete.returnValue === "delete") removeRoom(entry.id);
      };
      confirmDelete.showModal();
    });
    saved.append(row);
  }
}

const validRoom = entry => typeof entry?.id === "string" &&
  /^[0-9a-f]{32}$/.test(entry.id) && typeof entry.name === "string";

async function loadRooms() {
  try {
    const response = await fetch("/api/rooms", { cache: "no-store" });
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
    const response = await fetch("/api/rooms/" + id, { method: "DELETE" });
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
const session = loadRooms();
el("create").onsubmit = async event => {
  event.preventDefault();
  if (lobby.disabled) return;
  lobby.disabled = true;
  message("Creating room…");
  try {
    if (!await session && !await loadRooms()) return;
    const name = roomName.value.trim() || roomName.placeholder;
    const response = await fetch("/api/rooms", {
      method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify({ name }),
    });
    if (response.status === 429) return message("Please wait a minute before creating another room.");
    if (!response.ok) throw new Error();
    const entry = await response.json();
    if (!validRoom(entry)) throw new Error();
    rooms.unshift(entry);
    roomName.value = "";
    renderRooms();
    choose(entry.id, roomName, entry.name);
  } catch {
    message("Couldn’t create a room. Allow site cookies and try again.");
  } finally {
    lobby.disabled = false;
  }
};

function accept(value) {
  const id = invitation(value);
  if (!id) {
    room.focus();
    return message("Paste a room code or a Labyrinth invitation.");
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

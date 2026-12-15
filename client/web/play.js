import "./art.js";

const canvas = document.querySelector("#game");
const menu = document.querySelector("main");
const lobby = document.querySelector("#lobby");
const create = document.querySelector("#create");
const roomName = document.querySelector("#roomName");
const join = document.querySelector("#join");
const room = document.querySelector("#room");
const status = document.querySelector("#status");
const library = document.querySelector("#library");
const saved = document.querySelector("#saved");
const confirmDelete = document.querySelector("dialog");
const reload = document.querySelector("#reload");
const resume = document.querySelector("#resume");
const wsOrigin = (location.protocol === "https:" ? "wss://" : "ws://") + location.host;

// Never follow a pasted URL. Extract only a valid room at this origin.
function invitation(text) {
  let name = text.trim();
  const prefix = wsOrigin + "/rooms/";
  if (name.startsWith(prefix) && name.endsWith("/join")) name = name.slice(prefix.length, -5);
  else if (name.startsWith(location.origin + "/#")) name = name.slice(location.origin.length + 2);
  else if (name.startsWith("#")) name = name.slice(1);
  return /^[a-z0-9_-]{1,32}$/.test(name) ? name : "";
}

if (location.hash) {
  room.value = invitation(location.hash);
  history.replaceState(null, "", location.pathname);
  if (room.value) {
    status.textContent = "Invitation ready. Choose Join room to play with friends.";
    join.querySelector("button").focus();
  }
}

let audio;
let nextBlock = 0;
function startAudio() {
  const muted = () => { document.querySelector("#audio").textContent = "Sound unavailable"; };
  try {
    audio ??= new AudioContext();
    audio.resume().catch(muted);
  } catch { muted(); }
}

// Copy each interleaved PCM16 block before WASM recycles its memory. Schedule
// on the audio clock, with two blocks of lead after an underrun and a hard cap.
window.labAudio = bytes => {
  if (audio?.state !== "running" || document.hidden) return;
  const now = audio.currentTime;
  if (nextBlock > now + 0.2) return;
  const data = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
  const buffer = audio.createBuffer(2, bytes.byteLength / 4, 48000);
  for (let channel = 0; channel < 2; channel++) {
    const output = buffer.getChannelData(channel);
    for (let i = 0; i < output.length; i++) {
      output[i] = data.getInt16(i * 4 + channel * 2, true) / 32768;
    }
  }
  const source = audio.createBufferSource();
  source.buffer = buffer;
  source.connect(audio.destination);
  if (nextBlock <= now) nextBlock = now + 2 * buffer.duration;
  source.start(nextBlock);
  nextBlock += buffer.duration;
};

let ready = false;
let stopped = false;
let timeout;
window.labPlaying = () => ready && document.pointerLockElement === canvas && document.hasFocus();
window.labReady = () => {
  if (stopped || ready) return;
  clearTimeout(timeout);
  ready = true;
  menu.hidden = true;
  resume.hidden = false;
};

const capture = document.querySelector("#capture");
const share = document.querySelector("#share");
const leave = document.querySelector("#leave");
function lockFailed() {
  capture.textContent = "Click again to allow mouse control";
}
function play() {
  if (!ready || window.labPlaying()) return;
  canvas.focus();
  canvas.requestPointerLock()?.catch(lockFailed);
  startAudio();
}
capture.onclick = canvas.onclick = play;
document.onpointerlockerror = lockFailed;
document.onpointerlockchange = () => {
  resume.hidden = !ready || window.labPlaying();
  capture.textContent = "Click to resume";
};
window.addEventListener("blur", () => {
  if (document.pointerLockElement === canvas) document.exitPointerLock();
});
reload.onclick = () => location.reload();

function message(text, retry = false) {
  status.textContent = text;
  lobby.disabled = !retry;
}

async function savedSeat(path) {
  const hash = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(path));
  const key = "labyrinth:" + btoa(String.fromCharCode(...new Uint8Array(hash)));
  const token = localStorage.getItem(key);
  if (token === null) {
    // Ensure a return ticket can be stored before taking a new seat.
    localStorage.setItem("labyrinth:test", "1");
    localStorage.removeItem("labyrinth:test");
  } else if (!/^[1-9][0-9]{0,38}$/.test(token)) throw new Error();
  return { token: token ?? "0", save: ticket => localStorage.setItem(key, ticket) };
}

function connect(id, seat, client) {
  const socket = new WebSocket(wsOrigin + pathFor(id));
  share.onclick = () => copyInvite(id, share);
  leave.onclick = () => {
    leave.disabled = true;
    leave.textContent = "Leaving…";
    ready = false;
    socket.onmessage = null;
    // A normal close tells the authority to checkpoint before we return.
    socket.onclose = () => location.reload();
    socket.close(1000);
  };
  socket.binaryType = "arraybuffer";
  let joined = false;
  timeout = setTimeout(() => end("The room took too long to respond. Try again."), 30000);
  const closeOnHide = () => socket.close();
  window.addEventListener("pagehide", closeOnHide);
  function end(reason) {
    clearTimeout(timeout);
    window.removeEventListener("pagehide", closeOnHide);
    socket.onmessage = socket.onopen = socket.onclose = null;
    socket.close();
    if (joined) {
      stopped = true;
      ready = false;
      audio?.close();
      document.exitPointerLock();
      resume.hidden = lobby.hidden = true;
      menu.hidden = reload.hidden = false;
    }
    message(reason, !joined);
  }
  function renderFailed() {
    end("Rendering stopped. Check hardware acceleration, then reload.");
  }
  // A WebGPU device can disappear after the socket and renderer start.
  window.addEventListener("error", renderFailed, { once: true });
  socket.addEventListener("close", () => window.removeEventListener("error", renderFailed));
  socket.onclose = () => end(joined ? "Connection lost. Reload to rejoin."
    : "Couldn’t reach the room. Check your invitation and try again.");
  socket.onopen = () => {
    try { socket.send(client.hello(seat.token)); }
    catch { end("Couldn’t read the saved ticket on this device."); }
  };
  socket.onmessage = event => {
    try {
      const packet = new Uint8Array(event.data);
      if (!joined) {
        const ticket = client.welcome(packet);
        joined = true;
        clearTimeout(timeout);
        timeout = setTimeout(() => end("The game couldn’t start. Check WebGPU and reload."), 60000);
        seat.save(ticket);
        room.value = "";
        message("Entering Saffron Mill…");
        socket.send(client.exchange(new Uint8Array()));
      } else {
        socket.send(client.exchange(packet));
      }
    } catch (error) {
      const known = new Map([
        ["already connected", "Your seat is open on another screen."],
        ["room full or unknown return ticket", "The room is full or your ticket has expired."],
        ["incompatible protocol", "The room needs a newer game client. Reload this page."],
      ]);
      end(known.get(error.message) ?? "Couldn’t continue the expedition. Reload and try again.");
    }
  };
}

async function loadClient() {
  const [client, response] = await Promise.all([import("./client.js"), fetch("./client.wasm.gz")]);
  if (!response.ok) throw new Error();
  // The published asset is a gzip file, independent of HTTP compression.
  const wasm = new Response(response.body.pipeThrough(new DecompressionStream("gzip")), {
    headers: { "Content-Type": "application/wasm" },
  });
  await client.default({ module_or_path: wasm });
  return client;
}

const pathFor = id => "/rooms/" + id + "/join";
async function copyInvite(id, button) {
  const link = location.origin + "/#" + id;
  try {
    await navigator.clipboard.writeText(link);
    const label = button.textContent;
    button.disabled = true;
    button.textContent = "Copied!";
    setTimeout(() => { button.disabled = false; button.textContent = label; }, 1900);
  } catch {
    window.prompt("Copy this private invitation", link);
  }
}

let rooms = [];
function renderRooms() {
  library.hidden = !rooms.length;
  saved.replaceChildren();
  let number = 1;
  const names = new Set(rooms.map(entry => entry.name));
  roomName.placeholder = "Saffron Mill";
  while (names.has(roomName.placeholder)) roomName.placeholder = "Saffron Mill " + ++number;
  for (const entry of rooms) {
    const row = document.createElement("li");
    const name = document.createElement("strong");
    name.textContent = entry.name;
    row.append(name);
    function action(label, handler) {
      const button = document.createElement("button");
      button.type = "button";
      button.textContent = label;
      button.onclick = () => handler(button);
      row.append(button);
    }
    action("Play", () => launch(entry.id));
    action("Copy invite", button => copyInvite(entry.id, button));
    action("Delete", () => {
      document.querySelector("#deleting").textContent = entry.name;
      confirmDelete.returnValue = "cancel";
      confirmDelete.onclose = () => {
        if (confirmDelete.returnValue === "delete") removeRoom(entry.id);
      };
      confirmDelete.showModal();
    });
    saved.append(row);
  }
}

const validRoom = entry => /^[0-9a-f]{32}$/.test(entry?.id) && typeof entry.name === "string";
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
    if (!lobby.disabled) status.textContent = "Couldn’t load saved rooms. You can still join by invitation.";
    return false;
  }
}

async function removeRoom(id) {
  message("Deleting room…");
  try {
    const response = await fetch("/api/rooms/" + id, { method: "DELETE" });
    if (response.status !== 204) throw new Error();
    rooms = rooms.filter(entry => entry.id !== id);
    renderRooms();
    message("Room deleted.", true);
  } catch {
    message("Couldn’t delete this room. Refresh your saved rooms and try again.", true);
  }
}

// The first GET establishes ownership. Never race it with the first POST.
const session = loadRooms();
async function newRoom() {
  if (!await session && !await loadRooms()) throw new Error();
  const name = roomName.value.trim() || roomName.placeholder;
  const response = await fetch("/api/rooms", {
    method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify({ name }),
  });
  if (response.status === 429) throw new Error("busy");
  if (!response.ok) throw new Error();
  const entry = await response.json();
  if (!validRoom(entry)) throw new Error();
  rooms.unshift(entry);
  roomName.value = "";
  renderRooms();
  return entry.id;
}

let game;
async function launch(id) {
  if (lobby.disabled) return;
  startAudio();
  message("Preparing the game…");
  try {
    if (!await navigator.gpu.requestAdapter()) throw new Error();
  } catch {
    return message("WebGPU is unavailable. Enable hardware acceleration and reload.", true);
  }
  if (!id) {
    message("Creating your room…");
    try { id = await newRoom(); }
    catch (error) {
      return message(error.message === "busy" ? "Please wait a minute before creating another room."
        : "Couldn’t create a room. Allow site cookies and try again.", true);
    }
  }
  let seat;
  try { seat = await savedSeat(pathFor(id)); }
  catch { return message("Allow site storage to keep your return ticket.", true); }
  try {
    message("Loading Saffron Mill…");
    game ??= await loadClient();
    message("Joining the room…");
    connect(id, seat, game);
  } catch { message("Couldn’t load the game. Check your connection and try again.", true); }
}

create.onsubmit = event => {
  event.preventDefault();
  launch();
};
join.onsubmit = event => {
  event.preventDefault();
  const id = invitation(room.value);
  if (!id) return message("Paste your room code or a private link for this site.", true);
  launch(id);
};

if (!navigator.gpu || !canvas.requestPointerLock) {
  create.hidden = join.hidden = true;
  message("Use a desktop browser with WebGPU, a keyboard and a mouse to play.");
}

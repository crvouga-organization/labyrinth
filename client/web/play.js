import "./art.js";

const canvas = document.querySelector("#game");
const menu = document.querySelector("main");
const form = document.querySelector("form");
const room = document.querySelector("#room");
const status = document.querySelector("p");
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

const capture = resume.querySelector("button");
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
  room.disabled = form.querySelector("button").disabled = !retry;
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

function connect(path, seat, client) {
  const socket = new WebSocket(wsOrigin + path);
  socket.binaryType = "arraybuffer";
  let joined = false;
  timeout = setTimeout(() => end("The room took too long to respond. Try again."), 30000);
  const leave = () => socket.close();
  window.addEventListener("pagehide", leave);
  function end(reason) {
    clearTimeout(timeout);
    window.removeEventListener("pagehide", leave);
    socket.onmessage = socket.onopen = socket.onclose = null;
    socket.close();
    if (joined) {
      stopped = true;
      ready = false;
      audio?.close();
      document.exitPointerLock();
      resume.hidden = form.hidden = true;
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

let game;
form.onsubmit = async event => {
  event.preventDefault();
  const name = invitation(room.value);
  if (!name) return message("Paste your room code or a private link for this site.", true);
  const path = "/rooms/" + name + "/join";
  startAudio();
  message("Preparing the game…");
  try {
    if (!await navigator.gpu.requestAdapter()) throw new Error();
  } catch {
    return message("WebGPU is unavailable. Enable hardware acceleration and reload.", true);
  }
  let seat;
  try { seat = await savedSeat(path); }
  catch { return message("Allow site storage to keep your return ticket.", true); }
  try {
    game ??= await loadClient();
    message("Joining the room…");
    connect(path, seat, game);
  } catch { message("Couldn’t load the game. Check your connection and try again.", true); }
};

if (!navigator.gpu || !canvas.requestPointerLock) {
  form.hidden = true;
  message("Use a desktop browser with WebGPU, a keyboard and a mouse to play.");
}

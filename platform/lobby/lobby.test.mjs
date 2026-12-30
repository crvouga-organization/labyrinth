import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { copyFileSync, mkdirSync, mkdtempSync, readFileSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { test } from "node:test";
import { pathToFileURL } from "node:url";
import { runInNewContext } from "node:vm";
import { browserRoom, invitation, islandSeed, links } from "./invites.js";

const origin = "https://labyrinth.chrisvouga.dev";

test("optional island seeds stay decimal strings and never enter invitations", () => {
  const max = "18446744073709551615";
  assert.equal(islandSeed(" " + max + " "), max);
  assert.equal(islandSeed("0007"), "7");
  assert.equal(islandSeed("0"), "0");
  assert.equal(islandSeed("9007199254740993"), "9007199254740993");
  assert.equal(JSON.stringify({ seed: islandSeed("  ") }), "{}");
  for (const value of ["18446744073709551616", "123.4", "+1", "-1", "1e4", "0x7", 7, null]) {
    assert.equal(islandSeed(value), null);
  }
  assert.equal(invitation(origin + "/#mill?seed=" + max, origin), "");
});

test("the public site manages only browser rooms and accepts older root invitations", () => {
  const id = "a8".repeat(16);
  const { invite, browser, launch } = links(id);
  assert.equal(invite, origin + "/play/#" + id);
  assert.equal(browser, "/play/#" + id);
  assert.equal(launch, undefined);
  for (const input of [id, "#" + id, invite, origin + "/#" + id, "wss://labyrinth.chrisvouga.dev/play/rooms/" + id + "/join"]) {
    assert.equal(invitation(" " + input + " ", origin), id);
  }
  for (const invalid of ["", "west_1", "salt-bay", "A".repeat(32), "a".repeat(33), "labyrinth://join/" + id,
    "wss://labyrinth.chrisvouga.dev/rooms/" + id + "/join", "https://other.test/#" + id, origin + "/#" + id + "&ticket=1"]) {
    assert.equal(invitation(invalid, origin), "");
  }
  for (const invalid of ["", "west_1", "a".repeat(33)]) assert.throws(() => links(invalid), /Invalid room/);
});

test("validation lobbies keep named rooms and socket invitations on their own origin", () => {
  const local = "http://127.0.0.1:8787";
  for (const id of ["west_1", "salt-bay", "a8".repeat(16)]) {
    const { invite, launch } = links(id, local);
    assert.equal(invite, local + "/#" + id);
    assert.equal(launch, undefined);
    assert.equal(invitation("labyrinth://join/" + id, local), "");
    for (const input of [id, "#" + id, invite, "ws://127.0.0.1:8787/rooms/" + id + "/join"]) {
      assert.equal(invitation(" " + input + " ", local), id);
    }
  }
  for (const invalid of ["", "A", "a".repeat(33), "https://other.test/#west", "ws://other.test/rooms/west/join",
    "west?ticket=42", "#west#42", "west%2fjoin", "labyrinth://join/../west", local + "/#west&ticket=1"]) {
    assert.equal(invitation(invalid, local), "");
    assert.throws(() => links(invalid, local), /Invalid room/);
  }
});

test("a pasted URL cannot change a room’s host or port", () => {
  const id = "ab".repeat(16);
  const origins = [origin, "http://localhost:8789", "http://localhost:8790", "http://127.0.0.1:8790", "http://127.0.0.1:8791"];
  for (const here of origins) {
    for (const source of origins) {
      const expected = source === here ? id : "";
      assert.equal(invitation(source + "/#" + id, here), expected);
      assert.equal(invitation(source + "/play/#" + id, here), expected);
    }
    for (const code of [id, "#" + id]) assert.equal(invitation(code, here), id);
  }
});

test("browser invites carry only the room fragment and stay local during validation", () => {
  for (const id of ["west_1", "salt-bay", "ab".repeat(16)]) {
    const browser = "/play/#" + id;
    assert.equal(browserRoom(new URL(browser, origin)), id.length === 32 ? id : "");
    for (const port of [8787, 8788, 8789, 8790, 8791]) {
      for (const local of ["http://127.0.0.1:" + port, "http://localhost:" + port]) {
        assert.equal(links(id, local).browser, browser);
        assert.equal(links(id, local).invite, local + "/#" + id);
        assert.equal(invitation(local + browser, local), id);
        assert.equal(browserRoom(new URL(browser, local)), id);
      }
    }
  }
  const id = "ab".repeat(16), browser = "/play/#" + id;
  for (const refused of ["https://invalid.invalid", "http://localhost:8792", "http://127.0.0.2:8789",
    "http://localhost:8789.example", "https://localhost:8789", "http://localhost:8789/"]) {
    assert.equal(links(id, refused).invite, origin + browser);
    assert.equal(invitation(origin + "/#" + id, refused), "");
    assert.equal(invitation(origin + browser, refused), "");
    assert.equal(invitation(refused + "/#" + id, refused), "");
    assert.equal(invitation(refused + browser, refused), "");
  }
  for (const invalid of ["#west?seed=1", "?ticket=42#west", "#", "#https://bad", "#west%2fjoin"])
    assert.equal(browserRoom(new URL("/play/" + invalid, origin)), "");
});

test("the site door is browser-only and is not a second menu", () => {
  const html = readFileSync(new URL("./index.html", import.meta.url), "utf8");
  assert.doesNotMatch(html, /releases\/download|\.zip"|labyrinth:\/\/|desktop/i);
  assert.match(html, /location\.replace\("\/play\/" \+ location\.hash\)/);
  assert.doesNotMatch(html, /<form\b|<canvas|roomName|src="\.\/lobby\.js"|\.wasm|WebGPU/i);
  const code = readFileSync(new URL("./lobby.js", import.meta.url), "utf8");
  assert.doesNotMatch(code, /return\.labyrinth|\.launch|navigator\.gpu|WebAssembly|new WebSocket|document|fetch/);
  const headers = readFileSync(new URL("./_headers", import.meta.url), "utf8");
  assert.match(headers, /Referrer-Policy: no-referrer/);
  assert.doesNotMatch(headers, /unsafe-eval/);
});

test("the public Web player keeps sockets, seats and Back to rooms inside its own path", () => {
  const api = {}, sockets = [], visits = [], seats = new Map([["seat", "root"]]);
  const vm = {
    LibraryManager: { library: api }, mergeInto: Object.assign, UTF8ToString: x => x, HEAPU8: new Uint8Array(16),
    WebSocket: class { constructor(url) { sockets.push(url); } },
    localStorage: { getItem: k => seats.get(k) ?? null, setItem: (k, v) => seats.set(k, v) },
  };
  vm.window = vm;
  for (const name of ["Session/Engine/RoomWeb", "Player/Engine/WebControls"]) {
    const path = new URL("../../Assets/Labyrinth/" + name + ".jslib", import.meta.url);
    runInNewContext(readFileSync(path, "utf8"), vm);
  }
  vm.LabyrinthRooms = api.$LabyrinthRooms;
  const room = "/rooms/mill/join";
  const open = (path, local) => api.LabyrinthRoomOpen(path, new URL(origin).host, local, 65536, 34);
  for (const [url, prefix, local] of [
    [origin + "/play/#mill", "/play", false],
    [origin + "/", "", false],
    ["http://localhost:8787/play/#mill", "", true],
    ["http://127.0.0.1:8791/play/#mill", "", true],
  ]) {
    vm.location = new URL(url);
    vm.location.assign = value => visits.push(value);
    assert.equal(open("/play" + room, local), 0);
    assert.ok(open(room, local));
    assert.equal(sockets.pop(), vm.location.origin.replace(/^http/, "ws") + prefix + room);
    api.LabyrinthBackToLobby();
    assert.equal(visits.pop(), prefix ? "/play/" : "/");
    if (prefix) {
      assert.equal(api.LabyrinthRoomLoad("seat", 1, 12), 0);
      assert.equal(api.LabyrinthRoomStore("seat", 0, "fresh"), 1);
      assert.equal(api.LabyrinthRoomLoad("seat", 1, 12), 5);
      assert.equal(seats.get("seat"), "root");
    } else assert.equal(api.LabyrinthRoomLoad("seat", 1, 12), 4);
  }
  vm.location = new URL("https://elsewhere.invalid/play/");
  assert.equal(open(room, true), 0);
  assert.deepEqual(sockets, []);
});

test("the web player joins the room in the address and keeps Tab on the canvas", async t => {
  const dir = mkdtempSync(join(tmpdir(), "labyrinth-play-"));
  t.after(() => rmSync(dir, { recursive: true, force: true }));
  mkdirSync(join(dir, "rooms"));
  copyFileSync(new URL("invites.js", import.meta.url), join(dir, "rooms", "invites.js"));
  copyFileSync(new URL("play/play.js", import.meta.url), join(dir, "play.js"));
  const id = "ab".repeat(16), invite = origin + "/play/#" + id;
  const requests = [];
  const fields = new Map();
  const element = () => ({
    children: [], value: "", hidden: false, focus() {},
    addEventListener(type, listener) { (this.listeners ??= {})[type] = listener; },
  });
  function field(name) {
    if (!fields.has(name)) fields.set(name, element());
    return fields.get(name);
  }
  field("game").dataset = { package: "c".repeat(64), build: "Harbor", extension: ".gz" };
  let started;
  const location = new URL(invite);
  const globals = {
    location, history: { replaceState() {} },
    document: { getElementById: field, createElement: element, head: { append(script) { script.onload(); } } },
    window: { createUnityInstance(_canvas, config) { started = config; return {}; } },
    fetch: async (path, init) => {
      requests.push([init?.method ?? "GET", path]);
      return new Response(null, { status: 404 });
    },
  };
  for (const [name, value] of Object.entries(globals)) {
    const prior = Object.getOwnPropertyDescriptor(globalThis, name);
    t.after(() => prior ? Object.defineProperty(globalThis, name, prior) : delete globalThis[name]);
    Object.defineProperty(globalThis, name, { value, configurable: true });
  }
  await import(pathToFileURL(join(dir, "play.js")));
  assert.deepEqual(started.arguments, ["--join", id]);
  assert.equal(started.autoSyncPersistentDataPath, true);
  assert.deepEqual(started.webglContextAttributes, {
    preserveDrawingBuffer: false, powerPreference: 2, premultipliedAlpha: true,
  });
  assert.deepEqual(requests, []);
  const canvas = field("unity-canvas");
  const paste = canvas.labyrinthInvitation;
  assert.equal(paste(invite), id);
  assert.equal(paste(origin.replace(/^http/, "ws") + "/play/rooms/" + id + "/join"), id);
  const wrong = ["mill", "g".repeat(32), "labyrinth://join/" + id,
    origin.replace(/^http/, "ws") + "/rooms/" + id + "/join",
    "http://localhost:8787/play/#" + id, origin + "/play/?q=1#" + id];
  for (const value of wrong) assert.equal(paste(value), "");
  let kept = false;
  canvas.listeners.keydown({ key: "Tab", preventDefault() { kept = true; } });
  assert.equal(kept, true);
  canvas.listeners.keydown({ key: "e", preventDefault() { throw new Error("game keys stay with Unity"); } });
});

import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { copyFileSync, mkdirSync, mkdtempSync, readFileSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { test } from "node:test";
import { pathToFileURL } from "node:url";
import { runInNewContext } from "node:vm";
import { browserRoom, invitation, islandSeed, links, returnFile } from "./invites.js";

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
  const html = readFileSync(new URL("./index.html", import.meta.url), "utf8");
  assert.match(html, /id="islandSeed" type="text" inputmode="numeric"/);
});

test("saved rooms, named expeditions and socket invitations open the same desktop room", () => {
  for (const id of ["west_1", "salt-bay", "a8".repeat(16)]) {
    const { invite, launch } = links(id);
    assert.equal(invite, origin + "/#" + id);
    assert.equal(launch, "labyrinth://join/" + id);
    for (const input of [id, "#" + id, invite, launch, "wss://labyrinth.chrisvouga.dev/rooms/" + id + "/join"]) {
      assert.equal(invitation(" " + input + " ", origin), id);
    }
  }
  for (const invalid of ["", "A", "a".repeat(33), "https://other.test/#west", "wss://other.test/rooms/west/join",
    "west?ticket=42", "#west#42", "west%2fjoin", "labyrinth://join/../west", origin + "/#west&ticket=1"]) {
    assert.equal(invitation(invalid, origin), "");
    assert.throws(() => links(invalid), /Invalid room/);
  }
});

test("only a matching browser seat yields a private file with the original decimal u128", async () => {
  const room = "west";
  const key = "labyrinth:" + createHash("sha256").update("/rooms/west/join").digest("base64");
  const ticket = ((1n << 128n) - 1n).toString();
  const storage = { getItem: name => name === key ? ticket : null };
  assert.equal(await returnFile("east", storage), null);
  assert.equal(await returnFile(room, { getItem: () => null }), null);
  const file = await returnFile(room, storage);
  assert.ok(file.size <= 256);
  assert.equal(file.type, "application/octet-stream");
  assert.equal(await file.text(), JSON.stringify({ room, ticket }));
  assert.equal(JSON.stringify(links(room)).includes(ticket), false);
  for (const invalid of ["0", "-1", "01", "1.1", "1e5", " 1", (1n << 128n).toString()]) {
    await assert.rejects(returnFile(room, { getItem: () => invalid }), /Unreadable return ticket/);
  }
});

test("a pasted URL cannot change a room’s host or port", () => {
  const origins = [origin, "http://localhost:8789", "http://localhost:8790", "http://127.0.0.1:8790", "http://127.0.0.1:8791"];
  for (const here of origins) {
    for (const source of origins) {
      const expected = source === here ? "west" : "";
      assert.equal(invitation(source + "/#west", here), expected);
      assert.equal(invitation(source + "/play/#west", here), expected);
      assert.equal(invitation(source.replace(/^http/, "ws") + "/rooms/west/join", here), expected);
    }
    for (const code of ["west", "#west", "labyrinth://join/west"]) assert.equal(invitation(code, here), "west");
  }
});

test("browser invites carry only the room fragment and stay local during validation", () => {
  for (const id of ["west_1", "salt-bay", "ab".repeat(16)]) {
    const { browser } = links(id);
    assert.equal(browser, "/play/#" + id);
    assert.equal(invitation(origin + browser, origin), id);
    assert.equal(browserRoom(new URL(browser, origin)), id.length === 32 ? id : "");
    for (const port of [8787, 8788, 8789, 8790, 8791]) {
      for (const local of ["http://127.0.0.1:" + port, "http://localhost:" + port]) {
        assert.equal(links(id, local).invite, local + "/#" + id);
        assert.equal(invitation(local + browser, local), id);
        assert.equal(browserRoom(new URL(browser, local)), id);
      }
    }
    for (const refused of ["https://invalid.invalid", "http://localhost:8792", "http://127.0.0.2:8789",
      "http://localhost:8789.example", "https://localhost:8789", "http://localhost:8789/"]) {
      assert.equal(links(id, refused).invite, origin + "/#" + id);
      assert.equal(invitation(origin + "/#" + id, refused), "");
      assert.equal(invitation(origin + browser, refused), "");
      assert.equal(invitation(refused + "/#" + id, refused), "");
      assert.equal(invitation(refused + "/play/#" + id, refused), "");
    }
  }
  for (const invalid of ["#west?seed=1", "?ticket=42#west", "#", "#https://bad", "#west%2fjoin"])
    assert.equal(browserRoom(new URL("/play/" + invalid, origin)), "");
});

test("the lobby offers five standalone downloads without requiring game support", () => {
  const html = readFileSync(new URL("./index.html", import.meta.url), "utf8");
  const releases = "https://github.com/crvouga-organization/labyrinth/releases/download/desktop/";
  for (const platform of ["linux-x64", "linux-arm64", "windows-x64", "macos-arm64", "macos-x64"]) {
    assert.ok(html.includes('href="' + releases + "Labyrinth-" + platform + '.zip"'), platform);
  }
  assert.match(html, /src="\.\/lobby\.js"/);
  assert.doesNotMatch(html, /<canvas|\.wasm|WebGPU/i);
  const code = readFileSync(new URL("./lobby.js", import.meta.url), "utf8");
  assert.match(code, /download\.download = "return\.labyrinth"/);
  assert.doesNotMatch(code, /navigator\.gpu|WebAssembly|new WebSocket/);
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
    assert.equal(visits.pop(), prefix ? "/play/rooms/" : "/");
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

test("the browser lobby creates, invites, plays and deletes only within /play/", async t => {
  const dir = mkdtempSync(join(tmpdir(), "labyrinth-play-"));
  t.after(() => rmSync(dir, { recursive: true, force: true }));
  mkdirSync(join(dir, "rooms"));
  for (const name of ["lobby.js", "invites.js"]) {
    copyFileSync(new URL(name, import.meta.url), join(dir, "rooms", name));
  }
  copyFileSync(new URL("play/play.js", import.meta.url), join(dir, "play.js"));
  const id = "ab".repeat(16), invite = origin + "/play/#" + id;
  const requests = [];
  const fields = new Map();
  const element = () => ({
    children: [], value: "", classList: { remove() {} }, focus() {}, setAttribute() {}, showModal() {},
    replaceWith(other) { this.replacement = other; }, replaceChildren() { this.children = []; },
    append(...items) { this.children.push(...items); },
  });
  function field(name) {
    if (!fields.has(name)) fields.set(name, element());
    return fields.get(name);
  }
  field("game").dataset = { package: "c".repeat(64), build: "Harbor", extension: ".gz" };
  let shared, started, reads = 0;
  const location = new URL(origin + "/play/rooms/");
  const globals = {
    location, navigator: { clipboard: { writeText(text) { shared = text; } } },
    document: { getElementById: field, querySelector: field, createElement: element,
      head: { append(script) { script.onload(); } } },
    window: { addEventListener() {}, createUnityInstance(canvas, config) { started = config.arguments; return {}; } },
    localStorage: { getItem() { reads++; return null; } },
    fetch: async (path, init) => {
      requests.push([init.method ?? "GET", path]);
      if (init.method === "DELETE") return new Response(null, { status: 204 });
      return Response.json(init.method === "POST" ? { id, ...JSON.parse(init.body) } : { rooms: [] });
    },
  };
  for (const [name, value] of Object.entries(globals)) {
    const prior = Object.getOwnPropertyDescriptor(globalThis, name);
    t.after(() => prior ? Object.defineProperty(globalThis, name, prior) : delete globalThis[name]);
    Object.defineProperty(globalThis, name, { value, configurable: true });
  }
  await import(pathToFileURL(join(dir, "rooms/lobby.js")));
  const submit = form => field(form).onsubmit({ preventDefault() {} });
  field("roomName").value = "Harbor";
  await submit("create");
  assert.equal(field("launch").replacement, field("play"));
  assert.equal(field("launch").href, undefined);
  assert.equal(field(".downloads").hidden, true);
  assert.equal(field("play").href, "/play/#" + id);
  await field("share").onclick();
  assert.equal(shared, invite);
  field("back").onclick();
  const wrong = ["mill", "g".repeat(32), origin + "/#" + id, "labyrinth://join/" + id,
    origin.replace(/^http/, "ws") + "/rooms/" + id + "/join",
    "http://localhost:8787/play/#" + id, origin + "/play/?q=1#" + id];
  for (const value of wrong) {
    field("room").value = value;
    await submit("join");
    assert.equal(field("departure").hidden, true);
  }
  field("room").value = invite;
  await submit("join");
  assert.equal(field("departure").hidden, false);
  assert.equal(reads, 0);
  location.href = invite;
  await import(pathToFileURL(join(dir, "play.js")));
  assert.deepEqual(started, ["--join", id]);
  assert.equal(field("rooms").href, "/play/rooms/");
  const paste = field("unity-canvas").labyrinthInvitation;
  assert.equal(paste(invite), id);
  assert.equal(paste(origin.replace(/^http/, "ws") + "/play/rooms/" + id + "/join"), id);
  for (const value of wrong) assert.equal(paste(value), "");
  const remove = field("saved").children[0].children.find(item => item.textContent === "Delete");
  remove.onclick();
  field("dialog").returnValue = "delete";
  await field("dialog").onclose();
  assert.deepEqual(requests, [["GET", "/play/api/rooms"], ["POST", "/play/api/rooms"],
    ["DELETE", "/play/api/rooms/" + id]]);
});

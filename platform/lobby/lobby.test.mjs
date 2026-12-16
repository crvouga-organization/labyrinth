import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { readFileSync } from "node:fs";
import { test } from "node:test";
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
    assert.equal(browserRoom(new URL(browser, origin)), id);
    for (const port of [8787, 8788, 8789, 8790, 8791]) {
      for (const local of ["http://127.0.0.1:" + port, "http://localhost:" + port]) {
        assert.equal(links(id, local).invite, local + "/#" + id);
        assert.equal(invitation(local + browser, local), id);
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

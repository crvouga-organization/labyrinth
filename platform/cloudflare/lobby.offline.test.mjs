import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { test } from "node:test";
import { offline } from "./offline.mjs";

// Exercise the shipped handlers and the Worker together, without rendering.
class Element {
  value = "";
  children = [];
  isConnected = true;
  append(...items) { this.children.push(...items); }
  replaceChildren() { this.children = []; }
  setAttribute(key, value) { this[key] = value; }
  showModal() { this.open = true; }
  focus() {}
  select() {}
}

test("the lobby creates once, shares only the room ID and confirms owner deletion", async t => {
  const host = offline(t);
  const html = readFileSync(new URL("../lobby/index.html", import.meta.url), "utf8");
  const fields = new Map([...html.matchAll(/\bid="([^"]+)"/g)].map(([, key]) => [key, new Element()]));
  const field = key => fields.get(key);
  const dialog = new Element();
  const requests = [];
  let cookie, invite;
  const globals = {
    document: { getElementById: field, createElement: () => new Element(), querySelector: () => dialog },
    window: { addEventListener() {} }, location: { origin: "https://local", hash: "" },
    navigator: { clipboard: { writeText: text => { invite = text; } } },
    localStorage: { getItem: () => null },
    fetch: async (path, init = {}) => {
      requests.push([init.method ?? "GET", path]);
      const response = await host.request(path, { ...init,
        headers: { ...init.headers, Origin: "https://local", Cookie: cookie ?? "" } });
      const issued = response.headers.get("Set-Cookie");
      if (issued) cookie = issued.split(";")[0];
      return response;
    },
  };
  for (const [name, value] of Object.entries(globals)) {
    const prior = Object.getOwnPropertyDescriptor(globalThis, name);
    t.after(() => prior ? Object.defineProperty(globalThis, name, prior) : delete globalThis[name]);
    Object.defineProperty(globalThis, name, { value, configurable: true });
  }
  await import("../lobby/lobby.js");
  const submit = form => field(form).onsubmit({ preventDefault() {} });
  field("roomName").value = "Harbor";
  field("islandSeed").value = "18446744073709551615";
  await Promise.all([submit("create"), submit("create")]);
  assert.deepEqual(requests, [["GET", "/api/rooms"], ["POST", "/api/rooms"]]);
  const { id, seed } = host.directory.prepare("SELECT id, seed FROM rooms").get();
  assert.equal(seed, "18446744073709551615");
  assert.ok(field("selectedSeed").textContent.includes(seed));
  assert.equal(field("launch").href, "labyrinth://join/" + id);
  await field("share").onclick();
  assert.equal(invite, "https://labyrinth.chrisvouga.dev/#" + id);
  field("back").onclick();
  field("room").value = invite;
  submit("join");
  assert.equal(field("launch").href, "labyrinth://join/" + id);
  assert.equal(host.sql(id), undefined, "opening an invite consumed a seat");
  field("back").onclick();

  const remove = field("saved").children[0].children.find(item => item.textContent === "Delete");
  remove.onclick();
  assert.ok(dialog.open);
  await dialog.onclose();
  assert.equal(requests.length, 2);
  remove.onclick();
  dialog.returnValue = "delete";
  await dialog.onclose();
  assert.deepEqual(requests.at(-1), ["DELETE", "/api/rooms/" + id]);
  assert.equal(field("library").hidden, true);
  assert.equal((await host.join(id)).status, 404);
});

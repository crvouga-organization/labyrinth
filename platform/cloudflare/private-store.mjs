// Test-only loopback transport. Bind one callback to one intercepted writer
// so a delayed request cannot acquire the replacement process's epoch.
import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { once } from "node:events";
import { createServer } from "node:http";
import contract from "./room-contract.json" with { type: "json" };

const sha = bytes => createHash("sha256").update(bytes).digest();

// Observe the RoomSave envelope, leaving the simulation payload to C#.
// Wait for the last leave, not an earlier admission or periodic checkpoint.
export function savedCrew(save, guests, seed, departed = true) {
  if (!save) return false;
  assert.ok(save.length > 211 && save.readBigUInt64LE() > 0n);
  assert.equal(save.toString("ascii", 8, 12), "LRM1");
  assert.equal(save.readUInt16LE(12), contract.schema);
  assert.equal(save.readUInt32LE(14), contract.generator);
  assert.ok(save.subarray(18, 34).equals(guests[0].history));
  assert.equal(save[34], Number(seed !== undefined));
  assert.equal(save.readBigUInt64LE(35).toString(), guests[0].seed);
  for (const guest of guests) {
    const account = 75 + guest.seat * 24;
    if (Boolean(save.readBigUInt64LE(account + 16)) !== departed) return false;
    assert.ok(save.subarray(account, account + 16).equals(guest.ticket), "A saved ticket changed");
  }
  assert.ok(save.subarray(43, 75).equals(sha(guests[0].bytes)));
  assert.ok(save.subarray(-32).equals(sha(save.subarray(0, -32))));
  return true;
}

// Compare only test-room accounts inside the host. No private seat bytes
// cross the observer boundary. Replacing a buffer alone cannot prove a save.
export function advancingCrew(before, after, chart, seed, seats) {
  const history = before.subarray(18, 34);
  const guests = seats.map(seat => {
    const start = 75 + seat * 24;
    const ticket = before.subarray(start, start + 16);
    assert.ok(ticket.some(Boolean), "Missing seat before restart");
    return { seat, ticket, history, seed, bytes: chart };
  });
  assert.ok(guests.every(({ ticket }, i) => guests.findIndex(g => g.ticket.equals(ticket)) === i),
    "Duplicate restart ticket");
  assert.ok(savedCrew(before, guests, seed, false), "A seat was already disconnected");
  assert.ok(savedCrew(after, guests, seed, false), "A leave was saved before the crash");
  return after.readBigUInt64LE() > before.readBigUInt64LE();
}

export async function privateStore(forward) {
  const calls = [];
  let failure, chart, checkpoint, loadedChart, restored, admission;
  let missingAt, survey;
  const server = createServer(async (req, res) => {
    try {
      const path = req.url;
      const read = req.method === "GET";
      const received = performance.now();
      assert.ok((["/chart", "/checkpoint"].includes(path) && (read || req.method === "PUT")) ||
        (/^\/claim\/[0-9]+$/.test(path) && req.method === "POST"), "Unexpected private request");
      const headers = {};
      for (const key of ["content-length", "content-type"])
        if (req.headers[key] !== undefined) headers[key] = req.headers[key];
      let body;
      if (!read) {
        const limit = path === "/chart" ? 64 << 20 : path === "/checkpoint" ? 1 << 20 : 16;
        const length = Number(headers["content-length"]);
        assert.ok(Number.isInteger(length) && length > 0 && length <= limit, "Invalid private body size");
        body = Buffer.alloc(length);
        let offset = 0;
        for await (const part of req) {
          assert.ok(offset + part.length <= length);
          offset += part.copy(body, offset);
        }
        assert.equal(offset, length);
      }
      const response = await forward(path, { method: req.method, headers, body });
      const data = Buffer.from(await response.arrayBuffer());
      calls.push([req.method, path, response.status]);
      // Measure the room process from the empty-chart reply to its first
      // publication request. This includes generation, sealing and validation.
      // Keep upload and storage separate. A cached read has no creation time.
      if (path === "/chart" && response.status === 204) {
        if (read) missingAt ??= performance.now();
        else if (missingAt !== undefined) survey ??= Object.freeze({
          createMs: received - missingAt, publishMs: performance.now() - received, bytes: body.length,
        });
      }
      if (read && response.status === 200) {
        assert.equal(response.headers.get("Content-Length"), String(data.length));
        if (path === "/chart") loadedChart = data;
        if (path === "/checkpoint") restored = data;
      }
      if (!read && response.status === 204) {
        if (path === "/chart") chart = body;
        if (path === "/checkpoint") checkpoint = body;
      }
      res.writeHead(response.status, response.status === 200 ? { "Content-Length": data.length } : {});
      res.end(data);
    } catch (error) {
      failure ??= error;
      res.writeHead(500).end();
    }
  });
  server.listen(0, "127.0.0.1");
  await once(server, "listening");
  return {
    origin: "http://127.0.0.1:" + server.address().port,
    calls,
    get chart() { return chart; },
    get survey() { return survey; },
    get checkpoint() { return checkpoint; },
    get loadedChart() { return loadedChart; },
    get restored() { return restored; },
    admitted(guests, seed) {
      assert.ok(savedCrew(checkpoint, guests, seed, false), "Missing connected crew checkpoint");
      admission = checkpoint.readBigUInt64LE();
    },
    departed(guests, seed) {
      assert.ok(admission, "The connected crew was never observed");
      return checkpoint.readBigUInt64LE() > admission && savedCrew(checkpoint, guests, seed);
    },
    async close() {
      const closed = once(server, "close");
      server.close();
      server.closeAllConnections();
      await closed;
      if (failure) throw failure;
    },
  };
}

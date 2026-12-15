import assert from "node:assert/strict";
import { test } from "node:test";
import { attachDomain, ensureWorker, HOST } from "./domain.mjs";

const account = "0".repeat(32);
const env = { CLOUDFLARE_ACCOUNT_ID: account, CLOUDFLARE_API_TOKEN: "fixture" };
const base = `https://api.cloudflare.com/client/v4/accounts/${account}/workers/`;
const domain = {
  hostname: "labyrinth.chrisvouga.dev", service: "labyrinth",
  environment: "production", enabled: true, previews_enabled: false,
};
const ok = result => Response.json({ success: true, result });

test("check observes, apply attaches only a missing host and verifies it once", async () => {
  assert.equal(HOST, domain.hostname);
  const records = [];
  const methods = [];
  const request = async (url, options) => {
    methods.push(options.method);
    assert.equal(options.redirect, "error");
    assert.equal(options.headers.Authorization, "Bearer fixture");
    if (options.method === "GET") {
      assert.equal(url, base + "domains?hostname=" + HOST);
      return ok(records);
    }
    assert.equal(options.method, "PUT");
    assert.equal(url, base + "scripts/labyrinth/domains/records");
    assert.deepEqual(JSON.parse(options.body), {
      override_scope: false,
      override_existing_origin: false,
      override_existing_dns_record: false,
      origins: [{ hostname: HOST, enabled: true, previews_enabled: false }],
    });
    records.push(domain);
    return ok(records);
  };
  assert.equal(await ensureWorker(env, request), false);
  assert.deepEqual(methods, ["GET"]);
  await attachDomain(env, request);
  await attachDomain(env, request);
  assert.deepEqual(methods, ["GET", "GET", "PUT", "GET", "GET"]);
});

test("refuses drift, malformed responses and conflicting claims before a write", async () => {
  for (const rows of [
    null, {}, [null], [domain, domain], [{ ...domain, service: "other" }],
    [{ ...domain, hostname: "other.example" }], [{ ...domain, environment: "staging" }],
    [{ ...domain, enabled: false }], [{ ...domain, previews_enabled: true }],
  ]) {
    await assert.rejects(attachDomain(env, async (_, { method }) => {
      assert.equal(method, "GET");
      return ok(rows);
    }), /Invalid Worker domain list|Conflicting Worker domain/);
  }
  for (const other of [{ LABYRINTH_CUSTOM_DOMAIN: "other.example" }, { LABYRINTH_WORKER_NAME: "other" }]) {
    await assert.rejects(ensureWorker({ ...env, ...other }, assert.fail), /deployment settings/);
  }
});

test("failed reads, concurrent writes and unconfirmed attachments fail closed", async () => {
  const denied = () => Response.json({ success: false, result: [], errors: ["private"] }, { status: 409 });
  await assert.rejects(attachDomain(env, denied), { message: "Cloudflare domain request failed (HTTP 409)" });
  for (const [write, message] of [[denied, /HTTP 409/], [() => ok([]), /not confirmed/]]) {
    let writes = 0;
    await assert.rejects(attachDomain(env, async (_, { method }) => {
      if (method === "GET") return ok([]);
      writes++;
      return write();
    }), message);
    assert.equal(writes, 1);
  }
});

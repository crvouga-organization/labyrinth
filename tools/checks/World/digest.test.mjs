import assert from 'node:assert/strict';
import { createHash, webcrypto } from 'node:crypto';
import { readFileSync } from 'node:fs';
import test from 'node:test';
import { setImmediate } from 'node:timers/promises';
import { runInNewContext } from 'node:vm';

const file = new URL('../../../Assets/Labyrinth/World/Engine/BrowserDigest.jslib', import.meta.url);
function reader(crypto) {
  const api = {}, memory = new WebAssembly.Memory({ initial: 34, maximum: 64 });
  const page = {
    LibraryManager: { library: api }, mergeInto: Object.assign, Uint8Array, ArrayBuffer, crypto,
    HEAPU8: new Uint8Array(memory.buffer)
  };
  runInNewContext(readFileSync(file, 'utf8'), page);
  page.LabyrinthChartChecks = api.$LabyrinthChartChecks;
  return { page, memory, begin: api.LabyrinthChartBegin, poll: api.LabyrinthChartPoll, end: api.LabyrinthChartEnd };
}

test('chart banks use exact offsets and return to the current heap after growth', async () => {
  const { page, memory, begin, poll, end } = reader(webcrypto);
  const base = 4096, start = 78, count = 1993773;
  const data = page.HEAPU8.subarray(base, base + start + count + 32);
  for (let i = 0; i < data.length; ++i) data[i] = (i * 31 + (i >> 9)) & 255;
  const expected = createHash('sha256').update(data.subarray(start, start + count)).digest('hex');
  const id = begin(base, start, count);
  assert.ok(id > 0);
  assert.equal(poll(id, 128), 0);
  data.fill(0);
  memory.grow(1);
  page.HEAPU8 = new Uint8Array(memory.buffer);
  const until = Date.now() + 5000;
  while (poll(id, 128) === 0 && Date.now() < until) await setImmediate();
  assert.equal(poll(id, 128), 1);
  assert.equal(Buffer.from(page.HEAPU8.subarray(128, 160)).toString('hex'), expected);
  end(id);
  assert.equal(poll(id, 128), -1);
});

test('late completion cannot publish the result for a cancelled bank to the next reader', async () => {
  const results = [];
  const { begin, poll, end, page } = reader({ subtle: { digest(name) {
    assert.equal(name, 'SHA-256');
    return new Promise(resolve => results.push(resolve));
  } } });
  const first = begin(80, 0, 40);
  end(first);
  const second = begin(192, 10, 73);
  results[0](new Uint8Array(32).fill(7).buffer);
  await setImmediate();
  assert.equal(poll(first, 128), -1);
  assert.equal(poll(second, 128), 0);
  assert.equal(page.HEAPU8[128], 0);
  results[1](new Uint8Array(32).fill(11).buffer);
  await setImmediate();
  assert.equal(poll(second, 128), 1);
  assert.equal(page.HEAPU8[128], 11);
  end(second);
  assert.equal(Object.keys(page.LabyrinthChartChecks.pending).length, 0);
});

test('missing support uses the managed reader, a failed digest rejects the chart', async () => {
  assert.equal(reader(undefined).begin(64, 0, 8), 0);
  assert.equal(reader(webcrypto).begin(64, -8, 8), -1);
  assert.equal(reader(webcrypto).begin(64, 8, 32 << 20), -1);
  for (const digest of [async () => { throw new Error(); }, async () => new ArrayBuffer(31)]) {
    const { begin, poll, end } = reader({ subtle: { digest } });
    const id = begin(64, 0, 8);
    await setImmediate();
    assert.equal(poll(id, 128), -1);
    end(id);
  }
});

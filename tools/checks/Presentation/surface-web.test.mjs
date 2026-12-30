// SurfaceWeb.jslib unpacks the painted surfaces in workers of the page. Here
// they are threads of Node, given every surface of the game. What the C# makes
// of the same bytes stands in surfaces.txt. No browser is involved.
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { setTimeout as pause } from 'node:timers/promises';
import { runInNewContext } from 'node:vm';
import { Worker as Thread } from 'node:worker_threads';

const at = path => new URL(`../../../${path}`, import.meta.url);
const source = readFileSync(at('Assets/Labyrinth/Rendering/Engine/SurfaceWeb.jslib'), 'utf8');
const forms = [[1024, 1], [512, 1], [512, 0], [256, 1]];

// What a page gives the game: memory, workers made from the text behind a
// link, and a log.
function page({ cores = 8, make, clock = () => performance.now() } = {}) {
  const said = [], links = new Map(), alive = new Set(), library = {}, memory = new Uint8Array(4 << 20);
  class Worker {
    constructor(link) {
      const text = links.get(link);
      assert.ok(text, 'a worker needs a link that still leads somewhere');
      this.sent = [];
      alive.add(this);
      if (make) { make(this, text); return; }
      this.thread = new Thread(`'use strict'; const { parentPort } = require('node:worker_threads');
        const self = { postMessage: (data, list) => parentPort.postMessage(data, list) };
        parentPort.on('message', data => self.onmessage({ data }));\n${text}`, { eval: true });
      this.thread.on('message', data => this.onmessage?.({ data }));
      this.thread.on('error', error => this.onerror?.({ message: String(error) }));
      // A failed test must not wait for them.
      this.thread.unref();
    }
    postMessage(data, list) { this.sent.push(data); this.thread?.postMessage(data, list); }
    terminate() { alive.delete(this); this.thread?.terminate(); }
  }
  const world = {
    LibraryManager: { library }, mergeInto: Object.assign, HEAPU8: memory, Worker,
    Blob: class { constructor(parts) { this.text = parts.join(''); } },
    URL: { createObjectURL: blob => { const link = `blob:${links.size}`; links.set(link, blob.text); return link; }, revokeObjectURL: link => links.set(link, '') },
    navigator: { hardwareConcurrency: cores }, performance: { now: clock }, console: { log: line => said.push(line) },
  };
  runInNewContext(source, world);
  world.LabSurfaces = library.$LabSurfaces;
  const call = name => library[`LabyrinthSurfaces${name}`];
  return {
    said, alive, memory, linked: () => [...links.values()].filter(Boolean).length,
    join: call('Join'), leave: call('Leave'), ready: call('Ready'), take: call('Take'),
    ask(coded, widest = 256, blocks = 1, kind = 0) { memory.set(coded, 64); return call('Ask')(64, coded.length, widest, blocks, kind); },
    async wait(id) { let length; while ((length = call('Ready')(id)) === 0) await pause(1); return length; },
  };
}

function pictures() {
  const pack = readFileSync(at('tools/ingredients/Scans/scans.pack')), pages = pack.readInt32LE(8), parts = pack.readInt32LE(12);
  const start = i => i === 2 * pages ? pack.length : pack.readInt32LE(20 + 4 * (parts + i));
  return readFileSync(new URL('surfaces.txt', import.meta.url), 'utf8').split('\n').filter(line => line && line[0] !== '#').map(line => {
    const [name, map, ...digests] = line.split(' '), [family, slice] = name.split('/'), second = map === 'relief';
    if (family === 'scans') {
      const i = 2 * +slice.split('-')[1] + second;
      return { name: line, kind: second ? 2 : 1, digests, coded: pack.subarray(start(i), start(i + 1)) };
    }
    const file = readFileSync(at(`tools/ingredients/Materials/${family === 'surfaces' ? 'Coded' : 'Foliage'}/${slice}.surface`)), first = file.readInt32LE(16);
    return { name: line, kind: second ? 2 : file.readFloatLE(0) === 0 ? 1 : 0, digests, coded: second ? file.subarray(24 + first) : file.subarray(24, 24 + first) };
  });
}
const all = pictures(), small = all.find(p => p.name.startsWith('surfaces/plaster colour'));

test('workers give every surface the bytes that the game gives it', async () => {
  const web = page({ cores: 5 }), jobs = [];
  assert.equal(web.join(), 4);
  // Exercise each kind in every format, or all combinations for a full bake.
  for (let turn = 0; turn < (process.env.SURFACES === 'all' ? forms.length : 1); turn++)
    all.forEach((picture, i) => jobs.push([picture, ((i >> 1) + i % 2 + turn) % forms.length]));
  assert.ok(all.length >= 96 && new Set(jobs.map(([p, form]) => `${p.kind} ${form}`)).size === 3 * forms.length, 'each kind of picture in each form');
  const away = [];
  let next = 0;
  while (next < jobs.length || away.length) {
    while (next < jobs.length && away.length < 8) {
      const [picture, form] = jobs[next++];
      away.push([picture, form, web.ask(picture.coded, ...forms[form], picture.kind)]);
    }
    const [picture, form, id] = away.shift(), length = await web.wait(id);
    assert.ok(length > 0, picture.name);
    web.memory.fill(0xa5, 1 << 20, (1 << 20) + length + 16);
    assert.equal(web.take(id, 1 << 20, length), 1);
    assert.equal(createHash('sha256').update(web.memory.subarray(1 << 20, (1 << 20) + length)).digest('hex').slice(0, 16), picture.digests[form], `${picture.name}, ${forms[form][0]} wide`);
    assert.ok(web.memory.subarray((1 << 20) + length, (1 << 20) + length + 16).every(b => b === 0xa5), 'nothing beyond its end');
  }
  web.leave();
  assert.equal(web.alive.size + web.linked(), 0);
  assert.equal(web.said.length, 1);
  assert.match(web.said[0], new RegExp(`^Surfaces: ${jobs.length} pictures unpacked by 4 workers in \\d+ ms\\.$`));
});

test('a damaged picture is lost alone', async () => {
  const web = page(), torn = Uint8Array.from(small.coded.subarray(0, small.coded.length >> 1));
  web.join();
  const ids = [web.ask(small.coded), web.ask(torn, 1024), web.ask(new Uint8Array(0)), web.ask(small.coded)], lengths = [];
  for (const id of ids) lengths.push(await web.wait(id));
  assert.deepEqual(lengths.map(l => l > 0), [true, false, false, true]);
  assert.equal(web.alive.size, 4);
  assert.deepEqual(web.said, []);
  web.leave();
});

test('as many workers as there are cores to spare, two to four', () => {
  for (const [cores, count] of [[undefined, 2], [1, 2], [2, 2], [4, 3], [8, 4], [64, 4]]) {
    const web = page({ cores, make() {} });
    assert.equal(web.join(), cores === undefined ? 4 : count);
    web.leave();
  }
});

test('they stay for whoever still wants something and go with the last', () => {
  const web = page({ make() {} });
  web.join(); web.join();
  const [first] = web.alive, id = web.ask(small.coded);
  web.leave();
  assert.equal(web.alive.size, 4);
  assert.equal(web.ready(id), 0);
  // Its room is used again, whether it was taken or came too late.
  const room = new ArrayBuffer(16);
  first.onmessage({ data: [id, room] });
  assert.equal(web.ready(id), 16);
  assert.equal(web.take(id, 64, 15), 0, 'another length than was promised');
  assert.equal(web.ready(id), -1);
  const late = web.ask(small.coded);
  assert.equal([...web.alive].flatMap(w => w.sent).at(-1)[5] ?? first.sent.at(-1)[5], room);
  web.take(late, 0, 0);
  [...web.alive].find(w => w.sent.some(m => m[0] === late)).onmessage({ data: [late, new ArrayBuffer(8)] });
  assert.equal(web.ready(late), -1);
  web.leave(); web.leave();
  assert.equal(web.alive.size + web.linked(), 0);
  // A lower quality chosen in play and a higher one again calls them back.
  assert.equal(web.join(), 4);
  web.leave();
});

test('without workers the game is told to unpack by itself, and the log says so once', () => {
  const refused = page({ make() { throw new Error('refused by the policy of the page'); } });
  assert.equal(refused.join(), 0);
  assert.equal(refused.ask(small.coded), 0);
  assert.equal(refused.ready(0), -1);
  refused.leave();
  assert.equal(refused.join(), 0);
  refused.leave();
  assert.equal(refused.said.length, 1);
  assert.match(refused.said[0], /the game unpacks by itself \(Error: refused by the policy of the page\)/);

  // A browser may also start one and only then say that it can't.
  for (const spoil of [w => w.onerror({ preventDefault() {} }), w => w.onmessageerror({}), w => w.onmessage({ data: [w.sent[0][0], null, 'RangeError: no room'] })]) {
    const web = page({ make() {} }), ids = [1, 2, 3].map(() => (web.join(), web.ask(small.coded))), [first, second] = web.alive;
    second.onmessage({ data: [second.sent[0][0], new ArrayBuffer(16)] });
    spoil(first);
    assert.deepEqual(ids.map(web.ready), [-1, 16, -1], 'what is here stays good');
    assert.equal(web.take(ids[1], 64, 16), 1);
    assert.equal(web.ask(small.coded), 0);
    assert.equal(web.alive.size + web.linked(), 0);
    ids.forEach(web.leave);
    assert.equal(web.said.length, 1);
  }
});

test('ten silent seconds are enough, but time without a look at them does not count', () => {
  let now = 1000;
  const web = page({ make() {}, clock: () => now });
  web.join();
  const id = web.ask(small.coded), look = step => { now += step; return web.ready(id); };
  // Loading an island holds the thread for seconds and no answer can come in.
  for (let i = 0; i < 50; i++) assert.equal(look(5000), 0);
  const [first] = web.alive;
  first.onmessage({ data: [web.ask(small.coded), new ArrayBuffer(8)] });
  let frames = 0;
  while (look(16) === 0) frames++;
  assert.equal(frames, 625);
  assert.equal(look(16), -1);
  assert.match(web.said.join(), /^Surfaces: [^,]*no answer for ten seconds\)\.$/);
});

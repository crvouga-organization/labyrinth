// Exercise the actual WebGL imports with a replaceable WASM heap. No
// browser, network listener, origin storage or generated loader is used.
import assert from 'node:assert/strict';
import { createHash, webcrypto } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { setTimeout as delay } from 'node:timers/promises';
import { runInNewContext } from 'node:vm';
import { deflateRawSync } from 'node:zlib';

const source = readFileSync(new URL('../../../Assets/Labyrinth/Session/Engine/RoomWeb.jslib', import.meta.url), 'utf8');
const host = 'labyrinth.chrisvouga.dev';
const path = '/rooms/crew-7/join';
const controls = new URL('../../../Assets/Labyrinth/Player/Engine/WebControls.jslib', import.meta.url);

test('pointer capture belongs to the game canvas and returning to rooms stays in this tab', () => {
  const api = {}, destinations = [];
  const listeners = new Map();
  let requests = 0;
  const document = { pointerLockElement: null, exitPointerLock() { this.pointerLockElement = null; } };
  const canvas = {
    addEventListener: (event, listener) => listeners.set(event, listener),
    removeEventListener: (event, listener) => { if (listeners.get(event) === listener) listeners.delete(event); },
    requestPointerLock() { requests++; }
  };
  const window = { location: { assign: value => destinations.push(value) } };
  const context = {
    document, Module: { canvas }, window, LibraryManager: { library: api }, mergeInto: Object.assign
  };
  runInNewContext(readFileSync(controls, 'utf8'), context);
  context.LabyrinthLook = api.$LabyrinthLook;
  api.LabyrinthEnableLook(1);
  assert.deepEqual([...listeners.keys()], ['pointerdown']);
  listeners.get('pointerdown')({ button: 0, isTrusted: false });
  listeners.get('pointerdown')({ button: 2, isTrusted: true });
  assert.equal(requests, 0);
  listeners.get('pointerdown')({ button: 0, isTrusted: true });
  assert.equal(requests, 1);
  assert.equal(api.LabyrinthPointerCaptured(), 0);
  document.pointerLockElement = {};
  assert.equal(api.LabyrinthPointerCaptured(), 0);
  document.pointerLockElement = canvas;
  assert.equal(api.LabyrinthPointerCaptured(), 1);
  api.LabyrinthEnableLook(0);
  assert.equal(listeners.size, 0);
  assert.equal(api.LabyrinthPointerCaptured(), 0);
  api.LabyrinthBackToLobby();
  assert.deepEqual(destinations, ['/']);
});

test('the room directory stays on this origin and reports the status to the game', async () => {
  const api = {}, sent = [];
  const context = {
    UTF8ToString: value => value,
    SendMessage: (objectName, method, payload) => sent.push([objectName, method, payload]),
    fetch: async (url, options) => ({ status: 200, text: async () => JSON.stringify({ url, options }) }),
    navigator: { clipboard: { writeText() {} } },
    LibraryManager: { library: api }, mergeInto: Object.assign,
  };
  runInNewContext(readFileSync(controls, 'utf8'), context);
  api.LabyrinthDirectory('POST', '/rooms', '{}');
  api.LabyrinthDirectory('GET', '/play/api/rooms', '');
  assert.equal(api.LabyrinthCopy('https://labyrinth.chrisvouga.dev/play/#abcd'), 1);
  assert.equal(api.LabyrinthCopy(''), 0);
  assert.equal(sent[0][2], '0\n');
  await delay(0);
  assert.equal(sent[1][0], 'Labyrinth');
  assert.equal(sent[1][1], 'OnRooms');
  assert.match(sent[1][2], /^200\n/);
  assert.match(sent[1][2], /"credentials":"same-origin"/);
});

test('joining writes the room into the page address and ignores any other text', () => {
  const api = {};
  const id = 'ab'.repeat(16);
  let address = 'https://' + host + '/play/';
  const location = {
    get hash() { return new URL(address).hash; },
    get pathname() { return new URL(address).pathname; },
  };
  let replacements = 0;
  const context = {
    UTF8ToString: value => value,
    window: { location },
    history: { state: { kept: true }, replaceState(state, _title, next) {
      replacements++;
      assert.equal(state.kept, true);
      assert.equal(next, '/play/#' + id);
      address = 'https://' + host + next;
    } },
    LibraryManager: { library: api }, mergeInto: Object.assign,
  };
  runInNewContext(readFileSync(controls, 'utf8'), context);
  api.LabyrinthAddress('room');
  api.LabyrinthAddress('AB'.repeat(16));
  api.LabyrinthAddress(id + 'ff');
  assert.equal(replacements, 0);
  api.LabyrinthAddress(id);
  api.LabyrinthAddress(id);
  assert.equal(replacements, 1);
  assert.equal(location.hash, '#' + id);
  assert.equal(location.pathname, '/play/');
  assert.equal(new URL(address).search, '');
});

function fixture(origin = 'https://' + host) {
  const sockets = [], storage = new Map();
  class Socket {
    constructor(url) {
      this.url = url;
      this.readyState = 0;
      this.bufferedAmount = 0;
      this.sent = [];
      sockets.push(this);
    }
    send(bytes) { this.sent.push(bytes.slice()); }
    close() { this.readyState = 3; }
  }
  const api = {};
  const vm = {
    location: new URL(origin), WebSocket: Socket, Blob, DecompressionStream, Uint8Array, ArrayBuffer, crypto: webcrypto,
    HEAPU8: new Uint8Array(131072), UTF8ToString: value => value,
    LibraryManager: { library: api }, mergeInto: Object.assign,
    localStorage: { getItem: key => storage.get(key) ?? null, setItem: (key, value) => storage.set(key, value) }
  };
  runInNewContext(source, vm);
  vm.LabyrinthRooms = api.$LabyrinthRooms;
  const open = (room = path, local = 0) => api.LabyrinthRoomOpen(room, host, local, 65536, 34);
  return { vm, api, open, storage, sockets };
}

test('the title screen resolves pasted invitations through the lobby before opening a socket', async t => {
  // The public site is browser-only and accepts only 32-hex rooms (see
  // platform/lobby/lobby.test.mjs). Named rooms remain on validation origins.
  const site = 'https://' + host;
  const location = { origin: 'http://127.0.0.1:8787', hash: '#mill', search: '' };
  const history = { replaceState(_state, _title, url) {
    const next = new URL(url, location.origin + '/play/' + location.hash);
    assert.equal(next.href, location.origin + '/play/' + next.hash);
    location.hash = next.hash;
  } };
  const canvas = { focus() {}, addEventListener() {} };
  const fields = { 'unity-canvas': canvas, game: { dataset: {} }, voyage: {}, fullscreen: {} };
  const document = { getElementById: id => fields[id], createElement: () => ({}),
    head: { append: script => script.onload() } };
  let startup;
  const window = { createUnityInstance(element, config) {
    startup = { element, args: config.arguments, parse: element.labyrinthInvitation };
    return {};
  } };
  for (const [key, value] of Object.entries({ location, history, document, window })) {
    const prior = Object.getOwnPropertyDescriptor(globalThis, key);
    t.after(() => prior ? Object.defineProperty(globalThis, key, prior) : delete globalThis[key]);
    Object.defineProperty(globalThis, key, { value, configurable: true });
  }
  await import('../../../platform/lobby/play/play.js');
  assert.equal(startup.element, canvas);
  assert.deepEqual(startup.args, ['--join', 'mill']);
  assert.equal(typeof startup.parse, 'function');
  const api = {}, heap = new Uint8Array(40);
  runInNewContext(readFileSync(controls, 'utf8'), { Module: { canvas }, HEAPU8: heap, UTF8ToString: s => s,
    LibraryManager: { library: api }, mergeInto: Object.assign });
  function paste(text, expected = '', capacity = 32) {
    heap.fill(255);
    const size = api.LabyrinthInvitation(text, 4, capacity);
    assert.equal(size, expected.length);
    const bytes = new Uint8Array(40).fill(255);
    bytes.set(Buffer.from(expected), 4);
    assert.deepEqual(heap, bytes);
    return Buffer.from(heap.subarray(4, 4 + size)).toString();
  }
  const origins = ['http://localhost:8787', 'http://127.0.0.1:8787', 'http://127.0.0.1:8790', 'http://localhost:8791'];
  for (const origin of origins) {
    location.origin = origin;
    for (const source of origins) {
      const expected = source === origin ? 'crew-7' : '';
      for (const link of ['/#crew-7', '/play/#crew-7']) paste(source + link, expected);
      paste(source.replace(/^http/, 'ws') + path, expected);
    }
    for (const code of ['crew-7', '#crew-7']) paste(code, 'crew-7');
    paste('labyrinth://join/crew-7');
    const id = paste('  ' + origin + '/play/#crew-7  ', 'crew-7');
    const { open, sockets } = fixture(origin);
    assert.ok(open('/rooms/' + id + '/join', origin === site ? 0 : 1));
    assert.equal(sockets[0].url, origin.replace(/^http/, 'ws') + path);
  }
  paste('_', '_');
  paste('a'.repeat(32), 'a'.repeat(32));
  paste('crew-7', '', 5);
  for (const text of ['', 'x'.repeat(33), 'bay\0east', 'B', 'café', 'https://other.invalid/#west',
    location.origin + '/play/?x=1#west', '#west%2fjoin', '#west?ticket=2']) paste(text);
  // Reload after switching rooms from the title, then rejecting a bad paste.
  const selected = paste(location.origin + '/play/#harbor', 'harbor');
  paste(site + '/play/#other');
  paste('#other?ticket=2');
  await import('../../../platform/lobby/play/play.js?reload');
  assert.deepEqual(startup.args, ['--join', selected]);
  delete canvas.labyrinthInvitation;
  paste('west');
  for (const bad of ['a'.repeat(33), 'A', 'a\0b', 'café', site + '/#west', null, 12]) {
    canvas.labyrinthInvitation = () => bad;
    paste('west');
  }
});

test('only same-origin Worker paths and explicitly permitted validation hosts', () => {
  const { open, sockets } = fixture();
  for (const bad of ['/', '/room', '//host/rooms/c/join', '/rooms/a/join?ticket=1', '/rooms/../join',
                     '/rooms/A/join', '/rooms/x%2Fy/join', '/rooms/' + 'x'.repeat(33) + '/join'])
    assert.equal(open(bad), 0);
  assert.equal(sockets.length, 0);
  assert.ok(open() > 0);
  assert.equal(sockets[0].url, 'wss://' + host + path);
  for (const url of ['https://foreign.invalid', 'http://' + host, 'https://' + host + ':9999',
                     'http://localhost.invalid', 'http://127.0.0.2']) {
    const other = fixture(url);
    assert.equal(other.open(path, 1), 0);
  }
  for (const origin of ['http://127.0.0.1:8721', 'http://localhost:8321', 'https://[::1]']) {
    const local = fixture(origin);
    assert.equal(local.open(), 0);
    assert.ok(local.open(path, 1) > 0);
    assert.equal(local.sockets[0].url, origin.replace(/^http/, 'ws') + path);
  }
});

test('binary polling preserves ordering and bounds both directions', () => {
  const { vm, api, open, sockets } = fixture();
  const id = open();
  const socket = sockets[0];
  assert.equal(socket.binaryType, 'arraybuffer');
  assert.equal(api.LabyrinthRoomStatus(id), 0);
  socket.readyState = 1;
  assert.equal(api.LabyrinthRoomStatus(id), 1);
  vm.HEAPU8.set([9, 8, 7], 32);
  socket.bufferedAmount = 65534;
  assert.equal(api.LabyrinthRoomSend(id, 32, 3, 65536), 0);
  socket.bufferedAmount = 0;
  assert.equal(api.LabyrinthRoomSend(id, 32, 3, 65536), 1);
  assert.deepEqual(socket.sent, [Uint8Array.of(9, 8, 7)]);
  assert.equal(api.LabyrinthRoomPoll(id, 16, 65536), 0);
  for (let i = 0; i < 34; ++i) socket.onmessage({ data: Uint8Array.of(i).buffer });
  vm.HEAPU8 = new Uint8Array(131072);
  for (let i = 0; i < 34; ++i) {
    assert.equal(api.LabyrinthRoomPoll(id, 16, 65536), 1);
    assert.equal(vm.HEAPU8[16], i);
  }
  for (let i = 0; i < 35; ++i) socket.onmessage({ data: Uint8Array.of(i).buffer });
  assert.equal(api.LabyrinthRoomPoll(id, 16, 65536), -1);
  api.LabyrinthRoomClose(id);
  assert.equal(api.LabyrinthRoomStatus(id), -1);
  for (const bad of ['text', new ArrayBuffer(0), new ArrayBuffer(65537)]) {
    const next = open();
    sockets.at(-1).onmessage({ data: bad });
    assert.equal(api.LabyrinthRoomStatus(next), -1);
  }
});

test('bounded raw DEFLATE survives heap growth, rejects malformed charts and cancels cleanly', async () => {
  const { api, vm, open } = fixture();
  const bytes = Buffer.alloc(50000);
  for (let i = 0; i < bytes.length; i++) bytes[i] = i % 239;
  const encoded = deflateRawSync(bytes);
  async function decode(data, expected, cancel = false) {
    const id = open();
    vm.HEAPU8.set(data, 64);
    assert.equal(api.LabyrinthRoomInflate(id, 64, data.length, expected), 1);
    vm.HEAPU8.fill(0);
    vm.HEAPU8 = new Uint8Array(131072);
    if (cancel) api.LabyrinthRoomClose(id);
    try {
      // Inflate completes on another worker. A fixed number of immediate
      // microtasks can all run before the worker gets its first time slice.
      const deadline = performance.now() + 5000;
      while (performance.now() < deadline) {
        await delay(1);
        const result = api.LabyrinthRoomExpanded(id, 256, expected, 128);
        if (result !== 0) return result;
      }
      assert.fail('No DEFLATE result');
    } finally { api.LabyrinthRoomClose(id); }
  }
  assert.equal(await decode(encoded, bytes.length), 1);
  assert.deepEqual(Buffer.from(vm.HEAPU8.slice(256, 256 + bytes.length)), bytes);
  assert.deepEqual(Buffer.from(vm.HEAPU8.slice(128, 160)), createHash('sha256').update(bytes).digest());
  assert.equal(await decode(encoded, bytes.length - 1), -1);
  assert.equal(await decode(encoded, bytes.length + 1), -1);
  assert.equal(await decode(encoded.subarray(0, -1), bytes.length), -1);
  assert.equal(await decode(Buffer.concat([encoded, Buffer.of(1)]), bytes.length), -1);
  assert.equal(await decode(encoded, bytes.length, true), -1);
  vm.crypto = undefined;
  assert.equal(await decode(encoded, bytes.length), 2);
  assert.deepEqual(Buffer.from(vm.HEAPU8.slice(256, 256 + bytes.length)), bytes);
  vm.crypto = { subtle: { digest: async () => { throw new Error('digest unavailable'); } } };
  assert.equal(await decode(encoded, bytes.length), -1);
  vm.crypto = { subtle: { digest: async () => new ArrayBuffer(31) } };
  assert.equal(await decode(encoded, bytes.length), -1);
});

test('chart bytes and digest arrive together in the current heap, or neither after cancellation', async () => {
  for (const cancel of [false, true]) {
    const { api, vm, open } = fixture();
    const id = open(), source = Buffer.from('harbor soundings'), encoded = deflateRawSync(source);
    let release;
    const wait = new Promise(resolve => { release = resolve; });
    let started;
    const received = new Promise(resolve => { started = resolve; });
    vm.crypto = { subtle: { async digest(name, input) {
      started();
      await wait;
      return webcrypto.subtle.digest(name, input);
    } } };
    vm.HEAPU8.set(encoded, 64);
    assert.equal(api.LabyrinthRoomInflate(id, 64, encoded.length, source.length), 1);
    await received;
    assert.equal(api.LabyrinthRoomExpanded(id, 256, source.length, 128), 0);
    const before = vm.HEAPU8;
    before.fill(0);
    vm.HEAPU8 = new Uint8Array(2048);
    if (cancel) api.LabyrinthRoomClose(id);
    release();
    const until = performance.now() + 5000;
    let status;
    do {
      await delay(1);
      status = api.LabyrinthRoomExpanded(id, 256, source.length, 128);
    } while (!status && performance.now() < until);
    assert.equal(status, cancel ? -1 : 1);
    assert.ok(!before.some(Boolean));
    if (cancel) assert.ok(!vm.HEAPU8.some(Boolean));
    else {
      assert.deepEqual(Buffer.from(vm.HEAPU8.slice(256, 256 + source.length)), source);
      assert.deepEqual(Buffer.from(vm.HEAPU8.slice(128, 160)), createHash('sha256').update(source).digest());
      api.LabyrinthRoomClose(id);
    }
  }
});

test('a proposed browser seat cannot overwrite another tab or escape storage errors', () => {
  const { api, vm, storage } = fixture();
  const key = 'labyrinth:web:seat:fixture';
  assert.equal(api.LabyrinthRoomLoad(key, 10, 32), 0);
  assert.equal(api.LabyrinthRoomStore(key, 0, 'pending'), 1);
  assert.equal(api.LabyrinthRoomLoad(key, 10, 32), 7);
  assert.equal(Buffer.from(vm.HEAPU8.slice(10, 17)).toString(), 'pending');
  assert.equal(api.LabyrinthRoomStore(key, 'pending', 'confirmed'), 1);
  assert.equal(api.LabyrinthRoomStore(key, 'pending', 'stale'), 0);
  assert.equal(storage.get(key), 'confirmed');
  assert.equal(api.LabyrinthRoomLoad(key, 10, 8), -1);
  vm.localStorage = null;
  assert.equal(api.LabyrinthRoomStore(key, 'confirmed', 'changed'), 0);
  assert.equal(api.LabyrinthRoomLoad(key, 10, 32), -1);
});

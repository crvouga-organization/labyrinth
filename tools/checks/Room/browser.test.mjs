// Exercise the actual WebGL imports with a replaceable WASM heap. No
// browser, network listener, origin storage or generated loader is used.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { setImmediate as frame } from 'node:timers/promises';
import { runInNewContext } from 'node:vm';
import { deflateRawSync } from 'node:zlib';

const source = readFileSync(new URL('../../../Assets/Labyrinth/Session/Engine/RoomWeb.jslib', import.meta.url), 'utf8');
const host = 'labyrinth.chrisvouga.dev';
const path = '/rooms/crew-7/join';

test('pointer capture belongs to the game canvas and returning to rooms stays in this tab', () => {
  const api = {}, destinations = [];
  const document = { pointerLockElement: null };
  const canvas = {};
  const window = { location: { assign: value => destinations.push(value) } };
  const controls = new URL('../../../Assets/Labyrinth/Player/Engine/WebControls.jslib', import.meta.url);
  runInNewContext(readFileSync(controls, 'utf8'), {
    document, Module: { canvas }, window, LibraryManager: { library: api }, mergeInto: Object.assign
  });
  assert.equal(api.LabyrinthPointerCaptured(), 0);
  document.pointerLockElement = {};
  assert.equal(api.LabyrinthPointerCaptured(), 0);
  document.pointerLockElement = canvas;
  assert.equal(api.LabyrinthPointerCaptured(), 1);
  api.LabyrinthBackToLobby();
  assert.deepEqual(destinations, ['/']);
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
    location: new URL(origin), WebSocket: Socket, Blob, DecompressionStream, Uint8Array, ArrayBuffer,
    HEAPU8: new Uint8Array(131072), UTF8ToString: value => value,
    LibraryManager: { library: api }, mergeInto: Object.assign,
    localStorage: { getItem: key => storage.get(key) ?? null, setItem: (key, value) => storage.set(key, value) }
  };
  runInNewContext(source, vm);
  vm.LabyrinthRooms = api.$LabyrinthRooms;
  const open = (room = path, local = 0) => api.LabyrinthRoomOpen(room, host, local, 65536, 34);
  return { vm, api, open, storage, sockets };
}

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
      for (let i = 0; i < 1000; i++) {
        await frame();
        const result = api.LabyrinthRoomExpanded(id, 256, expected);
        if (result !== 0) return result;
      }
      assert.fail('No DEFLATE result');
    } finally { api.LabyrinthRoomClose(id); }
  }
  assert.equal(await decode(encoded, bytes.length), 1);
  assert.deepEqual(Buffer.from(vm.HEAPU8.slice(256, 256 + bytes.length)), bytes);
  assert.equal(await decode(encoded, bytes.length - 1), -1);
  assert.equal(await decode(encoded, bytes.length + 1), -1);
  assert.equal(await decode(encoded.subarray(0, -1), bytes.length), -1);
  assert.equal(await decode(Buffer.concat([encoded, Buffer.of(1)]), bytes.length), -1);
  assert.equal(await decode(encoded, bytes.length, true), -1);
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

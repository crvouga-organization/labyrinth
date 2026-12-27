// Evaluate the actual Unity imports against a simulated Web Audio clock.
// No browser, media, audio device or network is involved.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { runInNewContext } from 'node:vm';
// The browser presentation suite also checks the page's texture workers.
import './surface-web.test.mjs';

const source = readFileSync(new URL('../../../Assets/Labyrinth/Audio/Engine/SoundWeb.jslib', import.meta.url), 'utf8');

class Events {
  listeners = new Map();
  addEventListener(name, fn) {
    if (!this.listeners.has(name)) this.listeners.set(name, new Set());
    this.listeners.get(name).add(fn);
  }
  removeEventListener(name, fn) { this.listeners.get(name).delete(fn); }
  dispatch(type, isTrusted = true) {
    for (const fn of this.listeners.get(type) ?? []) fn({ type, isTrusted });
  }
  get count() { return [...this.listeners.values()].reduce((sum, set) => sum + set.size, 0); }
}

function fixture(active = false, limit = 11520) {
  const window = new Events(), document = new Events(), contexts = [], api = {};
  document.focused = true;
  document.hasFocus = () => document.focused;
  document.hidden = false;
  window.AudioContext = class {
    destination = {};
    currentTime = 3;
    state = 'suspended';
    plays = [];
    constructor() { contexts.push(this); }
    async resume() { if (!this.denied) this.state = 'running'; }
    async suspend() { this.state = 'suspended'; }
    async close() { this.state = 'closed'; }
    createGain() {
      this.output = { gain: {}, connect(to) { this.to = to; }, disconnect() { this.to = null; } };
      return this.output;
    }
    createBuffer(channels, length, rate) {
      const data = Array.from({ length: channels }, () => new Float32Array(length));
      return { rate, length, data, getChannelData(i) { return data[i]; } };
    }
    createBufferSource() {
      const plays = this.plays;
      return {
        connect(gain) { this.gain = gain; },
        disconnect() { this.gain = null; },
        start(at, offset) { this.at = at; this.offset = offset; plays.push(this); },
        stop(at) { this.stopped = true; this.stopAt = at; }
      };
    }
  };
  const vm = { window, document, navigator: { userActivation: { hasBeenActive: active } },
    HEAPF32: new Float32Array(Math.max(32768, limit * 2 + 4)),
    LibraryManager: { library: api }, mergeInto: Object.assign };
  runInNewContext(source, vm);
  vm.LabyrinthSound = api.$LabyrinthSound;
  const id = api.LabyrinthSoundOpen(48000, limit);
  const lead = (volume = .6, paused = 0) => api.LabyrinthSoundLead(id, volume, paused);
  const elapsed = () => api.LabyrinthSoundElapsed(id);
  const remaining = () => api.LabyrinthSoundRemaining(id);
  const submit = (frames = 960, ptr = 16, overlap = 0, unchanged = 0) =>
    api.LabyrinthSoundWrite(id, ptr, frames, overlap, unchanged);
  return { window, document, vm, contexts, lead, elapsed, remaining, submit, close: () => api.LabyrinthSoundClose(id) };
}

test('submission measures the unplayed queue after an intervening stall', () => {
  const { contexts, lead, elapsed, remaining, submit, close } = fixture(true, 96000);
  lead();
  const [ctx] = contexts;
  assert.equal(submit(95040), 1);
  ctx.currentTime += .38;
  assert.ok(Math.abs(lead() - 1.605) < 1e-8);
  ctx.currentTime += .25;
  assert.ok(Math.abs(remaining() - 1.355) < 1e-8);
  assert.ok(Math.abs(elapsed() - .38) < 1e-8);
  assert.equal(submit(91200, 16, 61440), 1);
  assert.equal(ctx.plays[1].offset, 0);
  assert.ok(Math.abs(ctx.plays[1].at - ctx.currentTime - .075) < 1e-8);
  lead();
  assert.ok(Math.abs(elapsed() - .25) < 1e-8);
  close();
  assert.equal(remaining(), -1);
});

test('the scheduler observes actual audio consumption through stalls and resets', () => {
  const { contexts, lead, elapsed, close } = fixture(true);
  lead();
  assert.equal(elapsed(), 0);
  const [ctx] = contexts;
  ctx.currentTime += 1.625;
  lead();
  assert.equal(elapsed(), 1.625);
  lead();
  assert.equal(elapsed(), 0);
  lead(0);
  ctx.currentTime += 10;
  assert.equal(lead(), -2);
  assert.equal(elapsed(), 0);
  close();
  assert.equal(elapsed(), 0);
});

test('activation, muted start, failed resume, next gesture and disposal', () => {
  const { window, document, contexts, lead, submit, close } = fixture();
  assert.equal(lead(), -1);
  window.dispatch('click', false);
  assert.equal(contexts.length, 0);
  assert.equal(lead(0), -1);
  window.dispatch('pointerdown');
  assert.equal(contexts.length, 0);
  assert.equal(submit(), 0);
  assert.equal(lead(), -2);
  const [context] = contexts;
  assert.equal(context.output.to, context.destination);
  assert.equal(context.output.gain.value, .6);
  assert.equal(lead(.2), 0);
  assert.equal(context.output.gain.value, .2);
  context.state = 'suspended';
  context.denied = true;
  window.dispatch('keydown');
  assert.equal(lead(), -1);
  context.denied = false;
  window.dispatch('touchend');
  assert.equal(lead(), 0);
  assert.equal(contexts.length, 1);
  close();
  close();
  assert.equal(context.state, 'closed');
  assert.equal(context.output.to, null);
  assert.equal(window.count + document.count, 0);
  assert.equal(lead(), -1);
  assert.equal(submit(), 0);
});

test('no audio device or unavailable context leaves playback disabled', () => {
  for (const unavailable of [undefined, class { constructor() { throw Error('unavailable'); } }]) {
    const { window, lead, submit, close } = fixture();
    window.AudioContext = unavailable;
    assert.equal(lead(), -1);
    window.dispatch('click');
    assert.equal(lead(), -1);
    assert.equal(submit(), 0);
    close();
    assert.equal(window.count, 0);
  }
});

test('each stereo packet is copied once and scheduled against the audio clock', () => {
  const { vm, contexts, lead, submit, close } = fixture(true);
  assert.equal(lead(), 0);
  const [ctx] = contexts;
  vm.HEAPF32.set([.25, -.25, .125, -.125], 4);
  assert.equal(submit(), 1);
  const [first] = ctx.plays;
  assert.equal(first.buffer.rate, 48000);
  assert.equal(first.buffer.length, 960);
  assert.equal(first.gain, ctx.output);
  assert.ok(Math.abs(first.at - 3.005) < 1e-8);
  vm.HEAPF32.fill(1);
  vm.HEAPF32 = new Float32Array(32768);
  assert.deepEqual([...first.buffer.data[0].slice(0, 3)], [.25, .125, 0]);
  assert.deepEqual([...first.buffer.data[1].slice(0, 3)], [-.25, -.125, 0]);
  assert.equal(submit(), 1);
  assert.equal(ctx.plays[1].at, first.at + .02);
  assert.ok(Math.abs(lead() - .045) < 1e-8);
  for (const node of ctx.plays) {
    node.onended();
    assert.equal(node.gain, null);
  }
  ctx.currentTime += 7;
  assert.equal(lead(), 0);
  assert.equal(submit(), 1);
  assert.ok(Math.abs(ctx.plays[2].at - ctx.currentTime - .005) < 1e-8);
  close();
  assert.equal(ctx.plays[2].stopped, true);
});

test('append only new stereo samples until a contact changes the queued sound', () => {
  const { contexts, vm, lead, submit, close } = fixture(true);
  lead();
  const [ctx] = contexts;
  assert.equal(submit(5760), 1);
  const [first] = ctx.plays;
  vm.HEAPF32.set([.5, -.25, .75, -.125], 4 + 2 * 2880);
  assert.equal(submit(3840, 16, 2880, 2880), 1);
  const second = ctx.plays[1];
  assert.equal(second.buffer.length, 960);
  assert.deepEqual([...second.buffer.data[0].slice(0, 2)], [.5, .75]);
  assert.deepEqual([...second.buffer.data[1].slice(0, 2)], [-.25, -.125]);
  assert.equal(first.stopped, undefined);
  assert.equal(second.at, first.at + .12);
  const before = lead();
  assert.equal(submit(3840, 16, 3840, 3840), 1);
  assert.equal(ctx.plays.length, 2);
  assert.equal(submit(3840, 16, 3840), 1);
  const replacement = ctx.plays[2];
  assert.equal(first.stopAt, replacement.at);
  assert.equal(second.stopAt, replacement.at);
  assert.equal(second.gain, null);
  assert.ok(first.gain);
  assert.ok(Math.abs(replacement.at - first.at - .06) < 1e-8);
  assert.ok(Math.abs(lead() - before) < 1e-8);
  close();
});

test('leave an entire intermittent reserve and its propagation delay in place', () => {
  const { contexts, vm, lead, submit, close } = fixture(true);
  lead();
  const [ctx] = contexts;
  assert.equal(submit(), 1);
  for (let i = 1; i <= 8; ++i) {
    assert.equal(submit(960 * (i + 1), 16, 960 * i, 960 * i), 1);
    assert.equal(ctx.plays[i].buffer.length, 960);
  }
  const before = lead();
  vm.HEAPF32.set([.5, -.25], 4 + 2 * 480);
  assert.equal(submit(5760, 16, 5760, 5761), 0);
  assert.equal(submit(5760, 16, 5760, -1), 0);
  assert.equal(submit(5760, 16, 5760, 480), 1);
  const replacement = ctx.plays[9];
  assert.equal(replacement.buffer.length, 5280);
  assert.equal(replacement.buffer.data[0][0], .5);
  assert.ok(Math.abs(replacement.at - ctx.plays[0].at - .07) < 1e-8);
  assert.equal(ctx.plays[3].stopAt, replacement.at);
  assert.deepEqual(ctx.plays.map(node => !!node.gain),
    [true, true, true, true, false, false, false, false, false, true]);
  assert.ok(Math.abs(lead() - before) < 1e-8);
  ctx.currentTime += .09;
  const result = submit(5760, 16, 5760, 480);
  assert.equal(result, 1 + 480 + Math.round(ctx.plays[10].offset * 48000));
  assert.ok(Math.abs(lead() - before + .09) < 1e-8);
  close();
});

test('a contact can replace only the unplayed tail without extending or doubling it', () => {
  const { contexts, lead, submit, close } = fixture(true);
  lead();
  const [ctx] = contexts;
  assert.equal(submit(960, 16, 960), 0);
  assert.equal(submit(11520), 1);
  const [first] = ctx.plays;
  ctx.currentTime += .04;
  const before = lead();
  assert.equal(submit(6720, 16, -1), 0);
  assert.equal(submit(6720, 16, 6721), 0);
  assert.equal(submit(6720, 16, 6720), 1);
  const second = ctx.plays[1];
  assert.ok(Math.abs(second.at - first.at - .1) < 1e-8);
  assert.equal(second.at, first.stopAt);
  assert.equal(second.offset, 0);
  assert.ok(Math.abs(lead() - before) < 1e-8);
  // A delayed submit must not repeat the start of the old buffer or
  // reschedule the already stopped first node to run alongside the second.
  ctx.currentTime += .1;
  const result = submit(6720, 16, 6720);
  const third = ctx.plays[2];
  assert.equal(result, 1 + Math.round(third.offset * 48000));
  assert.ok(Math.abs(third.at - .005 - ctx.currentTime) <= 1 / 48000);
  assert.ok(Math.abs(third.offset - .04) <= 1 / 48000);
  assert.equal(first.stopAt, second.at);
  assert.equal(second.stopAt, third.at);
  assert.ok(Math.abs(lead() - before + .1) < 1e-8);
  ctx.currentTime += .3;
  assert.equal(submit(6720, 16, 6720), 1 + 6720);
  assert.equal(ctx.plays.length, 3);
  assert.equal(submit(7680, 16, 6720), 1 + 6720);
  assert.ok(Math.abs(lead() - .025) < 1e-8);
  close();
});

test('volume, listener pause and page visibility stop queued work before resuming', () => {
  const { window, document, contexts, lead, submit, close } = fixture(true);
  lead();
  const [ctx] = contexts;
  for (const pause of ['mute', 'listener', 'hidden', 'blur', 'pagehide']) {
    assert.equal(submit(), 1);
    const node = ctx.plays.at(-1);
    if (pause === 'mute') assert.equal(lead(0), -1);
    if (pause === 'listener') assert.equal(lead(.5, 1), -1);
    if (pause === 'hidden') { document.hidden = true; document.dispatch('visibilitychange'); }
    if (pause === 'blur' || pause === 'pagehide') window.dispatch(pause);
    assert.equal(submit(), 0);
    assert.equal(node.stopped, true);
    assert.equal(node.gain, null);
    assert.equal(ctx.output.gain.value, 0);
    assert.equal(ctx.state, 'suspended');
    if (pause === 'hidden') { document.hidden = false; document.dispatch('visibilitychange'); }
    if (pause === 'blur') window.dispatch('focus');
    if (pause === 'pagehide') window.dispatch('pageshow');
    assert.equal(lead(), -2);
    assert.equal(lead(), 0);
    assert.equal(ctx.state, 'running');
  }
  close();
});

test('mixed duration and outstanding nodes stay bounded even when callbacks stall', () => {
  const { contexts, lead, submit, close } = fixture(true);
  lead();
  const [ctx] = contexts;
  for (const args of [[0], [11521], [960, 0], [960, 3], [960, 131068]]) assert.equal(submit(...args), 0);
  assert.equal(submit(11520), 1);
  assert.equal(submit(), 0);
  for (let i = 1; i < 16; ++i) {
    ctx.currentTime += .3;
    assert.equal(submit(), 1);
  }
  ctx.currentTime += .3;
  assert.equal(submit(), 0);
  ctx.plays[0].onended();
  assert.equal(submit(), 1);
  close();
  assert.ok(ctx.plays.every(node => !node.gain));
});

test('a 340 ms reserve consolidates small appends without interrupting the active source', () => {
  const { contexts, lead, submit, close } = fixture(true, 96000);
  lead();
  const [ctx] = contexts;
  assert.equal(submit(17 * 960), 1);
  const start = ctx.plays[0].at;
  for (let i = 1; i <= 17; i++) {
    ctx.currentTime += .02;
    // The safe prefix lasts 65 ms. The 260 ms already in the queue
    // matches the mixer exactly. Only the final block is new.
    assert.equal(submit(14 * 960, 16, 13 * 960, 13 * 960), 1);
    assert.ok(Math.abs(lead() - .345) < 1e-8);
    if (i === 12) {
      const tail = ctx.plays[i];
      assert.equal(tail.buffer.length, 14 * 960);
      assert.ok(Math.abs(tail.at - start - .300) < 1e-8);
      assert.equal(ctx.plays[0].stopAt, tail.at);
      assert.ok(ctx.plays[0].gain);
      assert.ok(ctx.plays.slice(1, i).every(source => !source.gain));
    } else assert.equal(ctx.plays[i].buffer.length, 960);
  }
  ctx.plays[0].onended();
  close();
  assert.ok(ctx.plays.every(source => !source.gain));
});

test('a full slow-display reserve accepts replacement audio but no excess duration', () => {
  const { contexts, lead, submit, close } = fixture(true, 96000);
  lead();
  const [ctx] = contexts;
  assert.equal(submit(96000), 1);
  assert.equal(submit(), 0);
  const before = lead();
  assert.equal(submit(92160, 16, 92160), 1);
  assert.ok(Math.abs(lead() - before) < 1e-8);
  assert.equal(ctx.plays[0].stopAt, ctx.plays[1].at);
  ctx.currentTime += 1.6;
  assert.equal(submit(96000, 16, 19200), 1);
  assert.ok(Math.abs(lead() - before) < 1e-8);
  assert.equal(ctx.plays[1].stopAt, ctx.plays[2].at);
  close();
});

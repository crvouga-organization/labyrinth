import assert from "node:assert/strict";
import { menuKey } from "./sail.mjs";

const distance = (a, b) => Math.hypot(a.x - b.x, a.z - b.z);

async function face(page, peer, target) {
  const { x, z, yaw } = peer.last;
  const goal = Math.atan2(target.x - x, target.z - z);
  const delta = goal - yaw;
  const dx = Math.round(Math.atan2(Math.sin(delta), Math.cos(delta)) / 0.0024);
  await page.locator("#unity-canvas").evaluate((canvas, movementX) => {
    canvas.dispatchEvent(new MouseEvent("mousemove", { bubbles: true, movementX }));
  }, dx);
  await peer.until("turn along the street", s => Math.cos(goal - s.yaw) > 0.99999);
}

// With slow software rendering a batch of eight commands can span 1.07 m.
// Release W before the corner, let the queue drain, then correct the aim.
// A blockage fails the capture. No relocation or substitute route.
async function walk(page, peer, target) {
  for (let attempt = 0; attempt < 5 && distance(peer.last, target) > 0.58; ++attempt) {
    await face(page, peer, target);
    const start = peer.last;
    const length = distance(start, target);
    const ahead = s => ((target.x - s.x) * (target.x - start.x) +
      (target.z - s.z) * (target.z - start.z)) / length;
    await page.keyboard.down("w");
    try {
      await peer.until("walking to the counter", s => ahead(s) < 0.55 ||
        s.ack - start.ack > 45 + 10 * length, 30_000 + 2500 * length);
    } finally { await page.keyboard.up("w"); }
    const ack = peer.last.ack;
    await peer.until("stopped walking", s => s.ack > ack + 8);
    console.log("Walked %s m, missed waypoint by %s m",
      distance(start, peer.last).toFixed(2), distance(peer.last, target).toFixed(2));
  }
  assert.ok(distance(peer.last, target) <= 0.58, "Street obstructed");
}

export async function visitMarket(page, peer, snap) {
  const { path, seller } = peer.first.course;
  for (const target of path) await walk(page, peer, target);
  await face(page, peer, seller);
  const turned = peer.last.ack;
  await peer.until("provisions", s => s.offer === "Buy" && s.ack > turned + 16);
  await snap("counter");
  await menuKey(page, "4");
  await peer.until("local work", s => s.selected === 3 && s.offer === "Talk");
  await snap("work");
  await menuKey(page, "e");
  await peer.until("accepted commission", s => s.job === 1 && s.offer === "Working");
  await snap("accepted");
  const purse = peer.last.purse;
  await menuKey(page, "2");
  await peer.until("spear offer", s => s.selected === 1 && s.offer === "BuySpear");
  const price = peer.last.price;
  assert.ok(price > 0 && price <= purse, "Invalid price for a new sailor");
  await snap("hire");
  await menuKey(page, "e");
  await peer.until("paid hire", s => s.gear === 1 && s.offer === "Equipped" && s.job === 1);
  assert.equal(peer.last.purse, purse - price, "Charge disagrees with the confirmed quote");
  await snap("equipped");
  console.log("Accepted work and hired a spear for %d coins", purse - peer.last.purse);
}

// Mirror only the game's final Web Audio gain bus to a second destination.
// Never request a device, record the desktop or replace game playback.
export function instrumentMix() {
  const outputs = new Set();
  const connect = GainNode.prototype.connect;
  GainNode.prototype.connect = function (target, ...args) {
    const result = connect.call(this, target, ...args);
    if (target === this.context.destination) outputs.add(this);
    return result;
  };
  window.startMix = () => {
    const active = [...outputs].filter(node => node.context.state === "running");
    if (active.length !== 1) throw new Error("Expected one active game gain bus, found " + active.length);
    const node = active[0];
    const dest = node.context.createMediaStreamDestination();
    connect.call(node, dest);
    const recorder = new MediaRecorder(dest.stream, { mimeType: "audio/webm;codecs=opus" });
    const chunks = [];
    recorder.ondataavailable = e => chunks.push(e.data);
    const start = performance.now();
    recorder.start();
    window.endMix = async () => {
      const end = performance.now();
      await new Promise((resolve, reject) => {
        recorder.onerror = e => reject(e.error);
        recorder.onstop = resolve;
        recorder.stop();
      });
      node.disconnect(dest);
      for (const track of dest.stream.getTracks()) track.stop();
      const data = new Uint8Array(await new Blob(chunks).arrayBuffer());
      const audio = await node.context.decodeAudioData(data.buffer.slice(0));
      let peak = 0, sum = 0;
      for (let i = 0; i < audio.numberOfChannels; ++i) {
        for (const sample of audio.getChannelData(i)) {
          peak = Math.max(peak, Math.abs(sample));
          sum += sample * sample;
        }
      }
      const parts = [];
      for (let n = 0; n < data.length; n += 24576)
        parts.push(btoa(String.fromCharCode(...data.subarray(n, n + 24576))));
      return { data: parts.join(""), end, peak, rms: Math.sqrt(sum / (audio.length * audio.numberOfChannels)) };
    };
    return start;
  };
}

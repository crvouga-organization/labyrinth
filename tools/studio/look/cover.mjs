// cover.mjs SCENE START CLIP END. The two stills see the same ground
// from the same eye as the first and last frames of a moving clip.
import assert from 'node:assert/strict'
import { openSync, closeSync, readFileSync, readSync } from 'node:fs'

const [dir, start, clip, end] = process.argv.slice(2)
const scene = JSON.parse(readFileSync(dir + '/scene.json'))
const file = openSync(dir + '/scene.bin')
function bytes(at, count) {
  const out = Buffer.alloc(count)
  assert.equal(readSync(file, out, 0, count, at), count, 'short scene')
  return out
}
function camera(name) {
  const index = scene.cams.findIndex(c => c.name === name)
  assert.ok(index >= 0, 'missing camera ' + name)
  return index
}

// Read the final torus independently of the GL seek state.
function field(cam, frame, name, plane, stride) {
  const t = scene.textures.find(t => t.cam === cam && t.name === name)
  assert.ok(t, 'missing ' + name)
  const data = bytes(t.offset, t.w * t.h * stride)
  for (const [c, f, x, z, w, h, ...sources] of scene.strips ?? []) {
    if (c !== cam || f > frame) continue
    assert.ok(x >= 0 && z >= 0 && x + w <= t.w && z + h <= t.h)
    const rows = bytes(sources[plane], w * h * stride)
    for (let i = 0; i < h; i++)
      rows.copy(data, ((z + i) * t.w + x) * stride, i * w * stride, (i + 1) * w * stride)
  }
  return data
}

// A different order of discovering the same plants is immaterial. A
// different mesh, size, position, turn or number of copies is visible.
function plants(cam, frame) {
  const found = []
  for (const m of scene.meshes) {
    if (m.cam !== cam || !['blade', 'plant', 'scan'].includes(m.layout)) continue
    if (m.layout === 'scan' && bytes(m.extra + 32, 4).readFloatLE() < 0) continue // town props
    const range = m.sightings === undefined ? null : bytes(m.sightings + 8 * frame, 8)
    const from = range?.readUInt32LE() ?? 0, count = range?.readUInt32LE(4) ?? m.placed
    assert.ok(from + count <= m.placed)
    const copies = bytes(m.no + 32 * from, 32 * count)
    for (let i = 0; i < copies.length; i += 32)
      found.push(m.name + ' ' + copies.toString('hex', i, i + 32))
  }
  return found.sort()
}

const moving = camera(clip), frames = scene.cams[moving].frames
assert.ok(frames.length > 1, clip + ' must move or hold for at least two frames')
for (const [key, k] of [[start, 0], [end, frames.length - 1]]) {
  const still = camera(key), ref = scene.cams[still].frames
  assert.equal(ref.length, 1, key + ' must be a still')
  assert.ok(bytes(ref[0].view, 64).equals(bytes(frames[k].view, 64)), key + ' has a different view')
  const expected = plants(still, 0), actual = plants(moving, k)
  assert.ok(expected.length === actual.length && actual.every((x, i) => x === expected[i]),
    key + ': selected ' + actual.length + ' copies, expected the same ' + expected.length + ' as the still')
  for (const [plane, name] of ['_LabLay', '_LabFacts', '_LabSward'].entries()) {
    const read = (cam, frame) => field(cam, frame, name, plane, plane ? 4 : 8)
    assert.ok(read(still, 0).equals(read(moving, k)), key + ' differs in ' + name)
  }
  console.log(clip, k, key, actual.length, 'copies and all cover texels match')
}
closeSync(file)

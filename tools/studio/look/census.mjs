// census.mjs SCENE [WIDTHxHEIGHT] [CAMERA ...]: what the solid things in a packed picture cost, before anybody cuts
// anything. By piece: draws in colour, in the depth laid down first and in the three shadow maps, and triangles. By
// place and stuff: how many triangles, and how many of them, or of the whole fittings they belong to, are too small
// to see. A fitting is whatever hangs together by its corners.
import { readFileSync } from 'node:fs'
const [dir, size = '2560x1664', ...only] = process.argv.slice(2), [W, H] = size.split('x').map(Number)
const scene = JSON.parse(readFileSync(dir + '/scene.json')), fd = readFileSync(dir + '/scene.bin'), bin = fd.buffer.slice(fd.byteOffset, fd.byteOffset + fd.length)
const F32 = new Float32Array(bin, 0, bin.byteLength >> 2), U8 = new Uint8Array(bin)
const skins = 'sand ripples shingle stones leaves cliff oak turf gravel mud moss soil path hay strata mossrock granite masonry cobbles plaster planks paint thatch shakes pine beech cloth iron'.split(' ')
const kinds = ['stone', 'wood', 'metal', 'cloth', 'leaf', 'lamp', 'glass', 'ground']
const seen = (b, M, near) => { // not wholly outside one of the six planes
  for (let p = near ? 1 : 0, q = 0; q < 6; q++) { const a = q >> 1, s = q & 1 ? -1 : 1; if (near && q === 4) continue
    let out = true
    for (let i = 0; i < 8 && out; i++) { const x = b[i & 1 ? 3 : 0], y = b[i & 2 ? 4 : 1], z = b[i & 4 ? 5 : 2], c = M[a] * x + M[4 + a] * y + M[8 + a] * z + M[12 + a], w = M[3] * x + M[7] * y + M[11] * z + M[15]; if (w + s * c >= 0) out = false }
    if (out) return false }
  return true }
// WALLS=0 counts what stands behind the walls of the maze as well.
const marks = process.env.WALLS === '0' ? 231 : 255
const own = m => m.layout === 'corner' && !/^(ground|canopy|trunk|plant)/.test(m.name)
// Whole fittings: corners at the same place belong together.
const cache = new Map()
function fittings(m) {
  if (cache.has(m)) return cache.get(m)
  const n = m.vb / 32, o = m.vo >> 2, idx = new Uint32Array(bin, m.io, m.count), up = new Int32Array(n).map((_, i) => i), at = new Map()
  const root = i => { while (up[i] !== i) { up[i] = up[up[i]]; i = up[i] } return i }
  for (let i = 0; i < n; i++) { const k = Math.round(F32[o + 8 * i] * 500) + ',' + Math.round(F32[o + 8 * i + 1] * 500) + ',' + Math.round(F32[o + 8 * i + 2] * 500), j = at.get(k); if (j === undefined) at.set(k, i); else up[root(i)] = root(j) }
  for (let t = 0; t < m.count; t += 3) { const a = root(idx[t]); up[root(idx[t + 1])] = a; up[root(idx[t + 2])] = a }
  const box = new Map()
  for (let i = 0; i < n; i++) { const r = root(i); let b = box.get(r); if (!b) box.set(r, b = [1e9, 1e9, 1e9, -1e9, -1e9, -1e9]); for (let k = 0; k < 3; k++) { const v = F32[o + 8 * i + k]; if (v < b[k]) b[k] = v; if (v > b[k + 3]) b[k + 3] = v } }
  const of = new Array(m.count / 3); for (let t = 0; t < m.count; t += 3) of[t / 3] = box.get(root(idx[t]))
  const r = { idx, o, of, count: box.size }; cache.set(m, r); return r
}
const reach = (b, e) => Math.hypot(...[0, 1, 2].map(k => Math.max(b[k] - e[k], 0, e[k] - b[k + 3]))), wide = b => Math.hypot(b[3] - b[0], b[4] - b[1], b[5] - b[2])
const pad = (s, n) => String(s).padStart(n), k = v => v >= 1e4 ? (v / 1e3).toFixed(0) + 'k' : String(Math.round(v))
scene.cams.forEach((cam, ci) => {
  if (only.length && !only.includes(cam.name)) return
  const f = cam.frames[0], view = new Float32Array(bin, f.view, 72), M = i => view.subarray(16 * i, 16 * i + 16), eye = [64, 65, 66].map(i => view[i]), V = M(0)
  const levels = f.levels === undefined ? null : new Uint8Array(bin, f.levels), focal = Math.hypot(V[1], V[5], V[9]) * H / 2
  // Dots of a shadow map to a metre, in each of the three.
  const dots = [1, 2, 3].map(i => Math.hypot(M(i)[0], M(i)[4], M(i)[8]) / 2 * (1 / view[71]) / 2)
  const total = { calls: 0, tris: 0 }, places = new Map(), stuff = new Map(), rows = []
  for (const m of scene.meshes) {
    if (m.cam !== undefined && m.cam !== ci && !m.cam.includes?.(ci) || m.frame !== undefined && m.frame !== 0) continue
    // As in view.js: 128 is gone behind a hill, 64 shows only its shadow, 32 is land that throws none. 16 and 8 say the same of walls: hidden, and no shadow.
    const mark = m.of === undefined || !levels ? 0 : levels[m.of] & marks, level = mark & 7
    if (marks === 255 && m.name.startsWith('behind walls')) continue
    if (m.of !== undefined && levels && !(level >= m.at[0] && level <= m.at[1]) || mark & 128) continue
    const colour = m.pass !== 'casting' && !(mark & 80) && (!m.box || seen(m.box, V)), maps = m.shadow && !(mark & 40) ? [0, 1, 2].filter(i => !(m.cascades && !(m.cascades >> i & 1)) && (!m.box || seen(m.box, M(i + 1), true))) : []
    if (!colour && !maps.length) continue
    const laid = colour && m.pass === 'opaque' ? 1 : 0, calls = (colour ? 1 : 0) + laid + maps.length, tris = m.count / 3 * calls
    total.calls += calls; total.tris += tris
    if (!own(m)) continue
    const mid = m.box ? [0, 2].map(a => (m.box[a] + m.box[a + 3]) / 2) : eye, p = fittings(m), e = eye, away = m.box ? reach(m.box, eye) : 0
    const row = { name: m.name, level, colour, laid, maps: maps.length, tris: m.count / 3, away, mid, span: m.box ? Math.max(m.box[3] - m.box[0], m.box[5] - m.box[2]) : 0, fittings: p.count, small: 0, tiny: 0, unseen: 0 }
    const place = /^court|^part wall/.test(m.name) ? 'maze' : /^fixtures/.test(m.name) ? 'fixtures' : /^part/.test(m.name) ? m.name.replace(/ cut.*/, '') : m.name.replace(/[-\d. ]+$/, '')
    row.place = place
    for (let t = 0; t < m.count; t += 3) {
      const a = p.o + 8 * p.idx[t], b = p.o + 8 * p.idx[t + 1], c = p.o + 8 * p.idx[t + 2], x = (F32[a] + F32[b] + F32[c]) / 3, y = (F32[a + 1] + F32[b + 1] + F32[c + 1]) / 3, z = (F32[a + 2] + F32[b + 2] + F32[c + 2]) / 3
      const d = Math.max(.05, Math.hypot(x - e[0], y - e[1], z - e[2])), dot = focal / d, side = (i, j) => Math.hypot(F32[i] - F32[j], F32[i + 1] - F32[j + 1], F32[i + 2] - F32[j + 2]), long = Math.max(side(a, b), side(b, c), side(c, a)) * dot
      const w = V[3] * x + V[7] * y + V[11] * z + V[15], inside = w > 0 && Math.abs(V[0] * x + V[4] * y + V[8] * z + V[12]) < w * 1.05 && Math.abs(V[1] * x + V[5] * y + V[9] * z + V[13]) < w * 1.05
      const whole = wide(p.of[t / 3]) * dot, kind = kinds[U8[4 * a + 27]] ?? U8[4 * a + 27], skin = skins[(U8[4 * a + 29] & 31) - 1] ?? 'plain', key = `${place.startsWith('part') ? 'town' : place} ${kind} ${skin}`
      let s = stuff.get(key); if (!s) stuff.set(key, s = { drawn: 0, inside: 0, small: 0, lost: 0, few: 0, cast: 0, castLost: 0 })
      if (colour) { s.drawn++; if (inside) { s.inside++; if (long < 2) { s.small++; row.small++ } if (whole < 2) s.lost++; if (whole < 5) { s.few++; row.tiny++ } } else row.unseen++ }
      for (const i of maps) { s.cast++; if (wide(p.of[t / 3]) * dots[i] < 2) s.castLost++ }
    }
    rows.push(row)
    let q = places.get(place); if (!q) places.set(place, q = { pieces: 0, colour: 0, laid: 0, maps: 0, tris: 0, cast: 0, small: 0 }); q.pieces++; q.colour += colour ? 1 : 0; q.laid += laid; q.maps += maps.length; q.tris += colour ? m.count / 3 : 0; q.cast += m.count / 3 * maps.length; q.small += row.small
  }
  console.log(`\n=== ${cam.name}: all things ${total.calls} draws, ${k(total.tris)} triangles; shadow dots to a metre ${dots.map(d => d.toFixed(0)).join(' ')}`)
  const sum = rows.reduce((s, r) => { s.c += r.colour ? 1 : 0; s.l += r.laid; s.m += r.maps; s.t += r.colour ? r.tris : 0; s.s += r.tris * r.maps; return s }, { c: 0, l: 0, m: 0, t: 0, s: 0 })
  console.log(`    built things: ${rows.length} pieces, draws ${sum.c} colour + ${sum.l} depth + ${sum.m} shadow, triangles ${k(sum.t)} colour, ${k(sum.s)} shadow`)
  for (const [lo, hi] of [[0, 160], [160, 600], [600, 2600], [2600, 1e9]]) { const r = rows.filter(r => r.tris >= lo && r.tris < hi); console.log(`    pieces of ${lo} to ${hi === 1e9 ? '...' : hi} triangles: ${r.length}, draws ${r.reduce((s, r) => s + (r.colour ? 1 : 0) + r.laid + r.maps, 0)}, triangles ${k(r.reduce((s, r) => s + r.tris, 0))}`) }
  console.log('  place                 pieces colour depth shadow   triangles   in shadow   under 2 dots')
  for (const [n, q] of [...places].sort((a, b) => b[1].colour + b[1].laid + b[1].maps - a[1].colour - a[1].laid - a[1].maps).slice(0, 24)) console.log('  ' + n.padEnd(22) + pad(q.pieces, 6) + pad(q.colour, 7) + pad(q.laid, 6) + pad(q.maps, 7) + pad(k(q.tris), 12) + pad(k(q.cast), 12) + pad(k(q.small), 14))
  console.log('  stuff                            triangles  in view  under 2 dots  fitting under 2  under 5   in shadow  fitting under 2 shadow dots')
  for (const [n, s] of [...stuff].sort((a, b) => b[1].drawn + b[1].cast - a[1].drawn - a[1].cast).slice(0, 26)) console.log('  ' + n.padEnd(32) + pad(k(s.drawn), 10) + pad(k(s.inside), 9) + pad(k(s.small), 14) + pad(k(s.lost), 17) + pad(k(s.few), 9) + pad(k(s.cast), 12) + pad(k(s.castLost), 12))
  console.log('  the pieces that cost most    level  away  span  east  north  triangles fittings  colour depth shadow  under 2 dots  fitting under 5  out of view')
  for (const r of rows.sort((a, b) => b.tris * ((b.colour ? 2 : 0) + b.maps) - a.tris * ((a.colour ? 2 : 0) + a.maps)).slice(0, 40)) console.log('  ' + r.name.padEnd(28) + pad(r.level, 5) + pad(r.away.toFixed(0), 6) + pad(r.span.toFixed(0), 6) + pad((r.mid[0] - eye[0]).toFixed(0), 6) + pad((r.mid[1] - eye[2]).toFixed(0), 7) + pad(k(r.tris), 10) + pad(r.fittings, 9) + pad(r.colour ? 1 : 0, 8) + pad(r.laid, 6) + pad(r.maps, 7) + pad(k(r.small), 14) + pad(k(r.tiny), 17) + pad(k(r.unseen), 13))
})

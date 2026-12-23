// look.mjs PACK SHADERS OUT [options as JSON]: draw an exported scene in a headless browser.
import http from 'node:http'
import { existsSync, readdirSync } from 'node:fs'
import { homedir } from 'node:os'
import { open, readFile, writeFile, mkdir } from 'node:fs/promises'
import { createRequire } from 'node:module'
import { dirname, join, normalize } from 'node:path'
import { fileURLToPath } from 'node:url'
const here = dirname(fileURLToPath(import.meta.url))
const [pack, shaders, out, options = '{}'] = process.argv.slice(2), o = JSON.parse(options)
const need = createRequire(process.env.PLAYWRIGHT || join(here, '../../browser/package.json')), { chromium } = need('playwright-core')
// A full Chromium that Playwright has fetched before. The headless shell has no GPU process of its own.
function found() {
  const cache = process.env.PLAYWRIGHT_BROWSERS_PATH || join(homedir(), '.cache/ms-playwright')
  for (const d of readdirSync(cache).filter(d => /^chromium-/.test(d)).sort().reverse())
    for (const at of ['chrome-linux64/chrome', 'chrome-linux-arm64/chrome', 'chrome-linux/chrome']) if (existsSync(join(cache, d, at))) return join(cache, d, at)
}
const roots = { scene: pack, shaders, ...Object.fromEntries(Object.entries(o.sets ?? {}).map(([k, v]) => ['shaders-' + k, v])) }, second = { scene: 'beside/scene', shaders: 'beside/look' }, types = { html: 'text/html', js: 'text/javascript', json: 'application/json' }
const server = http.createServer(async (q, r) => {
  try {
    const path = normalize(decodeURIComponent(new URL(q.url, 'http://x').pathname)).slice(1), parts = path.split('/')
    const from = parts[0] === 'beside' ? (parts.shift(), second) : roots, [top, ...rest] = parts
    const file = from[top] ? join(from[top], ...rest) : join(here, ...parts)
    const data = await readFile(file)
    r.writeHead(200, { 'content-type': types[path.split('.').pop()] ?? 'application/octet-stream' }); r.end(data)
  } catch { r.writeHead(404); r.end() }
}).listen(0, '127.0.0.1')
await new Promise(d => server.once('listening', d))
await mkdir(out, { recursive: true })
// {"share":true} lets several browsers draw one clip: whoever makes the file of a frame first draws it.
const mine = async (name, i) => { try { await (await open(join(out, `${name}-${String(i).padStart(4, '0')}.jpg`), 'wx')).close(); return true } catch (e) { if (e.code === 'EEXIST') return false; throw e } }
if (o.share) {
  const only = o.only ? o.only.split(',') : null, cams = JSON.parse(await readFile(join(pack, 'scene.json'))).cams.filter(c => !only || only.includes(c.name))
  if (cams.every(c => c.frames.every((_, i) => existsSync(join(out, `${c.name}-${String(i).padStart(4, '0')}.jpg`))))) { console.log('Nothing left to draw'); process.exit(0) }
}
const soft = ['--use-angle=gl-egl', '--ignore-gpu-blocklist', '--enable-unsafe-swiftshader'], metal = ['--use-angle=metal', '--enable-gpu', '--disable-gpu-vsync', '--disable-frame-rate-limit']
if (o.time && !o.metal) soft.push('--enable-gpu', '--disable-gpu-vsync', '--disable-frame-rate-limit')
const browser = await chromium.launch({ headless: true, executablePath: o.chrome ?? found(), args: [...(o.metal ? metal : o.swift ? ['--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'] : soft), '--mute-audio', '--js-flags=--max-old-space-size=4096'] })
try {
  const show = async at => {
    const page = await browser.newPage()
    page.on('console', m => m.type() === 'error' && !/404/.test(m.text()) && console.error(m.text())); page.on('pageerror', e => { console.error(String(e)); process.exitCode = 1 })
    await page.goto(`http://127.0.0.1:${server.address().port}/${at}view.html?${o.check ? 'check' : ''}${o.sun ? 'sun=' + o.sun : ''}`)
    await page.waitForFunction('window.ready')
    return page
  }
  const page = await show('')
  const info = await page.evaluate(sets => look.load(sets), Object.keys(o.sets ?? {}))
  if (o.time && /swiftshader|llvmpipe|softpipe/i.test(info.gpu)) console.log('SOFTWARE: these times say nothing about a graphics chip')
  console.log(info.gpu, (info.bytes / 1e6).toFixed(0) + ' MB', 'bc7', info.bptc)
  const [w, h] = (o.size ?? '1280x800').split('x').map(Number)
  await page.evaluate(([w, h, s]) => look.size(w, h, s), [w, h, o.samples ?? 2])
  // {"beside":true} has a second scene ready with shaders of its own, for tries that say the same.
  const other = o.beside ? await show('beside/') : null, others = (await other?.evaluate(() => look.load([])))?.cams.map(c => c[0])
  const on = t => t?.beside ? other : page
  const only = o.only ? new Set(o.only.split(',')) : null
  const timed = []
  // {"skip":"shadows,cutout"} leaves passes out, {"parts":"ground|sea"} draws only such meshes: quick studies of one surface.
  await page.evaluate(([skip, parts]) => { for (const s of skip) look.skip.add(s); look.parts(parts) }, [(o.skip ?? '').split(',').filter(Boolean), o.parts ?? ''])
  // {"with":{"atlas":2048}} draws pictures and clips the way a try would.
  if (o.with && !o.time) await page.evaluate(w => look.tune(w), o.with)
  // {"every":4,"from":1} draws frames 1, 5, 9 of a clip, so that several browsers can share one.
  const every = o.every ?? 1, from = o.from ?? 0
  // {"worst":3,"keep":"spire"} times every view as it is, then tries the ways
  // only on the slowest ones and on those to keep, until there are so many.
  let views = info.cams.keys().filter(cam => !only || only.has(info.cams[cam][0])).toArray(), first = o.worst && o.time
  if (first) views = [...views, null]
  for (let cam of views) {
    if (cam === null) {
      first = false
      const slow = timed.toSorted((a, b) => b.quick - a.quick).map(t => t.view), keep = (o.keep ?? '').split(',').filter(k => slow.includes(k))
      const chosen = [...new Set([...keep, ...slow])].slice(0, o.worst)
      console.log('slowest first:', slow.join(' ')); console.log('to be taken apart:', chosen.join(' '))
      views.push(...chosen.map(n => info.cams.findIndex(c => c[0] === n)))
      continue
    }
    const [name, frames] = info.cams[cam]
    if (o.time) {
      // The game caps the pixels it draws and stretches them over the window.
      const both = t => ({ ...o.with, ...t, without: [...(o.with?.without ?? []), ...(t.without ?? [])] })
      const set = t => {
        t = both(t)
        const k = t.scale ?? Math.min(1, Math.sqrt((t.pixels ?? 5760000) / (w * h)))
        return on(t).evaluate(([t, w, h, n, wide, high]) => { look.tune(t); look.size(w, h, n, wide, high) }, [t, Math.round(w * k), Math.round(h * k), t.samples ?? o.samples ?? 2, w, h])
      }
      const its = t => t?.beside ? others.indexOf(name) : cam
      const f = (a, n = 1) => a.map(x => x === null ? '-' : x.toFixed(n).padStart(5)).join(' ')
      await set(o.hold ? o.tries?.[0] ?? {} : {})
      // {"swap":[4096,2048]}: what changing the shadow map's size costs the frames it happens in.
      if (o.swap) {
        for (const r of await page.evaluate(([c, s]) => look.swap(c, s), [cam, o.swap])) {
          timed.push({ view: name, ...r }); console.log(name.padEnd(10), `to ${r.side}: steady ${f([r.steady])} (cpu ${f([r.steadyCpu])}), first ${f(r.first)}  next ${f(r.next)}  cpu of first ${f(r.cpu)}`)
        }
        continue
      }
      // {"hold":5,"rounds":6,"tries":[{},{"scale":0.85}]} changes from one way to the next every five seconds,
      // so that heat and whatever else the machine does fall on all of them. {"warm":60} heats it first, and
      // {"flat":40} adds as many frames flat out each time, for the milliseconds. A try's "name" is what is printed.
      if (o.hold && o.tries?.length > 1) {
        const got = o.tries.map(() => ({ missed: [], spans: [], mids: [] })), at = (a, q) => [...a].sort((x, y) => x - y)[Math.min(a.length - 1, Math.floor(q * a.length))]; let of = 0
        if (o.warm) { await set({}); const r = await page.evaluate(([c, s]) => look.hold(c, s), [cam, o.warm]); console.log(name.padEnd(10), `warmed for ${o.warm} s, ${r.late} of ${r.frames} missed, by thirds ${r.missed.join(' ')}`) }
        for (let k = 0; k < (o.rounds ?? 6); k++) for (const n of o.tries.keys()) {
          const m = k % 2 ? o.tries.length - 1 - n : n, g = got[m]
          await set(o.tries[m]); const r = await on(o.tries[m]).evaluate(([c, s, n]) => look.hold(c, s, n), [its(o.tries[m]), o.hold, o.flight]); g.missed.push(r.late); of += r.frames / o.tries.length
          if (o.flat) { const r = await on(o.tries[m]).evaluate(([c, n]) => look.run(c, n, 4, 2), [its(o.tries[m]), o.flat]); g.spans.push(...r.spans); g.mids.push(at(r.spans, .5)) }
        }
        for (const [n, t] of o.tries.entries()) {
          const g = got[n], all = g.missed.reduce((a, b) => a + b, 0), label = t.name ?? JSON.stringify(t)
          timed.push({ view: name, try: t, of, ...g, spans: undefined, p50: o.flat && at(g.spans, .5), p95: o.flat && at(g.spans, .95) })
          console.log(name.padEnd(10), label.padEnd(20), `${(100 * all / of).toFixed(1).padStart(5)}% of ${of} missed`, o.flat ? `flat out p50 ${f([at(g.spans, .5)])} p95 ${f([at(g.spans, .95)])}, rounds ${f(g.mids)}` : '', `missed by rounds ${g.missed.join(' ')}`)
        }
        continue
      }
      if (o.hold) {
        const r = await page.evaluate(([c, s, n]) => look.hold(c, s, n), [cam, o.hold, o.flight])
        timed.push({ view: name, ...r })
        console.log(name.padEnd(10), `60 a second for ${r.took.toFixed(0)} s: ${r.late} of ${r.frames} missed, ${(100 * r.late / r.frames).toFixed(1)}%, by thirds ${r.missed.join(' ')}`)
        continue
      }
      const { spans, ...plain } = await page.evaluate(([c, n]) => look.time(c, n), [cam, o.time])
      // A long run also tells how the frame changes as the machine warms: the middle one of each sixth.
      if (o.time >= 1000) console.log(name.padEnd(10), `over ${(spans.reduce((a, b) => a + b, 0) / 1000).toFixed(0)} s: ${f([0, 1, 2, 3, 4, 5].map(k => spans.slice(k * spans.length / 6, (k + 1) * spans.length / 6).sort((a, b) => a - b)[Math.floor(spans.length / 12)]))}`)
      timed.push({ view: name, ...plain })
      console.log(name.padEnd(10), `frame ${f(plain.frame)}  gpu ${f(plain.gpu)}  cpu ${f(plain.cpu)}  quick ${f([plain.quick])}  ${(plain.triangles / 1e6).toFixed(2)} M tris (${(plain.cast / 1e6).toFixed(2)} shadow) ${plain.calls} draws  ${plain.over}/${plain.frames} late${plain.disjoint ? ' disjoint ' + plain.disjoint : ''}`)
      // Each other way of drawing it, turn and turn about with the view as it
      // is, because a machine without a fan slows down as it warms.
      if (first) continue
      const tries = [...(o.without ?? '').split(',').filter(Boolean).map(w => ({ without: w.split('+') })), ...(o.tries ?? [])]
      for (const t of tries) {
        // Quick is the frame that a fifth of them beat. Other work on the machine only ever adds, so it moves least.
        const two = [[], []], all = [[], []], quick = side => all[side].sort((x, y) => x - y)[Math.floor(all[side].length / 5)]
        let r
        for (let k = 0; k < (o.rounds ?? 4); k++) for (const side of k % 2 ? [1, 0] : [0, 1]) {
          await set(side ? t : {})
          const got = await on(side && t).evaluate(([c, n]) => look.run(c, n, 4, 2), [its(side && t), o.short ?? 10])
          two[side].push(got.frame[0]); all[side].push(...got.spans); if (side) r = got
        }
        const p95 = [0, 1].map(k => all[k].sort((x, y) => x - y)[Math.floor(all[k].length * .95)]), long = [0, 1].map(k => all[k].filter(x => x > 1000 / 60).length / all[k].length)
        const mid = a => { a = [...a].sort((x, y) => x - y); return (a[(a.length - 1) >> 1] + a[a.length >> 1]) / 2 }, gains = two[0].map((x, i) => two[1][i] - x)
        const off = !t.beside && (t.set !== undefined || o.apart) ? await page.evaluate(([c, a, b]) => look.apart(c, a, b), [cam, both({}), both(t)]) : null
        const label = t.name ?? (t.without ? 'no ' + t.without.join('+') : Object.entries(t).filter(e => e[0] !== 'name').map(e => e.join(' ')).join(' '))
        if (off) { await writeFile(join(out, `apart-${name}-${label.replace(/[^a-z0-9]+/gi, '-')}.png`), Buffer.from(off.png, 'base64')); delete off.png }
        // {"whole":true} keeps every picture at full size, to cut the same place out of each.
        if (o.whole) for (const [who, how] of [...(t === tries[0] ? [['plain', {}]] : []), [label, t]]) {
          await set(how)
          const r = await on(how).evaluate(c => look.shot(c, 0, 'image/png'), its(how))
          await writeFile(join(out, `whole-${name}-${who.replace(/[^a-z0-9]+/gi, '-')}.png`), Buffer.from(r.png, 'base64'))
        }
        timed.push({ view: name, try: label, change: mid(gains), quick: [quick(0), quick(1)], p95, long, least: Math.min(...gains), most: Math.max(...gains), frame: mid(two[1]), triangles: r.triangles, calls: r.calls, apart: off })
        console.log(name.padEnd(10), label.padEnd(26), `${mid(gains) > 0 ? '+' : ''}${mid(gains).toFixed(1)} ms (${f([Math.min(...gains), Math.max(...gains)]).trim()})  ${mid(two[1]).toFixed(1)} against ${mid(two[0]).toFixed(1)}, quick ${(quick(1) - quick(0)).toFixed(1)} (${quick(1).toFixed(1)} against ${quick(0).toFixed(1)}), p95 ${p95[1].toFixed(1)} (${p95[0].toFixed(1)}), long ${(100 * long[1]).toFixed(0)}% (${(100 * long[0]).toFixed(0)}%)  ${(r.triangles / 1e6).toFixed(2)} M tris ${r.calls} draws${off ? `  apart ${off.mean.toFixed(2)} (${off.shift.toFixed(2)}), p99 ${off.p99}, most ${off.most}, ${(100 * off.over8).toFixed(2)}% over 8` : ''}`)
      }
      continue
    }
    // {"film":{"sail":30}} has the browser encode those clips itself, pictures a second.
    if (o.film?.[name]) {
      const t = Date.now()
      await writeFile(join(out, `${name}.h264`), Buffer.from(await page.evaluate(([c, r]) => look.film(c, r), [cam, o.film[name]]), 'base64'))
      console.log(name, `${frames} frames in ${((Date.now() - t) / 1000).toFixed(1)} s`)
      continue
    }
    // {"count":"far trees|2$"} counts how often the dots of such meshes are lit. Several patterns: a list.
    if (o.count) {
      for (const pattern of [o.count].flat()) {
        const r = await page.evaluate(([c, p]) => look.count(c, p), [cam, pattern])
        await writeFile(join(out, `count-${name}-${pattern.replace(/[^a-z0-9]+/gi, '-')}.png`), Buffer.from(r.png, 'base64'))
        console.log(name.padEnd(10), pattern.padEnd(26), `lit ${r.mean.toFixed(2)} a dot, on ${(100 * r.share).toFixed(0)}% of them, ${(r.mean / Math.max(.001, r.share)).toFixed(2)} deep; share by depth ${r.deep.slice(1, 10).map(x => (100 * x).toFixed(0)).join(' ')}`)
      }
      continue
    }
    let drawn = 0
    for (let i = from; i < frames; i += every) {
      if (o.share && !await mine(name, i)) continue
      const t = Date.now(), r = await page.evaluate(([c, i, type]) => look.shot(c, i, type, .95), [cam, i, frames > 1 ? 'image/jpeg' : 'image/png'])
      await writeFile(join(out, frames > 1 ? `${name}-${String(i).padStart(4, '0')}.jpg` : `${name}.png`), Buffer.from(r.png, 'base64'))
      if (!drawn++) console.log(name, `${Date.now() - t} ms`, JSON.stringify(r.stats))
    }
  }
  if (o.time) await writeFile(join(out, 'timing.json'), JSON.stringify({ gpu: info.gpu, size: [w, h], samples: o.samples ?? 2, timed }, null, 1))
} finally { await browser.close(); server.close() }

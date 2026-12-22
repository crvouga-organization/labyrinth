// look.mjs PACK SHADERS OUT [options as JSON]: draw an exported scene in a headless browser.
import http from 'node:http'
import { existsSync, readdirSync } from 'node:fs'
import { homedir } from 'node:os'
import { readFile, writeFile, mkdir } from 'node:fs/promises'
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
    for (const at of ['chrome-linux64/chrome', 'chrome-linux/chrome']) if (existsSync(join(cache, d, at))) return join(cache, d, at)
}
const roots = { scene: pack, shaders }, types = { html: 'text/html', js: 'text/javascript', json: 'application/json' }
const server = http.createServer(async (q, r) => {
  try {
    const path = normalize(decodeURIComponent(new URL(q.url, 'http://x').pathname)).slice(1), [top, ...rest] = path.split('/')
    const file = roots[top] ? join(roots[top], ...rest) : join(here, path)
    const data = await readFile(file)
    r.writeHead(200, { 'content-type': types[path.split('.').pop()] ?? 'application/octet-stream' }); r.end(data)
  } catch { r.writeHead(404); r.end() }
}).listen(0, '127.0.0.1')
await new Promise(d => server.once('listening', d))
await mkdir(out, { recursive: true })
const soft = ['--use-angle=gl-egl', '--ignore-gpu-blocklist', '--enable-unsafe-swiftshader'], metal = ['--use-angle=metal', '--enable-gpu', '--disable-gpu-vsync', '--disable-frame-rate-limit']
const browser = await chromium.launch({ headless: true, executablePath: o.chrome ?? found(), args: [...(o.metal ? metal : o.swift ? ['--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'] : soft), '--mute-audio', '--js-flags=--max-old-space-size=4096'] })
try {
  const page = await browser.newPage()
  page.on('console', m => m.type() === 'error' && console.error(m.text())); page.on('pageerror', e => { console.error(String(e)); process.exitCode = 1 })
  await page.goto(`http://127.0.0.1:${server.address().port}/view.html`)
  await page.waitForFunction('window.ready')
  const info = await page.evaluate(() => look.load())
  console.log(info.gpu, (info.bytes / 1e6).toFixed(0) + ' MB', 'bc7', info.bptc)
  const [w, h] = (o.size ?? '1280x800').split('x').map(Number)
  await page.evaluate(([w, h, s]) => look.size(w, h, s), [w, h, o.samples ?? 4])
  const only = o.only ? new Set(o.only.split(',')) : null
  // {"skip":"shadows,cutout"} leaves passes out, {"parts":"ground|sea"} draws only such meshes: quick studies of one surface.
  await page.evaluate(([skip, parts]) => { for (const s of skip) look.skip.add(s); look.parts(parts) }, [(o.skip ?? '').split(',').filter(Boolean), o.parts ?? ''])
  // {"every":4,"from":1} draws frames 1, 5, 9 of a clip, so that several browsers can share one.
  const every = o.every ?? 1, from = o.from ?? 0
  for (let cam = 0; cam < info.cams.length; cam++) {
    const [name, frames] = info.cams[cam]
    if (only && !only.has(name)) continue
    if (o.time) {
      for (const without of ['', ...(o.without ?? '').split(',').filter(Boolean)]) {
        await page.evaluate(w => { look.skip.clear(); if (w) look.skip.add(w) }, without)
        const t = await page.evaluate(([c, n, b]) => look.time(c, n, b), [cam, o.time, o.batch ?? 4])
        console.log(name.padEnd(12), (without ? 'without ' + without : '').padEnd(18), `p50 ${t.p50.toFixed(2)} p95 ${t.p95.toFixed(2)} p99 ${t.p99.toFixed(2)} ms`, JSON.stringify(t.stats))
      }
      continue
    }
    for (let i = from; i < frames; i += every) {
      const t = Date.now(), r = await page.evaluate(([c, i, type]) => look.shot(c, i, type, .95), [cam, i, frames > 1 ? 'image/jpeg' : 'image/png'])
      await writeFile(join(out, frames > 1 ? `${name}-${String(i).padStart(4, '0')}.jpg` : `${name}.png`), Buffer.from(r.png, 'base64'))
      if (i === from) console.log(name, `${Date.now() - t} ms`, JSON.stringify(r.stats))
    }
  }
} finally { await browser.close(); server.close() }

// Draws an exported scene the way the game's web renderer does: cascaded
// shadows, opaque with MSAA (2x, as on High), sky, then water. Nothing here decides how a
// surface looks. window.look is driven by look.mjs.
const canvas = document.getElementById('c')
const gl = canvas.getContext('webgl2', { antialias: false, alpha: false, powerPreference: 'high-performance', preserveDrawingBuffer: true })
if (!gl) throw new Error('No WebGL 2')
const ext = { float: gl.getExtension('EXT_color_buffer_float'), half: gl.getExtension('EXT_color_buffer_half_float'), aniso: gl.getExtension('EXT_texture_filter_anisotropic'),
  bptc: gl.getExtension('EXT_texture_compression_bptc'), linear: gl.getExtension('OES_texture_float_linear'), timer: gl.getExtension('EXT_disjoint_timer_query_webgl2') }
let ATLAS = 4096
const fail = m => { throw new Error(m) }
let scene, bin, programs = {}, sets = {}, chosen = '', textures = {}, meshes = [], W, H, SAMPLES = 4
const text = async u => { const r = await fetch(u); return r.ok ? r.text() : fail(u + ' ' + r.status) }

async function program(name, from, edit = x => x) {
  const make = async (type, file) => {
    const s = gl.createShader(type)
    gl.shaderSource(s, edit(await text(`${from}/${file}`), type))
    gl.compileShader(s)
    return s
  }
  const v = await make(gl.VERTEX_SHADER, name + '.vert'), f = await make(gl.FRAGMENT_SHADER, name + '.frag'), p = gl.createProgram()
  gl.attachShader(p, v); gl.attachShader(p, f); gl.linkProgram(p)
  if (!gl.getProgramParameter(p, gl.LINK_STATUS)) fail(name + ': ' + (gl.getShaderInfoLog(v) || '') + (gl.getShaderInfoLog(f) || '') + gl.getProgramInfoLog(p))
  gl.useProgram(p)
  const n = gl.getProgramParameter(p, gl.ACTIVE_UNIFORM_BLOCKS)
  for (let i = 0; i < n; i++) {
    const block = gl.getActiveUniformBlockName(p, i)
    gl.uniformBlockBinding(p, i, /View/.test(block) ? 0 : /Frame/.test(block) ? 1 : 2)
  }
  const used = []
  const u = gl.getProgramParameter(p, gl.ACTIVE_UNIFORMS)
  for (let i = 0; i < u; i++) {
    const info = gl.getActiveUniform(p, i), m = /^SPIRV_Cross_Combined(\w+?)(sampler_|SPIRV_Cross_Dummy)/.exec(info.name) ?? /^(_Bones)$/.exec(info.name)
    if (!m) continue
    gl.uniform1i(gl.getUniformLocation(p, info.name), used.length)
    used.push(m[1])
  }
  const attributes = {}
  const a = gl.getProgramParameter(p, gl.ACTIVE_ATTRIBUTES)
  for (let i = 0; i < a; i++) { const info = gl.getActiveAttrib(p, i); attributes[info.name] = gl.getAttribLocation(p, info.name) }
  return { p, used, attributes }
}

const targets = { '2d': gl.TEXTURE_2D, array: gl.TEXTURE_2D_ARRAY, '3d': gl.TEXTURE_3D }
function texture(t) {
  const target = targets[t.kind], id = gl.createTexture()
  gl.activeTexture(gl.TEXTURE15); gl.bindTexture(target, id)
  const F = { rgba8: [gl.RGBA8, gl.RGBA, gl.UNSIGNED_BYTE, 4], srgb8: [gl.SRGB8_ALPHA8, gl.RGBA, gl.UNSIGNED_BYTE, 4], r8: [gl.R8, gl.RED, gl.UNSIGNED_BYTE, 1],
    rgba16f: [gl.RGBA16F, gl.RGBA, gl.FLOAT, 16], rgba16h: [gl.RGBA16F, gl.RGBA, gl.HALF_FLOAT, 8], rg16h: [gl.RG16F, gl.RG, gl.HALF_FLOAT, 4], rgba32f: [gl.RGBA32F, gl.RGBA, gl.FLOAT, 16], r16f: [gl.R16F, gl.RED, gl.FLOAT, 4], bc7: [ext.bptc?.COMPRESSED_RGBA_BPTC_UNORM_EXT], bc7srgb: [ext.bptc?.COMPRESSED_SRGB_ALPHA_BPTC_UNORM_EXT] }[t.format]
  const flat = t.kind === '2d', block = t.format.startsWith('bc7'), mips = Math.max(1, t.mips || 0)
  const all = t.mips > 0 ? t.mips : 1 + Math.floor(Math.log2(Math.max(t.w, t.h)))
  if (flat) gl.texStorage2D(target, t.generate === false ? mips : all, F[0], t.w, t.h)
  else gl.texStorage3D(target, t.generate === false ? mips : all, F[0], t.w, t.h, t.layers)
  gl.pixelStorei(gl.UNPACK_ALIGNMENT, 1)
  let at = t.offset
  for (let m = 0; m < mips; m++) {
    const w = Math.max(1, t.w >> m), h = Math.max(1, t.h >> m), d = t.kind === '3d' ? Math.max(1, t.layers >> m) : t.layers || 1
    const bytes = (block ? Math.ceil(w / 4) * Math.ceil(h / 4) * 16 : w * h * F[3]) * d
    const data = F[2] === gl.FLOAT ? new Float32Array(bin, at, bytes / 4) : F[2] === gl.HALF_FLOAT ? new Uint16Array(bin, at, bytes / 2) : new Uint8Array(bin, at, bytes)
    if (block) flat ? gl.compressedTexSubImage2D(target, m, 0, 0, w, h, F[0], data) : gl.compressedTexSubImage3D(target, m, 0, 0, 0, w, h, d, F[0], data)
    else flat ? gl.texSubImage2D(target, m, 0, 0, w, h, F[1], F[2], data) : gl.texSubImage3D(target, m, 0, 0, 0, w, h, d, F[1], F[2], data)
    at += bytes
  }
  if (mips === 1 && t.generate !== false) gl.generateMipmap(target)
  const wrap = t.wrap === 'clamp' ? gl.CLAMP_TO_EDGE : gl.REPEAT
  gl.texParameteri(target, gl.TEXTURE_WRAP_S, wrap); gl.texParameteri(target, gl.TEXTURE_WRAP_T, wrap); gl.texParameteri(target, gl.TEXTURE_WRAP_R, wrap)
  gl.texParameteri(target, gl.TEXTURE_MAG_FILTER, gl.LINEAR)
  gl.texParameteri(target, gl.TEXTURE_MIN_FILTER, t.generate === false && mips === 1 ? gl.LINEAR : gl.LINEAR_MIPMAP_LINEAR)
  // Whole texels only, as core WebGL 2 reads 32-bit floats.
  if (t.format === 'rgba32f') { gl.texParameteri(target, gl.TEXTURE_MAG_FILTER, gl.NEAREST); gl.texParameteri(target, gl.TEXTURE_MIN_FILTER, gl.NEAREST) }
  if (ext.aniso && t.aniso) gl.texParameterf(target, ext.aniso.TEXTURE_MAX_ANISOTROPY_EXT, t.aniso)
  textures[t.cam === undefined ? t.name : t.name + '@' + t.cam] = { target, id, aniso: t.aniso || 0 }
}
// Maps that surround the eye come once for each camera.
function around(cam) { for (const t of scene.textures) if (t.cam === cam) textures[t.name] = textures[t.name + '@' + cam] }

function mesh(m) {
  const vb = gl.createBuffer(), ib = gl.createBuffer()
  gl.bindVertexArray(null)
  gl.bindBuffer(gl.ARRAY_BUFFER, vb); gl.bufferData(gl.ARRAY_BUFFER, new Uint8Array(bin, m.vo, m.vb), gl.STATIC_DRAW)
  gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, ib); gl.bufferData(gl.ELEMENT_ARRAY_BUFFER, new Uint8Array(bin, m.io, m.count * 4), gl.STATIC_DRAW)
  let inst = null
  if (m.placed) { inst = gl.createBuffer(); gl.bindBuffer(gl.ARRAY_BUFFER, inst); gl.bufferData(gl.ARRAY_BUFFER, new Uint8Array(bin, m.no, m.placed * 32), gl.STATIC_DRAW) }
  // Constants of one draw, in the order the shader declares them.
  let own = null
  if (m.extras) { own = gl.createBuffer(); gl.bindBuffer(gl.UNIFORM_BUFFER, own); gl.bufferData(gl.UNIFORM_BUFFER, new Float32Array(bin, m.extra, m.extras), gl.STATIC_DRAW) }
  meshes.push({ ...m, vb, ib, inst, own, arrays: {} })
}
const layouts = { corner: { stride: 32, position: [3, gl.FLOAT, false, 0], normal: [3, gl.FLOAT, false, 12], tint: [4, gl.UNSIGNED_BYTE, true, 24], facts: [4, gl.UNSIGNED_BYTE, true, 24], surface: [4, gl.UNSIGNED_BYTE, true, 28], more: [4, gl.UNSIGNED_BYTE, true, 28], flow: [4, gl.UNSIGNED_BYTE, true, 28] },
  point: { stride: 12, position: [3, gl.FLOAT, false, 0] } }
function bindMesh(m, name) {
  const prog = programs[name], own = chosen + name
  if (!m.arrays[own]) {
    const vao = m.arrays[own] = gl.createVertexArray(), L = scene.layouts?.[m.layout] ?? layouts[m.layout]
    gl.bindVertexArray(vao)
    gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, m.ib)
    for (const [attribute, at] of Object.entries(prog.attributes)) {
      const key = attribute.replace(/^(v|input)_/, '').replace(/^in_var_/, '')
      if (key === 'place' || key === 'turn') {
        if (!m.inst) { gl.disableVertexAttribArray(at); continue }
        gl.bindBuffer(gl.ARRAY_BUFFER, m.inst); gl.enableVertexAttribArray(at)
        gl.vertexAttribPointer(at, 4, gl.FLOAT, false, 32, key === 'place' ? 0 : 16); gl.vertexAttribDivisor(at, 1)
        ;(m.starts ??= {})[name] ??= []; m.starts[name].push([at, key === 'place' ? 0 : 16])
        continue
      }
      const d = L[key] ?? fail(`${name} wants ${attribute}`)
      gl.bindBuffer(gl.ARRAY_BUFFER, m.vb); gl.enableVertexAttribArray(at)
      gl.vertexAttribPointer(at, d[0], typeof d[1] === 'string' ? gl[d[1]] : d[1], d[2], L.stride, d[3])
    }
    m.loose = m.loose || {}
    m.loose[own] = m.inst ? null : Object.entries(prog.attributes).filter(([k]) => /place|turn/.test(k))
  }
  gl.bindVertexArray(m.arrays[own])
  if (m.loose[own]) for (const [k, at] of m.loose[own]) /place/.test(k) ? gl.vertexAttrib4f(at, 0, 0, 0, 1) : gl.vertexAttrib4f(at, 0, 1, 0, 0)
}

let viewBuffer, frameBuffer, extraBuffer, dome, shadow, main, stats
let DW = 2048, DH = 768
function setup() {
  for (const slot of [0, 1, 2]) {
    const b = gl.createBuffer()
    gl.bindBufferBase(gl.UNIFORM_BUFFER, slot, b); gl.bufferData(gl.UNIFORM_BUFFER, slot ? 1024 : ROOM, gl.DYNAMIC_DRAW)
    if (slot === 0) viewBuffer = b; else if (slot === 1) frameBuffer = b; else extraBuffer = b
  }
  if (scene.extra) { gl.bindBuffer(gl.UNIFORM_BUFFER, extraBuffer); gl.bufferData(gl.UNIFORM_BUFFER, new Float32Array(scene.extra), gl.STATIC_DRAW) }
  sky(); cascades()
}
function sky() {
  if (dome) { gl.deleteFramebuffer(dome.fb); gl.deleteTexture(dome.id); gl.deleteFramebuffer(dome.next); gl.deleteTexture(dome.spare) }
  const id = gl.createTexture(), fb = gl.createFramebuffer()
  gl.activeTexture(gl.TEXTURE15); gl.bindTexture(gl.TEXTURE_2D, id)
  gl.texStorage2D(gl.TEXTURE_2D, 1 + Math.floor(Math.log2(DW)) - 4, gl.RGBA16F, DW, DH)
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.REPEAT); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE)
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR)
  gl.bindFramebuffer(gl.FRAMEBUFFER, fb); gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.TEXTURE_2D, id, 0)
  if (gl.checkFramebufferStatus(gl.FRAMEBUFFER) !== gl.FRAMEBUFFER_COMPLETE) fail('No half float target')
  const spare = gl.createTexture(), next = gl.createFramebuffer()
  gl.bindTexture(gl.TEXTURE_2D, spare); gl.texStorage2D(gl.TEXTURE_2D, 1 + Math.floor(Math.log2(DW)) - 4, gl.RGBA16F, DW, DH)
  gl.bindFramebuffer(gl.FRAMEBUFFER, next); gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.TEXTURE_2D, spare, 0)
  dome = { id, fb, spare, next, key: null }
  textures._LabDome = { target: gl.TEXTURE_2D, id }
}
function cascades() {
  if (shadow) { gl.deleteFramebuffer(shadow.fb); gl.deleteTexture(shadow.id) }
  gl.activeTexture(gl.TEXTURE15)
  const depth = gl.createTexture(), sfb = gl.createFramebuffer()
  gl.bindTexture(gl.TEXTURE_2D, depth); gl.texStorage2D(gl.TEXTURE_2D, 1, gl.DEPTH_COMPONENT24, ATLAS, ATLAS)
  for (const [k, v] of [[gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE], [gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE], [gl.TEXTURE_MIN_FILTER, gl.LINEAR], [gl.TEXTURE_MAG_FILTER, gl.LINEAR],
    [gl.TEXTURE_COMPARE_MODE, gl.COMPARE_REF_TO_TEXTURE], [gl.TEXTURE_COMPARE_FUNC, gl.LEQUAL]]) gl.texParameteri(gl.TEXTURE_2D, k, v)
  gl.bindFramebuffer(gl.FRAMEBUFFER, sfb); gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.DEPTH_ATTACHMENT, gl.TEXTURE_2D, depth, 0)
  gl.drawBuffers([gl.NONE]); gl.readBuffer(gl.NONE)
  shadow = { id: depth, fb: sfb }
  textures._DepthMap = { target: gl.TEXTURE_2D, id: depth }
}
function size(w, h, samples, wide = w, high = h) {
  W = canvas.width = w; H = canvas.height = h; SAMPLES = Math.min(samples, gl.getParameter(gl.MAX_SAMPLES))
  if (main) { gl.deleteFramebuffer(main.fb); gl.deleteRenderbuffer(main.color); gl.deleteRenderbuffer(main.depth); gl.deleteFramebuffer(main.out); gl.deleteTexture(main.flat); gl.deleteFramebuffer(main.screen); gl.deleteTexture(main.full) }
  const buffer = (format, at) => { const r = gl.createRenderbuffer(); gl.bindRenderbuffer(gl.RENDERBUFFER, r); gl.renderbufferStorageMultisample(gl.RENDERBUFFER, SAMPLES, format, w, h); gl.framebufferRenderbuffer(gl.FRAMEBUFFER, at, gl.RENDERBUFFER, r); return r }
  const fb = gl.createFramebuffer(); gl.bindFramebuffer(gl.FRAMEBUFFER, fb)
  const color = buffer(gl.SRGB8_ALPHA8, gl.COLOR_ATTACHMENT0), depth = buffer(gl.DEPTH_COMPONENT24, gl.DEPTH_ATTACHMENT)
  const flat = gl.createTexture(), out = gl.createFramebuffer()
  gl.activeTexture(gl.TEXTURE15); gl.bindTexture(gl.TEXTURE_2D, flat); gl.texStorage2D(gl.TEXTURE_2D, 1, gl.SRGB8_ALPHA8, w, h)
  gl.bindFramebuffer(gl.FRAMEBUFFER, out); gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.TEXTURE_2D, flat, 0)
  const full = gl.createTexture(), screen = gl.createFramebuffer()
  gl.activeTexture(gl.TEXTURE15); gl.bindTexture(gl.TEXTURE_2D, full); gl.texStorage2D(gl.TEXTURE_2D, 1, gl.SRGB8_ALPHA8, wide, high)
  gl.bindFramebuffer(gl.FRAMEBUFFER, screen); gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.TEXTURE_2D, full, 0)
  main = { fb, color, depth, flat, out, full, screen, wide, high }
}
const checking = /check/.test(location.search)
let current, now = { cam: 0, frame: 0, pass: 0 }
function use(name) {
  const prog = programs[name] ?? fail('No program ' + name)
  if (current === prog) return
  current = prog
  gl.useProgram(prog.p)
  prog.used.forEach((n, i) => { const t = textures[n] ?? textures.blank; gl.activeTexture(gl.TEXTURE0 + i); gl.bindTexture(t.target, t.id) })
}
function visible(b, M, pad = 0) {
  if (!b) return true
  for (let r = 0; r < 3; r++) for (const s of [-1, 1]) {
    let v = M[15] + s * M[12 + r]
    for (let k = 0; k < 3; k++) { const t = M[k * 4 + 3] + s * M[k * 4 + r]; v += t * (t > 0 ? b[k + 3] + pad : b[k] - pad) }
    if (v < 0) return false
  }
  return true
}
// 72 numbers, then eight for a lamp. The shaders read 32 lamps, a second set of them may read 256.
const view = new Float32Array(72 + 8 * 32), ROOM = 4 * (72 + 8 * 256), frame = new Float32Array(232)
// The lamps that reach the picture, and the lists that draws have asked for. As in
// the game a draw gets up to eight lamps whose light touches it, the strongest there
// first. {"lamps":256} gives every draw every lamp, to show what the lists leave out.
const lamps = { all: [], stamp: '', lists: new Map(), bound: null }
function extent(m, list) {
  if (m.box || !m.inst) return m.box
  // Copies share one box about where they stand, with room for a tree or a tuft.
  const [side, up] = m.lists ? [7, 22] : [2, 2], from = list?.[0] ?? 0, n = list?.[1] ?? m.placed, at = new Float32Array(bin, m.no + from * 32, n * 8), b = [1e9, 1e9, 1e9, -1e9, -1e9, -1e9]
  for (let i = 0; i < n; i++) for (let k = 0; k < 3; k++) { b[k] = Math.min(b[k], at[8 * i + k] - (k === 1 ? 1 : side)); b[k + 3] = Math.max(b[k + 3], at[8 * i + k] + (k === 1 ? up : side)) }
  return b
}
function light(m, list) {
  if (m.lamps?.stamp !== lamps.stamp) {
    const b = lamps.all.length ? extent(m, list) : null, near = []
    lamps.all.forEach((x, i) => {
      let d = 0; if (b) for (let k = 0; k < 3; k++) d += (x[k] - Math.min(b[k + 3], Math.max(b[k], x[k]))) ** 2
      if (tune.lamps > 8 || d * x[3] < 1 && x[7] > 0) near.push([x[4] * x[7] / (1 + d), i])
    })
    m.lamps = { stamp: lamps.stamp, key: near.sort((a, b) => b[0] - a[0] || a[1] - b[1]).slice(0, tune.lamps).map(x => x[1]).join() }
  }
  let own = lamps.lists.get(m.lamps.key)
  if (!own) { own = { id: gl.createBuffer() }; lamps.lists.set(m.lamps.key, own); gl.bindBuffer(gl.UNIFORM_BUFFER, own.id); gl.bufferData(gl.UNIFORM_BUFFER, ROOM, gl.DYNAMIC_DRAW) }
  if (own.stamp !== lamps.stamp) {
    own.stamp = lamps.stamp
    const some = m.lamps.key === '' ? [] : m.lamps.key.split(',').map(i => lamps.all[i])
    const v = new Float32Array(72 + 8 * Math.max(1, some.length)); v.set(view.subarray(0, 72)); some.forEach((x, i) => { v.set(x, 72 + 8 * i); if (tune.lamps <= 8) for (let k = 4; k < 7; k++) v[72 + 8 * i + k] *= x[7] }); v[79] = some.length
    gl.bindBuffer(gl.UNIFORM_BUFFER, own.id); gl.bufferSubData(gl.UNIFORM_BUFFER, 0, v)
  }
  if (lamps.bound !== own.id) { gl.bindBufferBase(gl.UNIFORM_BUFFER, 0, own.id); lamps.bound = own.id }
}
function put(slot, buffer, data) { gl.bindBufferBase(gl.UNIFORM_BUFFER, slot, buffer); gl.bindBuffer(gl.UNIFORM_BUFFER, buffer); gl.bufferSubData(gl.UNIFORM_BUFFER, 0, data) }
// The same copies of a tree in its next level down, or as it is when that is the last.
function coarser(m) {
  if (m.next === undefined) {
    const [, kind, k] = /^(.* )(\d)$/.exec(m.name) ?? [], less = kind && meshes.find(x => x.name === kind + (+k + 1))
    m.next = less ? { ...less, inst: m.inst, lists: m.lists, placed: m.placed, no: m.no, arrays: {}, starts: {}, loose: {} } : null
  }
  return m.next ?? m
}
function draw(m, name) {
  // A list says which copies this camera, frame and pass want.
  const list = m.lists ? m.lists[now.cam]?.[now.frame]?.slice(2 * now.pass, 2 * now.pass + 2) : null
  if (m.lists && !list?.[1]) return
  if (tune.coarse && m.layout === 'tree' && now.pass === 0) m = coarser(m)
  use(name); bindMesh(m, name)
  if (now.lit) light(m, list)
  if (m.own) gl.bindBufferBase(gl.UNIFORM_BUFFER, 2, m.own)
  if (list) {
    gl.bindBuffer(gl.ARRAY_BUFFER, m.inst)
    for (const [at, offset] of m.starts[name]) gl.vertexAttribPointer(at, 4, gl.FLOAT, false, 32, list[0] * 32 + offset)
    gl.drawElementsInstanced(gl.TRIANGLES, m.count, gl.UNSIGNED_INT, 0, list[1]); stats.triangles += m.count / 3 * list[1]
  }
  else if (m.placed) { gl.drawElementsInstanced(gl.TRIANGLES, m.count, gl.UNSIGNED_INT, 0, m.placed); stats.triangles += m.count / 3 * m.placed }
  else { gl.drawElements(gl.TRIANGLES, m.count, gl.UNSIGNED_INT, 0); stats.triangles += m.count / 3 }
  if (m.own) gl.bindBufferBase(gl.UNIFORM_BUFFER, 2, extraBuffer)
  stats.calls++
  if (m.lists || m.cascades) { stats.treeCalls++; stats.trees += m.count / 3 * (list ? list[1] : 1) }
  if (checking) { const e = gl.getError(); if (e) fail(`${m.name} as ${name}: GL error ${e}`) }
}
// Which level of each surface this frame shows, as the exporter worked it out.
let levels, parts = null
// How far the levels go: {"level":9} asks for the last.
let most = 0
const level = m => m.of === undefined || (n => n >= m.at[0] && n <= m.at[1])(tune.level < 0 ? levels[m.of] & 31 : Math.min(tune.level, most))
// What the hills hide, 64 if its shadow still shows. {"hills":0} draws it all.
// Land that lies in the light itself has 32 and throws no shadow.
const behind = m => m.of !== undefined && tune.hills && (now.pass ? levels[m.of] & 160 : levels[m.of] > 63)
// The game hides a block of sprigs this many metres off: DistrictMeshes.SprigReach.
const SPRIGS = 39
const gone = m => m.name.startsWith('mantle sprigs') && [0, 1, 2].reduce((d, k) => d + Math.max(m.box[k] - view[64 + k], 0, view[64 + k] - m.box[k + 3]) ** 2, 0) >= SPRIGS * SPRIGS
// Some things have a mesh of their own for every picture of a clip.
function shown(m, cam) { return (m.cam === undefined || m.cam === cam || m.cam.includes?.(cam)) && (m.frame === undefined || m.frame === now.frame) && level(m) && !behind(m) && !gone(m) && (!parts || parts.test(m.name)) }
// Leave out a pass, a shader, a mesh or everything whose name starts so.
const skip = new Set()
// What a quality step may change. "far" and "sky" count frames between redraws.
// "casts" draws the shadow maps' geometry several times over, to find the price of a triangle.
// "solid" lays down the depth of solid things first and "strip" draws a slice of
// the next sky every frame, both as the game does.
// "equal" colours near trees only where their own depth lies, without cutting them out again.
// "nowrite" leaves the depth of all trees as the depth pass laid it down, 2 that of all cut out things.
// "oneside" casts the shadows of what is built from its front only.
// "coarse" draws near trees one level down, "cards" without coverage by sample.
// "atlas" overrides the side of the shadow map that the frame itself asks for.
// Shaders that bring Tree_LAID colour near trees by it, on the depth that Solid laid without an offset.
const laid = m => !counting && m.program === 'Tree.Tree' && !!programs['Tree.Tree_LAID']
const tune = { hills: 1, oneside: 0, atlas: 0, level: -1, far: 1, sky: 0, casts: 1, solid: 1, strip: 0, tick: 0, lamps: 8, coarse: 0, cards: 0, equal: 0, nowrite: 0 }
const SLICES = 32
// While counting, what it names adds a sixteenth of white for every dot it lights.
let counting = null
function paint(m) {
  if (!counting) return draw(m, m.program)
  const counted = counting.test(m.name) && programs[m.program + '#']
  gl.colorMask(!!counted, !!counted, !!counted, false)
  if (counted) { gl.enable(gl.BLEND); gl.blendFunc(gl.ONE, gl.ONE) }
  draw(m, counted ? m.program + '#' : m.program)
  gl.disable(gl.BLEND); gl.colorMask(true, true, true, true)
}
// "shadows:tree" leaves only the shadows of such things out.
// "solid:tree" leaves out the depth that such things lay down ahead of their colour.
// "colour:part wall" leaves out only the colour of solid things. Their depth
// stays, so nothing that stood behind them comes into the picture and the price.
// "*prop" is whatever has that anywhere in its name.
const named = (m, k) => k[0] === '*' ? m.name.includes(k.slice(1)) : m.name.startsWith(k)
const blank = m => tune.solid && [...skip].some(k => k.startsWith('colour:') && (named(m, k.slice(7)) || m.program.toLowerCase().startsWith(k.slice(7) + '.')) && programs[m.program.replace(/\..*/, '.Solid')])
const bare = m => [...skip].some(k => k.startsWith('solid:') && m.program.toLowerCase().startsWith(k.slice(6) + '.'))
const shadeless = m => [...skip].some(k => k.startsWith('shadows:') && (named(m, k.slice(8)) || m.program.toLowerCase().startsWith(k.slice(8) + '.')))
// "drawn:tree" leaves such things out of the picture. Their shadows stay.
const undrawn = m => [...skip].some(k => k.startsWith('drawn:') && (named(m, k.slice(6)) || m.program.toLowerCase().startsWith(k.slice(6) + '.')))
// "cascade:0" draws nothing into that shadow map.
// "level:0" leaves out the near trees that stand in that build.
const left = m => skip.size > 0 && [...skip].some(k => k === m.pass || m.layout === 'tree' && k === 'level:' + m.name.slice(-1) || named(m, k) || m.program.toLowerCase().startsWith(k + '.'))
function render(cam, index, seconds) {
  current = null; stats = { triangles: 0, calls: 0, cast: 0, trees: 0, treeCalls: 0 }; around(cam)
  const c = scene.cams[cam], F = scene.cams[cam].frames[Math.min(index, c.frames.length - 1)]
  now = { cam, frame: Math.min(index, c.frames.length - 1), pass: 0 }
  view.set(new Float32Array(bin, F.view, 72))
  view.fill(0, 72)
  const lit = new Float32Array(bin, F.view + 288, 1)[0]
  lamps.all = Array.from({ length: lit }, (_, i) => [...new Float32Array(bin, F.view + 304 + 32 * i, 8)])
  frame.set(new Float32Array(bin, F.frame, frame.length))
  levels = F.levels === undefined ? null : new Uint8Array(bin, F.levels)
  if (seconds !== undefined) frame[27] = seconds
  frame[54] = Math.log2(2048 / DW)   // a smaller sky starts with sharper mips
  frame[55] = 2 / (Math.hypot(view[1], view[5], view[9]) * H)   // metres a dot covers at one metre
  const side = tune.atlas || Math.round(1 / view[71])
  if (side !== ATLAS) { ATLAS = side; cascades() }
  view[71] = 1 / ATLAS; tune.tick++
  if (tune.sky && tune.tick % tune.sky === 0) dome.key = null
  put(1, frameBuffer, frame)
  const skyKey = [...frame.slice(0, 24), ...frame.slice(28, 32), ...frame.slice(48, 52)].map(x => x.toFixed(3)).join()
  gl.disable(gl.BLEND); gl.disable(gl.CULL_FACE); gl.frontFace(gl.CW)
  if (dome.key !== skyKey) {
    dome.key = skyKey
    gl.bindFramebuffer(gl.FRAMEBUFFER, dome.fb); gl.viewport(0, 0, DW, DH); gl.disable(gl.DEPTH_TEST)
    const own = textures._LabDome; textures._LabDome = textures.blank
    use('Dome.Dome'); gl.bindVertexArray(null)
    gl.drawArrays(gl.TRIANGLES, 0, 3)
    textures._LabDome = own; current = null
    gl.activeTexture(gl.TEXTURE15); gl.bindTexture(gl.TEXTURE_2D, dome.id); gl.generateMipmap(gl.TEXTURE_2D)
  }
  if (tune.strip) {
    const n = tune.tick % SLICES, own = textures._LabDome; textures._LabDome = textures.blank
    gl.bindFramebuffer(gl.FRAMEBUFFER, dome.next); gl.viewport(0, 0, DW, DH); gl.disable(gl.DEPTH_TEST)
    gl.enable(gl.SCISSOR_TEST); gl.scissor(n * DW / SLICES, 0, DW / SLICES, DH)
    use('Dome.Dome'); gl.bindVertexArray(null); gl.drawArrays(gl.TRIANGLES, 0, 3)
    gl.disable(gl.SCISSOR_TEST); textures._LabDome = own; current = null
    if (n === SLICES - 1) { gl.activeTexture(gl.TEXTURE15); gl.bindTexture(gl.TEXTURE_2D, dome.spare); gl.generateMipmap(gl.TEXTURE_2D) }
  }
  gl.enable(gl.DEPTH_TEST); gl.depthMask(true); gl.depthFunc(gl.LEQUAL)
  // ?sun=1 looks at the world as one of the shadow maps does.
  const sun = +(/sun=(\d)/.exec(location.search)?.[1] ?? 0), V = view.slice(16 * sun, 16 * sun + 16)
  if (!skip.has('shadows')) {
    gl.bindFramebuffer(gl.FRAMEBUFFER, shadow.fb); gl.viewport(0, 0, ATLAS, ATLAS)
    const held = tune.far > 1 && tune.tick % tune.far !== 0
    if (held) { gl.enable(gl.SCISSOR_TEST); gl.scissor(0, 0, ATLAS, ATLAS / 2) }
    gl.clear(gl.DEPTH_BUFFER_BIT); gl.disable(gl.SCISSOR_TEST)
    gl.enable(gl.POLYGON_OFFSET_FILL); gl.polygonOffset(2.5, 1)
    const own = textures._DepthMap; textures._DepthMap = textures.blank
    for (let k = 0; k < (held ? 2 : 3); k++) {
      const M = view.slice(16 * (k + 1), 16 * (k + 2)), half = ATLAS / 2
      gl.viewport(k === 1 ? half : 0, k === 2 ? half : 0, half, half)
      view.set(M, 0); put(0, viewBuffer, view); now.pass = k + 1
      for (const m of meshes) {
        if (skip.has('cascade:' + k) || !m.shadow || m.cascades && !(m.cascades >> k & 1) || !shown(m, cam) || left(m) || shadeless(m) || m.box && !visible(m.box, M, 1)) continue
        m.twosided || !tune.oneside && m.shadow.startsWith('District') ? gl.disable(gl.CULL_FACE) : gl.enable(gl.CULL_FACE)   // as LabyrinthDistrict's ShadowCaster
        for (let n = 0; n < tune.casts; n++) draw(m, m.shadow)
      }
    }
    textures._DepthMap = own; current = null
    stats.cast = stats.triangles
    gl.disable(gl.POLYGON_OFFSET_FILL)
  } else { gl.bindFramebuffer(gl.FRAMEBUFFER, shadow.fb); gl.viewport(0, 0, ATLAS, ATLAS); gl.clear(gl.DEPTH_BUFFER_BIT) }
  view.set(V, 0); put(0, viewBuffer, view); now.pass = sun
  gl.bindFramebuffer(gl.FRAMEBUFFER, main.fb); gl.viewport(0, 0, W, H)
  gl.clearColor(0, 0, 0, 1); gl.clear(gl.COLOR_BUFFER_BIT | gl.DEPTH_BUFFER_BIT)
  if (tune.solid) {
    gl.colorMask(false, false, false, false); gl.enable(gl.POLYGON_OFFSET_FILL); gl.polygonOffset(1, 1)
    // Solid things, then leaves with a depth of their own.
    for (const pass of ['opaque', 'cutout']) for (const m of meshes) {
      const solid = m.program.replace(/\..*/, '.Solid')
      if (m.pass !== pass || skip.has(pass) || !programs[solid] || bare(m) || undrawn(m) || pass === 'cutout' && m.program.startsWith('District') || !shown(m, cam) || left(m) || !visible(m.box, V, .5)) continue
      if (pass === 'cutout' && !(tune.cards && m.layout === 'tree')) gl.enable(gl.SAMPLE_ALPHA_TO_COVERAGE); else gl.disable(gl.SAMPLE_ALPHA_TO_COVERAGE)
      const same = tune.equal && m.layout === 'tree' || laid(m); if (same) gl.polygonOffset(0, 0)
      m.twosided ? gl.disable(gl.CULL_FACE) : gl.enable(gl.CULL_FACE); draw(m, solid)
      if (same) gl.polygonOffset(1, 1)
    }
    gl.disable(gl.SAMPLE_ALPHA_TO_COVERAGE)
    gl.colorMask(true, true, true, true); gl.disable(gl.POLYGON_OFFSET_FILL)
  }
  lamps.stamp = [cam, now.frame, ATLAS, tune.lamps].join(); lamps.bound = null; now.lit = true
  for (const pass of ['opaque', 'cutout']) {
    if (skip.has(pass)) continue
    if (pass === 'cutout') gl.enable(gl.SAMPLE_ALPHA_TO_COVERAGE)
    for (const m of meshes) {
      if (m.pass !== pass || !shown(m, cam) || left(m) || blank(m) || undrawn(m) || m.box && !visible(m.box, V, .5)) continue
      if (tune.cards && pass === 'cutout') m.layout === 'tree' ? gl.disable(gl.SAMPLE_ALPHA_TO_COVERAGE) : gl.enable(gl.SAMPLE_ALPHA_TO_COVERAGE)
      m.twosided ? gl.disable(gl.CULL_FACE) : gl.enable(gl.CULL_FACE)
      const same = tune.equal && m.layout === 'tree' || laid(m)
      if (same) { gl.depthFunc(gl.EQUAL); gl.depthMask(false); gl.disable(gl.SAMPLE_ALPHA_TO_COVERAGE) }
      if (tune.nowrite && (m.layout === 'tree' || m.layout === 'plate' || tune.nowrite > 1 && pass === 'cutout' && programs[m.program.replace(/\..*/, '.Solid')] && !m.program.startsWith('District'))) gl.depthMask(false)
      laid(m) ? draw(m, 'Tree.Tree_LAID') : paint(m)
      gl.depthMask(true)
      if (same) { gl.depthFunc(gl.LEQUAL); gl.depthMask(true); gl.enable(gl.SAMPLE_ALPHA_TO_COVERAGE) }
    }
    gl.disable(gl.SAMPLE_ALPHA_TO_COVERAGE)
  }
  // The sky sits on the far plane.
  now.lit = false
  gl.disable(gl.CULL_FACE); gl.depthMask(false)
  view[67] = 1; view[14] -= 0; put(0, viewBuffer, view)
  if (!counting && !skip.has('sky')) { gl.depthRange(1, 1); draw(meshes.find(m => m.name === 'sky'), 'Sky.Sky'); gl.depthRange(0, 1) }
  view[67] = 0; put(0, viewBuffer, view); now.lit = true; lamps.bound = null
  gl.depthMask(true)
  if (!skip.has('water') && !counting) {
    gl.enable(gl.BLEND); gl.blendFunc(gl.ONE, gl.ONE_MINUS_SRC_ALPHA)
    for (const m of meshes) {
      if (m.pass !== 'water' || !shown(m, cam) || left(m) || undrawn(m) || (m.box && !visible(m.box, V, 1))) continue
      gl.depthMask(m.writes !== false)
      draw(m, m.program)
    }
    gl.depthMask(true); gl.disable(gl.BLEND)
  }
  now.lit = false
  gl.bindFramebuffer(gl.READ_FRAMEBUFFER, main.fb); gl.bindFramebuffer(gl.DRAW_FRAMEBUFFER, main.out)
  // "last" leaves the samples unresolved and the picture where it was.
  if (!skip.has('last')) gl.blitFramebuffer(0, 0, W, H, 0, 0, W, H, gl.COLOR_BUFFER_BIT, gl.NEAREST)
  gl.invalidateFramebuffer(gl.READ_FRAMEBUFFER, [gl.COLOR_ATTACHMENT0, gl.DEPTH_ATTACHMENT])
  if (main.wide !== W) {
    gl.bindFramebuffer(gl.READ_FRAMEBUFFER, main.out); gl.bindFramebuffer(gl.DRAW_FRAMEBUFFER, main.screen)
    gl.blitFramebuffer(0, 0, W, H, 0, 0, main.wide, main.high, gl.COLOR_BUFFER_BIT, gl.LINEAR)
  }
  return stats
}
// Asking stops the browser until its GPU process answers, so not in a timed frame.
function check() { const e = gl.getError(); if (e) fail('GL error ' + e) }

window.look = {
  async load(more = []) {
    scene = JSON.parse(await text('scene/scene.json'))
    bin = await (await fetch('scene/scene.bin')).arrayBuffer()
    const wanted = new Set(['Dome.Dome', 'Sky.Sky', 'Tree.Tree_LAID', ...scene.meshes.flatMap(m => [m.program, m.shadow, m.program.replace(/\..*/, '.Solid')])].filter(Boolean))
    // A second translation of the shaders can be drawn beside the first.
    for (const set of ['', ...more]) {
      const from = 'shaders' + (set && '-' + set), all = sets[set] = {}
      await Promise.all(JSON.parse(await text(from + '/programs.json')).filter(n => wanted.has(n)).map(async n => { all[n] = await program(n, from) }))
    }
    programs = sets['']
    const blank = gl.createTexture(); gl.bindTexture(gl.TEXTURE_2D, blank); gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA8, 1, 1, 0, gl.RGBA, gl.UNSIGNED_BYTE, new Uint8Array(4))
    textures.blank = { target: gl.TEXTURE_2D, id: blank }
    { // Hash12 of every whole cell, for sets that read their noise. Same sums as LabyrinthFrame.hlsl.
      const n = 256, a = new Uint8Array(n * n), fr = v => v - Math.floor(v), id = gl.createTexture()
      for (let y = 0; y < n; y++) for (let x = 0; x < n; x++) {
        let q = [fr(x * .1031), fr(y * .1031), fr(x * .1031)]; const d = q[0] * (q[1] + 33.33) + q[1] * (q[2] + 33.33) + q[2] * (q[0] + 33.33)
        q = q.map(v => v + d); a[y * n + x] = Math.min(255, Math.floor(fr((q[0] + q[1]) * q[2]) * 256))
      }
      gl.bindTexture(gl.TEXTURE_2D, id); gl.pixelStorei(gl.UNPACK_ALIGNMENT, 1); gl.texStorage2D(gl.TEXTURE_2D, 1, gl.R8, n, n); gl.texSubImage2D(gl.TEXTURE_2D, 0, 0, 0, n, n, gl.RED, gl.UNSIGNED_BYTE, a); gl.pixelStorei(gl.UNPACK_ALIGNMENT, 4)
      for (const f of [gl.TEXTURE_MIN_FILTER, gl.TEXTURE_MAG_FILTER]) gl.texParameteri(gl.TEXTURE_2D, f, gl.LINEAR)
      for (const f of [gl.TEXTURE_WRAP_S, gl.TEXTURE_WRAP_T]) gl.texParameteri(gl.TEXTURE_2D, f, gl.REPEAT)
      textures._LabHash = { target: gl.TEXTURE_2D, id }
    }
    scene.textures.forEach(texture); scene.meshes.forEach(mesh); most = Math.max(0, ...scene.meshes.map(m => m.at?.[1] ?? 0)); setup()
    const info = gl.getExtension('WEBGL_debug_renderer_info')
    return { cams: scene.cams.map(c => [c.name, c.frames.length]), gpu: info ? gl.getParameter(info.UNMASKED_RENDERER_WEBGL) : '?', bytes: bin.byteLength, bptc: !!ext.bptc, samples: gl.getParameter(gl.MAX_SAMPLES) }
  },
  size, skip,
  parts(match) { parts = match ? new RegExp(match) : null },
  shot(cam, index, type = 'image/png', quality) {
    const s = render(cam, index); check()
    // Rows arrive bottom first.
    const data = new Uint8Array(W * H * 4), flat = new Uint8ClampedArray(W * H * 4)
    gl.bindFramebuffer(gl.READ_FRAMEBUFFER, main.out); gl.readPixels(0, 0, W, H, gl.RGBA, gl.UNSIGNED_BYTE, data)
    for (let y = 0; y < H; y++) flat.set(data.subarray((H - 1 - y) * W * 4, (H - y) * W * 4), y * W * 4)
    for (let i = 3; i < flat.length; i += 4) flat[i] = 255
    const c = new OffscreenCanvas(W, H); c.getContext('2d').putImageData(new ImageData(flat, W, H), 0, 0)
    return c.convertToBlob({ type, quality }).then(b => b.arrayBuffer()).then(b => { let s2 = ''; const u = new Uint8Array(b); for (let i = 0; i < u.length; i += 32768) s2 += String.fromCharCode.apply(null, u.subarray(i, i + 32768)); return { png: btoa(s2), stats: s } })
  },
  // A whole clip as an H.264 stream, by the encoder the browser brings along.
  async film(cam, rate, bitrate = Math.min(1e8, 14e6 * Math.max(1, W * H * rate / 27648000))) {
    const out = [], n = scene.cams[cam].frames.length; let bad = null
    const encoder = new VideoEncoder({ output: c => { const b = new Uint8Array(c.byteLength); c.copyTo(b); out.push(b) }, error: e => { bad = e } })
    const wish = { codec: W * H * rate > 62668800 ? 'avc1.640034' : 'avc1.640028', width: W, height: H, bitrate, framerate: rate, latencyMode: 'quality', avc: { format: 'annexb' } }
    if (!(await VideoEncoder.isConfigSupported(wish)).supported) fail('No H.264 encoder here')
    encoder.configure(wish)
    // BT.709 in the narrow range, a colour for four pixels: what every player takes.
    const data = new Uint8Array(W * H * 4), flat = new Uint8Array(W * H * 3 / 2), w2 = W / 2
    for (let i = 0; i < n && !bad; i++) {
      render(cam, i); gl.bindFramebuffer(gl.READ_FRAMEBUFFER, main.out); gl.readPixels(0, 0, W, H, gl.RGBA, gl.UNSIGNED_BYTE, data); check()
      for (let y = 0, o = 0; y < H; y++) for (let x = 0, p = (H - 1 - y) * W * 4; x < W; x++, p += 4) flat[o++] = 16.5 + .18259 * data[p] + .61423 * data[p + 1] + .06201 * data[p + 2]
      for (let y = 0, u = W * H, v = u * 5 / 4; y < H; y += 2) for (let x = 0, p = (H - 1 - y) * W * 4, q = p - W * 4; x < w2; x++, p += 8, q += 8) {
        const r = data[p] + data[p + 4] + data[q] + data[q + 4], g = data[p + 1] + data[p + 5] + data[q + 1] + data[q + 5], b = data[p + 2] + data[p + 6] + data[q + 2] + data[q + 6]
        flat[u++] = 128.5 - .02516 * r - .08464 * g + .1098 * b; flat[v++] = 128.5 + .1098 * r - .09973 * g - .01007 * b
      }
      const f = new VideoFrame(flat, { format: 'I420', codedWidth: W, codedHeight: H, colorSpace: { matrix: 'bt709', primaries: 'bt709', transfer: 'bt709', fullRange: false }, timestamp: Math.round(i * 1e6 / rate), duration: Math.round(1e6 / rate) })
      encoder.encode(f, { keyFrame: i % rate === 0 }); f.close()
      while (encoder.encodeQueueSize > 4) await new Promise(r => setTimeout(r, 1))
    }
    await encoder.flush(); encoder.close(); if (bad) fail(String(bad))
    let s = ''; for (const b of out) for (let i = 0; i < b.length; i += 32768) s += String.fromCharCode.apply(null, b.subarray(i, i + 32768))
    return btoa(s)
  },
  // How many times over the dots of what a pattern names are lit, behind what is
  // drawn ahead of them: the mean over the picture, the share of it that has
  // any, and the picture with a sixteenth of white for each.
  async count(cam, pattern) {
    const from = 'shaders', wanted = new Set(scene.meshes.filter(m => new RegExp(pattern).test(m.name) && programs[m.program]).map(m => m.program))
    for (const n of wanted) programs[n + '#'] ??= await program(n, from, (t, type) => type === gl.FRAGMENT_SHADER ? t.replace(/}\s*$/, '_entryPointOutput.rgb = vec3(.0625); }') : t)
    counting = new RegExp(pattern)
    try {
      const got = await this.shot(cam, 0), d = new Uint8Array(W * H * 4); let sum = 0, any = 0; const deep = new Uint32Array(17)
      gl.bindFramebuffer(gl.READ_FRAMEBUFFER, main.out); gl.readPixels(0, 0, W, H, gl.RGBA, gl.UNSIGNED_BYTE, d)
      for (let i = 0; i < d.length; i += 4) { const v = d[i] / 255, n = 16 * (v <= .04045 ? v / 12.92 : ((v + .055) / 1.055) ** 2.4); sum += n; if (n > .05) any++; deep[Math.round(n)]++ }
      return { png: got.png, mean: sum / (W * H), share: any / (W * H), deep: [...deep].map(x => x / (W * H)) }
    } finally { counting = null }
  },
  // How far apart two ways of drawing a view are, in steps of 255, and both of
  // them side by side where they differ most.
  async apart(cam, one, two) {
    const full = SAMPLES, take = to => { look.tune({ ...to, strip: 0 }); size(W, H, to.samples ?? full); render(cam, 0); const d = new Uint8Array(W * H * 4); gl.bindFramebuffer(gl.READ_FRAMEBUFFER, main.out); gl.readPixels(0, 0, W, H, gl.RGBA, gl.UNSIGNED_BYTE, d); return d }
    const a = take(one), b = take(two), count = new Uint32Array(256)
    const cw = Math.min(W, 640), ch = Math.min(H, 480), cell = 80, across = Math.ceil(W / cell), sums = new Float64Array(across * Math.ceil(H / cell))
    let sum = 0, signed = 0
    for (let i = 0; i < a.length; i += 4) { let most = 0; for (let k = 0; k < 3; k++) { const e = b[i + k] - a[i + k]; signed += e; sum += Math.abs(e); most = Math.max(most, Math.abs(e)) } count[most]++; sums[Math.floor((i >> 2) / W / cell) * across + Math.floor((i >> 2) % W / cell)] += most }
    size(W, H, full)
    const worst = sums.indexOf(Math.max(...sums)), x0 = Math.max(0, Math.min(W - cw, (worst % across + .5) * cell - cw / 2 | 0)), y0 = Math.max(0, Math.min(H - ch, (Math.floor(worst / across) + .5) * cell - ch / 2 | 0))
    const c = new OffscreenCanvas(cw * 2 + 8, ch), crop = new Uint8ClampedArray((cw * 2 + 8) * ch * 4).fill(255)
    for (const [n, d] of [a, b].entries()) for (let y = 0; y < ch; y++) crop.set(d.subarray(((y0 + ch - 1 - y) * W + x0) * 4, ((y0 + ch - 1 - y) * W + x0 + cw) * 4), (y * (cw * 2 + 8) + n * (cw + 8)) * 4)
    for (let i = 3; i < crop.length; i += 4) crop[i] = 255
    c.getContext('2d').putImageData(new ImageData(crop, cw * 2 + 8, ch), 0, 0)
    const u = new Uint8Array(await (await c.convertToBlob({ type: 'image/png' })).arrayBuffer()); let png = ''; for (let i = 0; i < u.length; i += 32768) png += String.fromCharCode.apply(null, u.subarray(i, i + 32768))
    const at = q => { let n = 0; for (let i = 0; i < 256; i++) { n += count[i]; if (n >= q * W * H) return i } }
    return { png: btoa(png), mean: sum / (W * H * 3), shift: signed / (W * H * 3), p95: at(.95), p99: at(.99), most: at(1), over8: count.slice(9).reduce((x, y) => x + y, 0) / (W * H) }
  },
  tune(to = {}) {
    const wide = to.dome ?? 2048
    if (wide !== DW) { DW = wide; DH = wide * 3 / 8; sky() }
    chosen = to.set ?? ''; programs = sets[chosen] ?? fail('No shaders ' + chosen); current = null
    tune.hills = to.hills ?? 1; tune.oneside = to.oneside ?? 0; tune.atlas = to.atlas ?? 0; tune.level = to.level ?? -1; tune.far = to.far ?? 1; tune.sky = to.sky ?? 0; tune.casts = to.casts ?? 1; tune.solid = to.solid ?? 1; tune.strip = to.strip ?? 1; tune.lamps = to.lamps ?? 8; tune.coarse = to.coarse ?? 0; tune.cards = to.cards ?? 0; tune.equal = to.equal ?? 0; tune.nowrite = to.nowrite ?? 0; tune.tick = 0
    if (ext.aniso) for (const t of Object.values(textures)) if (t.aniso) {
      const want = Math.min(t.aniso, to.aniso ?? 16)
      if (t.now !== want) { t.now = want; gl.activeTexture(gl.TEXTURE15); gl.bindTexture(t.target, t.id); gl.texParameterf(t.target, ext.aniso.TEXTURE_MAX_ANISOTROPY_EXT, want) }
    }
    // {"scan":512} leaves out the widest level of the scanned materials.
    for (const k of ['_LabSkin', '_LabGrain']) { const t = textures[k], at = Math.round(Math.log2(1024 / (to.scan ?? 1024))); if (t && (t.base ?? 0) !== at) { t.base = at; gl.activeTexture(gl.TEXTURE15); gl.bindTexture(t.target, t.id); gl.texParameteri(t.target, gl.TEXTURE_BASE_LEVEL, at) } }
    skip.clear(); for (const k of to.without ?? []) skip.add(k)
  },
  // Two frames in flight, the way a game loop runs. Each frame gives the time
  // since the one before it finished and the time spent handing it over. The
  // GPU's own clock needs a frame to itself, since a frame that waits behind
  // another counts the wait, so a few more are drawn one by one for it.
  async time(cam, frames, warm = 20) {
    const paced = await look.run(cam, frames, warm, 2)
    return { ...paced, gpu: ext.timer ? (await look.run(cam, Math.min(40, frames), 4, 1)).gpu : [null, null, null] }
  },
  // The way a game shows it: one frame every sixtieth of a second for a while,
  // so the machine settles at the clock and heat it would play at. Gives the
  // frames that missed their slot in each third of the run. The GPU's own time
  // is no measure here: with time to spare the chip slows its clock, and two
  // frames in work are timed on top of each other.
  async hold(cam, seconds, flight = 2, rate = 60) {
    const T = ext.timer ?? fail('No GPU clock'), channel = new MessageChannel(), rest = () => new Promise(r => { channel.port1.onmessage = r; channel.port2.postMessage(0) })
    const open = [], all = [], slot = 1000 / rate, from = performance.now()
    let late = 0, drawn = 0; const missed = [0, 0, 0], settle = rate / 2   // half a second to start in
    const read = () => { while (open.length && gl.getQueryParameter(open[0].q, gl.QUERY_RESULT_AVAILABLE)) { const f = open.shift(); if (!gl.getParameter(T.GPU_DISJOINT_EXT)) all.push([f.at, gl.getQueryParameter(f.q, gl.QUERY_RESULT) / 1e6]); gl.deleteQuery(f.q) } }
    for (let i = 0; i < seconds * rate; i++) {
      while (performance.now() - from < i * slot) { read(); await rest() }
      // The browser keeps two frames in work. When both are still there as the
      // next one is due, the picture stays on screen for another slot. With one
      // alone even an easy view misses: word that it is done comes some ms late.
      read()
      if (open.length >= flight) { if (i >= settle) { late++; missed[Math.floor(3 * i / (seconds * rate))]++ } continue }
      const q = gl.createQuery(); gl.beginQuery(T.TIME_ELAPSED_EXT, q)
      render(cam, i % scene.cams[cam].frames.length, 100 + i / rate); drawn++
      gl.endQuery(T.TIME_ELAPSED_EXT); gl.flush(); open.push({ q, at: i / rate })
    }
    for (let k = 0; k < 400 && open.length; k++) { read(); await rest() }
    check()
    return { late, missed, drawn, flight, frames: seconds * rate - settle, took: (performance.now() - from) / 1000, thirds: [0, 1, 2].map(k => {
      const a = all.filter(x => x[0] >= k * seconds / 3 && x[0] < (k + 1) * seconds / 3).map(x => x[1]).sort((x, y) => x - y), at = q => a[Math.min(a.length - 1, Math.floor(q * a.length))]
      return [at(.5), at(.95), at(.99)] }) }
  },
  // What a new shadow map costs the frame it comes in, the way a low sun asks
  // for one: the size changes every so many frames, each time in a new texture.
  async swap(cam, sides, times = 12, every = 24) {
    const channel = new MessageChannel(), rest = () => new Promise(r => { channel.port1.onmessage = r; channel.port2.postMessage(0) }), waiting = [], spans = []
    let last
    const finish = async () => { const f = waiting.shift(); while (gl.getSyncParameter(f.sync, gl.SYNC_STATUS) !== gl.SIGNALED) await rest(); const at = performance.now(); gl.deleteSync(f.sync); spans.push({ i: f.i, cpu: f.cpu, span: at - last }); last = at }
    for (let i = 0; i < (times + 1) * every; i++) {
      tune.atlas = sides[Math.floor(i / every) % sides.length]
      const t = performance.now(); render(cam, 0, 100 + i / 60)
      const sync = gl.fenceSync(gl.SYNC_GPU_COMMANDS_COMPLETE, 0); gl.flush(); waiting.push({ i, sync, cpu: performance.now() - t })
      if (waiting.length >= 2) await finish()
    }
    while (waiting.length) await finish()
    check(); tune.atlas = 0
    const mid = a => [...a].sort((x, y) => x - y)[a.length >> 1], kept = spans.filter(s => s.i >= every)
    return sides.map((side, n) => {
      const mine = kept.filter(s => Math.floor(s.i / every) % sides.length === n), of = (k, what) => mine.filter(s => k(s.i % every)).map(s => s[what])
      return { side, steady: mid(of(k => k > 4, 'span')), steadyCpu: mid(of(k => k > 4, 'cpu')), first: of(k => k === 0, 'span'), next: of(k => k === 1, 'span'), cpu: of(k => k === 0, 'cpu') }
    })
  },
  async run(cam, frames, warm, flight) {
    const channel = new MessageChannel(), rest = () => new Promise(r => { channel.port1.onmessage = r; channel.port2.postMessage(0) })
    const T = flight === 1 && ext.timer, waiting = [], spans = [], cpu = [], gpu = []
    let s, last, triangles = 0, cast = 0, calls = 0, disjoint = 0
    const finish = async () => {
      const f = waiting[0]
      while (gl.getSyncParameter(f.sync, gl.SYNC_STATUS) !== gl.SIGNALED) await rest()
      const now = performance.now()
      gl.deleteSync(f.sync); waiting.shift()
      if (f.i >= warm) { spans.push(now - last); cpu.push(f.cpu) }
      last = now
      if (f.query) late.push(f)
      while (late.length && gl.getQueryParameter(late[0].query, gl.QUERY_RESULT_AVAILABLE)) read()
    }
    const late = [], read = () => {
      const f = late.shift(), bad = gl.getParameter(T.GPU_DISJOINT_EXT)
      if (bad) disjoint++; else if (f.i >= warm) gpu.push(gl.getQueryParameter(f.query, gl.QUERY_RESULT) / 1e6)
      gl.deleteQuery(f.query)
    }
    for (let i = 0; i < frames + warm; i++) {
      const query = T ? gl.createQuery() : null, t = performance.now()
      if (query) gl.beginQuery(T.TIME_ELAPSED_EXT, query)
      s = render(cam, i % scene.cams[cam].frames.length, 100 + i / 60)
      if (query) gl.endQuery(T.TIME_ELAPSED_EXT)
      const sync = gl.fenceSync(gl.SYNC_GPU_COMMANDS_COMPLETE, 0)
      gl.flush()
      waiting.push({ i, query, sync, cpu: performance.now() - t })
      if (i >= warm) { triangles += s.triangles; cast += s.cast; calls += s.calls }
      if (waiting.length >= flight) await finish()
    }
    while (waiting.length) await finish()
    check()
    for (let k = 0; k < 200 && late.length; k++) { await rest(); if (gl.getQueryParameter(late[0].query, gl.QUERY_RESULT_AVAILABLE)) read() }
    const at = (a, q) => a.length ? a[Math.min(a.length - 1, Math.floor(q * a.length))] : null
    const three = a => { a = [...a].sort((x, y) => x - y); return [at(a, .5), at(a, .95), at(a, .99)] }
    return { frame: three(spans), cpu: three(cpu), gpu: three(gpu), spans, quick: at([...spans].sort((x, y) => x - y), .2), over: spans.filter(x => x > 16.67).length, frames: spans.length, disjoint,
      triangles: Math.round(triangles / frames), cast: Math.round(cast / frames), calls: Math.round(calls / frames) }
  }
}
window.ready = true

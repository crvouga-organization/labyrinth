#!/usr/bin/env python3
"""Reduces MakeHuman's CC0 base body to the one small file the game uses.

    python3 -B tools/people/reduce.py MAKEHUMAN_CHECKOUT OUTPUT

See README.md for the source, its licence and the layout of the file.
"""
import hashlib, os, struct, sys, time, zlib
from multiprocessing import get_context
import numpy as np
from scipy import sparse
from scipy.spatial import cKDTree
from builds import BODY, Builds
from drape import swing
from garments import garments
from heads import Head, hats, heads
from pieces import SLOT, clip
from raw import BONE, BONES, FACE, Raw, collapse, fan, library, light, normals
from skin import skin

UNIT = 24000.           # positions, in shares of stature
WOVEN = 2048.           # cloth coordinates, in shares of stature
JOB = {}


def marks(raw):
    """The point each bone turns about, then a few more the game asks for."""
    j = lambda n: (lambda p: raw.joint(p, n))
    half = lambda a, b, f=.5: (lambda p: raw.joint(p, a) * (1 - f) + raw.joint(p, b) * f)
    on = lambda n, d: (lambda p: raw.joint(p, n) + np.array(d))
    at = {'pelvis': j('pelvis'), 'waist': j('spine-3'), 'chest': j('spine-2'), 'neck': j('neck'), 'head': j('head'), 'jaw': j('jaw'),
          'cape': half('neck', 'spine-1', .4), 'tail': half('head', 'neck', .3)}
    for s in 'LR':
        l = s.lower() + '-'
        at.update({f'eye.{s}': j(l + 'eye'), f'lid.{s}': j(l + 'eye'), f'brow.{s}': on(l + 'eye', (.0025, .0125, .0140)), f'lip.{s}': on('mouth', (.0195 if s == 'L' else -.0195, -.0190, .0510)), f'clav.{s}': j(l + 'clavicle'), f'arm.{s}': j(l + 'shoulder'), f'fore.{s}': j(l + 'elbow'),
                   f'twist.{s}': half(l + 'elbow', l + 'hand'), f'hand.{s}': j(l + 'hand'), f'thigh.{s}': j(l + 'upper-leg'), f'shin.{s}': j(l + 'knee'),
                   f'foot.{s}': j(l + 'ankle'), f'toe.{s}': j(l + 'foot-1')})
        for f in range(1, 6):
            for k in range(1, 4): at[f'f{f}{k}.{s}'] = j(f'{l}finger-{f}-{k}' if f > 1 else f'{l}finger-1-{k}')
    names = list(BONES)
    more = {'crown': lambda p: p[TOP], 'mouth': j('mouth')}
    for s in 'LR':
        l = s.lower() + '-'
        for f in range(1, 6): more[f'tip{f}.{s}'] = j(f'{l}finger-{f}-4')
        more[f'ball.{s}'] = j(l + 'foot-1'); more[f'toes.{s}'] = j(l + 'foot-2')
    TOP = int(np.argmax(raw.points[:13380, 1]))
    return names + list(more), [at[n] for n in names] + list(more.values())


def four(w):
    """The four strongest bones, in 255ths that add up exactly."""
    order = np.argsort(-w, 1, kind='stable')[:, :4]
    v = np.take_along_axis(w, order, 1); v[v < .02] = 0
    v = v / v.sum(1, keepdims=True) * 255
    b = np.floor(v).astype(int)
    lack = 255 - b.sum(1)
    for i in np.nonzero(lack)[0]:
        for k in np.argsort(-(v[i] - b[i]), kind='stable')[:lack[i]]: b[i, k] += 1
    order[b == 0] = 0
    return order.astype(np.uint8), b.astype(np.uint8)


def around(at, tris, n, fine, own, area):
    """For every kept corner the share each fine one has in the cloth it stands for.

    A few corners carry a whole sleeve. Read at a point, one of them takes the
    slope of a single wrinkle and lays it over a hand's breadth of cloth.
    """
    e = np.vstack([tris[:, [0, 1]], tris[:, [1, 2]], tris[:, [2, 0]]])
    long, count = np.zeros(len(at)), np.zeros(len(at))
    d = np.linalg.norm(at[e[:, 0]] - at[e[:, 1]], axis=1)
    for k in (0, 1): np.add.at(long, e[:, k], d); np.add.at(count, e[:, k], 1)
    reach = .45 * long / np.maximum(1, count)
    r, c, v = [], [], []
    for i, near in enumerate(cKDTree(fine).query_ball_point(at, 2 * reach + 1e-6)):
        near = np.array(near, int)
        w = np.exp(-(np.linalg.norm(fine[near] - at[i], axis=1) / max(reach[i], 1e-5)) ** 2) * np.clip(own[near] @ n[i], 0, 1) ** 2 * area[near]
        r += [i] * len(near); c += near.tolist(); v += (w / max(w.sum(), 1e-12)).tolist()
    return sparse.csr_matrix((v, (r, c)), (len(at), len(fine)))


def poses(raw, mean):
    """Arms down and arms forward, so that what is left of an armpit is what an armpit needs."""
    out = []
    for way in ([.07, -.99, .02], [.12, -.25, .95]):
        turns = []
        for s, side in (('L', 1), ('R', -1)):
            at, elbow = raw.joint(mean, s.lower() + '-shoulder'), raw.joint(mean, s.lower() + '-elbow')
            limb = [i for b, i in BONE.items() if b.endswith('.' + s) and (b.split('.')[0] in ('arm', 'fore', 'twist', 'hand') or b[0] == 'f' and b[1].isdigit())]
            turns.append((limb, at, swing(elbow - at, np.array(way) * [side, 1, 1])))
        out.append(lambda w, x, turns=turns: x + sum(w[:, limb].sum(1)[:, None] * ((x - at) @ (r.T - np.eye(3))) for limb, at, r in turns))
    return out


def reduce(i):
    p, b, lib, body, others = (JOB[k] for k in ('pieces', 'builds', 'lib', 'body', 'others'))
    p = p[i]
    mean = b.mean
    full = p.make(mean)
    states = np.stack([full] + [p.make(o) for o in others] + [moved(p.w, full) for moved in JOB['poses']])
    fine = lambda q, v: p.fine(q) if hasattr(p, 'fine') else normals(v, p.tris)
    levels, t = [], p.tris
    for budget in p.budget:
        t = collapse(lib, states, t, budget, weight=p.heavy, lock=p.locks) if budget and len(t) > budget else (t if budget else t[:0])
        levels.append(t)
    used = np.unique(levels[0]); back = np.full(len(full), -1); back[used] = np.arange(len(used))
    levels = [back[l] for l in levels]
    n = fine(mean, full)
    aged = mean + b.deltas[b.names.index('old')]
    a = p.make(aged)
    old = fine(aged, a)
    # What hangs on a body is lit by the cloth about a corner, not by the thread under it.
    cloth = hasattr(p, 'outer') and p.outer
    lit = used
    if cloth:
        face = p.tris[(p.tris < cloth).all(1)]
        area = np.zeros(cloth); big = np.linalg.norm(np.cross(full[face[:, 1]] - full[face[:, 0]], full[face[:, 2]] - full[face[:, 0]]), axis=1)
        for k in range(3): np.add.at(area, face[:, k], big)
        out_ = np.flatnonzero(used < cloth)
        share = around(full[used], levels[0], n[used], full[:cloth], n[:cloth], area)[out_]
        lit = np.arange(len(full))
    # Ambient light: the bare body and the piece itself, but not the skin right under it.
    v = np.vstack([mean[:13380], full]); f = np.vstack([body, p.tris + 13380])
    shade = np.ones(len(lit)) if p.name[:3] in ('eye', 'las') else light(lib, v, f, full[lit], n[lit], rays=128 if lit is used else 64, reach=.22, lift=.0012 if p.name.startswith('skin') else .002)
    whole_n, whole_old, n, old = n, old, n[used], old[used]
    if cloth:
        whole = shade[used]; whole[out_] = share @ shade[:cloth]; shade = whole
        for v, w in ((n, whole_n), (old, whole_old)):
            v[out_] = share @ w[:cloth]
            v /= np.linalg.norm(v, axis=1, keepdims=True)
    out = dict(name=p.name, levels=levels, at=full[used], uv=p.uv[used], slot=p.slot[used], kind=p.kind[used])
    out['bones'], out['weights'] = four(p.w[used])
    out['tone'] = p.tone[used] * (.30 + .70 * np.clip(shade, 0, 1) ** .9)
    out['flush'] = p.flush[used] if hasattr(p, 'flush') else np.zeros(len(used))
    out['shave'] = p.shave[used] if hasattr(p, 'shave') else np.zeros(len(used))
    coarse = normals(full[used], levels[0])
    out['detail'] = n - coarse
    out['worn'] = old - normals(a[used], levels[0])
    out['morphs'] = {}
    for m, d in enumerate(b.deltas):
        if m >= b.body_count and p.w[:, HEADED].sum(1).max() < .5: continue
        d = p.make(mean + d)[used] - full[used]
        if np.abs(d).max() > .00025: out['morphs'][m] = d
    return out


HEADED = [BONE['neck'], BONE['head']] + FACE


def pack(names, base, moved, builds, pieces):
    flip = np.array([-1, 1, 1])         # the game's left is -x
    out = bytearray(b'LABFIG01')
    s16 = lambda v, u=UNIT: np.clip(np.rint(np.asarray(v) * u), -32767, 32767).astype('<i2').tobytes()
    s8 = lambda v: np.clip(np.rint(np.asarray(v) * 100), -127, 127).astype(np.int8).tobytes()
    u8 = lambda v: np.clip(np.rint(np.asarray(v) * 255), 0, 255).astype(np.uint8).tobytes()
    text = lambda s: bytes([len(s)]) + s.encode()
    out += struct.pack('<5H', len(BONES), len(names), len(builds.names), builds.body_count, len(pieces))
    for n in names + builds.names: out += text(n)
    out += s16(base * flip)
    for m in moved: out += s16(m * flip)
    for p in pieces:
        n = len(p['at'])
        out += text(p['name']) + struct.pack('<4H', n, *(len(l) for l in p['levels']))
        out += s16(p['at'] * flip) + s8(p['detail'] * flip) + s8(p['worn'] * flip) + s16(p['uv'], WOVEN)
        out += p['slot'].tobytes() + p['kind'].tobytes() + u8(p['tone'] / 1.6) + u8(np.where(np.isin(p['slot'], (SLOT['skin'], SLOT['hair'])), p['flush'], 0)) + u8(p['shave'])
        out += p['bones'].tobytes() + p['weights'].tobytes()
        for l in p['levels']: out += l[:, [0, 2, 1]].astype('<u2').tobytes()
        out += bytes([len(p['morphs'])])
        for m, d in p['morphs'].items():
            unit = float(np.abs(d).max() / 127)
            out += bytes([m]) + struct.pack('<f', unit) + np.rint(d * flip / unit).astype(np.int8).tobytes()
    return bytes(out)


def main(source, target):
    start = time.time()
    raw = Raw(source); b = Builds(raw); lib = library()
    k = Head(raw, b, lib)
    pieces = skin(k) + heads(k) + hats(k) + garments(k)
    others = [b.mix(male=1, strong=.6), b.mix(male=-1, heavy=.8), b.mix(old=1), b.mix(thin=1), b.mix(child=1)]
    JOB.update(poses=poses(raw, b.mean), pieces=pieces, builds=b, lib=lib, body=fan(raw.quads('body')), others=others)
    names, find = marks(raw)
    base = np.array([f(b.mean) for f in find])
    moved = [np.array([f(b.mean + d) for f in find]) - base for d in b.deltas]
    with get_context('fork').Pool(min(6, os.cpu_count())) as pool: done = pool.map(reduce, range(len(pieces)), chunksize=1)
    data = pack(names, base, moved, b, done)
    with open(target, 'wb') as f: f.write(data)
    for p in done: print(f"{p['name']:16}{len(p['at']):6} points {'/'.join(str(len(l)) for l in p['levels']):>14} faces {len(p['morphs']):3} morphs")
    print(len(data), 'bytes,', len(zlib.compress(data, 9)), 'packed,', hashlib.sha256(data).hexdigest(), round(time.time() - start, 1), 's')


if __name__ == '__main__':
    if len(sys.argv) != 3: sys.exit(__doc__)
    main(*sys.argv[1:])

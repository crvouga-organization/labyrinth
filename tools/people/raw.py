"""Reads the parts of MakeHuman's CC0 asset folder that reduce.py needs."""
import ctypes, json, subprocess, tempfile
from pathlib import Path
import numpy as np

HERE = Path(__file__).resolve().parent
BONES = ['pelvis', 'waist', 'chest', 'neck', 'head', 'jaw', 'eye.L', 'eye.R', 'lid.L', 'lid.R', 'brow.L', 'brow.R', 'lip.L', 'lip.R']
for s in 'LR':
    BONES += [b + '.' + s for b in ('clav', 'arm', 'fore', 'twist', 'hand')]
for s in 'LR':
    BONES += [b + '.' + s for b in ('thigh', 'shin', 'foot', 'toe')]
BONES += ['cape', 'tail']
for s in 'LR':
    BONES += [f'f{f}{k}.{s}' for f in range(1, 6) for k in range(1, 4)]
BONE = {b: i for i, b in enumerate(BONES)}
BODY = slice(0, 13380)
# What moves in a face. All of it rides on the head.
FACE = [BONE[b] for b in ('jaw', 'eye.L', 'eye.R', 'lid.L', 'lid.R', 'brow.L', 'brow.R', 'lip.L', 'lip.R')]


def bone_for(name):
    base, _, side = name.partition('.')
    side = '.' + side if side else ''
    if base.startswith(('root', 'pelvis', 'spine05')): return 'pelvis'
    if base in ('spine04', 'spine03'): return 'waist'
    if base in ('spine02', 'spine01', 'breast'): return 'chest'
    if base.startswith('neck'): return 'neck'
    if base in ('jaw', 'special04', 'oris01', 'oris02', 'oris06', 'oris07') and not (base == 'oris06' and not side): return 'jaw'
    if base.startswith('tongue'): return 'jaw'
    if base == 'eye': return 'eye' + side
    if base == 'orbicularis03': return 'lid' + side
    if base in ('clavicle', 'shoulder01'): return 'clav' + side
    if base.startswith('upperarm'): return 'arm' + side
    if base == 'lowerarm01': return 'fore' + side
    if base == 'lowerarm02': return 'twist' + side
    if base == 'wrist' or base.startswith('metacarpal'): return 'hand' + side
    if base.startswith('finger'): return f'f{base[6]}{base[8]}' + side
    if base.startswith('upperleg'): return 'thigh' + side
    if base.startswith('lowerleg'): return 'shin' + side
    if base == 'foot': return 'foot' + side
    if base.startswith('toe'): return 'toe' + side
    return 'head'


class Raw:
    def __init__(self, folder):
        self.data = Path(folder) / 'makehuman/data'
        v, vt, self.groups, g = [], [], {}, None
        for line in open(self.data / '3dobjs/base.obj'):
            a = line.split()
            if not a: continue
            if a[0] == 'v': v.append([float(x) for x in a[1:4]])
            elif a[0] == 'vt': vt.append([float(x) for x in a[1:3]])
            elif a[0] == 'g': g = self.groups.setdefault(a[1], [])
            elif a[0] == 'f': g.append([tuple(int(y) - 1 if y else -1 for y in (x + '/').split('/')[:2]) for x in a[1:]])
        self.points, self.uvs, self.cache = np.array(v), np.array(vt), {}
        raw = json.load(open(self.data / 'rigs/default_weights.mhw'))['weights']
        self.weights = np.zeros((len(v), len(BONES)))
        for name, rows in raw.items():
            for i, w in rows: self.weights[int(i), BONE[bone_for(name)]] += w
        self.weights /= self.weights.sum(1, keepdims=True)

    def target(self, name):
        if name not in self.cache:
            d = np.zeros_like(self.points)
            for line in open(self.data / 'targets' / (name + '.target')):
                if line[0] == '#' or not line.strip(): continue
                a = line.split()
                d[int(a[0])] = [float(x) for x in a[1:4]]
            self.cache[name] = d
        return self.cache[name]

    def express(self, mean):
        """Hands the skin about the brows and the corners of the mouth to bones of its own."""
        x, y, z = mean[BODY].T
        front = np.clip((z - .055) / .015, 0, 1)
        for s, side in (('L', 1), ('R', -1)):
            over = y - .9445
            brow = np.exp(-((x * side - .0205) / .0178) ** 4 - (over / np.where(over > 0, .0135, .0065)) ** 2)
            # Both lips go with a corner alike, or every smile would part them.
            lip = .9 * np.exp(-((x * side - .0205) / .0130) ** 2 - ((y - .8895) / .0145) ** 4)
            for name, w in (('brow.', brow), ('lip.', lip)):
                w = np.where(w * front > .03, w * front, 0)[:, None]
                self.weights[BODY] *= 1 - w
                self.weights[BODY, BONE[name + s]] += w[:, 0]

    def quads(self, group):
        return np.array([[c[0] for c in q] for q in self.groups[group]])

    def joint(self, points, name):
        i = sorted({c[0] for q in self.groups['joint-' + name] for c in q})
        return points[..., i, :].mean(-2)


def library():
    out = Path(tempfile.gettempdir()) / 'labyrinth-sculpt'
    out.mkdir(exist_ok=True)
    so = out / 'sculpt.so'
    subprocess.run(['cc', '-O2', '-shared', '-fPIC', '-o', so, HERE / 'sculpt.c', '-lm'], check=True)
    return ctypes.CDLL(str(so))


def fan(quads):
    return np.vstack([quads[:, [0, 1, 2]], quads[:, [0, 2, 3]]])


def normals(p, t):
    a, b, c = p[t[:, 0]], p[t[:, 1]], p[t[:, 2]]
    f = np.cross(b - a, c - a)
    n = np.zeros_like(p)
    for i in range(3): np.add.at(n, t[:, i], f)
    return n / np.maximum(1e-15, np.linalg.norm(n, axis=1, keepdims=True))


def collapse(lib, builds, t, target, weight=None, lock=None):
    builds = np.ascontiguousarray(builds, dtype=np.float64)
    n = builds.shape[1]
    t = np.ascontiguousarray(t, dtype=np.int32).copy()
    weight = np.ones(n) if weight is None else np.asarray(weight, np.float64).copy()
    lock = np.zeros(n, np.uint8) if lock is None else np.asarray(lock, np.uint8).copy()
    left = lib.collapse(builds.ctypes.data_as(ctypes.c_void_p), builds.shape[0], n, t.ctypes.data_as(ctypes.c_void_p), len(t),
                        weight.ctypes.data_as(ctypes.c_void_p), lock.ctypes.data_as(ctypes.c_void_p), int(target))
    return t[:left].copy()


def light(lib, v, f, p, n, rays=96, reach=.35, lift=.0012):
    v, p, n = (np.ascontiguousarray(x, np.float32) for x in (v, p, n))
    f = np.ascontiguousarray(f, np.int32)
    out = np.zeros(len(p), np.float32)
    lib.light(*(x.ctypes.data_as(ctypes.c_void_p) for x in (v, f)), len(f), p.ctypes.data_as(ctypes.c_void_p),
              n.ctypes.data_as(ctypes.c_void_p), len(p), rays, ctypes.c_float(reach), ctypes.c_float(lift), out.ctypes.data_as(ctypes.c_void_p))
    return out

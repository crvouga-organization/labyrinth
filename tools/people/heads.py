"""Eyes, brows, hair, beards, hats, straps and bags."""
import numpy as np
from raw import BONE, fan, normals
from pieces import KIND, SLOT, Piece, Tailor, bump, clip, ease, grid, turned

TAU = 2 * np.pi


class Head(Tailor):
    def __init__(self, raw, builds, lib):
        super().__init__(raw, builds, lib)
        from scipy import sparse
        q = raw.quads('body')
        w = raw.weights
        top = w[:, [BONE[b] for b in ('head', 'jaw', 'neck', 'lid.L', 'lid.R')]].sum(1)
        q = q[(top[q] > .5).all(1) & (builds.mean[q, 1] > .82).all(1)]
        ids = np.unique(q); back = np.full(len(raw.points), -1); back[ids] = np.arange(len(ids))
        self.hsub, self.hquads = self.divide(sparse.csr_matrix((np.ones(len(ids)), (np.arange(len(ids)), ids)), (len(ids), len(raw.points))), back[q])
        self.htris = fan(self.hquads)
        self.hp = self.hsub @ builds.mean
        self.hw = self.hsub @ w
        self.hsoft = self.umbrella(self.hquads, len(self.hp), .7)
        ear = np.linalg.norm(raw.target('ears/l-ear-wing-incr') + raw.target('ears/r-ear-wing-incr'), axis=1)
        self.ear = self.hsub @ np.clip(ear / ear.max() * 4, 0, 1)
        self.c = np.array([0, .937, .018])
        lip = np.linalg.norm(raw.target('mouth/mouth-upperlip-volume-incr'), axis=1)
        self.lip = np.flatnonzero(lip > .5 * lip.max())
        d = self.hp - self.c
        self.az = np.arctan2(d[:, 0], d[:, 2])
        self.el = np.arcsin(d[:, 1] / np.linalg.norm(d, axis=1))

    def hair_line(self, az, front=.9735, temple=.9605, ear=.930, nape=.882):
        from scipy.interpolate import PchipInterpolator
        a = np.abs(az)
        return PchipInterpolator([0, .45, .80, 1.05, 1.28, 1.50, 1.85, 2.25, np.pi], [front, front - .003, temple, ear + .010, ear - .012, ear + .010, ear - .012, nape + .012, nape])(a)

    def cap(self, name, field, thick, budget, smooth=3, slot=SLOT['hair'], kind=KIND['hair'], tone=1., hem=.003, uv=None, rim=None):
        """A layer over the head, thin at its edge. `rim` says where skin shows between the hairs."""
        t, cut = clip(self.htris, field)
        t, edge = turned(t, cut.shape[0])
        thick = np.broadcast_to(thick, len(self.hp))

        def make(p):
            s = self.hsub @ p
            for _ in range(smooth): s = self.hsoft @ s
            n = normals(s, self.htris)
            c = p[self.raw.groups['joint-head'][0][0][0]]
            o, m = cut @ (s + n * thick[:, None]), cut @ n
            return np.vstack([o, o[edge] - m[edge] * hem])
        cat = lambda v: np.concatenate([v, v[edge]])
        if uv is None: uv = np.stack([np.abs(self.az) * .075, self.hp[:, 1]], 1)
        shade = cut @ np.broadcast_to(tone, len(self.hp)).astype(float)
        lock = np.zeros(cut.shape[0] + len(edge), np.uint8); lock[edge] = 1; lock[cut.shape[0]:] = 1
        w = cut @ self.hw
        if slot == SLOT['hair'] and 'beard' not in name and 'brow' not in name:
            w = w.copy(); w[:, BONE['head']] += w[:, [BONE['lid.L'], BONE['lid.R'], BONE['jaw']]].sum(1); w[:, [BONE['lid.L'], BONE['lid.R'], BONE['jaw']]] = 0
        piece = Piece(name, make, t, cat(w), slot, kind, cat(cut @ uv), budget, np.concatenate([shade, shade[edge] * .6]), locks=lock)
        # Where hair begins it lies on the skin, and is lit as the skin is.
        def fine(p):
            v, bare = make(p), cut @ normals(self.hsub @ p, self.htris)
            own = normals(v, t)[:cut.shape[0]]
            up = ease(np.clip(cut @ field / .006, 0, 1))[:, None]
            m = bare + (own - bare) * up
            m /= np.linalg.norm(m, axis=1, keepdims=True)
            return np.vstack([m, bare[edge]])
        piece.fine = fine
        if rim is not None: piece.flush = cat(cut @ np.clip(np.broadcast_to(rim, len(self.hp)), 0, 1))
        return piece

    def crown(self, p, y, columns, tilt=0., reach=.012, grow=0.):
        """The outline of the skull at a height, without the ears. `tilt` lifts the front."""
        s = self.hsub @ p
        c = self.hp.copy()
        h = c[:, 1] - tilt * (c[:, 2] - self.c[2])
        on = (np.abs(h - y) < reach) & (self.ear < .01)
        a = np.arange(columns) * TAU / columns
        ref, q = self.hp[on], s[on]
        out = np.zeros((columns, 3))
        for i, g in enumerate(a):
            d = np.angle(np.exp(1j * (np.arctan2(ref[:, 0], ref[:, 2] - self.c[2]) - g)))
            k = np.exp(-(d / .20) ** 2)
            out[i] = (q * k[:, None]).sum(0) / k.sum()
        if grow: out += np.stack([np.sin(a), 0 * a, np.cos(a)], 1) * grow
        return out, a

    def rigid(self, shape, bone):
        w = np.zeros(shape + (self.w.shape[1],)); w[..., BONE[bone]] = 1
        return w


    def clear(self, q, g, ref, gap, below=9.):
        """Pushes a sheet out of the body. Which points touch is decided on the average build."""
        s = self.sub @ q
        n = normals(s, self.tris)
        i = self.tree.query(ref, 5)[1]
        c, m = s[i].mean(-2), n[i].mean(-2)
        m /= np.linalg.norm(m, axis=-1, keepdims=True)
        lack = np.maximum(0, gap - ((g - c) * m).sum(-1)) * (ref[..., 1] < below) * (np.linalg.norm(ref - self.p[i].mean(-2), axis=-1) < .05)
        return g + m * lack[..., None]


def heads(k: Head):
    out = []
    raw, mean = k.raw, k.builds.mean
    az, y, p = k.az, k.hp[:, 1], k.hp
    # Eyes: a dome with a raised cornea. The shader draws the iris from uv.
    for s, tag in (('l', 'L'), ('r', 'R')):
        ids = np.unique(raw.quads(f'helper-{s}-eye'))
        rad0 = None

        def dome(q, ids=ids):
            e = q[ids]
            c = (e.min(0) + e.max(0)) / 2
            r = (e[:, 1].max() - e[:, 1].min()) / 2
            res = []
            for th in np.radians([0.5, 13, 24, 31, 38, 50, 64, 80]):
                a = np.arange(14) * TAU / 14
                bulge = 1 + .055 * ease((np.radians(36) - th) / np.radians(20))
                res.append(c + r * bulge * np.stack([np.sin(th) * np.sin(a), np.sin(th) * np.cos(a), np.full(14, np.cos(th))], 1))
            return np.array(res)
        a = np.arange(14) * TAU / 14
        uv = np.stack([np.stack([np.sin(t) * np.sin(a), np.sin(t) * np.cos(a)], 1) for t in np.radians([0.5, 13, 24, 31, 38, 50, 64, 80])])
        out.append(k.sheet('eye.' + tag, dome, SLOT['eye'], KIND['eye'], (180, 60, 0), uv=uv, w=k.rigid((8, 14), 'eye.' + tag), tone=np.ones((8, 14))))
        # A short dark rim of lashes.
        lash = raw.quads(f'helper-{s}-eyelashes-2')
        li = np.unique(lash); back = np.full(len(raw.points), -1); back[li] = np.arange(len(li))
        body = raw.quads('body'); bi = np.unique(body)
        from scipy.spatial import cKDTree
        d, near = cKDTree(mean[bi]).query(mean[li]); near = bi[near]
        # Every hair hangs on the lid's edge where its own root is, not on
        # whatever skin its tip happens to lie over.
        e = back[np.concatenate([lash[:, [0, 1]], lash[:, [1, 2]], lash[:, [2, 3]], lash[:, [3, 0]]])]
        far = np.where(d < .00085, d, 9.); root = np.arange(len(li))
        for _ in range(8):
            for one, two in np.vstack([e, e[:, ::-1]]):
                f = far[one] + np.linalg.norm(mean[li[one]] - mean[li[two]])
                if f < far[two]: far[two], root[two] = f, root[one]
        near = near[root]
        t = fan(back[lash]); t = np.vstack([t, t[:, ::-1]])
        long = .24 - .19 * ease((np.abs(mean[li][:, :1]) - .0205) / .005)   # shorter towards the temple, or they look painted on
        out.append(Piece('lash.' + tag, lambda q, li=li, near=near, long=long: q[near] + (q[li] - q[near]) * long, t, raw.weights[li] * 0 + raw.weights[near], SLOT['lash'], KIND['hair'], mean[li][:, :2], (90, 0, 0)))
    # The upper teeth, seen when somebody speaks.
    bow = np.linspace(-.019, .019, 9)

    def teeth(q):
        lip = q[k.lip].mean(0) - mean[k.lip].mean(0)
        return np.array([np.stack([bow, np.full(9, h) - 6 * bow ** 2 * down, z - 17 * bow ** 2], 1) + lip for h, z, down in ((.8960, .0838, 0), (.8885, .0846, 1), (.8886, .0826, 1))])
    out.append(k.sheet('teeth', teeth, SLOT['tooth'], KIND['skin'], (32, 0, 0), closed=False, w=k.rigid((3, 9), 'head'), tone=np.array([.25, .55, .3])[:, None]))
    eye = {s: raw.joint(mean, s + '-eye') for s in 'lr'}
    ax = np.abs(p[:, 0])
    # Brows follow the ridge above the eye and thin out towards the temple.
    ridge = np.interp(ax, [.005, .012, .020, .030, .040], [.9446, .9457, .9468, .9459, .9410])
    for name, half in (('brow.fine', .0023), ('brow.full', .0034)):
        wide = half * np.interp(ax, [.0050, .009, .018, .030, .0400], [-.4, 1, 1.1, .7, -.4])
        f = np.where(p[:, 2] > .03, wide - np.abs(y - ridge), -.01)
        out.append(k.cap(name, f, .0008 + .0011 * np.clip(f / half, 0, 1), (130, 44, 0), smooth=0, hem=.0015, uv=np.stack([y * 2, ax], 1), rim=np.maximum(.76, 1 - f / half)))

    line = k.hair_line(az) + .0016 * k.noise(9, 130, p)
    fr, sd, bk = bump(az / 1.0), bump((np.abs(az) - 1.5) / .8), ease((np.abs(az) - 1.4) / 1.2)
    up = ease((y - .955) / .05)
    # Which way the strands lie: swept back, parted, or out from the crown.
    swept = np.stack([np.where(p[:, 1] > .965, p[:, 0], np.sign(p[:, 0]) * (.055 + (.975 - p[:, 1]))), p[:, 2]], 1)
    crownward = np.stack([np.abs(az) * .075, y], 1)
    side = p[:, 0] - .022
    parted = np.stack([p[:, 2] * 1.0, side], 1)

    def comb(u, f, seed=1):
        n = k.noise(seed, 60, p)
        return np.sin(u * f + 1.8 * n) + .5 * np.sin(u * f * 2.3 + n * 3 + 1)
    clump = lambda u, f, a=.0018: a * comb(u, f)
    edge = lambda f, w=.010: ease(np.clip(f / w, 0, 1))
    skull = np.minimum(y - line, (.5 - k.ear) * .016)
    cover = edge(skull, .013)

    # Under a hat the hair does not end, it is only covered.
    def style(name, thick, budget, uv, field=skull, tone=1., ends=None, locks=None):
        # It is darker between two locks than on them.
        if locks is not None: tone = tone * (1.06 - .34 * ease((.35 - comb(*locks)) / 1.5) * edge(field, .010))
        out.append(k.cap('hair.' + name, field, thick, budget, uv=uv, tone=tone, rim=1 - (field if ends is None else ends) / .012))
    # Cut short it falls forward in tufts, no two of them equally long.
    fringe = np.minimum(y - line + bump(az / 1.15) * (.0030 + .0030 * comb(az, 21, 3)), (.5 - k.ear) * .016)
    tufts = edge(fringe, .011)
    style('crop', tufts * (.0044 + .0056 * up + .003 * fr) + clump(np.abs(az), 26, .0017) * tufts, (600, 160, 40), crownward, field=fringe, locks=(np.abs(az), 26))
    style('swept', cover * (.0060 + .0110 * up + .006 * fr * up + .003 * bk) + clump(swept[:, 0], 340, .0016) * cover, (620, 170, 44), swept, locks=(swept[:, 0], 340))
    style('parted', cover * (.0062 + .0085 * up + .0035 * sd - .0050 * bump(side / .006) * up * (p[:, 2] > -.02)) + clump(parted[:, 0], 320, .0014) * cover, (640, 170, 44), parted, locks=(parted[:, 0], 320), tone=1 - .55 * bump(side / .005) * up * (p[:, 2] > -.02))
    curls = np.sin(p[:, 0] * 330 + 2 * k.noise(2, 90, p)) * np.sin(p[:, 1] * 330 + 1) * np.sin(p[:, 2] * 330 + 2)
    style('curly', cover * (.0125 + .0125 * up + .0045 * fr * up) + cover * curls * .0042, (760, 200, 50), crownward * 1.7)
    round_ = cover * (.0210 + .0150 * up + .006 * bk) + cover * k.noise(4, 210, p) * .0016
    style('round', round_, (560, 160, 44), crownward * 2.2)
    bald = np.minimum.reduce([skull, .968 - y, (np.abs(az) - .92) * .07])
    style('ring', edge(bald, .012) * .0062 + clump(np.abs(az), 30, .0012) * edge(bald), (380, 110, 30), crownward, field=bald)
    style('pulled', cover * (.0046 + .0062 * up) + clump(swept[:, 0], 330, .0011) * cover, (560, 150, 40), swept, locks=(swept[:, 0], 330))

    hat = np.minimum(skull, .966 + .18 * (p[:, 2] - .018) - y)
    style('under', edge(hat, .012) * .0066 + clump(np.abs(az), 26, .0012) * edge(hat), (380, 110, 30), crownward, field=hat, ends=skull)

    # Hair that hangs starts inside the cap, clears the shoulders and ends in uneven points.
    def fall(name, start, length, budget, puff=.010, wave=.004, seed=5, ends=.5):
        cols, lv = 45, np.linspace(0, 1, 11)
        a = np.linspace(start, TAU - start, cols)
        rng = np.random.default_rng(seed)
        tip = length * (1 + .10 * np.sin(a * 9 + 1) + .06 * np.sin(a * 23)) * (.86 + .14 * np.sin((a - start) / (TAU - 2 * start) * np.pi))
        lock_ = np.sin(a * 13 + rng.uniform(0, 6)) + .5 * np.sin(a * 29 + 1)
        r_ = np.stack([np.sin(a), 0 * a, np.cos(a)], 1)

        def make(q):
            head, ha = k.crown(q, .945, 48)
            at = lambda ring, ra: np.stack([np.interp(a, np.append(ra, TAU), np.append(ring[:, i], ring[0, i])) for i in range(3)], 1)
            h = at(head, ha)
            c = np.array([0, 0, k.crown(mean, .945, 48)[0][:, 2].mean()])
            flat = (h - c) * [1, 0, 1]; rad = np.linalg.norm(flat, axis=1); out_ = flat / rad[:, None]
            s = k.sub @ q
            res = []
            for f in lv:
                yy = .962 - tip * f
                keep = (rad + .002 + puff * ease(f * 4)) * (1 - .16 * ease((f - .15) / .85) * bump((a - np.pi) / 2.4)) + wave * lock_ * (.3 + f) + .002 * np.sin(f * 17 + 3 * a)
                x = c + out_ * keep[:, None]
                x[:, 1] = yy
                # Rest on the shoulders and the back instead of passing through them.
                res.append(x)
            res = np.array(res)
            for _ in range(2): res = k.clear(q, res, res if ref is None else ref, .022, .865)
            return res
        ref = None
        m = ref = make(mean)
        w = np.zeros(m.shape[:2] + (k.w.shape[1],))
        d = np.clip((.905 - m[..., 1]) / .10, 0, 1); d = ease(d)
        w[..., BONE['head']] = 1 - d; w[..., BONE['neck']] = d * .35; w[..., BONE['chest']] = d * .65
        run = np.stack([np.broadcast_to(a * .075, m.shape[:2]), m[..., 1]], 2)
        tone = np.broadcast_to(1 + .16 * lock_, m.shape[:2]) * (1 - .15 * lv[:, None])
        out.append(k.sheet('hair.' + name, make, SLOT['hair'], KIND['hair'], budget, closed=False, w=w, uv=run, tone=tone))
    fall('bob', .98, .098, (460, 130, 34), puff=.0125)
    fall('long', 1.12, .215, (620, 160, 40), puff=.0125)
    fall('mane', 1.10, .150, (520, 140, 36), puff=.0175, wave=.0065, seed=8)

    def tube(name, path, radius, budget, columns=8, slot=SLOT['hair'], kind=KIND['hair'], w=None, twist=0., flat=1.):
        def make(q):
            c = path(q)
            t = np.gradient(c, axis=0); t /= np.linalg.norm(t, axis=1, keepdims=True)
            x = np.cross(t, [0., .3, 1.]); x /= np.linalg.norm(x, axis=1, keepdims=True); v = np.cross(t, x)
            a = np.arange(columns) * TAU / columns
            r = radius(np.linspace(0, 1, len(c)))
            return np.array([c[i] + r[i] * (np.cos(a + twist * i)[:, None] * x[i] + np.sin(a + twist * i)[:, None] * v[i] * flat) for i in range(len(c))])
        m = make(mean)
        out.append(k.sheet(name, make, slot, kind, budget, w=w(m) if w else k.rigid(m.shape[:2], 'head'), flip=True,
                           uv=np.stack([np.broadcast_to(np.arange(columns) * .008, m.shape[:2]), m[..., 1]], 2)))
    back_ = lambda q, y_, d: k.crown(q, y_, 8)[0][4] + [0, 0, -d]

    def bun(q):
        c = back_(q, .955, .004)
        return np.array([c + [0, .010 * f - .004, -.030 * f + .004] for f in np.linspace(0, 1, 7)])
    tube('hair.bun', bun, lambda f: .0215 * np.sqrt(np.clip(1 - (2 * f - 1) ** 2, 1e-5, 1)), (150, 44, 14), 12)

    def tailpath(q):
        a = back_(q, .952, .006); b = back_(q, .90, .030)
        nape = (k.sub @ q)[k.tree.query([0, .80, -.05])[1]]
        c, d = nape + [0, .02, -.030], nape + [0, -.075, -.026]
        f = np.linspace(0, 1, 11)[:, None]
        return (1 - f) ** 3 * a + 3 * f * (1 - f) ** 2 * b + 3 * f * f * (1 - f) * c + f ** 3 * d

    def tailweight(m):
        w = np.zeros(m.shape[:2] + (k.w.shape[1],)); f = ease(np.linspace(-.1, 1, m.shape[0]) * 1.2)[:, None]
        w[..., BONE['head']] = 1 - f; w[..., BONE['tail']] = f
        return w
    tube('hair.tail', tailpath, lambda f: .0125 * np.interp(f, [0, .08, .35, .8, 1], [.45, .85, 1.15, .75, .12]), (190, 56, 16), 9, w=tailweight)
    tube('hair.braid', tailpath, lambda f: .0098 * np.interp(f, [0, .05, .9, .93, 1], [.6, 1, .75, .5, .3]) * (1 + .22 * np.abs(np.sin(f * np.pi * 7.5))), (260, 60, 16), 8, w=tailweight)

    # Beards hang on the jaw. The lips stay free.
    lip = raw.joint(mean, 'mouth')
    mouth_y = .8885
    chin = p[:, 2] > .02
    cheek = np.interp(np.abs(az), [0, .32, .62, .90, 1.05, 1.30], [.8870, .890, .899, .911, .926, .950])
    lipgap = np.sqrt((ax / .0205) ** 2 + ((y - mouth_y) / .0105) ** 2) - 1
    under = np.interp(p[:, 2], [.02, .05, .09], [.872, .858, .850])
    jawband = np.minimum.reduce([cheek - y, y - under, (np.interp(y, [.86, .89, .90, .93], [1.45, 1.40, 1.24, 1.20]) - np.abs(az)) * .06, (.5 - k.ear) * .016, (p[:, 2] - .012) * .8])
    full = np.minimum(jawband, lipgap * .012)
    out.append(k.cap('beard.short', full, edge(full, .008) * .0048 + clump(np.abs(az), 30, .0009) * edge(full), (420, 120, 30), smooth=1, uv=np.stack([np.abs(az) * .06, y], 1), rim=1 - full / .010))
    hang = ease((.889 - y) / .03) * bump(az / 1.15)
    out.append(k.cap('beard.full', full, edge(full, .009) * (.0072 + .018 * hang) + clump(np.abs(az), 21, .0022) * edge(full), (520, 150, 36), smooth=2, uv=np.stack([np.abs(az) * .06, y], 1), rim=1 - full / .010))
    over = np.where(p[:, 2] > .05, .0031 * np.interp(ax, [0, .004, .014, .025], [.6, .95, 1, -.3]) - np.abs(y - np.interp(ax, [0, .010, .025], [.8985, .8980, .8860])), -.01)
    out.append(k.cap('beard.lip', over, .0022 + .0040 * np.clip(over / .003, 0, 1), (140, 44, 0), smooth=0, uv=np.stack([ax * 2, y], 1), rim=1 - over / .0026))
    chops = np.minimum(jawband, (np.abs(az) - .62) * .07)
    out.append(k.cap('beard.chops', chops, edge(chops, .007) * .0060 + clump(np.abs(az), 34, .0010) * edge(chops), (300, 90, 24), smooth=1, uv=np.stack([np.abs(az) * .06, y], 1), rim=1 - chops / .010))
    return out


def hats(k: Head):
    out, mean = [], k.builds.mean
    cols = 28

    def lathe(name, rows_, slot, kind, budget, base=.961, tilt=.18, floppy=0., tone=None, bone='head', flip=False):
        """rows: (outwards, up, share of the skull's own outline). Follows the skull at the band."""
        def make(q):
            ring, a = k.crown(q, base, cols, tilt)
            c = ring.mean(0)
            res = []
            for i, (o, u, f) in enumerate(rows_):
                d = (ring - c) * [1, 1, 1]
                r = np.linalg.norm(d * [1, 0, 1], axis=1, keepdims=True)
                x = c + d * f + d / r * [1, 0, 1] * o
                x[:, 1] += u + floppy * np.sin(2 * a + 1.1) * max(0, o) + floppy * .5 * np.sin(3 * a) * max(0, o)
                res.append(x)
            return np.array(res)
        m = make(mean)
        out.append(k.sheet(name, make, slot, kind, budget, w=k.rigid(m.shape[:2], bone), flip=flip, tone=None if tone is None else np.array(tone)[:, None],
                           uv=np.stack([np.broadcast_to(np.minimum(np.arange(cols), cols - np.arange(cols)) * .018, m.shape[:2]), np.broadcast_to(np.cumsum([0] + [np.hypot(b[0] - a[0], b[1] - a[1]) + .06 * abs(b[2] - a[2]) for a, b in zip(rows_, rows_[1:])])[:, None], m.shape[:2])], 2)))
    t = .012
    trim, wool, coat, linen = SLOT['trim'], SLOT['wool'], SLOT['coat'], SLOT['linen']
    lathe('hat.felt', [(0, .058, .02), (.004, .060, .5), (t - .002, .050, .82), (t, .030, .97), (t + .002, .006, 1), (t + .004, .001, 1), (.036, -.004, 1), (.058, -.002, 1), (.059, -.004, 1), (.034, -.008, 1), (t - .002, -.004, 1)],
          SLOT['leather'], KIND['wool'], (420, 120, 40), floppy=.16, tone=[1, 1, 1, .95, .45, .6, 1, 1.1, .8, .45, .3])
    lathe('hat.straw', [(0, .044, .02), (.002, .046, .55), (t, .040, .92), (t + .001, .014, 1), (t + .003, .002, 1), (.045, -.006, 1), (.083, -.016, 1), (.083, -.018, 1), (.040, -.010, 1), (t - .002, -.004, 1)],
          linen, KIND['wool'], (420, 120, 40), floppy=.10, tone=[1, 1, 1, .6, .6, 1, 1.1, .8, .45, .3])
    lathe('hat.knit', [(0, .066, .02), (.002, .063, .35), (.010, .049, .74), (.0125, .024, .96), (.013, .010, 1), (.0165, .009, 1), (.0175, -.002, 1), (.0165, -.012, 1), (.011, -.013, 1)],
          wool, KIND['wool'], (400, 100, 30), base=.960, tone=[1, 1, 1, 1, .55, .9, 1.05, .9, .5])
    lathe('hat.coif', [(0, .050, .02), (.004, .050, .45), (.0105, .042, .80), (.0125, .018, .99), (.0125, -.004, 1), (.0135, -.008, 1), (.009, -.010, 1)],
          linen, KIND['cloth'], (340, 90, 26), base=.956, tilt=.34, tone=[1, 1, 1, 1, .7, .95, .5])
    lathe('hat.band', [(.0105, .008, 1), (.0135, .006, 1), (.0140, -.006, 1), (.0110, -.009, 1)], trim, KIND['cloth'], (170, 56, 0), base=.962, tone=[.6, 1, 1, .6])

    # A scarf in three loose turns, and a cape with its hood down.
    def neckring(q, y, grow, tilt=-.35):
        s = k.sub @ q
        ring, a = k.ring(q, y, 36, tilt=(0, tilt), layer=s, only=k.w[:, BONE['neck']] > .25, reach=.014)
        return ring + np.stack([np.sin(a), 0 * a, np.cos(a)], 1) * np.reshape(np.broadcast_to(grow, 36), (36, 1)), a

    def scarf(q):
        res = []
        for i, (yy, g, dy) in enumerate(((0, .012, -.012), (0, .030, -.010), (0, .033, -.001), (0, .024, .007), (0, .026, .013), (0, .019, .022), (0, .006, .023))):
            r, a = neckring(q, .852, g + .0028 * np.sin(3 * np.arange(36) * TAU / 36 + i * 1.9))
            r = r.copy(); r[:, 1] += dy - .012 + .003 * np.sin(2 * a + i)
            res.append(r)
        return np.array(res)
    out.append(k.sheet('scarf', scarf, trim, KIND['wool'], (300, 80, 20), tone=np.array([.5, .85, 1.05, .6, 1.05, 1, .5])[:, None], flip=True))

    def cape(q, low=.700, wide=.006):
        s = k.sub @ q
        n = normals(s, k.tris)
        a = np.arange(56) * TAU / 56
        nr, na = neckring(q, .850, .010)
        neck_ = np.stack([np.interp(a, np.append(na, TAU), np.append(nr[:, i], nr[0, i])) for i in range(3)], 1)
        neck_[:, 1] -= .010
        res = [neck_ + [0, .006, 0] - .006 * np.stack([np.sin(a), 0 * a, np.cos(a)], 1), neck_ + [0, .004, 0]]
        d = np.stack([np.sin(a), 0 * a, np.cos(a) * .78], 1)
        sl, sr = k.raw.joint(q, 'l-shoulder'), k.raw.joint(q, 'r-shoulder')
        half = (sl[0] - sr[0]) / 2
        for f in np.linspace(.16, 1, 9):
            out_ = np.sin(np.pi / 2 * min(1, f * 1.7))
            reach = np.sqrt(((half + .025) * np.sin(a)) ** 2 + (.098 * np.cos(a)) ** 2)
            r0 = np.linalg.norm((neck_ - neck_.mean(0)) * [1, 0, 1], axis=1)
            rad = r0 + (reach - r0) * out_
            pl = np.sin(9 * a + .7 * np.sin(2 * a)) * .0065 * f + np.sin(21 * a) * .002 * f
            x = np.stack([np.sin(a), 0 * a, np.cos(a)], 1) * (rad + wide * f + pl)[:, None]
            x[:, 2] += neck_[:, 2].mean() * (1 - f) + .002 * f
            drop = .846 - .026 * out_ - (.820 - low) * ease((f - .30) / .70) + .012 * np.cos(a) * f
            x[:, 1] = drop + .003 * np.abs(np.sin(a)) * bump((f - .35) / .35)
            res.append(x)
        x = res[-1].copy(); x[:, [0, 2]] *= .955; x[:, 1] += .002; res.append(x)
        res = np.array(res)
        for _ in range(2): res[1:] = k.clear(q, res[1:], (res if ref is None else ref)[1:], .0165)
        return res
    ref = None
    m = ref = cape(mean)
    w = np.zeros(m.shape[:2] + (k.w.shape[1],))
    f = np.clip(np.linspace(-.1, 1.05, len(m)), 0, 1)[:, None]
    sidew = ease((np.abs(m[..., 0]) - .070) / .085) * f * .80      # it falls with the arm it lies on
    for s, on in (('L', m[..., 0] > 0), ('R', m[..., 0] <= 0)): w[..., BONE['arm.' + s]] = sidew * on
    w[..., BONE['cape']] = (1 - sidew) * ease(f * 1.2) * .7; w[..., BONE['chest']] = 1 - sidew - w[..., BONE['cape']]
    fold = np.sin(9 * np.arange(56) * TAU / 56 + .7 * np.sin(2 * np.arange(56) * TAU / 56))
    tone = np.concatenate([[.5, .8], np.ones(9), [.4]])[:, None] * (1 + .16 * fold * f)
    out.append(k.sheet('mantle', cape, coat, KIND['wool'], (640, 180, 46), w=w, tone=tone))

    def hood(q):
        res = []
        for i, (g, dy, dz) in enumerate(((.012, .004, 0), (.026, .010, -.012), (.034, .022, -.026), (.028, .034, -.034), (.014, .036, -.030), (.008, .024, -.016))):
            r, a = neckring(q, .850, 0)
            bk = ease((np.abs(np.angle(np.exp(1j * a))) - .8) / 1.6)
            r = r + np.stack([np.sin(a), 0 * a, np.cos(a)], 1) * (.012 + (g - .012) * bk + .002 * np.sin(5 * a + i))[:, None]
            r[:, 1] += dy * bk - .008; r[:, 2] += dz * bk
            res.append(r)
        return np.array(res)
    out.append(k.sheet('hooddown', hood, coat, KIND['wool'], (260, 76, 20), tone=np.array([.55, .9, 1.05, 1, .7, .35])[:, None], flip=True))

    # A strap from one shoulder to the other hip, with a bag on the end of it.
    def strap(q, away=.0205):
        s = k.sub @ q
        n = normals(s, k.tris)
        a, b = np.array([-.066, .826, 0]), np.array([.108, .560, 0])
        d = b - a; up = np.array([d[1], -d[0], 0]); up /= np.linalg.norm(up); d /= np.linalg.norm(d)
        mid = (a + b) / 2 + [0, 0, .003]
        h = (k.p - mid) @ up
        on = (np.abs(h) < .012) & (k.arms < .45) & (k.legs < .8)
        ref = np.arctan2((k.p[on] - mid) @ d, k.p[on][:, 2])
        res = [[] for _ in range(4)]
        for g in np.arange(40) * TAU / 40:
            e = np.angle(np.exp(1j * (ref - g))); w_ = np.exp(-(e / .13) ** 2); w_ /= w_.sum()
            c, m_ = (s[on] * w_[:, None]).sum(0), (n[on] * w_[:, None]).sum(0); m_ /= np.linalg.norm(m_)
            for i, (o, lift) in enumerate(((-.0085, .1), (-.0075, 1), (.0075, 1), (.0085, .1))): res[i].append(c + up * o + m_ * (away * (.86 + .14 * lift)))
        return np.array(res)
    out.append(k.sheet('strap', strap, SLOT['leather'], KIND['leather'], (190, 60, 0), tone=np.array([.5, 1, 1, .5])[:, None], flip=False))

    def bag(q, at=(.118, .545, -.004), size=(.017, .048, .058), round_=.7):
        s = k.sub @ q; i = k.tree.query(at, 6)[1]
        c = s[i].mean(0) + (np.array(at) - k.p[i].mean(0))
        res = []
        for f in np.linspace(-1, 1, 7):
            a = np.arange(16) * TAU / 16
            e = (1 - abs(f) ** 3.2) ** .5 if abs(f) < 1 else .02
            sx = np.sign(np.sin(a)) * np.abs(np.sin(a)) ** round_; cz = np.sign(np.cos(a)) * np.abs(np.cos(a)) ** round_
            res.append(c + np.stack([size[0] * sx * e * (1.1 - .15 * f), np.full(16, f * size[1] * .78 + .006 * abs(f)), size[2] * cz * (.35 + .65 * e)], 1))
        return np.array(res)
    for name, args, budget in (('satchel', {}, (170, 60, 20)), ('pouch', dict(at=(-.098, .580, .040), size=(.016, .026, .022)), (110, 36, 0))):
        m = bag(mean, **args)
        w = k.rigid(m.shape[:2], 'pelvis')
        flap = np.linspace(-1, 1, 7)
        out.append(k.sheet(name, lambda q, args=args: bag(q, **args), SLOT['leather'], KIND['leather'], budget, w=w, flip=True, tone=np.where(np.abs(flap - .1) < .2, .62, np.where(flap > .2, 1.08, .92))[:, None]))
    return out

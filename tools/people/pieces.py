"""Clothes, hair and small things, cut from the base body.

A piece is a function of one build. It always returns the same corners in the
same order, so the difference between two builds is that piece's morph.
"""
import numpy as np
from scipy import sparse
from scipy.spatial import cKDTree
from raw import BONE, BONES, fan, normals

SLOT = {s: i for i, s in enumerate('skin hair coat linen legs leather trim metal eye mouth sole wool lash tooth'.split())}
KIND = {s: i for i, s in enumerate('skin hair cloth leather metal eye wool mail felt straw'.split())}


def ease(x):
    x = np.clip(x, 0, 1)
    return x * x * (3 - 2 * x)


def bump(x):
    x = np.clip(np.abs(x), 0, 1)
    return (1 - x * x) ** 2


def rows(quads):
    """Orders a tube of quads into rings: columns run down, 0 at the top."""
    edges = {}
    for q in quads:
        for i in range(4):
            e = tuple(sorted((q[i], q[(i + 1) % 4])))
            edges[e] = edges.get(e, 0) + 1
    near = {}
    for a, b in edges:
        near.setdefault(a, set()).add(b)
        near.setdefault(b, set()).add(a)
    rim = {}
    for (a, b), n in edges.items():
        if n == 1: rim.setdefault(a, []).append(b); rim.setdefault(b, []).append(a)
    return near, rim


class Shop:
    """Shared measurements of the average build, and the loose layer over it."""

    def __init__(self, raw, builds, lib):
        self.raw, self.builds, self.lib = raw, builds, lib
        mean = builds.mean
        w = raw.weights
        q = raw.quads('helper-tights')
        ids = np.unique(q)
        back = np.full(len(raw.points), -1); back[ids] = np.arange(len(ids))
        self.sub, self.quads = self.divide(sparse.csr_matrix((np.ones(len(ids)), (np.arange(len(ids)), ids)), (len(ids), len(raw.points))), back[q])
        self.soft = self.umbrella(self.quads, self.sub.shape[0])
        self.sub = self.soft @ self.sub
        self.tris = fan(self.quads)
        self.p = p = self.sub @ mean
        self.w = self.sub @ w
        self.x, self.y, self.z = p.T
        j = lambda n: raw.joint(mean, n)
        self.j = j
        self.__dict__.update(self.measure(p, self.w))
        self.skirt()

    def measure(self, p, w):
        """Where each point lies: 0..1..2 down a limb, and the angle round it with 0 in front."""
        n, j = len(p), self.j
        arm, leg, along, turn = np.zeros((2, n)), np.zeros((2, n)), np.zeros(n), np.zeros(n)
        for s, k in enumerate('lr'):
            tag = '.' + k.upper()
            pick = lambda names: w[:, [BONE[b + tag] for b in names]].sum(1)
            arm[s] = pick(['arm', 'fore', 'twist', 'hand'] + [f'f{a}{b}' for a in range(1, 6) for b in range(1, 4)])
            leg[s] = pick(['thigh', 'shin', 'foot', 'toe'])
            for chain, share in ((['shoulder', 'elbow', 'hand'], arm[s]), (['upper-leg', 'knee', 'ankle'], leg[s])):
                a, b, c = (j(k + '-' + m) for m in chain)
                best = None
                for i, (u, v) in enumerate(((a, b), (b, c))):
                    d = v - u
                    t = (p - u) @ d / (d @ d)
                    near = u + np.clip(t, 0 if i else -9, 1 if not i else 9)[:, None] * d
                    gap = np.linalg.norm(p - near, axis=1)
                    if best is None: best = (gap, t, p - near)
                    else:
                        far = gap < best[0]
                        best = (np.where(far, gap, best[0]), np.where(far, 1 + t, best[1]), np.where(far[:, None], p - near, best[2]))
                on = share > .5
                along[on] = best[1][on]
                turn[on] = np.arctan2(best[2][on, 0] * (1 if s == 0 else -1), best[2][on, 2])
        torso = np.maximum(arm.max(0), leg.max(0)) <= .5
        turn[torso] = np.arctan2(p[torso, 0], p[torso, 2] + .005)
        return dict(arm=arm, leg=leg, along=along, turn=turn, side=np.where(p[:, 0] >= 0, 0, 1), torso=torso,
                    isarm=arm.max(0) > .5, isleg=leg.max(0) > .5)

    @staticmethod
    def divide(points, quads):
        """One round of splitting. Points are rows of a matrix over the source."""
        n = points.shape[0]
        edges, out = {}, []
        for q in quads:
            for i in range(4): edges.setdefault(tuple(sorted((q[i], q[(i + 1) % 4]))), len(edges))
        e = np.array(list(edges))
        rowse = np.repeat(np.arange(len(e)), 2)
        mid = sparse.csr_matrix((np.full(2 * len(e), .5), (rowse, e.ravel())), (len(e), n)) @ points
        face = sparse.csr_matrix((np.full(4 * len(quads), .25), (np.repeat(np.arange(len(quads)), 4), quads.ravel())), (len(quads), n)) @ points
        for f, q in enumerate(quads):
            m = [n + edges[tuple(sorted((q[i], q[(i + 1) % 4])))] for i in range(4)]
            c = n + len(e) + f
            out += [[q[i], m[i], c, m[i - 1]] for i in range(4)]
        return sparse.vstack([points, mid, face]).tocsr(), np.array(out)

    @staticmethod
    def umbrella(quads, n, amount=.5):
        """Averages each point with its neighbours. Open edges only along the edge."""
        count = {}
        for q in quads:
            for i in range(4):
                e = tuple(sorted((q[i], q[(i + 1) % 4]))); count[e] = count.get(e, 0) + 1
        rim = {v for e, c in count.items() if c == 1 for v in e}
        near = [[] for _ in range(n)]
        for (a, b), c in count.items():
            if a not in rim or c == 1: near[a].append(b)
            if b not in rim or c == 1: near[b].append(a)
        r, c, d = [], [], []
        for i, l in enumerate(near):
            r.append(i); c.append(i); d.append(1 - amount if l else 1)
            for k in l: r.append(i); c.append(k); d.append(amount / len(l))
        return sparse.csr_matrix((d, (r, c)), (n, n))

    def skirt(self):
        q = self.raw.quads('helper-skirt')
        near, rim = rows(q)
        top = max(rim, key=lambda v: self.builds.mean[v, 1] + (abs(self.builds.mean[v, 0]) < 1e-4) * .01 + (self.builds.mean[v, 2] > 0) * .001)
        ring = [top]
        step = max(rim[top], key=lambda v: self.builds.mean[v, 0])
        while step != top:
            ring.append(step)
            step = [v for v in rim[step] if v != ring[-2]][0]
        grid, seen = [ring], set(ring)
        while True:
            nxt = []
            for v in grid[-1]:
                d = [k for k in near[v] if k not in seen]
                if len(d) != 1: break
                nxt.append(d[0])
            if len(nxt) != len(ring): break
            grid.append(nxt); seen.update(nxt)
        self.skirting = np.array(grid)

    def drape(self, p, columns, levels, start=0., stop=2 * np.pi):
        """A sheet hung from the waist. Angles from the front towards the left, levels in metres of height."""
        g = p[self.skirting]
        r, c = self.skirting.shape
        # Angles are fixed on the average build so columns stay put in every other.
        m = self.builds.mean[self.skirting]
        a = np.linspace(start, stop, columns, endpoint=abs(stop - start) < 2 * np.pi - 1e-6)
        out = np.zeros((len(levels), columns, 3))
        for i, y in enumerate(levels):
            t = np.interp(-y, -m[:, :, 1].mean(1), np.arange(r))
            lo = min(int(t), r - 2); f = t - lo
            row, ref = g[lo] * (1 - f) + g[lo + 1] * f, m[lo] * (1 - f) + m[lo + 1] * f
            ang = np.unwrap(np.arctan2(ref[:, 0], ref[:, 2] - ref[:, 2].mean()))
            if ang[-1] < ang[0]: ang, row = ang[::-1], row[::-1]
            order = np.concatenate([ang - 2 * np.pi, ang, ang + 2 * np.pi])
            for k in range(3): out[i, :, k] = np.interp(a, order, np.tile(row[:, k], 3))
        return out, a

    def ring(self, p, y, columns, tilt=(0, 0), only=None, reach=.014, layer=None):
        """Radius of the loose layer round a tilted cut, as points."""
        pts = self.sub @ p if layer is None else layer
        m = self.p if layer is None else layer
        n = np.array([tilt[0], 1., tilt[1]]); n /= np.linalg.norm(n)
        only = self.torso if only is None else only
        band = only & (np.abs((self.p - [0, y, 0]) @ n) < reach)
        ref, q = self.p[band], pts[band]
        c = np.array([(ref[:, 0].min() + ref[:, 0].max()) / 2, 0, (ref[:, 2].min() + ref[:, 2].max()) / 2])
        ang = np.arctan2(ref[:, 0] - c[0], ref[:, 2] - c[2])
        a = np.arange(columns) * 2 * np.pi / columns
        out = np.zeros((columns, 3))
        for i, t in enumerate(a):
            d = np.angle(np.exp(1j * (ang - t)))
            k = np.exp(-(d / .16) ** 2)
            out[i] = (q * k[:, None]).sum(0) / k.sum()
        return out, a


class Piece:
    def __init__(self, name, make, tris, w, slot, kind, uv, budget, tone=None, faces=False, locks=None, heavy=None, extra=None):
        self.name, self.make, self.tris, self.w, self.budget, self.faces = name, make, np.asarray(tris), w, budget, faces
        n = len(w)
        self.slot = np.broadcast_to(np.asarray(slot), n).astype(np.uint8).copy()
        self.kind = np.broadcast_to(np.asarray(kind), n).astype(np.uint8).copy()
        self.uv = uv
        self.tone = np.ones(n) if tone is None else np.broadcast_to(tone, n).copy()
        self.locks, self.heavy = locks, heavy


def grid(rows_, columns, closed, start=0, flip=False):
    t = []
    for r in range(rows_ - 1):
        for c in range(columns if closed else columns - 1):
            a, b = r * columns + c, r * columns + (c + 1) % columns
            q = [a, a + columns, b + columns, b]
            if flip: q = q[::-1]
            t += [[q[0], q[1], q[2]], [q[0], q[2], q[3]]]
    return np.array(t) + start


def join(*parts):
    """[(points, tris, weights, slot, kind, uv, tone)] -> one set."""
    at, P, T, rest = 0, [], [], [[] for _ in range(5)]
    for p, t, *more in parts:
        P.append(p); T.append(np.asarray(t) + at); at += len(p)
        for l, v in zip(rest, more): l.append(np.broadcast_to(v, (len(p),) + np.shape(v)[1:]) if np.ndim(v) else np.full(len(p), v))
    return np.vstack(P), np.vstack(T), [np.concatenate(l) for l in rest]


def clip(t, f):
    """Cuts triangles where the field changes sign. Returns the kept triangles and, for
    every corner, the two sources and the share of the second."""
    new, ids, src = {}, {}, []

    def corner(i):
        if i not in ids: ids[i] = len(src); src.append((i, i, 0.))
        return ids[i]

    def cut(a, b):
        k = (min(a, b), max(a, b))
        if k not in new:
            x = f[k[0]] / (f[k[0]] - f[k[1]])
            if x < .03 or x > .97: new[k] = corner(k[0] if x < .5 else k[1])
            else: new[k] = len(src); src.append((*k, x))
        return new[k]
    out = []
    for tri in t:
        on = [f[i] > 0 for i in tri]
        if all(on): out.append([corner(i) for i in tri]); continue
        if not any(on): continue
        k = on.index(True) if sum(on) == 1 else on.index(False)
        a, b, c = tri[k], tri[(k + 1) % 3], tri[(k + 2) % 3]
        if sum(on) == 1: out.append([corner(a), cut(a, b), cut(a, c)])
        else:
            x, y = cut(a, b), cut(a, c)
            out += [[x, corner(b), corner(c)], [x, corner(c), y]]
    out = np.array([q for q in out if len(set(q)) == 3])
    src = np.array(src)
    n = len(src)
    m = sparse.csr_matrix((np.concatenate([1 - src[:, 2], src[:, 2]]), (np.tile(np.arange(n), 2), np.concatenate([src[:, 0], src[:, 1]]).astype(int))), (n, len(f)))
    used = np.unique(out); back = np.full(n, -1); back[used] = np.arange(len(used))
    return back[out], m[used]


def border(t):
    count = {}
    for f in t:
        for i in range(3):
            e = (f[i], f[(i + 1) % 3]); count.setdefault(tuple(sorted(e)), []).append(e)
    return [e[0] for e in count.values() if len(e) == 1]


def turned(t, n):
    """A hem: every open edge gets a second row behind it."""
    rim = border(t)
    edge = np.unique([v for e in rim for v in e]) if rim else np.zeros(0, int)
    at = {v: n + i for i, v in enumerate(edge)}
    more = [x for a, b in rim for x in ([b, a, at[a]], [b, at[a], at[b]])]
    return np.vstack([t] + ([np.array(more)] if more else [])), edge


class Tailor(Shop):
    def __init__(self, raw, builds, lib):
        super().__init__(raw, builds, lib)
        self.arms, self.legs = self.arm.max(0), self.leg.max(0)
        self.armness, self.legness = ease((self.arms - .25) / .5), ease((self.legs - .25) / .5)
        self.bodyness = 1 - np.maximum(self.armness, self.legness)
        self.softer = self.umbrella(self.quads, len(self.p), .6)
        # Cloth bridges the armpit, so its hold on the arm fades in more slowly than skin's.
        pit = (bump((self.y - .70) / .13) * (np.where(self.isarm, self.along, 0) < .45))[:, None]
        for _ in range(20): self.w = self.w + pit * .8 * (self.softer @ self.w - self.w)
        self.w /= self.w.sum(1, keepdims=True)
        self.tree = cKDTree(self.p)

    def near(self, points, k=6):
        d, i = self.tree.query(points, k)
        a = 1 / (d + 1e-3) ** 2
        w = (self.w[i] * a[..., None]).sum(1) / a.sum(1)[:, None]
        return w

    def falls(self, s):
        """How far cloth stands off the trunk because it hangs from what sticks out above.

        It comes in slower than the body does, spans the hollow between two
        breasts or shoulder blades, and is back on the body at the belt.
        """
        if not hasattr(self, 'hung'):
            on = np.flatnonzero((self.bodyness > .05) & (self.y > .585) & (self.y < .81))
            rows, cols = np.linspace(.795, .600, 20), np.arange(36) * 2 * np.pi / 36
            y, a = self.y[on], self.turn[on]
            round_ = np.angle(np.exp(1j * (a[None] - cols[:, None])))
            k = np.exp(-(round_[None] / .17) ** 2 - ((y[None, None] - rows[:, None, None]) / .009) ** 2).reshape(-1, len(on)) + 1e-12
            middle = np.interp(self.y, rows[::-1], [np.average(self.p[on, 2], weights=np.exp(-((y - r) / .012) ** 2)) for r in rows[::-1]])
            self.hung = on, k / k.sum(1, keepdims=True), (k / k.sum(0)).T, middle[on], ease((y - .612) / .040) * ease((.800 - y) / .02) * ease((self.bodyness[on] - .5) / .4) * ease((.35 - self.arms[on]) / .3)
        on, gather, spread, middle, pinch = self.hung
        side = np.stack([s[on, 0], s[on, 2] - middle], 1)
        far = np.linalg.norm(side, axis=1)
        body = (gather @ far).reshape(20, 36)
        cloth = body.copy()
        for i in range(1, 20): cloth[i] = np.maximum(cloth[i], cloth[i - 1] - .42 * .0103)
        for i in (1, 2): cloth = np.maximum(cloth, (np.roll(cloth, i, 1) + np.roll(cloth, -i, 1)) / 2)
        lift = spread @ (cloth - body).ravel() * pinch
        out = np.zeros_like(s)
        out[on, 0], out[on, 2] = side[:, 0] / far * lift, side[:, 1] / far * lift
        return out

    def shell(self, name, field, away, slot, kind, budget, smooth=2, hem=.004, tone=1., move=None, uv=None, hang=0.):
        """Cloth where the field is positive, `away` from the body, with a turned edge."""
        n = len(self.p)
        t, cut = clip(self.tris, field)
        face, outer = t, cut.shape[0]
        t, edge = turned(t, outer)
        away = np.broadcast_to(away, n)

        def make(p):
            s = self.sub @ p
            for _ in range(smooth): s = self.softer @ s
            m = normals(s, self.tris)
            o = s + m * away[:, None]
            if hang: o = o + hang * self.falls(s)
            if move is not None: o = move(o, p)
            o, m = cut @ o, cut @ m
            return np.vstack([o, o[edge] - m[edge] * hem])
        cat = lambda v: np.concatenate([v, v[edge]])
        r = np.where(self.isarm, .034, np.where(self.isleg, .055, .13))
        flat = np.stack([np.arcsin(np.sin(self.turn)) * r, np.where(self.torso, self.y, self.along * .24)], 1) if uv is None else uv
        shade = np.broadcast_to(tone, n).astype(float)
        pick = lambda v: np.asarray(np.broadcast_to(v, n))[np.asarray(cut.argmax(1)).ravel()]
        lock = np.zeros(cut.shape[0] + len(edge), np.uint8); lock[edge] = 1; lock[cut.shape[0]:] = 1
        shade = cut @ shade
        piece = Piece(name, make, t, cat(cut @ self.w), cat(pick(slot)), cat(pick(kind)), cat(cut @ flat), budget,
                      np.concatenate([shade, shade[edge] * .4]), locks=lock)

        # The edge turned under is not what the light falls on.
        def fine(p):
            v = make(p)
            m = normals(v, t); m[:outer] = normals(v[:outer], face)
            return m
        piece.fine, piece.outer = fine, outer
        return piece

    def sheet(self, name, make, slot, kind, budget, closed=True, tone=None, uv=None, w=None, flip=False, both=False, lock=None, lift=1):
        """A grid of points from make(p), rows by columns. `lift` keeps its weave clear of what is cut from the body."""
        g = make(self.builds.mean)
        r, c = g.shape[:2]
        t = grid(r, c, closed, flip=flip)
        if both: t = np.vstack([t, t[:, ::-1] + r * c])
        flat = lambda v: np.vstack([v.reshape(-1, v.shape[-1])] * (2 if both else 1))
        if w is None: w = self.near(g.reshape(-1, 3)).reshape(r, c, -1)
        if uv is None:
            run = np.cumsum(np.linalg.norm(np.diff(g, axis=1, prepend=g[:, :1]), axis=2), 1)
            if closed:
                # One width of cloth for every row, measured both ways round from
                # a side, so that nothing shears and what turns back does so under an arm.
                whole = run[:, -1] + np.linalg.norm(g[:, 0] - g[:, -1], axis=1)
                mid = np.argsort(whole)[r // 2]
                from_ = (run[mid] + whole[mid] / 4) % whole[mid]
                run = np.broadcast_to(np.minimum(from_, whole[mid] - from_), (r, c))
            else:
                run = run - run[:, c // 2:c // 2 + 1]       # a panel falls from its middle
            uv = np.stack([run, g[..., 1] + lift * (kind in (KIND['cloth'], KIND['wool']))], 2)
        tone = np.ones((r, c)) if tone is None else np.broadcast_to(tone, (r, c))
        per = lambda v: flat(np.broadcast_to(np.asarray(v).reshape(-1, 1) if np.ndim(v) else v, (r, c))[..., None])[:, 0]
        return Piece(name, lambda p: flat(make(p)), t, flat(np.asarray(w)), per(slot), per(kind), flat(uv), budget, flat(tone[..., None])[:, 0],
                     locks=None if lock is None else flat(lock[..., None])[:, 0])

    # Folds. Heights along the normal, in shares of stature.
    def noise(self, seed, scale, p=None):
        p = self.p if p is None else p
        rng = np.random.default_rng(seed)
        v = np.zeros(p.shape[:-1])
        for _ in range(5):
            d = rng.normal(size=3); d /= np.linalg.norm(d)
            v += np.sin(p @ d * scale * rng.uniform(.7, 1.5) + rng.uniform(0, 6.28))
        return v / 3

    def sleeve_folds(self, amount=1.):
        t, a, n = self.along, self.turn, self.noise(3, 40)
        inner = .5 + .5 * np.cos(a)
        crook = bump((t - 1.0) / .34) * inner * np.sin(t * 44 + 1.7 * np.sin(a) + n)
        spiral = bump((t - .55) / .6) * np.sin(2 * a + t * 13 + n) * .55
        cuff = bump((t - 1.86) / .24) * np.sin(7 * a + 2 * n) * .75
        return (crook * .0036 + spiral * .0024 + cuff * .0021) * amount * self.armness

    def leg_folds(self, amount=1., cuff=1.8):
        t, a, n = self.along, self.turn, self.noise(5, 36)
        back = .5 - .5 * np.cos(a)
        knee = bump((t - 1.02) / .3) * back * np.sin(t * 38 + 1.4 * np.sin(a) + n)
        crotch = bump((t + .02) / .42) * np.sin(3.2 * a + t * 17 + n) * .8
        stack = bump((t - cuff) / .3) * np.sin(t * 52 + 1.3 * np.sin(a + n) + n) * 1.1
        drape = bump((t - .9) / 1.2) * np.sin(2 * a + 1.5 * t + n) * .5
        return (knee * .0044 + crotch * .0036 + stack * .0042 + drape * .0035) * amount * self.legness

    def body_folds(self, waist=.615, amount=1.):
        n, a = self.noise(7, 26), self.turn
        gather = bump((self.y - waist) / .075) * np.sin(15 * a + 2.2 * n) * .0030
        pull = bump((np.abs(self.x) - .075) / .06) * bump((self.y - .72) / .10) * np.sin(self.y * 105 + np.abs(self.x) * 82 + n) * .0030
        blouse = bump((self.y - waist - .035) / .055) * .0075
        broad = np.sin(self.y * 31 + 3 * np.sin(a) + 2 * n) * .0016
        return (gather + pull + blouse + broad) * amount * self.bodyness

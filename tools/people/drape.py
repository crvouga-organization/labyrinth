"""A short cape, let fall over a body with its arms at its sides.

Cut on the pose the base body stands in, arms half raised, a cape comes down
with them like a board. So the arms are lowered first, the cloth falls and
folds where it will, and then every corner is taken back to that first pose
by the same weights that will lower it again in the game.
"""
import numpy as np
from scipy import sparse
from scipy.spatial import cKDTree
from pieces import ease
from raw import BONE, normals

ROWS, COLUMNS, GAP = 11, 56, .0040
FULL, FOLD = .74, .15


def swing(a, b):
    """The least rotation that takes direction a to b."""
    a, b = a / np.linalg.norm(a), b / np.linalg.norm(b)
    v, c = np.cross(a, b), a @ b
    x = np.array([[0, -v[2], v[1]], [v[2], 0, -v[0]], [-v[1], v[0], 0]])
    return np.eye(3) + x + x @ x / (1 + c)


class Mantle:
    def __init__(self, k, collar, low):
        self.k, self.collar, self.low = k, collar, low
        self.arms = [sum(k.w[:, BONE[b + s]] for b in ('arm.', 'fore.', 'twist.', 'hand.')) + sum(k.w[:, i] for b, i in BONE.items() if b[0] == 'f' and b[1].isdigit() and b.endswith(s)) for s in 'LR']
        self.mean = k.builds.mean
        body, _ = self.lowered(self.mean)
        self.body = body
        self.near = np.flatnonzero((body[:, 1] > .60) & (body[:, 1] < .90))
        self.lies = self.fall()
        tree = cKDTree(body[self.near])
        d, i = tree.query(self.lies.reshape(-1, 3), 24)
        v = np.exp(-(d / .022) ** 2); v /= v.sum(1, keepdims=True)
        self.follow = sparse.csr_matrix((v.ravel(), (np.repeat(np.arange(len(i)), 24), self.near[i].ravel())), (len(i), len(body)))
        down = np.linspace(0, 1, ROWS)[:, None]
        w = np.stack([(self.follow @ a).reshape(ROWS, COLUMNS) for a in self.arms]) * ease(down * 1.6) * .5
        for _ in range(6): w = (w + np.roll(w, 1, 2) + np.roll(w, -1, 2)) / 3
        self.w = w.reshape(2, -1)

    def turns(self, q):
        out = []
        for s, side in (('l', 1), ('r', -1)):
            at, elbow = self.k.raw.joint(q, s + '-shoulder'), self.k.raw.joint(q, s + '-elbow')
            out.append((swing(elbow - at, np.array([.07 * side, -.99, .02])), at))
        return out

    def lowered(self, q):
        # Over the thickest thing that is worn under it.
        k = self.k
        s = k.sub @ q
        for _ in range(4): s = k.softer @ s
        s = s + normals(s, k.tris) * .0118 + .5 * k.falls(s)
        out, turns = s.copy(), self.turns(q)
        for a, (r, at) in zip(self.arms, turns): out += a[:, None] * ((s - at) @ r.T + at - s)
        return out, turns

    def fall(self):
        """The cloth settles under its own weight, a little stiff and never through the body."""
        a = np.arange(COLUMNS) * 2 * np.pi / COLUMNS
        f = np.linspace(0, 1, ROWS)[:, None]
        neck = self.collar(self.mean, a)
        out = np.stack([np.sin(a), 0 * a, np.cos(a)], 1)
        long = .118 + .062 * np.abs(np.sin(a)) ** 1.5 - .006 * np.cos(a) + (.700 - self.low)
        x = neck[None] + (out * [1.25, 0, .95])[None] * (f * long)[..., None] + np.array([0, .006, 0]) * np.sin(np.pi * f)[..., None]
        rng = np.random.default_rng(11)
        x[2:, :, 1] += .004 * np.sin(9 * a + .8 * np.sin(2 * a)) + rng.uniform(-.0008, .0008, (ROWS - 2, COLUMNS))
        pts, tris = self.body, self.k.tris
        n = normals(pts, tris)
        near = self.near; tree = cKDTree(pts[near])
        along = np.broadcast_to(long / (ROWS - 1), (ROWS - 1, COLUMNS))
        # More cloth goes round at the hem than the body needs there. That is what folds.
        first = np.linalg.norm(neck - np.roll(neck, -1, 0), axis=1)
        round_ = first[None] + FULL * 2 * np.pi / COLUMNS * (f * long)
        lean = np.hypot(along, (round_[1:] + round_[:-1]) / 2)
        old = x.copy()

        def pull(p, q, rest, stiff, push=1.):
            # Cloth can be pulled tight. Pushed together it only folds.
            d = q - p; l = np.linalg.norm(d, axis=-1, keepdims=True)
            by = .5 * stiff * (1 - rest[..., None] / np.maximum(l, 1e-6))
            return d * np.where(by < 0, by * push, by)
        for step in range(420):
            v = (x - old) * .965; old = x.copy()
            x[1:] += v[1:] + np.array([0, -.00011, 0])
            for _ in range(3):
                for odd in (0, 1):
                    i = np.arange(odd, ROWS - 1, 2)
                    d = pull(x[i], x[i + 1], along[i], 1); x[i] += d; x[i + 1] -= d
                    c = np.arange(odd, COLUMNS, 2); e = (c + 1) % COLUMNS
                    d = pull(x[:, c], x[:, e], round_[:, c], .9, FOLD); x[:, c] += d; x[:, e] -= d
                    for by in (1, -1):
                        e = np.roll(np.arange(COLUMNS), -by)
                        d = pull(x[i], x[i + 1][:, e], lean[i], .25, 0)
                        x[i] += d; y = np.zeros_like(d); y[:, e] = d; x[i + 1] -= y
                # Stiff wool does not fold sharper than this.
                x[1:] += .03 * ((np.roll(x, 1, 1) + np.roll(x, -1, 1)) / 2 - x)[1:]
                x[1:-1] += .06 * ((x[2:] + x[:-2]) / 2 - x[1:-1])
                x[0] = neck
            p = x[1:].reshape(-1, 3)
            d, i = tree.query(p, 6)
            v = np.exp(-(d / .010) ** 2) + 1e-9; v /= v.sum(1, keepdims=True)
            m = (n[near[i]] * v[..., None]).sum(1); m /= np.linalg.norm(m, axis=1, keepdims=True)
            off = ((p[:, None] - pts[near[i]]) * m[:, None]).sum(2)
            off = (off * v).sum(1)
            keep = GAP * np.ones((ROWS - 1) * COLUMNS)
            out_ = np.maximum(0, keep - off)
            x[1:] = (p + m * out_[:, None]).reshape(ROWS - 1, COLUMNS, 3)
            # It rubs on what it lies on.
            held = (out_ > 0).reshape(ROWS - 1, COLUMNS, 1)
            old[1:] = np.where(held, old[1:] + .6 * (x[1:] - old[1:]), old[1:])
        return x

    def __call__(self, q):
        body, turns = self.lowered(q)
        x = self.lies.reshape(-1, 3) + self.follow @ (body - self.body)
        m, by = np.broadcast_to(np.eye(3), (len(x), 3, 3)).copy(), x.copy()
        for w, (r, at) in zip(self.w, turns):
            m += w[:, None, None] * (r - np.eye(3)); by -= w[:, None] * (at - r @ at)
        x = np.linalg.solve(m, by[..., None])[..., 0].reshape(ROWS, COLUMNS, 3)
        # Turned under at the hem.
        return np.concatenate([x, (x[-1] + .16 * (x[-2] - x[-1]) + ([0, 0, .0] - x[-1]) * [.05, 0, .05])[None]])

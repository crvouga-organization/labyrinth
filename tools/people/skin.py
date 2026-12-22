"""The bare parts of the body: what clothes leave open."""
import numpy as np
from raw import BONE, fan, normals
from pieces import KIND, SLOT, Piece, bump, clip, ease


def skin(k):
    raw, mean = k.raw, k.builds.mean
    q = raw.quads('body')
    ids = np.unique(q); back = np.full(len(raw.points), -1); back[ids] = np.arange(len(ids))
    t, p, w = fan(back[q]), mean[ids], raw.weights[ids]
    m = k.measure(p, w)
    x, y, z = p.T
    ax = np.abs(x)
    n = normals(p, t)
    along, arm, leg = m['along'], m['isarm'], m['isleg']

    # Where blood shows: 0 is plain skin, 1 is the lip itself.
    lips = np.zeros(len(p))
    for a in ('upper', 'lower'):
        d = np.linalg.norm(raw.target(f'mouth/mouth-{a}lip-volume-incr'), axis=1)[ids]
        lips = np.maximum(lips, ease((d / d.max() - .36) / .22) * (z > .07))
    ear = np.linalg.norm(raw.target('ears/l-ear-wing-incr') + raw.target('ears/r-ear-wing-incr'), axis=1)[ids]
    ear = np.clip(ear / ear.max() * 2, 0, 1)
    spot = lambda c, r: bump(np.linalg.norm((p - c) * [1, 1, .6], axis=1) / r)
    eye = raw.joint(mean, 'l-eye'); nose = p[np.argmax(z * (y > .895) * (y < .925))]
    cheek = np.maximum(spot([.031, .911, .078], .022), spot([-.031, .911, .078], .022))
    flush = np.maximum.reduce([lips, .62 * ear, .34 * cheek, .56 * spot(nose, .019)])
    lidded = np.maximum(spot(eye + [0, 0, .012], .020), spot(eye * [-1, 1, 1] + [0, 0, .012], .020))
    flush = np.maximum(flush, .20 * lidded * (z > .05))
    for s in 'lr':
        for f in range(1, 6):
            for b in range(2, 5):
                flush = np.maximum(flush, (.62 if b == 4 else .5) * bump(np.linalg.norm(p - raw.joint(mean, f'{s}-finger-{f}-{b}'), axis=1) / (.012 if b < 4 else .016)))
        flush = np.maximum(flush, .35 * bump(np.linalg.norm(p - raw.joint(mean, s + '-elbow'), axis=1) / .03))
        flush = np.maximum(flush, .30 * bump(np.linalg.norm(p - raw.joint(mean, s + '-knee'), axis=1) / .04))
    # The eye lies deep. Skin is thin and dark there, most of all at the nose.
    inner = np.maximum(spot([eye[0] * .62, eye[1] - .001, eye[2] + .010], .013), spot([-eye[0] * .62, eye[1] - .001, eye[2] + .010], .013))
    hollow = np.clip(.22 * np.maximum(spot(eye + [0, .004, .012], .024), spot(eye * [-1, 1, 1] + [0, .004, .012], .024)) + .16 * inner, 0, .34) * (z > .04)
    # Where a shaved beard would show.
    jaw = np.interp(ax, [0, .012, .022, .034, .046], [.905, .904, .899, .909, .930])
    shave = ease((jaw - y) / .008) * ease((y - .850) / .014) * ease((z - .010) / .02) * (1 - lips) * (1 - ear) * (~arm)
    shave = np.where(y < .84, 0, shave)

    inside = np.zeros(len(p), bool)       # the bag of the mouth
    tag = raw.groups['joint-mouth'] if 'joint-mouth' in raw.groups else None
    centre = np.array([0, .8888, .036])
    deep = (np.abs(y - centre[1]) < .022) & (ax < .032) & (z > .030) & (z < .098)
    inside = deep & (n @ [0, 0, 1.] < .75) & (np.linalg.norm((p - centre) * [1, 1.2, 1], axis=1) < .038) & (lips < .25) & (z < centre[2] + .004) & (y > .868)
    slot = np.where(inside, SLOT['mouth'], SLOT['skin'])
    face = np.clip(np.maximum.reduce([lips, lidded, spot(nose, .022), .6 * cheek]), 0, 1)
    front = ease((z - .045) / .03) * ease((y - .868) / .01) * ease((.972 - y) / .012)
    round_mouth = bump(np.linalg.norm((p - centre) * [.7, 1, .12], axis=1) / .024)
    heavy = np.where(inside, .02, 1 + 4 * front + np.maximum(14 * face * (z > .03), 34 * round_mouth) + 1.5 * (ear > .2))

    def part(name, field, budget, heavy=heavy):
        f, cut = clip(t, field)
        lock = np.zeros(cut.shape[0], np.uint8)
        from pieces import border
        rim = border(f)
        if rim: lock[np.unique(rim)] = 1
        pick = np.asarray(cut.argmax(1)).ravel()
        piece = Piece(name, lambda q_, cut=cut: cut @ q_[ids], f, cut @ w, slot[pick], KIND['skin'], np.zeros((cut.shape[0], 2)), budget, locks=lock, heavy=cut @ heavy)
        piece.flush, piece.shave = cut @ flush, cut @ shave
        piece.tone = piece.tone * (1 - cut @ hollow) * np.where(slot[pick] == SLOT['mouth'], .12, 1)
        piece.fine = lambda q_, cut=cut: cut @ normals(q_[ids], t)
        return piece
    limb = lambda on, a, b=9.: np.where(on, np.minimum(along - a, b - along), -.05)
    head = np.where(arm | leg, -.02, y - (.775 + .020 * (1 - bump(m['turn'] / 1.2))))
    return [part('skin.head', head, (3000, 520, 130)),
            part('skin.hands', limb(arm, 1.74), (1080, 210, 40)),
            part('skin.forearms', limb(arm, 1.02), (1240, 250, 56)),
            part('skin.calves', limb(leg, 1.04, 1.99), (260, 80, 24)),
            part('skin.feet', limb(leg, 1.93), (560, 120, 32))]

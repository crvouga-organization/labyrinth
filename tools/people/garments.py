"""The wardrobe. Every number is a share of stature."""
import numpy as np
from raw import BONE, normals
from pieces import KIND, SLOT, Tailor, bump, ease

TAU = 2 * np.pi


def garments(k: Tailor):
    out = []
    arm, leg, t, y, x, turn = k.isarm, k.isleg, k.along, k.y, k.x, k.turn
    front = .5 + .5 * np.cos(turn)
    open_neck = .826 + .020 * (1 - front) - .030 * bump(turn / .5)
    high_neck = .846 + .012 * (1 - front)

    def top(low, neck, sleeve, hole=None):
        """Positive over the chest and the arms down to `sleeve`."""
        body = np.minimum(neck - y, y - low) * 10
        f = np.where(arm, sleeve - t, np.where(leg, -1, body))
        # Limits of a thigh still count as hip above the crotch line.
        f = np.where(leg, (y - low) * 10, f)
        return np.minimum(f, (hole - k.arms) if hole is not None else 9)

    def bottom(high, hem):
        return np.where(leg, hem - t, np.where(arm, -1, (high - y) * 10))

    cloth, linen, coat = KIND['cloth'], SLOT['linen'], SLOT['coat']
    upper = k.armness * bump((t - .50) / .62)
    tight = -.0040 * bump((y - .609) / .017) * k.bodyness
    loose = .0054 + .0035 * bump((y - .70) / .12) * k.bodyness
    sleeve = .0004 + .0052 * bump((t - 1.62) / .5) + .001 * bump((t - .6) / .5)

    def wrist(away, band):
        """A sleeve is full on the forearm and gathered into a plain band at the wrist."""
        close = ease((t - 1.62) / .15) * k.armness
        return (away + .0016 * bump((t - 1.54) / .13) * k.armness) * (1 - close) + band * close
    # The tail of a shirt goes inside the waistband, not through it.
    tail = np.where(y < .7, ease((y - .592) / .020), 1.) * (1 - k.armness) + k.armness
    out.append(k.shell('shirt', top(.572, open_neck, 1.92), wrist(loose + sleeve * k.armness + k.body_folds() + k.sleeve_folds(1.3), .0032) * tail + .0012 * (1 - tail), linen, cloth, (1240, 330, 80), hang=.6))
    roll = bump((t - 1.12) / .10) * k.armness
    out.append(k.shell('rolled', top(.572, open_neck, 1.19), (loose + k.armness * (.002 + .004 * bump((t - .8) / .5)) + k.body_folds() + k.sleeve_folds(1.1) + roll * (.0060 + .0015 * np.sin(t * 190))) * tail + .0012 * (1 - tail),
                       linen, cloth, (1080, 290, 72), tone=1 - .25 * bump((t - 1.0) / .03) * k.armness))

    def cutout(low, back, half):
        """A neckline between two straps that go right over the shoulders."""
        ahead = ease(.5 + 1.5 * np.cos(turn))
        return (low + (back - low) * (1 - ahead)) + .20 * ease((np.abs(x) - half * .15 * ahead - half * .55 * (1 - ahead)) / (half * (1.15 - .4 * (1 - ahead))))
    deep = cutout(.705, .826, .050)
    # Under a vest or a jerkin only the arms and the open neck are ever seen.
    show = np.maximum(k.arms - .24, (y - (deep - .012)) * 10)
    # What is covered lies flat, or it comes through.
    flat = np.where(k.arms < .42, .28 + .72 * ease((y - deep + .004) / .012), 1.)
    out.append(k.shell('undershirt', np.minimum(top(.545, open_neck, 1.92), show), wrist(loose * .8 + sleeve * k.armness + k.sleeve_folds(1.3), .0032) * flat, linen, cloth, (800, 220, 56)))
    out.append(k.shell('underrolled', np.minimum(top(.545, open_neck, 1.19), show), (loose * .8 + k.armness * (.002 + .004 * bump((t - .8) / .5)) + k.sleeve_folds(1.1)) * flat + roll * (.0072 + .0015 * np.sin(t * 190)),
                       linen, cloth, (660, 180, 48), tone=1 - .25 * bump((t - 1.0) / .03) * k.armness))
    # A work smock keeps its fullness above the belt.
    out.append(k.shell('smock', top(.594, open_neck, 1.88), wrist(.0074 - .0026 * upper + .005 * k.armness * bump((t - 1.45) / .6) + tight + k.body_folds(amount=1.5) + k.sleeve_folds(1.6), .0040), coat, cloth, (1240, 330, 80), smooth=3, hem=.005, hang=.45))
    out.append(k.shell('vest', top(.548, deep, 9, .42), .0130 + .002 * bump((y - .56) / .05) + k.body_folds(amount=.45), coat, cloth, (620, 170, 44), smooth=4, hem=.006,
                       tone=1 - .35 * bump(np.abs(turn) / .035) * (y < .73)))
    laced = cutout(.752, .800, .066)
    out.append(k.shell('bodice', top(.609, laced, 9, .40), .0118 + k.body_folds(amount=.3), coat, cloth, (560, 150, 40), smooth=4, hem=.005,
                       tone=1 - .5 * bump(np.sin(y * 260) / .35) * bump(np.abs(np.abs(turn) - .07) / .03) - .3 * bump(turn / .02)))
    tabs = .0022 * np.sin(9 * turn) * bump((y - .52) / .07)
    out.append(k.shell('jerkin', top(.515, high_neck - .012, .20), .0150 + .0055 * k.armness * bump((t - .10) / .16) + tabs + k.body_folds(amount=.25), SLOT['leather'], KIND['leather'], (820, 210, 52), smooth=5, hem=.007,
                       tone=1 - .4 * np.maximum(bump(turn / .035), bump((np.abs(turn) - 1.62) / .05)) * k.bodyness))
    out.append(k.shell('mail', top(.535, high_neck - .004, .78), .0135 + .003 * bump((t - .6) / .4) * k.armness + k.body_folds(amount=.7), SLOT['metal'], KIND['mail'], (900, 230, 56), smooth=4, hem=.004, hang=.8))
    turnback = np.where(t > 1.58, .0045, 0) * k.armness
    # A collar lies on the neck, and leaves room in front for a chin that sinks.
    stands = high_neck - .013 * front ** 3
    lies = .0098 * ease((y - stands + .040) / .032) * k.bodyness
    out.append(k.shell('coat', top(.594, stands, 1.88), .0140 - lies - .0035 * upper + tight + turnback + k.body_folds(amount=.7) + k.sleeve_folds(1.5) * (1 - ease((t - 1.5) / .1)), coat, cloth, (1320, 340, 84), smooth=4, hem=.008, hang=.7,
                       tone=1 - .45 * np.maximum(bump((t - 1.585) / .035) * k.armness, bump((turn - .10) / .03) * k.bodyness)))
    wool = KIND['wool']
    out.append(k.shell('jumper', top(.540, high_neck + .002, 1.90), wrist(.0090 - .0026 * upper + .0035 * bump((y - .555) / .02) * k.bodyness + k.body_folds(amount=.8) + k.sleeve_folds(1.2), .0056),
                       SLOT['wool'], wool, (1180, 310, 76), smooth=4, hem=.006, hang=.5))

    legs = SLOT['legs']
    waist = .604
    out.append(k.shell('trousers', bottom(waist, 1.90), .0062 + .0060 * bump((t - 1.3) / .8) * k.legness + .004 * bump((t - .1) / .5) * k.legness + k.leg_folds(1.3, 1.78), legs, cloth, (980, 270, 64), smooth=3, hem=.005))
    # Tucked into boots the cloth bags over the top and is gone below it.
    out.append(k.shell('tucked', bottom(waist, 1.52), .0062 + .0075 * bump((t - 1.18) / .24) * k.legness + .004 * bump((t - .1) / .5) * k.legness - .004 * ease((t - 1.30) / .10) * k.legness + k.leg_folds(1.3, 1.22) * (t < 1.36), legs, cloth, (820, 230, 56), smooth=3, hem=.005))
    out.append(k.shell('breeches', bottom(waist, 1.17), .0066 + .0100 * bump((t - .85) / .34) * k.legness + .005 * bump((t - .3) / .5) * k.legness + k.leg_folds(1.3, 1.02), legs, cloth, (820, 230, 56), smooth=3, hem=.005))
    out.append(k.shell('stockings', np.where(leg, np.minimum(t - .98, 1.96 - t), -1), .0026 + .0010 * np.sin(t * 60 + 2 * np.sin(turn)) * bump((t - 1.75) / .2), SLOT['wool'], wool, (330, 96, 24), smooth=1, hem=.002))

    # Boots and shoes take their shape from the foot, filled out over the toes.
    foot = k.w[:, [BONE['foot.L'], BONE['foot.R'], BONE['toe.L'], BONE['toe.R']]].sum(1)
    heel = {s: k.j(f'{s}-ankle') for s in 'lr'}
    sole = -.0072

    def last(o, p, under):
        """Flatten the bottom, square the toe and give the sole a lip. What counts as
        bottom is settled once, or mixing several builds would tear it."""
        o = o.copy()
        for i, s in enumerate('lr'):
            on = (foot > .3) & (k.side == i)
            c = k.raw.joint(p, s + '-ankle')
            toe = k.raw.joint(p, s + '-foot-2')
            d = toe - c; d[1] = 0; long_ = np.linalg.norm(d); d /= long_
            along = (o[on] - c) @ d / long_
            over = np.array([d[2], 0, -d[0]])
            off = (o[on] - c) @ over
            wide = np.interp(along, [-.45, -.2, .2, .6, .95, 1.2], [.021, .0245, .0225, .0285, .026, .012])
            keep = np.clip(off, -wide, wide * 1.0)
            o[on] += (keep - off)[:, None] * over * .9
            o[on, 1] = np.where(along > .55, np.minimum(o[on, 1], .036 - .010 * ease((along - .55) / .6)), o[on, 1])
        o[:, 1] += (sole - o[:, 1]) * under
        return o

    def footwear(name, high, budget, cuff, slack):
        f = np.where(leg, t - high, -1)
        away = .0062 + .0014 * foot + slack * bump((t - 1.62) / .4) * (1 - foot)
        ring = cuff * bump((t - high - .05) / .06)
        crease = .0022 * np.sin(t * 70 + 1.2 * np.sin(turn)) * bump((t - 1.88) / .16) * (1 - foot * .4)
        low = foot * ease((.013 - y) / .004)
        slot = SLOT['leather']
        out_ = away + ring + crease
        s = k.sub @ k.builds.mean
        for _ in range(5): s = k.softer @ s
        under = ease((.0150 - (s + normals(s, k.tris) * out_[:, None])[:, 1]) / .0060) * (foot > .3)
        return k.shell(name, f, out_, slot, KIND['leather'], budget, smooth=5, hem=.004, move=lambda o, p: last(o, p, under),
                       tone=1 - .35 * bump((t - high - .115) / .02) * (cuff > 0) - .55 * low)
    out.append(footwear('boots', 1.33, (860, 220, 60), .0070, .0070))
    out.append(footwear('shoes', 1.885, (560, 150, 44), 0, 0))

    # Skirts hang from the belt. Their folds open towards the hem.
    top_y = .612

    def flared(name, low, gap, flare, folds, slot, kind, budget, away=.010, level=None, thick=True, columns=72, spread=0.):
        cols = columns if gap == 0 else columns + 1
        lv = np.linspace(0, 1, 12)
        a = np.linspace(0, TAU, cols, endpoint=False) if gap == 0 else np.linspace(gap, TAU - gap, cols)
        hem = np.full(cols, float(low)) + (0 if level is None else level(a))
        rng = np.random.default_rng(int(1000 * low) + 17)
        ph, amp = rng.uniform(0, TAU, 4), rng.uniform(.6, 1.2, cols)
        n = 11 if folds else 0

        def make(p):
            top_ = top_y
            rowsy = np.linspace(top_, .10, 24)
            g, _ = k.drape(p, cols, rowsy, a[0], a[-1] + (TAU / cols if gap == 0 else 0))
            g0 = g
            res = np.zeros((len(lv) + (2 if thick else 0), cols, 3))
            for i, f in enumerate(lv):
                yy = top_ + (hem - top_) * f
                fi = np.interp(-yy, -rowsy, np.arange(len(rowsy)))
                lo = np.minimum(fi.astype(int), len(rowsy) - 2); fr = (fi - lo)[:, None]
                q = g0[lo, np.arange(cols)] * (1 - fr) + g0[lo + 1, np.arange(cols)] * fr
                q[:, 1] = yy
                r = np.stack([np.sin(a), np.zeros(cols), np.cos(a)], 1)
                wave = np.sin(n * a + ph[0] + .8 * np.sin(3 * a + ph[1])) + .45 * np.sin(2 * n * a + ph[2] + 2 * f)
                q += r * (away + flare * f ** 1.3 + folds * (.25 + f) * wave * (.5 + .5 * f))[:, None]
                q[:, 1] += .004 * f * np.sin(5 * a + ph[3])
                if gap: q[:, 0] += np.sign(np.sin(a)) * spread * f * bump((np.minimum(a, TAU - a) - gap) / .5)
                res[i] = q
            if thick:
                r = np.stack([np.sin(a), np.zeros(cols), np.cos(a)], 1)
                res[len(lv)] = res[len(lv) - 1] - r * .006 + [0, .001, 0]
                res[len(lv) + 1] = res[len(lv) - 2] - r * .008
            return res
        m = make(k.builds.mean)
        r, c = m.shape[:2]
        w = np.zeros((r, c, k.w.shape[1]))
        down = np.clip((top_y - m[..., 1]) / .5, 0, 1)
        left = ease(.5 + m[..., 0] / .11)
        hip = ease(np.clip((top_y - .02 - m[..., 1]) / .10, 0, 1)) * .97
        # Below the belt it lies on the trousers and has to go where they go, or
        # they come through as soon as somebody sits down.
        under = k.near(m.reshape(-1, 3)).reshape(r, c, -1)
        leg = sum(under[..., BONE[b + s]] for b in ('thigh.', 'shin.') for s in 'LR')
        hip += (leg - hip) * (1 - ease((down - .30) / .24))
        # In front it hangs from the knee. Behind, a calf that swings back takes it along.
        shin = ease(np.clip((.33 - m[..., 1]) / .14, 0, 1)) * (.60 + .38 * ease(.5 - m[..., 2] / .06))
        for s, share in (('L', left), ('R', 1 - left)):
            w[..., BONE['thigh.' + s]] = hip * share * (1 - shin)
            w[..., BONE['shin.' + s]] = hip * share * shin
        w[..., BONE['pelvis']] = 1 - hip
        f = np.concatenate([lv, [1, .9]]) if thick else lv
        wave = np.sin(n * a + ph[0] + .8 * np.sin(3 * a + ph[1]))
        tone = 1 + (.20 * wave if folds else 0) * np.minimum(1, f + .2)[:, None] - .30 * bump(f / .10)[:, None]
        tone[-2:] *= .45 if thick else 1
        lock = np.zeros((r, c), np.uint8); lock[0] = 1
        return k.sheet(name, make, slot, kind, budget, closed=gap == 0, tone=tone, w=w, lock=lock)
    out.append(flared('smockskirt', .435, 0, .016, .0042, coat, cloth, (430, 120, 34)))
    out.append(flared('coatskirt', .330, .035, .030, .0050, coat, cloth, (520, 140, 36), away=.0170, spread=.004))
    out.append(flared('longskirt', .070, 0, .046, .0085, legs, cloth, (820, 220, 48), away=.009))
    out.append(flared('mailskirt', .455, 0, .010, .0026, SLOT['metal'], KIND['mail'], (340, 96, 30), away=.0135))
    out.append(flared('jerkinskirt', .470, .10, .012, .0020, SLOT['leather'], KIND['leather'], (360, 100, 30), away=.0150))

    # An apron is a panel from the breastbone to the knee.
    def apron(p):
        cols, lv = 25, np.linspace(0, 1, 10)
        a = np.linspace(-1.12, 1.12, cols)
        g, _ = k.drape(p, 73, np.linspace(top_y, .30, 16), -np.pi, np.pi)
        ang = np.linspace(-np.pi, np.pi, 73)
        res = []
        s = k.sub @ p
        for f in np.linspace(0, 1, 6):       # the bib
            yy = .775 + (top_y - .775) * f
            r, ra = k.ring(p, yy, 48, layer=s)
            wide = .50 + .62 * ease((f - .55) / .45)
            b = np.linspace(-wide, wide, cols)
            q = np.stack([np.interp(b % TAU, np.append(ra, TAU), np.append(r[:, i], r[0, i])) for i in range(3)], 1)
            q += np.stack([np.sin(b), 0 * b, np.cos(b)], 1) * (.0190 + .0085 * f)
            q[:, 1] = yy
            res.append(q)
        for f in np.linspace(.12, 1, 8):
            i = f * 15; lo = min(int(i), 14); row = g[lo] * (1 - i + lo) + g[lo + 1] * (i - lo)
            q = np.stack([np.interp(a, ang, row[:, j]) for j in range(3)], 1)
            fold = .0045 * np.sin(7 * a + 1.1) * f + .002 * np.sin(17 * a + 2) * f
            q += np.stack([np.sin(a), 0 * a, np.cos(a)], 1) * (.0255 + .034 * f ** 1.2 + fold)[:, None]
            res.append(q)
        return np.array(res)
    m = apron(k.builds.mean)
    w = k.near(m.reshape(-1, 3)).reshape(m.shape[0], m.shape[1], -1)
    for i in range(6, len(m)):
        f = (i - 5) / 8
        left = ease(.5 + m[i, :, 0] / .12); hip = .72 * ease(f * 1.4)
        w[i] = 0; w[i, :, BONE['pelvis']] = 1 - hip; w[i, :, BONE['thigh.L']] = hip * left; w[i, :, BONE['thigh.R']] = hip * (1 - left)
    tone = np.ones(m.shape[:2]); tone[0] = .7; tone[-1] = .72; tone[5] = .6; tone[:, [0, -1]] *= .75
    out.append(k.sheet('apron', apron, SLOT['trim'], cloth, (330, 96, 26), closed=False, w=w, tone=tone, lift=2))

    # Belts and straps lie on whatever is worn, so they come in two sizes.
    def band(name, height, half, away, slot, kind, budget, thick=.0045, sag=.006, wave=0.):
        def make(p):
            res = []
            for dy, d in ((half * .9, 0), (half, thick * .8), (half * .3, thick * 1.12), (-half * .3, thick * 1.12), (-half, thick * .8), (-half * .9, 0)):
                r, a = k.ring(p, height, 40)
                q = r + np.stack([np.sin(a), 0 * a, np.cos(a)], 1) * (away + d + wave * np.sin(3 * a + dy * 300))[:, None]
                q[:, 1] = height + dy - sag * np.cos(a) + wave * np.sin(5 * a)
                res.append(q)
            return np.array(res)
        return k.sheet(name, make, slot, kind, budget, tone=np.array([.5, .9, 1, 1, .9, .5])[:, None], lift=2)
    for size, away in (('', .0165), ('.wide', .0230)):
        out.append(band('belt' + size, .612, .0115, away, SLOT['leather'], KIND['leather'], (240, 72, 0)))
        out.append(band('sash' + size, .612, .0200, away, SLOT['trim'], cloth, (300, 80, 18), thick=.006, wave=.0016))
    return out

"""Named builds of the base body. A build is one full set of points.

Heights are normalised so that everybody stands on 0 and reaches 1. The game
multiplies by a person's own height. Every morph is a difference from the
same average adult, so any mixture of them is a plausible person.
"""
import numpy as np
from raw import BONE, FACE as FEATURES

EVEN = {'caucasian': .34, 'african': .33, 'asian': .33}
BOTH = {'male': .5, 'female': .5}

# Signed axes of the face, one MakeHuman target each. l- stands for both sides.
FACE = '''head/head-oval head/head-round head/head-rectangular head/head-square head/head-triangular
head/head-invertedtriangular head/head-diamond head/head-fat-incr head/head-scale-vert-incr head/head-scale-horiz-incr
head/head-scale-depth-incr head/head-age-incr forehead/forehead-trans-forward forehead/forehead-temple-incr forehead/forehead-nubian-incr
eyebrows/eyebrows-angle-up eyebrows/eyebrows-trans-down eyebrows/eyebrows-trans-forward
eyes/l-eye-scale-incr eyes/l-eye-trans-out eyes/l-eye-height2-incr eyes/l-eye-corner2-up eyes/l-eye-epicanthus-in eyes/l-eye-bag-incr eyes/l-eye-eyefold-down
nose/nose-scale-vert-incr nose/nose-scale-horiz-incr nose/nose-scale-depth-incr nose/nose-hump-incr nose/nose-curve-concave
nose/nose-point-up nose/nose-point-width-incr nose/nose-volume-incr nose/nose-width1-incr nose/nose-nostrils-width-incr
mouth/mouth-scale-horiz-incr mouth/mouth-upperlip-volume-incr mouth/mouth-lowerlip-volume-incr mouth/mouth-angles-up mouth/mouth-laugh-lines-in
chin/chin-prominent-incr chin/chin-width-incr chin/chin-height-incr chin/chin-cleft-incr chin/chin-jaw-drop-incr
cheek/l-cheek-bones-incr cheek/l-cheek-volume-incr cheek/l-cheek-inner-decr ears/l-ear-scale-incr ears/l-ear-wing-incr ears/l-ear-lobe-incr
neck/neck-double-incr'''.split()
BODY = ['male', 'old', 'child', 'heavy', 'thin', 'strong', 'slack', 'african', 'asian', 'belly', 'shoulders', 'hips', 'chestdeep', 'neckthick']


class Builds:
    def __init__(self, raw):
        self.raw = raw
        self.mean = self.settle(self.macro())
        self.scale = self.last
        raw.express(self.mean)
        self.names, self.deltas = [], []
        for name in BODY:
            self.names.append(name)
            self.deltas.append(self.settle(self.body(name)) - self.mean)
        self.body_count = len(self.names)
        for path in FACE:
            pair = [path] if '/l-' not in path else [path, path.replace('/l-', '/r-')]
            self.names.append(path.split('/')[-1].replace('l-', '', 1).replace('-incr', '').replace('-decr', ''))
            self.deltas.append(self.styled(self.macro(), sum(raw.target(p) for p in pair)))
        # The base face hangs its mouth a little. A calm one is level, and its jaw is shut far enough
        # for the lower lip to press against the upper.
        shut, hinge = np.radians(-.9), raw.joint(self.mean, 'head') - [0, .004, 0]
        turn = np.array([[1, 0, 0], [0, np.cos(shut), -np.sin(shut)], [0, np.sin(shut), np.cos(shut)]])
        self.mean = self.mean + raw.weights[:, [BONE['jaw']]] * ((self.mean - hinge) @ (turn.T - np.eye(3)))
        self.mean = self.mean + raw.weights[:, [BONE['lip.L'], BONE['lip.R']]].sum(1)[:, None] * [0, .0022, 0]

    def macro(self, gender=BOTH, age='young', muscle='average', weight='average', race=EVEN):
        t, r = self.raw.target, self.raw.points.copy()
        for g, a in gender.items():
            for c, b in race.items(): r += a * b * t(f'macrodetails/{c}-{g}-{age}')
            r += a * t(f'macrodetails/universal-{g}-{age}-{muscle}muscle-{weight}weight')
            # Laced, wrapped and belted cloth holds a chest closer than bare skin does.
            if g == 'female': r += .6 * a * t(f'breast/female-{age}-{muscle}muscle-{weight}weight-mincup-averagefirmness')
        return r

    def body(self, name):
        t = self.raw.target
        m = self.macro
        if name == 'male': return m({'male': 1})
        if name == 'old': return m(age='old')
        if name == 'child': return m(age='child')
        if name == 'heavy': return m(weight='max')
        if name == 'thin': return m(weight='min')
        if name == 'strong': return m(muscle='max')
        if name == 'slack': return m(muscle='min')
        if name in ('african', 'asian'): return m(race={name: 1})
        if name == 'belly': return m() + .8 * t('stomach/stomach-pregnant-incr')
        if name == 'shoulders': return m() + t('measure/measure-shoulder-dist-incr')
        if name == 'hips': return m() + t('hip/hip-scale-horiz-incr')
        if name == 'chestdeep': return m() + t('torso/torso-scale-depth-incr')
        return m() + t('neck/neck-scale-horiz-incr') + t('neck/neck-scale-depth-incr')

    def shape(self, p):
        """A light hand: slightly larger head, eyes and hands, all of it smooth."""
        r, w = self.raw, self.raw.weights
        p = p + .35 * (r.target('eyes/l-eye-scale-incr') + r.target('eyes/r-eye-scale-incr'))
        head = w[:, [BONE['head']] + FEATURES].sum(1) + .5 * w[:, BONE['neck']]
        q = p + (head * .075)[:, None] * (p - r.joint(p, 'neck'))
        for s in 'lr':
            c = r.joint(p, f's-hand'.replace('s-', s + '-'))
            m = w[:, [i for b, i in BONE.items() if b.endswith('.' + s.upper()) and (b.startswith('hand') or b[0] == 'f' and b[1].isdigit())]].sum(1)
            q += (m * .06)[:, None] * (p - c)
        return q

    def settle(self, p):
        p = self.shape(p)
        body = p[:13380]
        low, high = body[:, 1].min(), body[:, 1].max()
        self.last = 1 / (high - low)
        return (p - [0, low, 0]) * self.last

    def styled(self, base, delta):
        return (self.shape(base + delta) - self.shape(base)) * self.scale

    def mix(self, **amounts):
        p = self.mean.copy()
        for name, a in amounts.items(): p += a * self.deltas[self.names.index(name)]
        return p

# The triangles of one packed view by the name of its meshes, culled as view.js
# culls them: cost.py SCENE_DIRECTORY CAMERA [NAMES], where NAMES is a pattern
# for meshes that shall be listed one by one, with the place they stand at.
import json, sys, re, struct, collections
d, want = sys.argv[1], sys.argv[2]
s = json.load(open(d + '/scene.json')); bin_ = open(d + '/scene.bin', 'rb')
def read(at, n, f='f'):
    bin_.seek(at); return struct.unpack(f'<{n}' + f, bin_.read(n * struct.calcsize(f)))
cam = next(i for i, c in enumerate(s['cams']) if c['name'] == want)
F = s['cams'][cam]['frames'][0]; view = read(F['view'], 72); levels = None
if F.get('levels') is not None: bin_.seek(F['levels']); levels = bin_.read(100000)
def visible(b, M, pad=0):
    if not b: return True
    for r in range(3):
        for k in (-1, 1):
            v = M[15] + k * M[12 + r]
            for j in range(3):
                t = M[j * 4 + 3] + k * M[j * 4 + r]; v += t * (b[j + 3] + pad if t > 0 else b[j] - pad)
            if v < 0: return False
    return True
eye = view[64:67]
def shown(m):
    c = m.get('cam')
    if c is not None and c != cam and not (isinstance(c, list) and cam in c): return False
    if m.get('frame') not in (None, 0): return False
    if m.get('of') is not None and not (m['at'][0] <= levels[m['of']] <= m['at'][1]): return False
    if m['name'].startswith('mantle sprigs') and sum(max(m['box'][k] - eye[k], 0, eye[k] - m['box'][k + 3]) ** 2 for k in range(3)) >= 39 ** 2: return False
    return True
own = collections.defaultdict(lambda: [0, 0, 0, 0])
total = [0, 0]
for m in s['meshes']:
    if not shown(m): continue
    kind = re.sub(r' (cut )?\d+', '', m['name'])
    def count(p):
        if m.get('lists'):
            l = m['lists'][cam] and m['lists'][cam][0]; l = l and l[2 * p:2 * p + 2]; return m['count'] // 3 * l[1] if l and len(l) > 1 else 0
        return m['count'] // 3 * (m.get('placed') or 1)
    if len(sys.argv) > 3 and re.search(sys.argv[3], m['name']):
        b = m.get('box'); kind = m['name'] + (f" at {(b[0] + b[3]) / 2:.0f},{(b[2] + b[5]) / 2:.0f}" if b else '')
    e = own[kind]
    if m.get('shadow'):
        for k in range(3):
            if m.get('cascades') and not m['cascades'] >> k & 1: continue
            if visible(m.get('box'), view[16 * (k + 1):16 * (k + 2)], 1): e[0] += count(k + 1); e[3] += 1; total[0] += count(k + 1)
    if visible(m.get('box'), view[:16]):
        n = count(0); e[1] += n; e[3] += 1; total[1] += n
        if m['pass'] in ('opaque', 'cutout'): e[2] += n; total[1] += n
print(f"cast {total[0]}, seen with the depth pass {total[1]}, together {sum(total)}")
for k, e in sorted(own.items(), key=lambda x: -sum(x[1][:3])):
    if sum(e[:3]) > 4000: print(f"{sum(e[:3]):9} {k:34} cast {e[0]:8} seen {e[1]:8} depth {e[2]:8}")

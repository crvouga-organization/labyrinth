using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // What a surface is made of. The low bits are the shader's family, the
    // rest is the body that asks it for bind-space cloth, skin or hair.
    internal enum Hide : byte
    {
        Skin = 0 | 1 << 3,    // pores, and red light at the terminator
        Wet = 0 | 2 << 3,     // slime, tongues, eyes
        Fur = 0 | 3 << 3,     // strands along V
        Leather = 1 | 4 << 3, // worn grain: hide, chitin, horn
        Bark = Leather,
        Rock = 0 | 5 << 3,    // the same grain without the stain
        Cloth = 3 | 4 << 3,
        Metal = 2 | 4 << 3,
        Glow = 5              // an ember that burns by day as well
    }

    // A creature in its rest pose, bound to rigid joints. Metres, facing +Z,
    // standing on the origin. The surface is grown once, when a run is opened.
    internal sealed class Flesh
    {
        internal struct Corner
        {
            public Vector3 At, Normal;
            public Vector2 Cloth;  // bind-space metres
            public uint Dye;
            public Hide Hide;
            public byte One, Two;  // joints, the heavier one first
            public float Share;    // of the second, at most a half
        }

        public readonly Vector3[] Joints;
        public readonly Corner[] Corners;
        public readonly int[] Indices;
        public readonly float Reach; // radius of everything about the middle, for culling

        internal Flesh(Vector3[] joints, Corner[] corners, int[] indices)
        {
            Joints = joints; Corners = corners; Indices = indices;
            foreach (var c in corners) Reach = Max(Reach, c.At.Length());
        }

        // Where a corner goes when its joints have moved.
        public static Vector3 Place(in Corner c, Vector3[] joints, Bone[] bones, bool normal = false)
        {
            Vector3 from = normal ? c.Normal : c.At;
            Vector3 By(int k) => normal ? Vector3.Transform(from, bones[k].Turn) : bones[k].At + Vector3.Transform((from - joints[k]) * bones[k].Size, bones[k].Turn);
            return c.Share > 0 ? By(c.One) * (1 - c.Share) + By(c.Two) * c.Share : By(c.One);
        }

        internal struct Bone
        {
            public Vector3 At, Size;
            public Quaternion Turn;
            public Bone(Vector3 at, Quaternion turn) { At = at; Turn = turn; Size = Vector3.One; }

            // A point or a joint fixed to this one, given where it rests about it.
            public Vector3 Out(Vector3 local) => At + Vector3.Transform(local * Size, Turn);
        }
    }

    // Grows a skin over simple shapes. Each layer is one closed surface: the
    // smooth union of its shapes, walked by surface nets (Gibson 1998) and
    // pulled onto the exact field. Nearby joints share the corners between them.
    internal sealed partial class Sculptor
    {
        struct Shape
        {
            public int Joint;
            public byte Form;            // 0 ellipsoid, 1 tapered limb, 2 rounded slab
            public Vector3 A, B, Middle; // B: radii, far end or half extents
            public float R, S, Bound;
            public Quaternion Undo;
            public uint Dye;
            public Hide Hide;
            public bool Cut;
        }

        readonly List<Vector3> joints = new List<Vector3>();
        readonly List<int> parents = new List<int>();
        readonly List<Shape> shapes = new List<Shape>();
        readonly List<Flesh.Corner> corners = new List<Flesh.Corner>();
        readonly List<int> indices = new List<int>();

        // Of the layer being built.
        public Hide Hide = Hide.Skin;
        public uint Dye = 0x808080;
        public float Mottle = .16f, Grain = 9;      // how much the dye varies, and how finely per metre
        public float Rough, RoughGrain = 14;        // lumps in the surface itself, metres
        public Vector3 Flow = new Vector3(0, -1, 0); // the way hair lies, or water runs
        public uint Belly;                          // another dye for whatever faces down, or 0
        public float Loose = .06f;                  // how far joints share a surface, metres
        public float Thrift = 1;                    // of the corners each layer asks to keep, for a whole creature

        // Only a joint and the one it hangs from ever share a piece of skin.
        public int Joint(int parent, float x, float y, float z) { joints.Add(new Vector3(x, y, z)); parents.Add(parent); return joints.Count - 1; }
        public int Joint(int parent, Vector3 at) => Joint(parent, at.X, at.Y, at.Z);
        public Vector3 this[int joint] => joints[joint];
        public int Joints => joints.Count;
        public void Shift(int joint, Vector3 by) => joints[joint] += by;

        static uint Mix(uint a, uint b, float t) => Rgb(Vector3.Lerp(Rgb(a), Rgb(b), t));
        static Vector3 Rgb(uint c) => new Vector3(c >> 16 & 255, c >> 8 & 255, c & 255);
        static uint Rgb(Vector3 c)
        {
            c = Vector3.Clamp(c, Vector3.Zero, new Vector3(255));
            return (uint)(c.X + .5f) << 16 | (uint)(c.Y + .5f) << 8 | (uint)(c.Z + .5f);
        }

        // ------------------------------------------------------------ shapes

        public void Lump(int joint, Vector3 at, Vector3 size, Quaternion? turn = null, uint dye = 0, bool cut = false) => shapes.Add(new Shape
        {
            Joint = joint, Form = 0, A = at, B = size, Middle = at, Bound = Max(size.X, Max(size.Y, size.Z)), Undo = Quaternion.Conjugate(turn ?? Quaternion.Identity),
            Dye = dye == 0 ? Dye : dye, Hide = Hide, Cut = cut
        });

        public void Lump(int joint, Vector3 at, float r, uint dye = 0) => Lump(joint, at, new Vector3(r), null, dye);

        // Takes a hollow out: a socket, a mouth, the gap between two ribs.
        public void Hollow(int joint, Vector3 at, Vector3 size, uint dye = 0, Quaternion? turn = null) => Lump(joint, at, size, turn, dye, true);

        public void Limb(int joint, Vector3 a, Vector3 b, float ra, float rb, uint dye = 0) => shapes.Add(new Shape
        {
            Joint = joint, Form = 1, A = a, B = b, R = ra, S = rb, Middle = (a + b) * .5f, Bound = (b - a).Length() * .5f + Max(ra, rb),
            Undo = Quaternion.Identity, Dye = dye == 0 ? Dye : dye, Hide = Hide
        });

        public void Slab(int joint, Vector3 at, Vector3 half, float round, Quaternion? turn = null, uint dye = 0, bool cut = false) => shapes.Add(new Shape
        {
            Joint = joint, Form = 2, A = at, B = half - new Vector3(round), R = round, Middle = at, Bound = half.Length(),
            Undo = Quaternion.Conjugate(turn ?? Quaternion.Identity), Dye = dye == 0 ? Dye : dye, Hide = Hide, Cut = cut
        });

        static float Distance(in Shape s, Vector3 p)
        {
            switch (s.Form)
            {
                case 0:
                {
                    Vector3 q = Vector3.Transform(p - s.A, s.Undo) / s.B;
                    float k = q.Length();
                    if (k < 1e-4f) return -Min(s.B.X, Min(s.B.Y, s.B.Z));
                    float g = (q / s.B).Length();
                    return k * (k - 1) / g;
                }
                case 1:
                {
                    Vector3 d = s.B - s.A, q = p - s.A;
                    float t = Rules.Clamp(Vector3.Dot(q, d) / Max(1e-8f, d.LengthSquared()), 0, 1);
                    return (q - d * t).Length() - (s.R + (s.S - s.R) * t);
                }
                default:
                {
                    Vector3 q = Vector3.Abs(Vector3.Transform(p - s.A, s.Undo)) - s.B;
                    return Vector3.Max(q, Vector3.Zero).Length() + Min(0, Max(q.X, Max(q.Y, q.Z))) - s.R;
                }
            }
        }

        // ------------------------------------------------------------ noise

        static float Lattice(int x, int y, int z)
        {
            uint h = (uint)x * 0x8da6b343u ^ (uint)y * 0xd8163841u ^ (uint)z * 0xcb1ab31fu;
            h = (h ^ h >> 13) * 0x5bd1e995u;
            return (h >> 8 & 0xffff) / 65535f;
        }

        public static float Noise(Vector3 p)
        {
            int x = (int)Floor(p.X), y = (int)Floor(p.Y), z = (int)Floor(p.Z);
            float u = p.X - x, v = p.Y - y, w = p.Z - z;
            u = u * u * (3 - 2 * u); v = v * v * (3 - 2 * v); w = w * w * (3 - 2 * w);
            float Row(int j, int k) => Lattice(x, y + j, z + k) * (1 - u) + Lattice(x + 1, y + j, z + k) * u;
            return ((Row(0, 0) * (1 - v) + Row(1, 0) * v) * (1 - w) + (Row(0, 1) * (1 - v) + Row(1, 1) * v) * w) * 2 - 1;
        }

        // ------------------------------------------------------------ growing

        // Gather once for the field samples of a block or a corner. Reading a
        // Shape out of a List copies the whole transform on every sample.
        Shape[] near = Array.Empty<Shape>();
        int nearby;
        bool cuts;
        readonly Dictionary<int, float> pull = new Dictionary<int, float>();
        float blend;

        float Field(Vector3 p)
        {
            float sum = 0;
            for (int i = 0; i < nearby; i++)
            {
                ref readonly var s = ref near[i];
                if (s.Cut) continue;
                float d = Distance(s, p) / blend;
                if (d < 14) sum += Exp(-d);
            }
            float f = sum > 0 ? -blend * Log(sum) : blend * 14;
            if (Rough > 0) f += Rough * (Noise(p * RoughGrain) + .5f * Noise(p * RoughGrain * 2.1f));
            if (!cuts) return f;
            for (int i = 0; i < nearby; i++)
            {
                ref readonly var s = ref near[i];
                if (!s.Cut) continue;
                // The same smoothness on the way in.
                float d = -Distance(s, p), h = Max(0, 1 - Abs(f - d) / (blend * 2.5f));
                f = Max(f, d) + h * h * blend * .62f;
            }
            return f;
        }

        void Gather(Vector3 p, float slack)
        {
            nearby = 0;
            cuts = false;
            for (int i = 0; i < shapes.Count; i++)
            {
                var shape = shapes[i];
                if ((shape.Middle - p).Length() >= shape.Bound + slack) continue;
                near[nearby++] = shape;
                cuts |= shape.Cut;
            }
        }

        // Four samples at the corners of a tetrahedron give the slope, 4e long.
        Vector3 Slope(Vector3 p, float e)
        {
            float a = Field(p + new Vector3(e, -e, -e)), b = Field(p + new Vector3(-e, -e, e)), c = Field(p + new Vector3(-e, e, -e)), d = Field(p + new Vector3(e, e, e));
            return new Vector3(a - b - c + d, d + c - a - b, b + d - a - c);
        }

        // Closes the layer: polygonises everything added since the last one, then
        // gives up the corners that nobody would miss until that share is left.
        public void Grow(float cell, float smooth, float keep = .5f)
        {
            foreach (var _ in GrowSteps(cell, smooth, keep)) { }
        }

        // A pool's stones follow the actual bank, so their field is fitted
        // in the browser. Give the loading loop a turn between batches.
        public IEnumerable<int> GrowSteps(float cell, float smooth, float keep)
        {
            if (shapes.Count == 0) yield break;
            if (near.Length < shapes.Count) near = new Shape[shapes.Count];
            blend = smooth;
            Vector3 low = new Vector3(float.MaxValue), high = -low;
            foreach (var s in shapes)
            {
                if (s.Cut) continue;
                low = Vector3.Min(low, s.Middle - new Vector3(s.Bound));
                high = Vector3.Max(high, s.Middle + new Vector3(s.Bound));
            }
            float pad = cell * 2 + smooth + Rough * 2;
            low -= new Vector3(pad); high += new Vector3(pad);
            int nx = (int)((high.X - low.X) / cell) + 2, ny = (int)((high.Y - low.Y) / cell) + 2, nz = (int)((high.Z - low.Z) / cell) + 2;
            var field = new float[nx * ny * nz];
            // Blocks of cells, so that empty air and the deep inside cost nothing.
            const int block = 5;
            int blocks = 0;
            for (int bz = 0; bz < nz; bz += block) for (int by = 0; by < ny; by += block) for (int bx = 0; bx < nx; bx += block)
            {
                if (++blocks % 48 == 0) yield return 0;
                Vector3 mid = low + new Vector3(bx + (block - 1) * .5f, by + (block - 1) * .5f, bz + (block - 1) * .5f) * cell;
                float span = block * cell * .87f;
                Gather(mid, span + smooth * 9 + Rough * 2);
                float guess = nearby == 0 ? 99 : Field(mid);
                bool far = Abs(guess) > (span + smooth * 2 + Rough * 2) * 1.8f;
                for (int z = bz; z < Math.Min(nz, bz + block); z++) for (int y = by; y < Math.Min(ny, by + block); y++) for (int x = bx; x < Math.Min(nx, bx + block); x++)
                    field[x + nx * (y + ny * z)] = far ? guess : Field(low + new Vector3(x, y, z) * cell);
            }
            yield return 0;
            var seat = new int[field.Length];
            var points = new List<Vector3>();
            var crossed = new List<int>();
            int layer = nx * ny;
            for (int z = 0; z < nz - 1; z++) for (int y = 0; y < ny - 1; y++) for (int x = 0; x < nx - 1; x++)
            {
                int at = x + nx * (y + ny * z);
                if (x == 0 && y == 0 && z > 0 && (z & 7) == 0) yield return 0;
                bool inside = field[at] < 0;
                int up = at + layer;
                if (field[at + 1] < 0 == inside && field[at + nx] < 0 == inside && field[at + nx + 1] < 0 == inside &&
                    field[up] < 0 == inside && field[up + 1] < 0 == inside &&
                    field[up + nx] < 0 == inside && field[up + nx + 1] < 0 == inside) continue;
                Vector3 sum = default;
                int crossings = 0;
                for (int c = 0; c < 8; c++) for (int axis = 1; axis < 8; axis <<= 1)
                {
                    if ((c & axis) != 0) continue;
                    int o = c | axis;
                    float a = field[at + (c & 1) + nx * ((c >> 1 & 1) + ny * (c >> 2))], b = field[at + (o & 1) + nx * ((o >> 1 & 1) + ny * (o >> 2))];
                    if (a < 0 == b < 0) continue;
                    float t = a / (a - b);
                    Vector3 from = new Vector3(c & 1, c >> 1 & 1, c >> 2), to = new Vector3(o & 1, o >> 1 & 1, o >> 2);
                    sum += from + (to - from) * t;
                    crossings++;
                }
                seat[at] = points.Count;
                points.Add(low + (new Vector3(x, y, z) + sum / crossings) * cell);
                // Every cell sharing a crossing has a seat. Only interior
                // cells can start a face, which needs all four of them.
                if (x > 0 && y > 0 && z > 0) crossed.Add(at);
            }
            var skin = new Flesh.Corner[points.Count];
            for (int i = 0; i < skin.Length; i++)
            {
                if ((i & 511) == 0) yield return 0;
                skin[i] = Settle(points[i], cell);
            }
            yield return 0;
            Net(field, seat, skin, nx, ny, crossed, keep * Thrift);
            shapes.Clear();
        }

        // Onto the exact surface, with its slope, dye and joints.
        Flesh.Corner Settle(Vector3 p, float cell)
        {
            Gather(p, blend * 9 + cell + Rough * 2);
            Vector3 slope = default;
            for (int pass = 0; pass < 2; pass++)
            {
                float e = cell * (pass == 0 ? .3f : .42f);
                slope = Slope(p, e);
                float steep = slope.Length();
                if (steep < 1e-6f) break;
                Vector3 step = slope / steep * (Field(p) * Min(1.4f, 4 * e / steep));
                if (step.Length() > cell * .7f) step *= cell * .7f / step.Length();
                p -= step;
            }
            Vector3 n = slope.LengthSquared() > 1e-12f ? Vector3.Normalize(slope) : Vector3.UnitY;
            // Dye from the nearest shapes, a sharper blend than the surface's.
            Vector3 dye = default;
            float weight = 0, best = float.MaxValue;
            Hide hide = Hide;
            pull.Clear();
            for (int i = 0; i < nearby; i++)
            {
                ref readonly var s = ref near[i];
                float gap = Distance(s, p), d = Abs(gap);
                if (!s.Cut || d < cell * 1.2f)
                {
                    float w = Exp(-Max(0, s.Cut ? d * 1.6f : gap) / Max(.008f, blend * .45f));
                    dye += Rgb(s.Dye) * w;
                    weight += w;
                }
                if (s.Cut) continue;
                if (gap < best) { best = gap; hide = s.Hide; }
                if (joints.Count == 1) continue;
                float hold = Exp(-Max(-.5f * Loose, gap) / Loose);
                pull.TryGetValue(s.Joint, out float had);
                pull[s.Joint] = Max(had, hold);
            }
            dye /= Max(1e-6f, weight);
            // Folds and armpits lie in their own shade.
            float open = 0;
            for (int k = 1; k <= 3; k++) { float h = .035f * k * k; open += Rules.Clamp(Field(p + n * h) / h, 0, 1) / 3; }
            float speck = Noise(p * Grain) * .6f + Noise(p * Grain * 2.7f + new Vector3(7)) * .4f;
            if (Belly != 0) dye = Vector3.Lerp(dye, Rgb(Belly), Rules.Ease(Rules.Clamp(.35f - n.Y * .9f + speck * .3f, 0, 1)));
            dye *= (1 + Mottle * speck) * (.5f + .5f * open);
            int one = 0, two = 0;
            float first = 0, second = 0;
            foreach (var pair in pull) if (pair.Value > first) { one = pair.Key; first = pair.Value; }
            foreach (var pair in pull)
                if (pair.Value > second && pair.Key != one && (parents[pair.Key] == one || parents[one] == pair.Key)) { two = pair.Key; second = pair.Value; }
            float share = first > 0 ? second / (first + second) : 0;
            return new Flesh.Corner { At = p, Normal = n, Dye = Rgb(dye), Hide = hide, One = (byte)one, Two = (byte)(share < .02f ? one : two), Share = share < .02f ? 0 : share };
        }

        void Net(float[] field, int[] seat, Flesh.Corner[] skin, int nx, int ny, List<int> crossed, float keep)
        {
            var mesh = new List<int>();
            void Triangle(int a, int b, int c) { mesh.Add(a); mesh.Add(b); mesh.Add(c); }
            int[] stride = { 1, nx, nx * ny };
            foreach (int at in crossed)
            {
                for (int axis = 0; axis < 3; axis++)
                {
                    bool a = field[at] < 0, b = field[at + stride[axis]] < 0;
                    if (a == b) continue;
                    int u = stride[(axis + 1) % 3], v = stride[(axis + 2) % 3];
                    int p = seat[at], q = seat[at - u], r = seat[at - u - v], s = seat[at - v];
                    // Clockwise from outside, and along the flatter diagonal.
                    if (!a) (q, s) = (s, q);
                    if (Vector3.Dot(skin[p].Normal, skin[r].Normal) > Vector3.Dot(skin[q].Normal, skin[s].Normal)) { Triangle(p, r, q); Triangle(p, s, r); }
                    else { Triangle(p, s, q); Triangle(q, s, r); }
                }
            }
            var left = Thin(skin, mesh.ToArray(), keep);
            // A corner is repeated for each plane that its cloth is cut from.
            var cut = new Dictionary<int, int>();
            Vector3 flow = Vector3.Normalize(Flow);
            for (int i = 0; i < left.Length; i += 3)
            {
                if (left[i] < 0) continue;
                Vector3 n = skin[left[i]].Normal + skin[left[i + 1]].Normal + skin[left[i + 2]].Normal, m = Vector3.Abs(n);
                int plane = skin[left[i]].Hide == Hide.Fur ? 3 + Lie(Vector3.Normalize(n), flow) : m.X > m.Y && m.X > m.Z ? 0 : m.Y > m.Z ? 1 : 2;
                for (int k = 0; k < 3; k++)
                {
                    int key = left[i + k] * 16 + plane;
                    if (!cut.TryGetValue(key, out int at))
                    {
                        var c = skin[left[i + k]];
                        c.Cloth = Cloth(c.At, plane, flow);
                        cut[key] = at = corners.Count;
                        corners.Add(c);
                    }
                    indices.Add(at);
                }
            }
        }

        // The same body for somebody who stands well away from it.
        public static Flesh Far(Flesh near, float keep)
        {
            // Corners that a seam of the cloth has parted are one again.
            var seat = new Dictionary<(Vector3, byte), int>();
            var one = new int[near.Corners.Length];
            var skin = new List<Flesh.Corner>();
            for (int i = 0; i < one.Length; i++)
            {
                ref readonly var c = ref near.Corners[i];
                if (seat.TryGetValue((c.At, (byte)c.Hide), out one[i])) { var was = skin[one[i]]; was.Normal += c.Normal; skin[one[i]] = was; continue; }
                seat[(c.At, (byte)c.Hide)] = one[i] = skin.Count;
                skin.Add(c);
            }
            var mesh = new List<int>();
            for (int i = 0; i < near.Indices.Length; i += 3)
            {
                int a = one[near.Indices[i]], b = one[near.Indices[i + 1]], c = one[near.Indices[i + 2]];
                if (a != b && b != c && c != a) { mesh.Add(a); mesh.Add(b); mesh.Add(c); }
            }
            var all = skin.ToArray();
            for (int i = 0; i < all.Length; i++) all[i].Normal = all[i].Normal.LengthSquared() > 1e-8f ? Vector3.Normalize(all[i].Normal) : Vector3.UnitY;
            var left = Thin(all, mesh.ToArray(), keep, 1.7f);
            var kept = new int[all.Length];
            var corners = new List<Flesh.Corner>();
            var indices = new List<int>();
            foreach (int i in left)
            {
                if (i < 0) continue;
                if (kept[i] == 0) { corners.Add(all[i]); kept[i] = corners.Count; }
                indices.Add(kept[i] - 1);
            }
            return new Flesh(near.Joints, corners.ToArray(), indices.ToArray());
        }

        // Folds corners into a neighbour, the flattest places first. The slopes
        // are the field's own, so the light still falls on the full shape.
        static int[] Thin(Flesh.Corner[] skin, int[] mesh, float keep, float quick = 1.45f)
        {
            int live = mesh.Length / 3, goal = (int)(live * keep);
            if (keep >= 1 || live == 0) return mesh;
            var ring = new List<int>[skin.Length];
            for (int i = 0; i < mesh.Length; i++) (ring[mesh[i]] ??= new List<int>(8)).Add(i / 3);
            var busy = new int[skin.Length];
            float size = 0;
            for (int i = 0; i < Math.Min(mesh.Length, 300); i += 3) size += (skin[mesh[i]].At - skin[mesh[i + 1]].At).Length() / Math.Min(mesh.Length / 3, 100);
            float limit = size * .004f;
            // A vertex can occur twice around an edge. Visit it once in the
            // original triangle order. Negative marks count shared neighbours.
            var seen = new int[skin.Length];
            int visit = 0;
            for (int pass = 1; pass < 40 && live > goal; pass++, limit *= quick)
                for (int v = 0; v < skin.Length && live > goal; v++)
                {
                    var around = ring[v];
                    if (around == null || around.Count == 0 || busy[v] == pass) continue;
                    visit++;
                    ref var a = ref skin[v];
                    Vector3 dye = Rgb(a.Dye);
                    int best = -1;
                    float least = limit;
                    foreach (int t in around) for (int k = 0; k < 3; k++)
                    {
                        int u = mesh[t * 3 + k];
                        if (u == v || seen[u] == visit) continue;
                        seen[u] = visit;
                        if (busy[u] == pass) continue;
                        ref var b = ref skin[u];
                        float gap = (a.At - b.At).Length();
                        float cost = gap * (1.004f - Vector3.Dot(a.Normal, b.Normal) + .0009f * (dye - Rgb(b.Dye)).Length() + (a.One != b.One ? .02f : 0)) * (.5f + .5f * gap / size);
                        if (cost < least) { least = cost; best = u; }
                    }
                    if (best < 0) continue;
                    // Only a sound edge: two triangles on it, and nothing turned over.
                    int shared = 0;
                    foreach (int t in ring[best]) for (int k = 0; k < 3; k++)
                    {
                        int u = mesh[t * 3 + k];
                        if (u == best || seen[u] != visit) continue;
                        seen[u] = -visit;
                        shared++;
                    }
                    if (shared != 2) continue;
                    bool sound = true;
                    foreach (int t in around)
                    {
                        int i = t * 3;
                        if (mesh[i] == best || mesh[i + 1] == best || mesh[i + 2] == best) continue;
                        Vector3 Now(int n) => skin[n].At;
                        Vector3 x = Now(mesh[i]), y = Now(mesh[i + 1]), z = Now(mesh[i + 2]), was = Vector3.Cross(y - x, z - x);
                        if (mesh[i] == v) x = skin[best].At; else if (mesh[i + 1] == v) y = skin[best].At; else z = skin[best].At;
                        Vector3 then = Vector3.Cross(y - x, z - x);
                        if (Vector3.Dot(was, then) < .35f * was.Length() * then.Length() || then.LengthSquared() < 1e-14f) { sound = false; break; }
                    }
                    if (!sound) continue;
                    foreach (int t in around)
                    {
                        int i = t * 3;
                        if (mesh[i] == best || mesh[i + 1] == best || mesh[i + 2] == best)
                        {
                            for (int k = 0; k < 3; k++) if (mesh[i + k] != v) ring[mesh[i + k]].Remove(t);
                            mesh[i] = mesh[i + 1] = mesh[i + 2] = -1;
                            live--;
                            continue;
                        }
                        for (int k = 0; k < 3; k++) { if (mesh[i + k] == v) mesh[i + k] = best; busy[mesh[i + k]] = pass; }
                        ring[best].Add(t);
                    }
                    ring[v] = null;
                    busy[best] = pass;
                }
            return mesh;
        }

        // Two bind-space coordinates in metres, V along the way the hair lies.
        // Hair lies along the flow, and hangs where the flow would run into the
        // body. The light finds its strands by the way across them, taken from
        // the nearest of thirteen, so that no two neighbours differ by much.
        static readonly Vector3[] Combs = Comb();
        static Vector3[] Comb()
        {
            var all = new List<Vector3>();
            for (int x = 0; x < 2; x++) for (int y = -1; y < 2; y++) for (int z = -1; z < 2; z++)
                if (x > 0 || y > 0 || y == 0 && z > 0) all.Add(Vector3.Normalize(new Vector3(x, y, z)));
            return all.ToArray();
        }
        static int Lie(Vector3 n, Vector3 flow)
        {
            Vector3 lay = flow - n * Vector3.Dot(flow, n) + (n * n.Y - Vector3.UnitY) * .35f, across = Vector3.Cross(n, lay);
            int best = 0;
            for (int i = 1; i < Combs.Length; i++) if (Abs(Vector3.Dot(across, Combs[i])) > Abs(Vector3.Dot(across, Combs[best]))) best = i;
            return best;
        }

        static Vector2 Cloth(Vector3 p, int plane, Vector3 flow)
        {
            if (plane >= 3)
            {
                Vector3 across = Combs[plane - 3], along = flow - across * Vector3.Dot(flow, across);
                along = along.LengthSquared() < .02f ? Vector3.Normalize(Vector3.Cross(across, across.X * across.X < .5f ? Vector3.UnitX : Vector3.UnitY)) : Vector3.Normalize(along);
                return new Vector2(Vector3.Dot(p, across), Vector3.Dot(p, along));
            }
            Vector3 n = plane == 0 ? Vector3.UnitX : plane == 1 ? Vector3.UnitY : Vector3.UnitZ;
            Vector3 v = flow - n * Vector3.Dot(flow, n);
            v = v.LengthSquared() < .02f ? (plane == 1 ? Vector3.UnitZ : Vector3.UnitY) : Vector3.Normalize(v);
            return new Vector2(Vector3.Dot(p, Vector3.Cross(n, v)), Vector3.Dot(p, v));
        }

        // ------------------------------------------------------------ hard and thin pieces

        int Add(Vector3 at, Vector3 normal, Vector2 cloth, uint dye, int joint, int other = -1, float share = 0)
        {
            corners.Add(new Flesh.Corner
            {
                At = at, Normal = normal, Cloth = cloth, Dye = dye, Hide = Hide, One = (byte)joint, Two = (byte)(other < 0 ? joint : other), Share = other < 0 ? 0 : share
            });
            return corners.Count - 1;
        }

        // A tapered tube through a few points, closed at both ends: a horn, a
        // tooth, a claw, a chain, a cord. Dye runs from the root to the tip.
        public void Horn(int joint, Vector3[] path, float root, float tip, uint dye, uint end, int sides = 6, float flat = 1)
        {
            int rings = path.Length, first = corners.Count;
            Vector3 side = Vector3.Zero;
            float along = 0;
            for (int i = 0; i < rings; i++)
            {
                Vector3 way = Vector3.Normalize(path[Math.Min(rings - 1, i + 1)] - path[Math.Max(0, i - 1)]);
                if (i == 0) side = Vector3.Normalize(Vector3.Cross(way, Abs(way.Y) > .9f ? Vector3.UnitZ : Vector3.UnitY));
                else { side = Vector3.Normalize(side - way * Vector3.Dot(side, way)); along += (path[i] - path[i - 1]).Length(); }
                Vector3 up = Vector3.Cross(way, side);
                float t = i / (rings - 1f), r = root + (tip - root) * t;
                for (int k = 0; k <= sides; k++)
                {
                    float a = k * 2 * PI / sides;
                    Vector3 n = side * Cos(a) + up * (Sin(a) / flat);
                    Vector3 o = side * (Cos(a) * r) + up * (Sin(a) * r * flat);
                    Vector3 slope = Vector3.Normalize(Vector3.Normalize(n) + way * ((root - tip) / Max(.01f, (path[rings - 1] - path[0]).Length())));
                    Add(path[i] + o, slope, new Vector2(a * root, along), Mix(dye, end, t), joint);
                }
            }
            int row = sides + 1;
            for (int i = 0; i < rings - 1; i++) for (int k = 0; k < sides; k++)
            {
                int a = first + i * row + k;
                Quad(a, a + 1, a + row + 1, a + row);
            }
            foreach (int e in new[] { 0, rings - 1 })
            {
                Vector3 way = Vector3.Normalize(path[Math.Min(rings - 1, e + 1)] - path[Math.Max(0, e - 1)]) * (e == 0 ? -1 : 1);
                if (e > 0 && tip < .004f) continue;
                int hub = Add(path[e] + way * ((e == 0 ? root : tip) * .4f), way, default, e == 0 ? dye : end, joint);
                for (int k = 0; k < sides; k++)
                    if (e == 0) Tri(hub, first + k + 1, first + k); else Tri(hub, first + e * row + k, first + e * row + k + 1);
            }
        }

        public void Horn(int joint, Vector3 a, Vector3 b, float root, float tip, uint dye, uint end = 0, int sides = 5, Vector3 bow = default)
        {
            bool straight = bow == default;
            var path = straight ? new[] { a, b } : new[] { a, Vector3.Lerp(a, b, .3f) + bow * .8f, Vector3.Lerp(a, b, .65f) + bow * .85f, b };
            Horn(joint, path, root, tip, dye, end == 0 ? dye : end, sides);
        }

        public void Ball(int joint, Vector3 at, float r, uint dye, int around = 8, int rows = 6, Vector3? squash = null)
        {
            int first = corners.Count;
            Vector3 size = squash ?? Vector3.One;
            for (int j = 0; j <= rows; j++) for (int k = 0; k <= around; k++)
            {
                float a = k * 2 * PI / around, b = j * PI / rows;
                Vector3 n = new Vector3(Sin(b) * Sin(a), Cos(b), Sin(b) * Cos(a));
                Add(at + n * size * r, Vector3.Normalize(n / size), new Vector2(a, b) * r, dye, joint);
            }
            for (int j = 0; j < rows; j++) for (int k = 0; k < around; k++)
            {
                int a = first + j * (around + 1) + k;
                if (j > 0) Tri(a, a + 1, a + around + 2);
                if (j < rows - 1) Tri(a, a + around + 2, a + around + 1);
            }
        }

        // Cloth, webbing or a wing between two edges. Seen from both sides. The
        // edges may hang from different joints at each step along them.
        public void Sheet(Func<float, float, Vector3> shape, Func<float, float, (int One, int Two, float Share)> held, int across, int down,
                          Func<float, float, uint> dye, float thick = .008f, int only = -1)
        {
            for (int face = 0; face < 2; face++)
            {
                if (only >= 0 && face != only) continue;
                int first = corners.Count;
                for (int j = 0; j <= down; j++) for (int i = 0; i <= across; i++)
                {
                    float u = i / (float)across, v = j / (float)down, e = .02f;
                    Vector3 p = shape(u, v), du = shape(Min(1, u + e), v) - shape(Max(0, u - e), v), dv = shape(u, Min(1, v + e)) - shape(u, Max(0, v - e));
                    Vector3 n = Vector3.Cross(du, dv);
                    n = n.LengthSquared() > 1e-14f ? Vector3.Normalize(n) : Vector3.UnitY;
                    if (face == 1) n = -n;
                    var (one, two, share) = held(u, v);
                    if (share > .5f) (one, two, share) = (two, one, 1 - share);
                    Add(p + n * thick * .5f, n, new Vector2(Vector3.Dot(p, Vector3.UnitX) + Vector3.Dot(p, Vector3.UnitZ), p.Y), dye(u, v), one, two, share);
                }
                for (int j = 0; j < down; j++) for (int i = 0; i < across; i++)
                {
                    int a = first + j * (across + 1) + i;
                    if (face == 0) Quad(a, a + 1, a + across + 2, a + across + 1); else Quad(a, a + across + 1, a + across + 2, a + 1);
                }
            }
        }

        void Tri(int a, int b, int c) { indices.Add(a); indices.Add(b); indices.Add(c); }
        void Quad(int a, int b, int c, int d) { Tri(a, b, c); Tri(a, c, d); }

        public Flesh Finish()
        {
            // Outward faces turn clockwise, whichever way they were laid.
            for (int i = 0; i < indices.Count; i += 3)
            {
                var a = corners[indices[i]]; var b = corners[indices[i + 1]]; var c = corners[indices[i + 2]];
                Vector3 face = Vector3.Cross(b.At - a.At, c.At - a.At);
                if (Vector3.Dot(face, a.Normal + b.Normal + c.Normal) < 0) (indices[i + 1], indices[i + 2]) = (indices[i + 2], indices[i + 1]);
            }
            return new Flesh(joints.ToArray(), corners.ToArray(), indices.ToArray());
        }
    }
}

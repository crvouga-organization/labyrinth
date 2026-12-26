using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // Movable fittings only. Coordinates are local metres about the measured
    // pivots. The authority supplies every travel, support height and grip.
    internal sealed partial class Fittings
    {
        public const float PanHalf = Foundations.PanHalf, PlateHalf = Foundations.PlateHalf, PanTop = Foundations.Lip;
        public const float Shelf = 0.751f;
        public const int Mounts = 4;
        public const float ElbowRadius = .238f;
        public const int Marks = 6;
        public static Point Mount(int index) => ShipLayout.Trophies + new Point(0,(index - 1.5f) * .925f);
        // The blackened plate runs from 367 to 379 mm outboard of the
        // mount centre. Put even the backing just beyond its front face.
        public const float SealHeight = .694f - .291f;
        public static Point Escutcheon(int index) => Mount(index) + new Point(.380f,0);
        public static float TrophyYaw(ulong island) => Rules.Unit(island,94) * PI / 3;
        public static int Mark(ulong island) => (int)(Rules.Stream(island, 93) % Marks);
        public static int FirstTrophy(int count, bool currentInCradle) =>
            Math.Max(0, count - (currentInCradle ? 1 : 0) - Mounts);

        internal readonly struct Vertex
        {
            public readonly Vector3 Position, Normal;
            public readonly uint Color;
            // Lean: which way the grain of a board runs, or how a stone face
            // was laid, as Finishes packs it.
            public readonly byte Material, Detail, Lean;

            public Vertex(Vector3 position, Vector3 normal, uint color, byte material, byte detail = 0, byte lean = 0)
            {
                Position = position; Normal = normal; Color = color; Material = material; Detail = detail; Lean = lean;
            }

            public Vertex Turned(in Matrix4x4 m)
            {
                var normal = Vector3.Normalize(Vector3.TransformNormal(Normal, m));
                byte lean = Material != Wood ? Lean :
                    (byte)(Finishes.Lean(normal, Vector3.TransformNormal(Finishes.Grain(Normal, Lean, Detail), m), Detail) | Lean & 7);
                return new Vertex(Vector3.Transform(Position, m), normal, Color, Material, Detail, lean);
            }
        }

        const uint Iron = 0x3b3e41, Copper = 0x7f523b, Brass = 0x9b7242, Bright = 0xc08a4a;
        const uint Cedar = 0x7b5740, Ash = 0x957650, Dark = 0x3f322a, Jade = 0x5f7f70;
        const byte Matte = 0, Wood = 1, Metal = 2, Glass = 5;
        static readonly Vector3 X = Vector3.UnitX, Y = Vector3.UnitY, Z = Vector3.UnitZ;
        static readonly int[] Sides = { -1, 1 };
        public readonly List<Vertex> Vertices = new List<Vertex>();
        public readonly List<int> Indices = new List<int>();

        // Once something else holds its shape. The memory goes with it.
        internal void LetGo()
        {
            Vertices.Clear(); Vertices.Capacity = 0;
            Indices.Clear(); Indices.Capacity = 0;
        }

        void Face(Vector3 a, Vector3 b, Vector3 c, uint color, byte kind, Vector3? d = null,
                  byte panel = 0, byte saw = 0)
        {
            var facing = Vector3.Cross(b - a, c - a);
            if (d.HasValue && facing.LengthSquared() < 1e-18f) facing = Vector3.Cross(c - a, d.Value - a);
            // Nobody sees a side without area, and it faces nowhere.
            if (!(facing.LengthSquared() > 1e-18f)) return;
            var normal = Vector3.Normalize(facing);
            int start = Vertices.Count;
            if (kind == Glass && panel == 0) panel = DistrictPanels.Flame;
            // Grain follows the long edge, underfoot as well as in a wall.
            byte lean = 0;
            if (kind == Wood && d.HasValue)
            {
                Vector3 run = b - a, rise = d.Value - a;
                lean = (byte)(Finishes.Lean(normal, run.LengthSquared() > rise.LengthSquared() ? run : rise, panel) | saw);
            }
            else if (kind == Matte && d.HasValue && (panel & 60) >= DistrictPanels.Stone)
                lean = Finishes.Laid(normal, b - a, d.Value - a);
            // No two rooms behind a row of windows are the same.
            else if ((panel & 60) == DistrictPanels.Opening)
                lean = (byte)(Rules.Stream((ulong)(long)Round(a.X * 4 + a.Y * 512), (ulong)(long)Round(a.Z * 4)) & 7);
            Vertex Corner(Vector3 p, int i) => new Vertex(p, normal, color, kind,
                panel == 0 ? (byte)0 : (byte)(panel | i), lean);
            Vertices.Add(Corner(a, 0));
            Vertices.Add(Corner(b, 1));
            Vertices.Add(Corner(c, 2));
            Indices.Add(start); Indices.Add(start + 1); Indices.Add(start + 2);
            if (!d.HasValue) return;
            Vertices.Add(Corner(d.Value, 3));
            Indices.Add(start); Indices.Add(start + 2); Indices.Add(start + 3);
        }

        // Eight arrises, chamfered in plan. A nonzero cut is kept smaller
        // than the narrowest half dimension to keep even a thin inlay valid.
        void Block(Vector3 at, float width, float height, float depth, uint color, byte kind,
                   float chamfer = 0.009f)
        {
            float w = width / 2, h = height / 2, d = depth / 2;
            float r = Min(chamfer, Min(w, d) * 0.48f);
            Vector3[] ring =
            {
                new Vector3(-w+r,0,d), new Vector3(w-r,0,d), new Vector3(w,0,d-r), new Vector3(w,0,-d+r),
                new Vector3(w-r,0,-d), new Vector3(-w+r,0,-d), new Vector3(-w,0,-d+r), new Vector3(-w,0,d-r)
            };
            Vector3 high = at + Y * h, low = at - Y * h;
            // Grain follows the long bearing of the whole board.
            int cut = (int)(at.X * 71 + at.Y * 83 + at.Z * 47) & 3;
            // No two boards side by side came off the same place of a log.
            byte saw = 0;
            if (kind == Wood) { uint log = Log(at); cut = (int)(log & 3); saw = (byte)(log >> 2 & 7); }
            byte panel = kind == Matte && Min(w, Min(h, d)) > .07f ? (byte)(DistrictPanels.Stone | cut << 2) :
                kind != Wood ? (byte)0 : (byte)((cut << 6) |
                (h > Max(w,d) ? DistrictPanels.CrossGrain : DistrictPanels.Timber));
            for (int i = 0; i < 8; ++i)
            {
                var a = ring[i]; var b = ring[(i + 1) % 8];
                Face(low + a, low + b, high + b, color, kind, high + a, panel, saw);
            }
            // The ends are one board each, and a sliver beside it left and right.
            Face(high + ring[0], high + ring[1], high + ring[4], color, kind, high + ring[5], panel, saw);
            Face(low + ring[1], low + ring[0], low + ring[5], color, kind, low + ring[4], panel, saw);
            Face(high + ring[1], high + ring[2], high + ring[3], color, kind, high + ring[4]);
            Face(high + ring[5], high + ring[6], high + ring[7], color, kind, high + ring[0]);
            Face(low + ring[4], low + ring[3], low + ring[2], color, kind, low + ring[1]);
            Face(low + ring[0], low + ring[7], low + ring[6], color, kind, low + ring[5]);
        }

        static uint Log(Vector3 at)
        {
            uint h = unchecked((uint)(int)Round(at.X * 64) * 73856093u ^ (uint)(int)Round(at.Y * 64) * 19349663u ^ (uint)(int)Round(at.Z * 64) * 83492791u);
            h = unchecked((h ^ h >> 13) * 0x5bd1e995u);
            return h ^ h >> 15;
        }

        // Four sides are a squared post and stay flat. Anything with more is
        // round, and its corners say which way a round thing faces there.
        // Panes of glass stay panes.
        void Rod(Vector3 bottom, Vector3 top, float start, float end, uint color, byte kind = Metal, int sides = 10,
                 bool bottomCap = true, bool topCap = true)
        {
            Vector3 up = Vector3.Normalize(top - bottom);
            var across = Vector3.Normalize(Vector3.Cross(up, Abs(up.Z) > 0.95f ? -Y : Z));
            var towards = Vector3.Cross(across, up);
            Vector3 Direction(int i) => towards * Cos(2 * PI * i / sides) + across * Sin(2 * PI * i / sides);
            bool round = sides > 4 && kind != Glass;
            int first = Vertices.Count;
            float run = (top - bottom).Length();
            for (int i = 0; round && i < sides; ++i)
            {
                var a = Direction(i); var normal = Vector3.Normalize(a * run + up * (start - end));
                byte lean = kind == Wood ? Finishes.Lean(normal, up, 0) : (byte)0;
                Vertices.Add(new Vertex(bottom + a * start, normal, color, kind, 0, lean));
                Vertices.Add(new Vertex(top + a * end, normal, color, kind, 0, lean));
            }
            for (int i = 0; i < sides; ++i)
            {
                var a = Direction(i); var b = Direction((i + 1) % sides);
                if (round)
                {
                    int p = first + 2 * i, q = first + 2 * ((i + 1) % sides);
                    Indices.Add(p); Indices.Add(q); Indices.Add(q + 1);
                    Indices.Add(p); Indices.Add(q + 1); Indices.Add(p + 1);
                }
                else Face(bottom + a * start, bottom + b * start, top + b * end, color, kind, top + a * end);
                if (topCap) Face(top, top + a * end, top + b * end, color, kind);
                if (bottomCap) Face(bottom, bottom + b * start, bottom + a * start, color, kind);
            }
        }

        void Band(float y, float radius, float cord, uint color, int count = 24)
        {
            const int sides = 6;
            Vector3 At(int i, int j)
            {
                float a = 2 * PI * i / count, b = 2 * PI * j / sides;
                return (Z * Cos(a) + X * Sin(a)) * (radius + cord * Cos(b)) + Y * (y + cord * Sin(b));
            }
            for (int i = 0; i < count; ++i)
                for (int j = 0; j < sides; ++j)
                    Face(At(i, j), At(i + 1, j), At(i + 1, j + 1), color, Metal, At(i, j + 1));
        }

        // A blown pair, seated in the cups. Each ring shares its vertices
        // and its meridian slope. The join disappears into the neck ferrule.
        void Bulb(int side)
        {
            const int sectors = 32;
            const float mid = Harbor.CargoHalfHeight;
            var profile = new (float Y, float Radius)[]
            {
                (.111f, .119f), (.127f, .140f), (.144f, .151f), (.163f, .155f),
                (.187f, .153f), (.209f, .144f), (.231f, .127f), (.252f, .104f),
                (.273f, .075f), (.289f, .051f), (.301f, .039f), (.313f, .033f),
                (mid, .032f)
            };
            for (int j = 0; j < profile.Length; ++j)
            {
                var before = profile[Math.Max(0, j - 1)];
                var after = profile[Math.Min(profile.Length - 1, j + 1)];
                float slope = side * (after.Radius - before.Radius) / (after.Y - before.Y);
                float y = mid + side * (profile[j].Y - mid);
                var start = Vertices.Count;
                for (int i = 0; i < sectors; ++i)
                {
                    float angle = 2 * PI * i / sectors;
                    var radial = Z * Cos(angle) + X * Sin(angle);
                    var normal = Vector3.Normalize(radial - Y * slope);
                    Vertices.Add(new Vertex(Y * y + radial * profile[j].Radius, normal, 0x81b8a4, Glass));
                    if (j == 0) continue;
                    int a = start + i, b = start + (i + 1) % sectors;
                    if (side < 0) (a, b) = (b, a);
                    Indices.Add(a - sectors); Indices.Add(b - sectors); Indices.Add(b);
                    Indices.Add(a - sectors); Indices.Add(b); Indices.Add(a);
                }
            }
        }

        public static Fittings Tideglass()
        {
            var f = new Fittings();
            float r = Harbor.CargoRadius, mid = Harbor.CargoHalfHeight;
            foreach (int s in Sides)
            {
                float Edge(float v) => mid + s * (mid - v);
                // Keep the annular shoulders, but omit the caps buried
                // inside the adjacent cup, ferrules and support pins.
                f.Rod(Y * Edge(0), Y * Edge(0.036f), r * 0.72f, r * 0.79f, Iron, Metal, 24, bottomCap: s < 0);
                f.Rod(Y * Edge(0.035f), Y * Edge(0.066f), r * 0.78f, r * 0.64f, Brass, Metal, 24, bottomCap: false);
                f.Band(Edge(0.053f), 0.211f, 0.012f, Bright);
                f.Rod(Y * Edge(0.063f), Y * Edge(0.127f), 0.159f, 0.151f, Jade, Metal, 16, bottomCap: false);
                f.Bulb(s);
                f.Rod(Y * Edge(.081f), Y * Edge(.102f), .162f, .159f, Iron, Metal, 24, topCap: false);
                f.Rod(Y * Edge(.100f), Y * Edge(.108f), .162f, .162f, Brass, Metal, 24);
                f.Band(Edge(0.12f), 0.156f, 0.009f, Copper);
            }
            f.TideCrown();
            for (int i = 0; i < 6; ++i)
            {
                float a = PI * i / 3;
                var outwards = Z * Cos(a) + X * Sin(a);
                var center = outwards * (r * 0.86f) + Y * mid;
                foreach (int s in Sides)
                {
                    var end = outwards * 0.189f + Y * (mid + s * (mid - 0.05f));
                    var elbow = outwards * ElbowRadius + Y * (mid + s * 0.192f);
                    f.Rod(center, elbow, .019f, .014f, Brass, Metal, 9, topCap: false);
                    f.Rod(elbow, end, .013f, .024f, Copper, Metal, 9, bottomCap: false);
                    // Pins and turned shoulders put the load into the cups.
                    f.Rod(elbow - Y*.016f, elbow + Y*.016f, .021f, .021f, Iron, Metal, 9);
                    f.Rod(elbow, elbow + outwards * .025f, .012f, .007f, Bright, Metal, 8, bottomCap: false);
                    f.Rod(Vector3.Lerp(elbow, end, .62f), Vector3.Lerp(elbow, end, .81f),
                        .023f, .024f, Brass, Metal, 9);
                }
                f.Rod(center, center + outwards * 0.038f, 0.026f, 0.012f, Bright, Metal, 8);
            }
            // Grip rail radius 0.9r, the hypotenuse of the two motion offsets.
            f.Band(mid, Harbor.RailRadius, Harbor.RailThickness, Brass, 36);
            f.Rod(Y * (mid - .022f), Y * (mid + .022f), .043f, .043f, Dark, Matte, 24);
            foreach (int side in Sides)
                f.Band(mid + side * .015f, .043f, .006f, Bright);
            return f;
        }

        // The cradle has six brass claws and six long points in its seat.
        // Their mates here bear directly over the cup's six stays. Recess
        // the enamel and the centre stone so the iron rim takes a knock.
        void TideCrown()
        {
            const int count = 24;
            const float top = 2 * Harbor.CargoHalfHeight;
            const uint gold = 0xe0a555, pearl = 0xffdb8a, sea = 0x1e6668, deep = 0x103438;
            Vector3 At(int i, float radius, float depth)
            {
                float a = 2 * PI * (i % count) / count;
                return (Z * Cos(a) + X * Sin(a)) * radius + Y * (top - depth);
            }
            Vector3 Tip(int i) => At(i, i % 4 == 0 ? .148f : i % 2 == 0 ? .099f : .061f, .011f);
            for (int i = 0; i < count; i++)
            {
                int j = i + 1;
                void Turn(float outer, float high, float inner, float low, uint tint) =>
                    Face(At(i, inner, low), At(i, outer, high), At(j, outer, high), tint, Metal, At(j, inner, low));
                Turn(Harbor.CargoRadius * .72f, 0, .201f, 0, Iron);
                Turn(.201f, 0, .195f, .005f, gold);
                Turn(.195f, .005f, .169f, .005f, i % 4 is 0 or 3 ? Brass : deep);
                Turn(.169f, .005f, .157f, .011f, Bright);
                Face(Tip(i), At(i, .157f, .011f), At(j, .157f, .011f), sea, Metal, Tip(j));
                uint ray = (i % 4) switch { 0 => pearl, 3 => gold, 1 => Copper, _ => Bright };
                // The tips alternate in length. Fold each half along its
                // own ridge so even the short rays catch light correctly.
                Face(At(i, .044f, .004f), Tip(i), Tip(j), ray, Metal);
                Face(At(i, .044f, .004f), Tip(j), At(j, .044f, .004f), ray, Metal);
                Turn(.044f, .004f, .033f, .007f, Brass);
                Face(Y * (top - .001f), At(i, .033f, .007f), At(j, .033f, .007f),
                     i % 4 < 2 ? 0x55d8bau : 0x2ba594u, Metal);
                if (i % 4 == 0)
                    Rod(At(i, .182f, .006f), At(i, .182f, .001f), .011f, .008f, pearl, Metal, 5, bottomCap: false);
            }
        }

        // Six maker's seals in the brass recesses under the four shelves.
        // A saved island can supply its seal without loading its chart.
        public static Fittings Seal(int mark)
        {
            var f = new Fittings();
            const float r = 0.067f;
            f.Rod(default, X * .005f, r, r * .981f, 0xdcb56b, Metal, 14, false);
            f.Rod(X * .005f, X * .007f, .059f, .059f, 0x214b4b, Metal, 14, false);
            f.Rod(X * .007f, X * .016f, .021f, .017f, 0xf5cd89, Metal, 10, false);
            for (int i = 0; i < Rays(mark); ++i)
            {
                float angle = 2 * PI * i / Rays(mark);
                var ray = Y * Cos(angle) + Z * Sin(angle);
                // Cut each raised ray into the plate with a bevel to
                // either side. The socket and boss close its underside.
                var root = X * .007f + ray * .016f;
                var side = Vector3.Cross(X,ray) * .007f;
                var ridge = X * .017f + ray * .023f;
                var tip = X * .007f + ray * .055f;
                f.Face(root-side,tip,ridge,0xe9be74,Metal);
                f.Face(ridge,tip,root+side,0xf6d18a,Metal);
                f.Face(root+side,root-side,ridge,Brass,Metal);
            }
            foreach (int side in Sides)
                for (int i = 0; i < 3; ++i)
                {
                    var p = Z * (side * (0.11f + i * 0.042f));
                    f.Rod(p, p + X * 0.008f, 0.016f, 0.014f, i == mark % 3 ? 0x72c1afU : Copper, Metal, 6, false);
                }
            return f;
        }

        public static Fittings Coffer(bool lid)
        {
            var f = new Fittings();
            Point half = Chest.Half;
            float h = lid ? Chest.Crown - Chest.Rim - Chest.Wall : Chest.Rim;
            Vector3 pivot = lid ? -Z * half.Z : default;
            float thick = lid ? Chest.Wall : Chest.Rest;
            Vector3 deck = pivot + Y * (lid ? h + thick / 2 : thick / 2);
            f.Block(deck, 2 * half.X, thick, 2 * half.Z, Dark, Wood, 0.028f);
            foreach (int s in Sides)
            {
                f.Block(pivot + Y * (h / 2) + X * (s * (half.X - Chest.Wall / 2)),
                    Chest.Wall, h, half.Z * 2, Cedar, Wood);
                for (int i = 0; i < 3; i++)
                    f.Block(pivot + Y * ((i + 0.5f) * h / 3) + Z * (s * (half.Z - Chest.Wall / 2)),
                        2 * (half.X - Chest.Wall), h / 3 - 0.002f, Chest.Wall, i == 1 ? Cedar : Dark, Wood);
                float strap = s * 0.419f;
                foreach (int face in Sides)
                {
                    var at = pivot + X * strap + Z * (face * half.Z);
                    f.Block(at + Y * (h / 2), 0.093f, h, 0.018f, Iron, Metal);
                    for (int i = 0; i < 3; ++i)
                    {
                        var stud = at + Y * (h * (0.15f + 0.35f * i));
                        f.Rod(stud, stud + Z * (face * 0.023f), 0.017f, 0.012f, Bright, Metal, 7);
                    }
                }
                if (lid)
                {
                    f.Block(deck + X * strap + Y * (Chest.Wall / 2), 0.095f, 0.021f, 2 * half.Z, Iron, Metal);
                    f.Rod(X * (strap - 0.09f), X * (strap + 0.09f), 0.038f, 0.038f, Brass);
                }
            }
            var edge = pivot + Y * (lid ? 0.022f : h - 0.022f);
            foreach (int face in Sides)
            {
                f.Block(edge + Z * (face * half.Z), 2 * half.X, 0.044f, 0.022f, Brass, Metal);
                f.Block(edge + X * (face * half.X), 0.022f, 0.044f, 2 * half.Z, Copper, Metal);
            }
            var lockAt = edge - Z * (half.Z + 0.015f) + Y * (lid ? 0.052f : -0.052f);
            f.Block(lockAt, 0.164f, 0.13f, 0.025f, Jade, Metal);
            f.Rod(lockAt, lockAt - Z * 0.033f, 0.053f, 0.045f, Bright, Metal, 8);
            return f;
        }

        // Draw the end of each iron shoe down to a worn edge. The edge
        // bears on the sill at zero. The socket sits behind both lower ties.
        void Shoe(Vector3 p, float pitch, float depth)
        {
            var at = p + Y * .223f;
            var w = X * (pitch * .303f);
            var d = Z * (depth - .064f);
            var heel = w * .32f;
            var toe = d * .25f;
            var a = p - heel + toe;
            var b = p + heel + toe;
            var c = p + heel - toe;
            var e = p - heel - toe;
            Face(a, b, at + w + d, 0x495558, Metal, at - w + d);
            Face(b, c, at + w - d, 0x593f32, Metal, at + w + d);
            Face(c, e, at - w - d, 0x536362, Metal, at + w - d);
            Face(e, a, at - w + d, 0x674935, Metal, at - w - d);
            Face(a, e, c, Iron, Metal, b);
            Stock(at + Y*.06f, X*(pitch*.607f), Y*.137f, Z*(2*depth-.127f), 0x684636, Metal);
            Stock(p + Y*.37f, X*(pitch*.56f), Y*.037f, Z*(2*depth-.113f), 0xb67743, Metal);
        }

        // The physics cylinder is the outside of a bound cask. Form the
        // bilge by steaming the staves, then drive two pairs of hoops on
        // from the ends. The top head sits in a croze below the stave tips.
        public static Fittings Barrel()
        {
            var f = new Fittings();
            const float h = Foundations.CaskHeight, r = Foundations.CaskRadius;
            const float head = h - .048f;
            const int count = 18;
            float Radius(float t) => r - .003f - .079f * (2*t - 1) * (2*t - 1);
            Vector3 Ray(int i)
            {
                float a = (i % count) * (2 * PI / count);
                return Z * Cos(a) + X * Sin(a);
            }

            uint[] oak = { 0x84502b, 0x734327, 0x965833, 0x643d25, 0x884e2a };
            for (int i = 0; i < count; ++i)
            {
                Vector3 a = Ray(i), b = Ray(i + 1);
                Vector3 mid = Vector3.Normalize(a + b);
                uint color = oak[(i * 7 + i / 3) % oak.Length];
                byte panel = (byte)(DistrictPanels.CrossGrain | ((i & 3) << 6));
                // A shallow groove between boards, shaded down to the join.
                Vector3 start = Vector3.Lerp(a, b, .021f), end = Vector3.Lerp(b, a, .021f);
                Vector3 Tip(float t, Vector3 ray) => Y * (h * t) + ray * Radius(t);
                Vector3 lip = Tip(0, start), right = Tip(0, end);
                Vector3 root = Tip(0, a) - a * .004f, tail = Tip(0, b) - b * .004f;
                f.Face(default, tail, root, Dark, Wood);
                f.Face(root, tail, right, Dark, Wood, lip);
                for (int j = 1; j <= 8; ++j)
                {
                    float t = j * .125f;
                    Vector3 x = Tip(t, start), z = Tip(t, end);
                    Vector3 lo = Tip(t, a) - a * .004f, hi = Tip(t, b) - b * .004f;
                    f.Face(root, lip, x, Dark, Wood, lo);
                    f.Face(lip, right, z, color, Wood, x, panel);
                    f.Face(right, tail, hi, 0x593622, Wood, z);
                    root = lo; lip = x; right = z; tail = hi;
                }
                Vector3 innerL = Y * h + a * .265f, innerR = Y * h + b * .265f;
                Vector3 seatL = Y * head + a * .266f, seatR = Y * head + b * .266f;
                f.Face(innerL, lip, right, i % 2 == 0 ? Ash : 0xa76b3c, Wood, innerR);
                f.Face(innerL, root, lip, Dark, Wood);
                f.Face(innerR, right, tail, Dark, Wood);
                f.Face(seatR, seatL, innerL, Dark, Wood, innerR, panel);
                f.Face(Y * head, seatL, seatR, 0x69442a, Wood);

                void Hoop(float center, float breadth, uint finish, int join)
                {
                    float low = center - breadth / 2, high = center + breadth / 2;
                    float bottom = Min(r, Radius(low / h) + .008f);
                    float top = Min(r, Radius(high / h) + .008f);
                    var p = Y * low + a * bottom;
                    var q = Y * low + b * bottom;
                    var x = Y * high + a * top;
                    var z = Y * high + b * top;
                    f.Face(p, q, z, finish, Metal, x);
                    f.Face(p, p - .016f*a, q - .016f*b, Iron, Metal, q);
                    f.Face(x, z, z - .016f*b, finish, Metal, x - .016f*a);
                    if (i == join)
                    {
                        Vector3 pin = (p + q + x + z) * .25f;
                        f.Rod(pin - mid*.004f, pin + mid*.008f, .013f, .009f, Copper, Metal, 7);
                    }
                }
                Hoop(.047f, .047f, Iron, 3);
                Hoop(.252f, .055f, 0x35625b, 16);
                Hoop(h - .252f, .055f, 0x366867, 3);
                Hoop(h - .047f, .047f, Iron, 16);
            }
            // End boards butt against the croze. The bung is off-centre,
            // leaving the clear heel of the adze on the opposing side.
            for (int row = -2; row <= 2; ++row)
            {
                float x = (row + .5f)*.092f;
                float z = Sqrt(.264f*.264f-x*x);
                f.Stock(Y*(head+.003f)+X*x, X*.005f, Y*.006f, Z*(2*z), Dark, Wood);
            }
            var bung = Y * head + X * .186f;
            f.Rod(bung, bung + Y * .012f, .041f, .038f, Scale, Metal, 10);
            f.Rod(bung + Y * .011f, bung + Y * .021f, .031f, .029f, Ash, Wood, 10);
            return f;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Art;
using Labyrinth.Contracts;

namespace Labyrinth.Rendering
{
    // A tile of the integer samples of Hash12 in LabyrinthFrame.hlsl.
    // Store the origin at zero so that Repeat handles negative coordinates.
    // Only shading uses the table. Blade placement and animation still
    // evaluate the original function at their actual world coordinates.
    internal static class SurfaceNoise
    {
        public const int Side = 512;

        public static byte[] Table()
        {
            float Fraction(float x) => x - MathF.Floor(x);
            float Axis(int i) => Fraction((i < Side / 2 ? i : i - Side) * .1031f);
            var bytes = new byte[Side * Side];
            for (int j = 0; j < Side; ++j)
            {
                float y = Axis(j);
                for (int i = 0; i < Side; ++i)
                {
                    float x = Axis(i);
                    float d = x * (y + 33.33f) + y * (x + 33.33f) + x * (x + 33.33f);
                    float value = Fraction(((x + d) + (y + d)) * (x + d));
                    bytes[j * Side + i] = (byte)(value * 255 + .5f);
                }
            }
            return bytes;
        }
    }

    // Which scan covers a built surface. The recipes keep their own colours
    // and materials. This is the only place that turns those into slices of
    // the scan library, so a wall, a board and a hoop agree everywhere.
    // LabyrinthSkins.hlsl lists the slices in the same order.
    internal static class Finishes
    {
        public const byte Cliff = 5, Oak = 6, Path = 12, Strata = 14, Mossrock = 15, Granite = 16, Masonry = 17,
            Cobbles = 18, Plaster = 19, Planks = 20, Paint = 21, Thatch = 22, Shakes = 23, Cloth = 26, Iron = 27;
        // Claddings a recipe can ask for by name, after the eight families the
        // shader lights. Any Art or Rendering recipe may use them.
        public const byte ShakeClad = 8, ReedClad = 9, SlateClad = 10, RubbleClad = 11, RopeClad = 12, FiredClad = 13;
        public const byte StillWater = 14;
        public const byte DugSoil = 15; // loose earth at a burrow, see WildShelters
        // The cut of a slab of the old ways through the works. Whoever paved a
        // court later laid the floor over it: Displaced in LabyrinthDistrict.
        public const byte Trodden = 32;
        // A cord has no panels, so its corners are free to say what they are.
        public const byte Lay = 4;
        // The angle of the grain in the high five bits, the cut in the low three.
        const float Step = MathF.PI / 32;

        // How the shader lights a cladding: split wood and straw as timber,
        // slate, field stone and fired clay as stone, rope as cloth.
        public static byte Family(int material) => material switch
        {
            ShakeClad or ReedClad => 1,
            SlateClad or RubbleClad or FiredClad => 0,
            DugSoil => 0,
            StillWater => 2, // The same reflective basin surface as the stone courts.
            RopeClad => 3,
            _ => (byte)material
        };

        // One above the slice, so that zero means no scan at all.
        public static byte Of(int material, byte detail, bool bark, byte r, byte g, byte b, bool meadow = false)
        {
            int kind = detail & 60;
            switch (material)
            {
                case 0:
                    if (kind == DistrictPanels.Plaster || kind == DistrictPanels.Drum) return Plaster + 1;
                    if (kind == DistrictPanels.Clay) return Plaster + 1;
                    return (byte)(Stone(r, g, b) + 1);
                case 1:
                    if (bark) return meadow ? Root(r, g, b) : (byte)(Oak + 1);
                    return (byte)((Painted(r, g, b) ? Paint : Planks) + 1);
                case 2: return Iron + 1;
                case 3: case RopeClad: return Cloth + 1;
                case 7: return Path + 1;
                case ShakeClad: return Shakes + 1;
                case ReedClad: return Thatch + 1;
                case SlateClad: return Cliff + 1;
                case RubbleClad: return Masonry + 1;
                case FiredClad: return Plaster + 1;
                case DugSoil: return (byte)Skin.Soil + 1;
                default: return 0;
            }
        }

        // Workshop.RootDye gives smooth beech bark the most yellow
        // tint and plate bark the most red. A darker skirt has the same
        // hue. Read the dry colours before rain and light reach them.
        static byte Root(byte r, byte g, byte b)
        {
            int red = r - g, yellow = g - b;
            if (red >= 0 && yellow > 0)
            {
                if (2 * red < yellow) return (byte)Skin.Beech + 1;
                if (4 * red > 5 * yellow) return (byte)Skin.Pine + 1;
            }
            return Oak + 1;
        }

        // Fired clay and lime keep their dye. Stone with any warmth in it was
        // laid down in beds and splits along them. Grey stone came up molten.
        // Whatever grows on either is the shader's business, not a scan's.
        static byte Stone(byte r, byte g, byte b)
        {
            int high = Math.Max(r, Math.Max(g, b)), low = Math.Min(r, Math.Min(g, b));
            if (r == high && (high - low) * 100 > high * 46) return Plaster;
            return high - low < 12 ? Cliff : Strata;
        }

        // Bare timber runs from straw to umber. Anything else was painted.
        static bool Painted(byte r, byte g, byte b)
        {
            int high = Math.Max(r, Math.Max(g, b)), low = Math.Min(r, Math.Min(g, b));
            if ((high - low) * 100 < high * 22) return false;
            if (r != high || b != low) return true;
            // Hue from red to yellow, 0 to 60 degrees.
            float hue = 60f * (g - b) / (high - low);
            return hue < 13 && high > 120 || hue > 47;
        }

        // Grain follows the long edge of a board whichever way it leans. The
        // panel already says whether that is nearer the rise or the run.
        public static byte Cut(in Vector3 normal, in Vector3 across, in Vector3 up, byte detail)
        {
            int kind = detail & 60;
            uint seed = (uint)(BitConverter.SingleToInt32Bits(across.X + 3 * up.Y) >> 7 ^ BitConverter.SingleToInt32Bits(across.Z + 5 * up.Z) >> 5);
            byte cut = (byte)((seed ^ seed >> 3 ^ seed >> 6) & 7);
            if (kind >= DistrictPanels.Stone) return (byte)(cut | Laid(normal, across, up));
            if (kind != DistrictPanels.Timber && kind != DistrictPanels.CrossGrain) return cut;
            Vector3 way = across.LengthSquared() > up.LengthSquared() ? across : up;
            Frame(normal, out var side, out var rise);
            float angle = MathF.Atan2(Vector3.Dot(way, side), Vector3.Dot(way, rise));
            if (kind == DistrictPanels.Timber) angle -= MathF.PI / 2;
            int turn = (int)MathF.Round(angle / Step);
            return (byte)((turn & 31) << 3 | cut);
        }

        // The lean alone, for wood in a fitting, where the grain runs `way`.
        // A pole has no panels and is read along the axis each facet faces.
        public static byte Lean(in Vector3 normal, in Vector3 way, byte detail)
        {
            Frame(Read(normal, detail), out var side, out var rise);
            float angle = MathF.Atan2(Vector3.Dot(way, side), Vector3.Dot(way, rise));
            if ((detail & 60) == DistrictPanels.Timber) angle -= MathF.PI / 2;
            return (byte)(((int)MathF.Round(angle / Step) & 31) << 3);
        }

        // The way it runs, back from the lean, so that a part can be turned.
        public static Vector3 Grain(in Vector3 normal, byte lean, byte detail)
        {
            Frame(Read(normal, detail), out var side, out var rise);
            float angle = (lean >> 3) * Step + ((detail & 60) == DistrictPanels.Timber ? MathF.PI / 2 : 0);
            return rise * MathF.Cos(angle) + side * MathF.Sin(angle);
        }

        static Vector3 Read(in Vector3 normal, byte detail)
        {
            if ((detail & 60) != 0) return normal;
            var size = Vector3.Abs(normal);
            return size.Y >= MathF.Max(size.X, size.Z) ? new Vector3(0, normal.Y < 0 ? -1 : 1, 0) :
                size.X > size.Z ? new Vector3(normal.X < 0 ? -1 : 1, 0, 0) : new Vector3(0, 0, normal.Z < 0 ? -1 : 1);
        }

        // Nobody lifted a stone taller than a knee. A bigger face was laid: a
        // wall in courses, a coping or a kerb in a row, a pier in a pile. The
        // shader finds the stones, so a wall of them costs two triangles.
        public static byte Laid(in Vector3 normal, in Vector3 across, in Vector3 up)
        {
            if (MathF.Abs(normal.Y) > .5f) return 0;
            float wide = across.Length(), tall = up.Length();
            if (MathF.Abs(across.Y) > MathF.Abs(up.Y)) (wide, tall) = (tall, wide);
            if (wide > .72f && tall > .62f) return 64;
            return wide > MathF.Max(.72f, 2 * tall) ? (byte)128 : tall > .62f ? (byte)192 : (byte)0;
        }

        // The same frame as the vertex shader builds: up the face, or north on a level one.
        internal static void Frame(in Vector3 normal, out Vector3 side, out Vector3 rise)
        {
            rise = MathF.Abs(normal.Y) > .96f ? Vector3.UnitZ : Vector3.Normalize(Vector3.UnitY - normal * normal.Y);
            side = Vector3.Cross(rise, normal);
        }

        // One byte for each corner of a mesh, in step with its panels.
        public static byte[] Cuts(Chunk chunk, byte[] panels)
        {
            if (panels.Length == 0 || chunk.Waterline.Length > 0) return Array.Empty<byte>();
            var v = chunk.Vertices;
            var cuts = new byte[v.Length];
            for (int i = 0; i + 3 < v.Length; i++)
            {
                if ((panels[i] & 60) < DistrictPanels.Clay || (panels[i] & 3) != 0) continue;
                var a = new Vector3(v[i].X, v[i].Y, v[i].Z);
                byte cut = Cut(new Vector3(v[i].NX, v[i].NY, v[i].NZ), new Vector3(v[i + 1].X, v[i + 1].Y, v[i + 1].Z) - a,
                    new Vector3(v[i + 3].X, v[i + 3].Y, v[i + 3].Z) - a, panels[i]);
                cuts[i] = cuts[i + 1] = cuts[i + 2] = cuts[i + 3] = cut;
                i += 3;
            }
            if (chunk.Quarry != 0) Lift(chunk, panels, cuts);
            return cuts;
        }

        // The old works are laid in the same courses right through. A margin,
        // a pier's narrow return or a sloping bed is cut in the stones of the
        // wall it belongs to, so every upright face that is square with the
        // works joins in, however small. Where a wall is broken the faces lie
        // askew, and they join the wall whose corners they share. A fallen
        // block shares none. It is shorter than this and stays whole.
        static void Lift(Chunk chunk, byte[] panels, byte[] cuts)
        {
            const float block = 1.35f * 1.35f, slab = .15f;
            const int bits = 22;
            var v = chunk.Vertices;
            var f = chunk.Indices;
            uint[] walls = new uint[1 << bits - 5], floors = new uint[1 << bits - 5];
            List<int> askew = new List<int>(), thin = new List<int>();
            uint Place(in Vertex p)
            {
                uint h = unchecked((uint)(int)MathF.Round(p.X * 256) * 73856093u ^ (uint)(int)MathF.Round(p.Y * 256) * 19349663u ^ (uint)(int)MathF.Round(p.Z * 256) * 83492791u);
                return unchecked((h ^ h >> 15) * 0x9e3779b1u) >> 32 - bits;
            }
            void Keep(uint[] places, int i)
            {
                for (int k = 0; k < 3; k++) { uint at = Place(v[f[i + k]]); places[at >> 5] |= 1u << (int)(at & 31); }
            }
            bool Shares(uint[] places, int i, int least = 2)
            {
                int n = 0;
                for (int k = 0; k < 3; k++) { uint at = Place(v[f[i + k]]); n += (int)(places[at >> 5] >> (int)(at & 31) & 1); }
                return n >= least;
            }
            void Join(int i) { for (int k = 0; k < 3; k++) cuts[f[i + k]] = (byte)(cuts[f[i + k]] & 63 | 64); }
            void Tread(int i) { for (int k = 0; k < 3; k++) cuts[f[i + k]] = Trodden; }
            for (int i = 0; i + 2 < f.Length; i += 3)
            {
                ref readonly var a = ref v[f[i]];
                ref readonly var b = ref v[f[i + 1]];
                ref readonly var c = ref v[f[i + 2]];
                if (a.Material != 0) continue;
                // Some of the old ways climb steeply: up to one in one and a half.
                if (a.NY > .85f && panels[f[i]] == 0) { Tread(i); Keep(floors, i); }
                if (MathF.Abs(a.NY) > .5f) continue;
                static float Span(in Vertex p, in Vertex q) => (p.X - q.X) * (p.X - q.X) + (p.Y - q.Y) * (p.Y - q.Y) + (p.Z - q.Z) * (p.Z - q.Z);
                // A skirt hangs a hand's breadth from its slab, however the slab slopes.
                static bool Hangs(in Vertex p, in Vertex q) => MathF.Abs(p.X - q.X) + MathF.Abs(p.Z - q.Z) < .002f && MathF.Abs(p.Y - q.Y) < slab;
                float flat = MathF.Sqrt(a.NX * a.NX + a.NZ * a.NZ);
                bool square = MathF.Max(MathF.Abs(a.NX), MathF.Abs(a.NZ)) > .9998f * flat;
                bool large = MathF.Max(Span(a, b), MathF.Max(Span(b, c), Span(c, a))) >= block;
                if (Hangs(a, b) || Hangs(b, c) || Hangs(c, a)) thin.Add(square ? i : ~i);
                else if (square || large) { Join(i); if (large) Keep(walls, i); }
                else askew.Add(i);
            }
            // A break is a few faces deep, so a few rounds reach all of it.
            for (int round = 0, before = -1; round < 4 && askew.Count != before; round++)
            {
                before = askew.Count;
                askew.RemoveAll(i =>
                {
                    if (!Shares(walls, i)) return false;
                    Join(i); Keep(walls, i);
                    return true;
                });
            }
            // A sliver of a wall, or the skirt of a slab in the old way.
            foreach (int at in thin)
            {
                int i = Math.Max(at, ~at);
                bool wall = Shares(walls, i);
                if (!wall && Shares(floors, i, 1)) Tread(i); else if (wall || at >= 0) Join(i);
            }
        }

        // One scan for all the walls that came out of one hill, zero for the
        // rest. Damp has turned some of the stones green since.
        public static byte Quarry(int rgb) => rgb == 0 ? (byte)0 : (byte)(Stone((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb) + 1);
    }
}

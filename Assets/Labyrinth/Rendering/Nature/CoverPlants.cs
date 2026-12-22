using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Rendering
{
    // What stands between the blades. Append only: a number is a mesh.
    internal enum PlantKind : byte
    {
        Fern, Buckler, Bracken, Broadleaf, Laurel, Willow, Berry, Nettle, Dock,
        Dandelion, Celandine, Daisy, Thrift, Periwinkle, Sorrel, Reed, Rush, Wrack, Count
    }

    // One corner, 24 bytes. Place in quarters of a metre by four, and how far
    // the wind moves it. Facing and open sky. Which way the picture runs.
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    internal struct PlantCorner
    {
        public short X, Y, Z, Sway;
        public sbyte NX, NY, NZ, Sky, TX, TY, TZ, Side;
        public byte Page, Phase, Weed, Old;      // Weed: cast up by the sea, brown and wet
        public ushort U, V;
        public const int Size = 24;
        public const float Metres = 4;
    }

    // Small plants put together from the painted leaf pages. A fern is a
    // rosette of bent fronds, a bush a dome of sprays, a herb a few stems.
    // Metres throughout, the root at the origin.
    internal static class CoverPlants
    {
        public const int Count = (int)PlantKind.Count, Levels = 2;

        public readonly struct Card
        {
            public readonly float Height, Radius;       // metres at size one, to the farthest tip
            public readonly bool Casts;
            public Card(float height, float radius, bool casts) { Height = height; Radius = radius; Casts = casts; }
        }

        public static ref readonly Card At(PlantKind kind) => ref cards[(int)kind];

        static readonly LeafCell Fern0 = Cell("fern-0"), Fern1 = Cell("fern-1"), Bracken0 = Cell("bracken-0"),
            Broad = Cell("shrub-broad"), Laurel = Cell("shrub-laurel"), Willow = Cell("shrub-willow"), Berry = Cell("shrub-berry"),
            Reed0 = Cell("reed-0"), Reed1 = Cell("reed-1"), Rush0 = Cell("rush-0");
        static readonly LeafCell[] Herbs =
        {
            Cell("nettle"), Cell("dock"), Cell("dandelion"), Cell("celandine"), Cell("daisy"), Cell("thrift"), Cell("periwinkle"), Cell("sorrel")
        };
        static LeafCell Cell(string name) => Leaves.At(Leaves.Find(name));

        // Measured from the meshes themselves, once the pages are known.
        static readonly Card[] cards = Measure();
        static Card[] Measure()
        {
            var all = new Card[Count];
            for (int k = 0; k < Count; k++)
            {
                Build((PlantKind)k, 0, out var corners, out _);
                float high = 0, wide = 0;
                foreach (var c in corners)
                {
                    high = Max(high, c.Y / 32767f * PlantCorner.Metres);
                    wide = Max(wide, new Point(c.X, c.Z).Length / 32767f * PlantCorner.Metres);
                }
                // Low herbs drop no shadow worth the draw.
                all[k] = new Card(high, wide, high > .5f && (PlantKind)k != PlantKind.Dock);
            }
            return all;
        }

        // The open flower nearest to straight above the root, in texels of the
        // picture's cell from the lower left corner. Insects rest there, so a plant can be stood
        // by its head. The art check looks for petals in the same place.
        internal static (int X, int Y) Petals(PlantKind kind) => kind switch
        {
            PlantKind.Dandelion => (112, 326), PlantKind.Celandine => (169, 333), PlantKind.Daisy => (109, 346),
            PlantKind.Thrift => (168, 314), PlantKind.Periwinkle => (163, 302), PlantKind.Sorrel => (139, 416), _ => (-1, -1)
        };

        // The same place on the first stem, which every level keeps as it is.
        public static ref readonly V Head(PlantKind kind) => ref heads[(int)kind];
        static readonly V[] heads = Heads();
        static V[] Heads()
        {
            var all = new V[Count];
            for (int k = 0; k < Count; k++)
            {
                var (x, y) = Petals((PlantKind)k);
                if (x < 0) continue;
                Build((PlantKind)k, 0, out var c, out _);
                var leaf = Herbs[k - (int)PlantKind.Nettle];
                V low = V.Lerp(Place(c[0]), Place(c[1]), x / (float)leaf.Wide), high = V.Lerp(Place(c[2]), Place(c[3]), x / (float)leaf.Wide);
                all[k] = V.Lerp(low, high, y / (float)leaf.High);
            }
            return all;
        }
        internal static V Place(in PlantCorner c) => new V(c.X, c.Y, c.Z) * (PlantCorner.Metres / 32767);

        const float Golden = 2.3999632f;

        sealed class Sheaf
        {
            public readonly List<PlantCorner> Corners = new List<PlantCorner>();
            public readonly List<ushort> Faces = new List<ushort>();
            public int Drawn;
            public bool Weed;
            readonly ulong seed;
            public Sheaf(ulong seed) => this.seed = seed;
            public float Draw(int leaf, int n) => Rules.Unit(seed, (ulong)(16 * leaf + n));

            static short Wide(float x) => (short)Round(Rules.Clamp(x, -1, 1) * 32767);
            static sbyte Thin(float x) => (sbyte)Round(Rules.Clamp(x, -1, 1) * 127);
            static ushort Share(float x) => (ushort)(Rules.Clamp(x, 0, 1) * 65535 + .5f);

            void Add(V p, float sway, V n, float sky, V along, float u, float v, int page, float phase, float old)
            {
                const float k = 1 / PlantCorner.Metres;
                Corners.Add(new PlantCorner
                {
                    X = Wide(p.X * k), Y = Wide(p.Y * k), Z = Wide(p.Z * k), Sway = Wide(sway),
                    NX = Thin(n.X), NY = Thin(n.Y), NZ = Thin(n.Z), Sky = Thin(sky),
                    TX = Thin(along.X), TY = Thin(along.Y), TZ = Thin(along.Z), Side = 127,
                    U = Share(u), V = Share(v), Page = (byte)page, Phase = (byte)(phase * 255), Weed = (byte)(Weed ? 255 : 0), Old = (byte)(old * 255)
                });
            }

            // A strip that leaves the root at an angle and bows as it goes.
            // lift and droop in radians, round is how much of its light it
            // takes from the shape of the whole plant.
            public void Bow(in LeafCell leaf, V root, float turn, float lift, float droop, float length, float wide, int parts,
                            float twist, V heart, float round, float low, float phase)
            {
                V ahead = new V(Sin(turn), 0, Cos(turn)), side = new V(ahead.Z, 0, -ahead.X), p = root;
                int first = Corners.Count;
                float step = length / parts;
                for (int i = 0; i <= parts; i++)
                {
                    float s = i / (float)parts, angle = lift - droop * s * s;
                    V along = ahead * Cos(angle) + V.UnitY * Sin(angle);
                    V across = side * Cos(twist) + V.Cross(along, side) * Sin(twist);
                    V flat = V.Normalize(V.Cross(along, across));
                    if (flat.Y < 0) flat = -flat;
                    V out_ = p - heart, n = V.Normalize(flat * (1 - round) + (out_.LengthSquared() > 1e-5f ? V.Normalize(out_) : V.UnitY) * round + V.UnitY * .18f);
                    float sky = low + (1 - low) * Sqrt(s), sway = Min(1, (p.Y + .1f) * (p.Y + .1f) * .9f), half = .5f * wide;
                    Add(p - across * half, sway, n, sky, across, leaf.U0, leaf.V0 + (leaf.V1 - leaf.V0) * s, leaf.Slice, phase, Draw(Drawn, 15));
                    Add(p + across * half, sway, n, sky, across, leaf.U1, leaf.V0 + (leaf.V1 - leaf.V0) * s, leaf.Slice, phase, Draw(Drawn, 15));
                    if (i < parts)
                    {
                        float next = lift - droop * (s + .5f / parts) * (s + .5f / parts);
                        p += (ahead * Cos(next) + V.UnitY * Sin(next)) * step;
                        int a = first + 2 * i;
                        foreach (int f in new[] { a, a + 2, a + 3, a, a + 3, a + 1 }) Faces.Add((ushort)f);
                    }
                }
                Drawn++;
            }
        }

        public static void Build(PlantKind kind, int level, out PlantCorner[] corners, out ushort[] faces)
        {
            var g = new Sheaf(0x504c414e54UL + (ulong)kind);
            bool near = level == 0;
            switch (kind)
            {
                case PlantKind.Fern: Rosette(g, Fern0, near ? 9 : 5, near ? 3 : 2, 1.0f, 1.12f, .84f, near ? 1.15f : 1.9f); break;
                case PlantKind.Buckler: Rosette(g, Fern1, near ? 8 : 5, near ? 3 : 2, 1.16f, .98f, .80f, near ? 1.15f : 1.8f); break;
                case PlantKind.Bracken: Rosette(g, Bracken0, near ? 5 : 3, near ? 4 : 2, 1.30f, 1.35f, 1.22f, near ? 1 : 1.3f); break;
                case PlantKind.Broadleaf: Dome(g, Broad, near ? 20 : 9, near, .42f, .62f, 1.02f); break;
                case PlantKind.Laurel: Dome(g, Laurel, near ? 24 : 10, near, .40f, .60f, 1.0f); break;
                case PlantKind.Willow: Dome(g, Willow, near ? 24 : 10, near, .38f, .62f, 1.0f); break;
                case PlantKind.Berry: Dome(g, Berry, near ? 26 : 11, near, .38f, .54f, .94f); break;
                case PlantKind.Reed: Stand(g, near ? Reed0 : Reed0, Reed1, near ? 6 : 3, near ? 3 : 2, .22f, .92f); break;
                case PlantKind.Rush: Stand(g, Rush0, Rush0, near ? 5 : 3, near ? 2 : 1, .10f, .95f); break;
                case PlantKind.Wrack: g.Weed = true; Tangle(g, near ? 44 : 14, 1, near ? 1 : 2.2f); break;
                default:
                    var herb = Herbs[kind - PlantKind.Nettle];
                    bool tall = kind <= PlantKind.Dock;
                    Stand(g, herb, herb, near ? tall ? 6 : 4 : 2, near && tall ? 2 : 1, tall ? .14f : .05f, 1);
                    break;
            }
            corners = g.Corners.ToArray();
            faces = g.Faces.ToArray();
        }

        // Fronds round one crown, the young ones upright in the middle.
        static void Rosette(Sheaf g, in LeafCell leaf, int count, int parts, float lift, float droop, float length, float wide)
        {
            for (int i = 0; i < count; i++)
            {
                float age = i / (float)count, turn = i * Golden + .5f * (g.Draw(i, 1) - .5f);
                float reach = length * (.82f + .30f * g.Draw(i, 2));
                g.Bow(leaf, new V(Sin(turn), 0, Cos(turn)) * .03f, turn, lift + .28f * (.5f - age), droop * (.75f + .4f * g.Draw(i, 3)), reach,
                      leaf.Width * reach / leaf.Height * wide, parts, .5f * (g.Draw(i, 4) - .5f), new V(0, -.25f, 0), .25f, .45f, g.Draw(i, 5));
            }
        }

        // Sprays that point out of a dome. Each is lit as a piece of it.
        static void Dome(Sheaf g, in LeafCell leaf, int count, bool near, float core, float reach, float size)
        {
            for (int i = 0; i < count; i++)
            {
                // Evenly over the half ball and a little below its rim.
                float y = 1 - (i + .5f) / count * 1.12f, turn = i * Golden + .4f * (g.Draw(i, 1) - .5f);
                float up = Asin(Rules.Clamp(y, -1, 1)), flat = Cos(up);
                float inner = core * (.40f + .35f * g.Draw(i, 2));
                var root = new V(Sin(turn) * flat * inner, .22f + (y + .1f) * inner * 1.15f, Cos(turn) * flat * inner) * size;
                if (root.Y < .02f) root.Y = .02f;
                float length = leaf.Height * (near ? .82f : 1.12f) * (.8f + .4f * g.Draw(i, 3)) * size * (reach / .6f);
                g.Bow(leaf, root, turn, up * .85f + .22f, .55f * g.Draw(i, 4), length, length * leaf.Width / leaf.Height, near ? 2 : 1,
                      2.4f * (g.Draw(i, 5) - .5f), new V(0, .18f, 0), .72f, .30f + .35f * Max(0, y), g.Draw(i, 6));
            }
        }

        // Ribbons of weed as the last high water dropped them, one over another.
        static void Tangle(Sheaf g, int count, int parts, float wide)
        {
            for (int i = 0; i < count; i++)
            {
                // A wave drops it in a long heap, thickest in the middle, with
                // the ribbons lying along it.
                float x = .55f * (g.Draw(i, 1) + g.Draw(i, 2) - 1), z = .20f * (g.Draw(i, 3) + g.Draw(i, 10) - 1), length = .13f + .22f * g.Draw(i, 2);
                float lift = .10f * g.Draw(i, 5) * (1 - Abs(x)), turn = PI / 2 + 1.9f * (g.Draw(i, 4) - .5f) + (i % 2 == 0 ? PI : 0);
                var root = new V(x, .014f + .075f * (1 - Abs(x) / .55f) * (1 - Abs(z) / .20f) * g.Draw(i, 6), z);
                g.Bow(i % 3 == 0 ? Rush0 : Reed1, root, turn, lift, 1.8f * lift + .06f, length,
                      (.028f + .035f * g.Draw(i, 7)) * wide, parts, .3f * (g.Draw(i, 8) - .5f), new V(x, -.5f, 0), .2f, .55f, g.Draw(i, 9));
            }
        }

        // Stems close together, each on a card of its own.
        static void Stand(Sheaf g, in LeafCell one, in LeafCell other, int count, int parts, float spread, float upright)
        {
            for (int i = 0; i < count; i++)
            {
                LeafCell leaf = i % 2 == 0 ? one : other;
                float turn = i * Golden, out_ = spread * Sqrt(i / (float)count) * (.7f + .6f * g.Draw(i, 1));
                // The one in the middle stands up straight.
                float loose = i == 0 ? .3f : 1;
                float length = leaf.Height * (.76f + .30f * g.Draw(i, 2)), lean = PI / 2 - loose * (.10f + .26f * g.Draw(i, 3)) * (1.5f - .5f * upright);
                g.Bow(leaf, new V(Sin(turn), 0, Cos(turn)) * out_, turn + 1.1f * (g.Draw(i, 4) - .5f), lean, .22f * loose * g.Draw(i, 5), length,
                      length * leaf.Width / leaf.Height, parts, 1.9f * (g.Draw(i, 6) - .5f), new V(0, -.4f, 0), .30f, .40f, g.Draw(i, 7));
            }
        }
    }
}

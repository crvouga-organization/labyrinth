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
        Dandelion, Celandine, Daisy, Thrift, Periwinkle, Sorrel, Reed, Rush, Wrack, Marguerite,
        Rosette, BeachFig, Saltwort, Oat, Plume, Tussock, Count
    }

    // One corner, 24 bytes. Place in quarters of a metre by four, and how far
    // the wind moves it. Facing and open sky. Which way the picture runs.
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    internal struct PlantCorner
    {
        public short X, Y, Z, Sway;
        public sbyte NX, NY, NZ, Sky, TX, TY, TZ, Side;
        public byte Page, Phase, Skin, Old;      // painted leaf 0, solid 128, wrack 255
        public ushort U, V;
        public const int Size = 24;
        public const float Metres = 4;
    }

    // Small plants put together from the painted leaf pages. A fern is a
    // rosette of bent fronds, a bush a stool of shoots, a herb a few stems.
    // Metres throughout, the root at the origin.
    internal static partial class CoverPlants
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
        // The tall daisy is the short one on a longer stem.
        static ref readonly LeafCell Herb(PlantKind kind) => ref Herbs[(kind == PlantKind.Marguerite ? PlantKind.Daisy : kind) - PlantKind.Nettle];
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
                all[k] = new Card(high, wide, high > .5f &&
                    (PlantKind)k is not (PlantKind.Dock or PlantKind.Marguerite or PlantKind.Oat or PlantKind.Plume or PlantKind.Tussock));
            }
            return all;
        }

        // The open flower nearest to straight above the root, in texels of the
        // picture's cell from the lower left corner. Insects rest there, so a plant can be stood
        // by its head. The art check looks for petals in the same place.
        internal static (int X, int Y) Petals(PlantKind kind) => kind switch
        {
            PlantKind.Dandelion => (112, 326), PlantKind.Celandine => (169, 333), PlantKind.Daisy or PlantKind.Marguerite => (109, 346),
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
                if (Petals((PlantKind)k).X < 0) continue;
                Build((PlantKind)k, 0, out var c, out _);
                Bears((PlantKind)k, c, out int ring, out float across, out float up);
                all[k] = V.Lerp(V.Lerp(Place(c[ring]), Place(c[ring + 1]), across), V.Lerp(Place(c[ring + 2]), Place(c[ring + 3]), across), up);
            }
            return all;
        }
        // Which piece of the first stem carries the head, and where on it.
        internal static void Bears(PlantKind kind, PlantCorner[] c, out int ring, out float across, out float up)
        {
            var (x, y) = Petals(kind);
            ref readonly var leaf = ref Herb(kind);
            float v = (leaf.V0 + (leaf.V1 - leaf.V0) * y / leaf.High) * 65535;
            ring = 0; across = x / (float)leaf.Wide;
            while (c[ring + 2].V < v) ring += 2;
            up = (v - c[ring].V) / (c[ring + 2].V - c[ring].V);
        }
        internal static V Place(in PlantCorner c) => new V(c.X, c.Y, c.Z) * (PlantCorner.Metres / 32767);

        const float Golden = 2.3999632f;

        sealed class Sheaf
        {
            public readonly List<PlantCorner> Corners = new List<PlantCorner>();
            public readonly List<ushort> Faces = new List<ushort>();
            public int Drawn;
            // Below this share of the picture is only stem, drawn so many times
            // as long. Such a card has two pieces.
            public const float Stem = .38f;
            public float Stretch = 1;
            public byte Skin;       // Wrack ribbons use U for the ribbon index and lateral position.
            readonly ulong seed;
            public Sheaf(ulong seed) => this.seed = seed;
            public float Draw(int leaf, int n) => Rules.Unit(seed, (ulong)(16 * leaf + n));

            static short Wide(float x) => (short)Round(Rules.Clamp(x, -1, 1) * 32767);
            static sbyte Thin(float x) => (sbyte)Round(Rules.Clamp(x, -1, 1) * 127);
            static ushort Share(float x) => (ushort)(Rules.Clamp(x, 0, 1) * 65535 + .5f);

            void Add(V p, float s, float sway, V n, float sky, V along, float u, float v, int page, float phase, float old)
            {
                const float k = 1 / PlantCorner.Metres;
                if (Skin == 255) { u = (Drawn % 8 + (Corners.Count & 1)) / 8f; v = s; }
                Corners.Add(new PlantCorner
                {
                    X = Wide(p.X * k), Y = Wide(p.Y * k), Z = Wide(p.Z * k), Sway = Wide(sway),
                    NX = Thin(n.X), NY = Thin(n.Y), NZ = Thin(n.Z), Sky = Thin(sky),
                    TX = Thin(along.X), TY = Thin(along.Y), TZ = Thin(along.Z), Side = 127,
                    U = Share(u), V = Share(v), Page = (byte)page, Phase = (byte)(phase * 255), Skin = Skin, Old = (byte)(old * 255)
                });
            }

            // A modelled surface carries its linear colour in the coordinates
            // otherwise used to sample a leaf and vary its age. All joints
            // of a stem share the same phase, including the side branches.
            public void Flesh(V p, V n, V across, V colour)
            {
                Add(p, 0, .32f * p.Y * p.Y, n, Min(1, .59f + 2 * p.Y), across, colour.X, colour.Y, 0,
                    Draw(0, 0), colour.Z);
            }

            // A strip that leaves the root at an angle and bows as it goes.
            // lift and droop in radians, round is how much of its light it
            // takes from the shape of the whole plant.
            public void Bow(in LeafCell leaf, V root, float turn, float lift, float droop, float length, float wide, int parts,
                            float twist, V heart, float round, float low, float phase)
            {
                V ahead = new V(Sin(turn), 0, Cos(turn)), side = new V(ahead.Z, 0, -ahead.X), p = root;
                int first = Corners.Count;
                float long_ = 1 + Stem * (Stretch - 1), knee = Stem * Stretch / long_;
                bool tall = Stretch > 1;
                if (tall) { parts = 2; length *= long_; }
                float step = length / parts;
                for (int i = 0; i <= parts; i++)
                {
                    float s = i / (float)parts, up = s;
                    if (tall && i == 1) { s = knee; up = Stem; }
                    float angle = lift - droop * s * s;
                    V along = ahead * Cos(angle) + V.UnitY * Sin(angle);
                    V across = side * Cos(twist) + V.Cross(along, side) * Sin(twist);
                    V flat = V.Normalize(V.Cross(along, across));
                    if (flat.Y < 0) flat = -flat;
                    V out_ = p - heart, n = V.Normalize(flat * (1 - round) + (out_.LengthSquared() > 1e-5f ? V.Normalize(out_) : V.UnitY) * round + V.UnitY * .18f);
                    float sky = low + (1 - low) * Sqrt(s), sway = Min(1, (p.Y + .1f) * (p.Y + .1f) * .9f), half = .5f * wide;
                    Add(p - across * half, s, sway, n, sky, across, leaf.U0, leaf.V0 + (leaf.V1 - leaf.V0) * up, leaf.Slice, phase, Draw(Drawn, 15));
                    Add(p + across * half, s, sway, n, sky, across, leaf.U1, leaf.V0 + (leaf.V1 - leaf.V0) * up, leaf.Slice, phase, Draw(Drawn, 15));
                    if (i < parts)
                    {
                        if (tall) step = length * (i == 0 ? knee : 1 - knee);
                        float half_ = s + .5f * step / length, next = lift - droop * half_ * half_;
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
                case PlantKind.Broadleaf: Stool(g, Broad, near, .74f, .91f, .70f); break;
                case PlantKind.Laurel: Stool(g, Laurel, near, .54f, .62f, .46f); break;
                case PlantKind.Willow: Stool(g, Willow, near, .37f, 1.63f, 1.14f); break;
                case PlantKind.Berry: Stool(g, Berry, near, .86f, .76f, .59f); break;
                case PlantKind.Reed: Stand(g, near ? Reed0 : Reed0, Reed1, near ? 6 : 3, near ? 3 : 2, .22f, .92f); break;
                case PlantKind.Rush: Stand(g, Rush0, Rush0, near ? 5 : 3, near ? 2 : 1, .10f, .95f); break;
                case PlantKind.Rosette: case PlantKind.BeachFig: case PlantKind.Saltwort: Succulent(g,kind,near); break;
                case PlantKind.Tussock: RoughGrass(g,near); break;
                case PlantKind.Oat: case PlantKind.Plume: Meadow(g,kind == PlantKind.Plume,near); break;
                case PlantKind.Wrack: g.Skin = 255; Tangle(g, near ? 40 : 13, near ? 2 : 1, near ? 1 : 1.9f); break;
                default:
                    ref readonly var herb = ref Herb(kind);
                    if (kind == PlantKind.Marguerite) g.Stretch = 2.9f;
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

        // The wands of the willow spring up and arch over the bank. A
        // berry bush spreads from the same kind of stool, close to the
        // ground. Side shoots start on an actual joint of their parent.
        static void Stool(Sheaf g, in LeafCell leaf, bool near, float spread, float bow, float drop)
        {
            int rods = near ? 7 : 4, parts = near ? 4 : 2;
            var heart = new V(0, .21f, 0);
            for (int i = 0; i < rods; i++)
            {
                float turn = i * Golden + .32f * (g.Draw(i, 1) - .5f);
                float rim = (i % 4 + g.Draw(i, 2)) * .25f;
                float lift = 1.51f - spread * rim;
                float length = leaf.Height * (1.34f + .32f * g.Draw(i, 3) - .31f * rim);
                float phase = g.Draw(i, 4);
                V root = new V(Sin(turn), 0, Cos(turn)) * (.12f * rim);
                int first = g.Corners.Count;
                g.Bow(leaf, root, turn, lift, bow * (.65f + .45f * rim), length,
                      leaf.Width * (near ? .81f : 1.08f), parts, .43f * (g.Draw(i, 5) - .5f),
                      heart, .58f, .30f, phase);
                int joint = first + parts;
                V fork = (Place(g.Corners[joint]) + Place(g.Corners[joint+1])) * .5f;
                for (int side = -1; side <= 1; side += 2)
                {
                    float angle = turn + side * (.85f + .65f * g.Draw(i, 7 + side));
                    float reach = length * (.48f + .17f * g.Draw(i, 10 + side));
                    g.Bow(leaf, fork, angle, lift * .56f, drop, reach, leaf.Width * (near ? .63f : .78f),
                          near ? 2 : 1, side * .57f, heart, .70f, .52f, phase);
                }
            }
        }

        // Ribbons of weed as the last high water dropped them, one over another.
        static void Tangle(Sheaf g, int count, int parts, float wide)
        {
            for (int i = 0; i < count; i++)
            {
                // A wave drops it in a long heap, thickest in the middle, with
                // the ribbons lying along it.
                float x = .55f * (g.Draw(i, 1) + g.Draw(i, 2) - 1), z = .20f * (g.Draw(i, 3) + g.Draw(i, 10) - 1), length = .20f + .34f * g.Draw(i, 2);
                float lift = .10f * g.Draw(i, 5) * (1 - Abs(x)), turn = PI / 2 + 1.9f * (g.Draw(i, 4) - .5f) + (i % 2 == 0 ? PI : 0);
                var root = new V(x, .014f + .075f * (1 - Abs(x) / .55f) * (1 - Abs(z) / .20f) * g.Draw(i, 6), z);
                g.Bow(Broad, root, turn, lift, 1.8f * lift + .06f, length,
                      (.085f + .070f * g.Draw(i, 7)) * wide, parts, .3f * (g.Draw(i, 8) - .5f), new V(x, -.5f, 0), .2f, .55f, g.Draw(i, 9));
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

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Rendering
{
    // One corner of a blade, 12 bytes. Where it roots on its tile, how far up
    // the blade it lies and on which side. Then its rank among its
    // neighbours, two draws of its own, and what it belongs to.
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    internal struct BladeCorner
    {
        public ushort X, Z, Along, Side;
        public byte Rank, One, Two, Part;       // Part: 0 blade, 255 flower
        public const int Size = 12;
    }

    // The meshes that every meadow is drawn from. A coarser one holds the
    // first blades of the finer one, so nothing moves when they change over.
    internal static class CoverBlades
    {
        public const float Tile = 4;
        public const int Levels = 4;
        // Blades on a tile, corners up a blade, flowers, and how far the
        // middle of a tile may be, in metres.
        public static readonly int[] Blades = { 1300, 760, 202, 81 }, Rings = { 3, 2, 1, 1 }, Flowers = { 72, 72, 24, 24 };
        public static readonly float[] Reach = { 8, 15, 27, 48.5f };
        // Painted tufts on the tiles of the first levels, each of a few narrow
        // cards, fewer from further off, and corners up a card. A cutout hides
        // nothing from the graphics card, so past 12 metres solid blades do.
        public const int TuftLevels = 2;
        public static readonly int[] Tufts = { 220, 140 }, Cards = { 5, 4 }, Bends = { 2, 1 };

        // The same corners as a blade. Part is the number of the card.
        public static void BuildTufts(int level, out BladeCorner[] corners, out ushort[] faces)
        {
            int cards = Cards[level], bends = Bends[level];
            corners = new BladeCorner[Tufts[level] * cards * 2 * (bends + 1)];
            faces = new ushort[Tufts[level] * cards * 6 * bends];
            int c = 0, f = 0;
            foreach (int i in Together(Tufts[level]))
            for (int k = 0; k < cards; k++)
            {
                var (x, z) = Root(i);
                for (int r = 0; r <= bends; r++)
                {
                    if (r < bends) foreach (int at in new[] { 0, 2, 3, 0, 3, 1 }) faces[f++] = (ushort)(c + at);
                    for (int side = 0; side < 2; side++)
                        corners[c++] = new BladeCorner
                        {
                            X = Wide(x), Z = Wide(z), Along = Wide(r / (float)bends), Side = Wide(side), Rank = Thin(i / (float)Tufts[0]),
                            One = Thin(Rules.Unit(0x54554654, (ulong)(4 * i))), Two = Thin(Rules.Unit(0x54554654, (ulong)(4 * i + 1))), Part = (byte)k
                        };
                }
            }
        }

        // The first so many roots, those that stand together listed together.
        // The graphics card works on some thirty corners at once and is done
        // early only where none of them stands. The order shows in no picture.
        static int[] Together(int count)
        {
            const int side = 8;
            var order = new int[count];
            var keys = new int[count];
            for (int i = 0; i < count; i++)
            {
                var (x, z) = Root(i);
                int a = Math.Min(side - 1, (int)(x * side)), b = Math.Min(side - 1, (int)(z * side)), key = 0;
                for (int k = 0; k < 3; k++) key |= (a >> k & 1) << 2 * k | (b >> k & 1) << 2 * k + 1;
                order[i] = i;
                keys[i] = key * count + i;
            }
            Array.Sort(keys, order);
            return order;
        }

        static ushort Wide(float x) => (ushort)(Rules.Clamp(x, 0, 1) * 65535 + .5f);
        static byte Thin(float x) => (byte)(Rules.Clamp(x, 0, 1) * 255 + .5f);
        // Any first part of this sequence is spread evenly (Roberts' R2).
        static (float, float) Root(int i) => ((float)(.5 + i * .7548776662466927 - Math.Floor(.5 + i * .7548776662466927)),
                                              (float)(.5 + i * .5698402909980532 - Math.Floor(.5 + i * .5698402909980532)));

        public static void Build(int level, out BladeCorner[] corners, out ushort[] faces)
        {
            var c = new List<BladeCorner>();
            var f = new List<ushort>();
            int rings = Rings[level], count = Blades[level];
            void Add(int i, float x, float z, float along, float side, float rank, int part) => c.Add(new BladeCorner
            {
                X = Wide(x), Z = Wide(z), Along = Wide(along), Side = Wide(side * .5f + .5f), Rank = Thin(rank),
                One = Thin(Rules.Unit(0x424c4144, (ulong)(4 * i))), Two = Thin(Rules.Unit(0x424c4144, (ulong)(4 * i + 1))), Part = (byte)part
            });
            foreach (int i in Together(count))
            {
                var (x, z) = Root(i);
                float rank = i / (float)Blades[0];
                int first = c.Count;
                for (int r = 0; r < rings; r++)
                {
                    float along = r / (float)rings;
                    // Closer rings where the blade bends most.
                    along = Pow(along, .85f);
                    Add(i, x, z, along, -1, rank, 0);
                    Add(i, x, z, along, 1, rank, 0);
                }
                Add(i, x, z, 1, 0, rank, 0);
                for (int r = 0; r + 1 < rings; r++)
                {
                    int a = first + 2 * r;
                    Face(a, a + 2, a + 1); Face(a + 1, a + 2, a + 3);
                }
                Face(c.Count - 3, c.Count - 1, c.Count - 2);
            }
            // A flower is a thin stem and a shallow cup of petals. Side counts
            // the petals round, and part says where the corner lies.
            int petals = level == 0 ? 6 : 4;
            for (int i = 0; i < Flowers[level]; i++)
            {
                var (x, z) = Root(i * 13 + 5);
                float rank = i / (float)Flowers[0];
                int id = 100000 + i, first = c.Count;
                Add(id, x, z, 0, -1, rank, 85); Add(id, x, z, 0, 1, rank, 85); Add(id, x, z, 1, 0, rank, 85);
                Face(first, first + 2, first + 1);
                int heart = c.Count;
                Add(id, x, z, 1, 0, rank, 170);
                for (int k = 0; k < petals; k++) Add(id, x, z, 1, 2f * k / petals - 1, rank, 255);
                for (int k = 0; k < petals; k++) Face(heart, heart + 1 + (k + 1) % petals, heart + 1 + k);
            }
            corners = c.ToArray();
            faces = f.ToArray();
            void Face(int a, int b, int d) { f.Add((ushort)a); f.Add((ushort)b); f.Add((ushort)d); }
        }

        // The tiles to draw this frame: nearest first by level. inside takes a
        // box and says whether the camera can see it.
        public static void Choose(V eye, CoverMap map, Func<V, V, bool> inside, List<V>[] tiles)
        {
            foreach (var list in tiles) list.Clear();
            int reach = (int)Ceiling(Reach[Levels - 1] / Tile), cx = (int)Floor(eye.X / Tile), cz = (int)Floor(eye.Z / Tile);
            for (int j = -reach; j <= reach; j++)
            for (int i = -reach; i <= reach; i++)
            {
                var low = new Point((cx + i) * Tile, (cz + j) * Tile);
                float dx = low.X + Tile * .5f - eye.X, dz = low.Z + Tile * .5f - eye.Z, away = Sqrt(dx * dx + dz * dz);
                if (away >= Reach[Levels - 1] || !map.Grows(low, Tile)) continue;
                float a = map.HeightAt(low), b = map.HeightAt(low + new Point(Tile, 0)), c = map.HeightAt(low + new Point(0, Tile)),
                      d = map.HeightAt(low + new Point(Tile, Tile)), least = Min(Min(a, b), Min(c, d)), most = Max(Max(a, b), Max(c, d));
                if (!inside(new V(low.X - .5f, least - .6f, low.Z - .5f), new V(low.X + Tile + .5f, most + 1.6f, low.Z + Tile + .5f))) continue;
                int level = 0;
                while (away >= Reach[level]) level++;
                tiles[level].Add(new V(low.X, least, low.Z));
            }
        }
    }
}

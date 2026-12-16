using System;
using System.Collections.Generic;
using System.IO;
using Labyrinth.Contracts;
using Labyrinth.Persistence;
using static Labyrinth.Checks.Banks;

namespace Labyrinth.Checks
{
    public sealed partial class LegacyIsland
    {
        Climate ReadClimate(int index)
        {
            var body = new Cursor(source.Biome);
            body.Take(72 * source.Seeds.Length);
            if (!body.Take(8).SequenceEqual(System.Text.Encoding.ASCII.GetBytes("CLIMv001")))
                throw new InvalidDataException("Missing climate calendar.");
            body.Take(156 * index);
            if (body.U64() != Seed) throw new InvalidDataException("Mismatched climate.");
            float latitude = body.I16() / 100f * (MathF.PI / 180);
            body.Take(26);
            float startC = body.I16() / 100f;
            return new Climate(body.U16() / 10f, latitude, body.U16() / 60f, body.U16() / 10000f, startC);
        }

        (Farm, Point, Point[]) ReadFarm(int index, List<Footway> paths)
        {
            var page = new Cursor(source.Husbandry);
            for (int id = 0; id <= index; ++id)
            {
                if (page.U64() != source.Seeds[id]) throw new InvalidDataException("Wrong farm.");
                int farmer = page.Byte();
                page.Byte();
                Point trailhead = page.Point();
                var farm = new Farm(farmer, page.Point(), page.Point(), page.Point(), page.Point(),
                    page.Point(), page.Point(), page.Point(), page.Point(), page.Point());
                var grazing = new Point[6];
                for (int i = 0; i < grazing.Length; ++i) grazing[i] = page.Point();
                page.F32();
                int count = page.U16();
                if (id != index)
                {
                    page.Take(count * 9);
                    page.Take(page.U16() * 6);
                    continue;
                }
                var cells = new Point[count];
                for (int i = 0; i < count; i++)
                {
                    float z = page.I16();
                    cells[i] = new Point(page.I16(), z) * 0.5f;
                    page.Take(5);
                }
                int runs = page.U16();
                for (int i = 0; i < runs; i++)
                {
                    int a = page.U16(), b = page.U16();
                    if (a >= count || b >= count) throw new InvalidDataException("Invalid farm tread.");
                    float radius = page.Byte() * 0.01f, pressure = page.Byte() / 255f;
                    paths.Add(new Footway(cells[a], cells[b], pressure, pressure, radius, radius));
                }
                return (farm, trailhead, grazing);
            }
            throw new InvalidDataException("Missing farm.");
        }

        static Point Cm(ref Cursor s) => new Point(s.I16() * 0.01f, s.I16() * 0.01f);
        static Portal Passage(ref Cursor s) =>
            new Portal(Cm(ref s), Cm(ref s), s.I16() * 0.01f);

        (Block[], Works) ReadWorks(int index)
        {
            const int grid = 59 * 37;
            var page = new Cursor(source.Valley);
            for (int id = 0; id < index; ++id)
                page.Take(29 * 2 + grid + 10 * page.U16());
            int count = page.U16();
            Portal entrance = Passage(ref page);
            Point center = Cm(ref page);
            Portal gate = new Portal(center, new Point(0, 1), page.I16() * 0.01f);
            float side = page.I16() * 0.01f;
            Point pan = center + new Point(side * 6, -5);
            Portal shortcut = Passage(ref page);
            page.Take(3 * 10 + grid);
            Block[] walls = new Block[count + 17];
            for (int i = 0; i < count; ++i)
            {
                Point a = Cm(ref page), b = Cm(ref page);
                walls[i] = new Block((a + b) * 0.5f, (b - a) * 0.5f, page.I16() * 0.01f);
            }
            ulong draw = Rules.Stream(Seed, 47);
            float s = (draw & 2) == 0 ? 1 : -1;
            float bend = ((draw & 1) == 0 ? 1 : -1) * (5.2f + ((draw >> 2) % 3) * 0.45f);
            float width = 8.5f + ((draw >> 5) % 4) * 0.45f;
            float bed = Field.OriginalVertex(288, 269);
            void Wall(float x0, float x1, float z0, float z1, float top)
            {
                walls[count++] = new Block(new Point(x0 + x1, z0 + z1) * 0.5f,
                    new Point(x1 - x0, z1 - z0) * 0.5f, bed + top);
            }
            void Both(float z0, float z1, float left, float right, float top)
            {
                Wall(-14, left, z0, z1, top);
                Wall(right, 14, z0, z1, top + (top > 6 ? 0.7f : 0));
            }
            float low = MathF.Min(0, bend) - 2, high = MathF.Max(0, bend) + 2;
            Both(8, 12.4f, -1.97f, 1.97f, 10.4f);
            Both(12.4f, 16.6f, low, high, 11.6f);
            Both(16.6f, 19.4f, bend - 2, bend + 2, 13.2f);
            Both(19.4f, 23.6f, low, high, 10.7f);
            Both(23.6f, 26, -2.25f, 2.25f, 7.8f);
            Both(26, 39.6f, -width, width, 4);
            Both(39.6f, 40.4f, -1.8f, 1.8f, 10.2f);
            Both(40.4f, 54, -width, width, 4.1f);
            Wall(-14, 14, 54, 56, 8.2f);
            float z = 34.5f + ((draw >> 9) % 3) * 0.55f;
            var sluice = new Portal(new Point(0, 40), new Point(0, 1), Sample(new Point(0, 40)).Y, 1.8f);
            var works = new Works(entrance, gate, shortcut, pan, pan - new Point(0, 6), sluice,
                new Point(s * 2.65f, z), new Point(s * 2.65f, z - 4.2f), new Point(-s * 1.75f, 29),
                new Point(s * (width - 1.9f), z + 1), new Point(-s * (width - 1), 37),
                new Point(1.42f, 41.1f), new Point(0, 47));
            return (walls, works);
        }
    }
}

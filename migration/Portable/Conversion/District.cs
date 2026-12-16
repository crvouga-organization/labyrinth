using System;
using System.IO;
using Labyrinth.Contracts;
using static Labyrinth.Checks.Banks;

namespace Labyrinth.Checks
{
    public sealed partial class LegacyIsland
    {
        Climate ReadClimate(int index)
        {
            var body = new Cursor(Source.Biome);
            body.Take(72 * Source.Seeds.Length);
            if (!body.Take(8).SequenceEqual(System.Text.Encoding.ASCII.GetBytes("CLIMv001")))
                throw new InvalidDataException("Missing climate calendar.");
            body.Take(156 * index);
            if (body.U64() != Seed) throw new InvalidDataException("Mismatched climate.");
            float latitude = body.I16() / 100f * (MathF.PI / 180);
            body.Take(26);
            float startC = body.I16() / 100f;
            return new Climate(body.U16() / 10f, latitude, body.U16() / 60f, body.U16() / 10000f, startC);
        }

        Farm ReadFarm(int index)
        {
            var page = new Cursor(Source.Husbandry);
            for (int id = 0; id <= index; ++id)
            {
                if (page.U64() != Source.Seeds[id]) throw new InvalidDataException("Wrong farm.");
                int farmer = page.Byte();
                page.Byte();
                page.Point();
                var farm = new Farm(farmer, page.Point(), page.Point(), page.Point(), page.Point(),
                    page.Point(), page.Point(), page.Point(), page.Point(), page.Point());
                if (id == index) return farm;
                page.Take(6 * 8 + 4);
                page.Take(page.U16() * 9);
                page.Take(page.U16() * 6);
            }
            throw new InvalidDataException("Missing farm.");
        }

        static Point Cm(ref Cursor s) => new Point(s.I16() / 100f, s.I16() / 100f);
        static Portal Passage(ref Cursor s) =>
            new Portal(Cm(ref s), Cm(ref s).Unit, s.I16() / 100f);

        (Block[], Works) ReadWorks(int index)
        {
            const int grid = 59 * 37;
            var page = new Cursor(Source.Valley);
            for (int id = 0; id < index; ++id)
                page.Take(29 * 2 + grid + 10 * page.U16());
            int count = page.U16();
            Portal entrance = Passage(ref page);
            Point center = Cm(ref page);
            Portal gate = new Portal(center, new Point(0, 1), page.I16() / 100f);
            float side = Math.Sign(page.I16());
            Point pan = center + new Point(side * 6, -5);
            Portal shortcut = Passage(ref page);
            page.Take(3 * 10 + grid);
            Block[] walls = new Block[count];
            for (int i = 0; i < count; ++i)
            {
                Point a = Cm(ref page), b = Cm(ref page);
                walls[i] = new Block((a + b) * 0.5f, (b - a) * 0.5f, page.I16() / 100f);
            }
            ulong draw = Rules.Stream(Seed, 47);
            float s = (draw & 2) == 0 ? 1 : -1;
            float width = 8.5f + ((draw >> 5) % 4) * 0.45f;
            float z = 34.5f + ((draw >> 9) % 3) * 0.55f;
            var sluice = new Portal(new Point(0, 40), new Point(0, 1), Sample(new Point(0, 40)).Y, 1.88f);
            var works = new Works(entrance, gate, shortcut, pan, pan - new Point(0, 6), sluice,
                new Point(s * 2.65f, z), new Point(s * 2.65f, z - 4.2f), new Point(-s * 1.75f, 29),
                new Point(s * (width - 1.9f), z + 1), new Point(-s * (width - 1), 37),
                new Point(1.42f, 41.1f), new Point(0, 47));
            return (walls, works);
        }
    }
}

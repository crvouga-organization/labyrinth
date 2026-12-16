using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using Labyrinth.Contracts;
using Labyrinth.Persistence;
using static Labyrinth.Checks.Banks;

namespace Labyrinth.Checks
{
    public sealed partial class LegacyIsland
    {
        const int TownWidth = 225, TownHeight = 193, Lots = 38, TownHeader = 35;
        const int PathStart = TownHeader + 29 * Lots, TownGrid = PathStart + 384 * 8;
        const int TownPage = TownGrid + TownWidth * TownHeight * 5;
        static Block Bridge(Point at, Point across, float length, float top) =>
            new Block(at, across.X != 0 ? new Point(length, 1.65f) : new Point(1.65f, length), top);

        (Point stand, Point seller, Supplier kind, byte price, byte stores, bool abandoned) Commerce(int index)
        {
            var row = new Cursor(source.Commerce.AsSpan(8 + index * 189, 189));
            if (row.U64() != Seed) throw new InvalidDataException("Wrong trading ledger.");
            Supplier kind = (Supplier)row.Byte();
            row.Byte();
            byte stores = checked((byte)row.U16()), price = row.Byte();
            Point seller = row.Point(), stand = row.Point();
            row.Take(4 + 24 + 18 + 5);
            return (stand, seller, kind, price, stores, row.Byte() == 3);
        }

        Plot[] ReadPlots()
        {
            int count = town.Span[32];
            if (count < 2 || count > Lots) throw new InvalidDataException("Invalid town plot count.");
            Plot[] plots = new Plot[count];
            var row = new Cursor(town.Span[TownHeader..PathStart]);
            for (int j = 0; j < count; j++)
                plots[j] = new Plot(new Block(row.Point(), row.Point(), row.F32()), row.Point(), (Trade)row.Byte());
            return plots;
        }

        List<Point> ReadRoad(int index, List<Footway> paths)
        {
            int count = BinaryPrimitives.ReadUInt16LittleEndian(town.Span[33..]);
            if (count < 2 || count > 384) throw new InvalidDataException("Invalid road count.");
            var road = new List<Point>(count);
            var row = new Cursor(town.Span[PathStart..TownGrid]);
            for (int j = 0; j < count; j++) road.Add(row.Point());
            if (!road[0].Equals(Port.Landing) || !road[^1].Equals(Port.Exit))
                throw new InvalidDataException("Road disconnected from the port.");
            var tracks = new Cursor(source.Tracks);
            for (int page = 0; page <= index; ++page)
            {
                int routes = tracks.Byte();
                if (routes < 1 || routes > 3) throw new InvalidDataException("Invalid path count.");
                for (int route = 0; route < routes; ++route)
                {
                    int n = tracks.U16();
                    if (n < 2 || n > 512) throw new InvalidDataException("Invalid path length.");
                    if (page != index) { tracks.Take(n * 10); continue; }
                    Point previous = default;
                    float pressure = 0, width = 0;
                    for (int j = 0; j < n; ++j)
                    {
                        Point p = tracks.Point();
                        float load = tracks.Byte() / 255f, radius = tracks.Byte() * 0.01f;
                        if (j > 0) paths.Add(new Footway(previous, p, pressure, load, width, radius));
                        if (route == 0)
                        {
                            if (j > 0) road.Add(p);
                            else if (!p.Equals(road[^1])) throw new InvalidDataException("Track misses port exit.");
                        }
                        previous = p;
                        pressure = load;
                        width = radius;
                    }
                }
                tracks.Take(4);
                tracks.Take(tracks.Byte() * tracks.Byte() * 2);
                tracks.Take(tracks.U16() * 2);
            }
            return road;
        }

        List<Stem> ReadTrees(int index)
        {
            const int columns = 36, cells = columns * columns;
            int offset = 8 + (cells * source.Seeds.Length + 1) * 4;
            var directory = new Cursor(source.Grove.AsSpan(8 + index * cells * 4, (cells + 1) * 4));
            int start = checked((int)directory.U32());
            var trees = new List<Stem>();
            for (int tile = 0; tile < cells; tile++)
            {
                int stop = checked((int)directory.U32());
                if (stop < start || stop > start + 42) throw new InvalidDataException("Invalid stem run.");
                var corner = new Point(tile % columns * 32 - 576, tile / columns * 32 - 576);
                var records = new Cursor(source.Grove.AsSpan(checked(offset + start * 12), (stop - start) * 12));
                while (start < stop)
                {
                    var at = corner + new Point(records.U16() / 1000f, records.U16() / 1000f);
                    float height = records.U16() / 1000f;
                    ulong id = records.Byte() | ((ulong)(index * cells + tile) << 8);
                    for (int k = 3; k < 8; k++) id |= (ulong)records.Byte() << (8 * k);
                    trees.Add(new Stem(at, height, id));
                    start++;
                }
            }
            return trees;
        }

    }
}

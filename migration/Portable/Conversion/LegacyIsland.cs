using System;
using System.Collections.Generic;
using System.IO;
using Labyrinth.Contracts;
using static Labyrinth.Checks.Banks;

namespace Labyrinth.Checks
{
    public sealed partial class LegacyIsland : IIsland
    {
        public ulong Seed { get; }
        public Geography Frame { get; }
        public Port Port { get; }
        public IReadOnlyList<Plot> Plots { get; }
        public IReadOnlyList<Block> Walls { get; }
        public IReadOnlyList<Stem> Trees { get; }
        public IReadOnlyList<Point> Road { get; }
        public Works Works { get; }
        public Farm Farm { get; }
        public Climate Climate { get; }

        private static class Source
        {
            public static readonly ulong[] Seeds = Catalogue();
            public static readonly byte[] Inlet = Read("inlet", "MILLi002");
            public static readonly byte[] Town = Read("town", "MILLt002");
            public static readonly byte[] Commerce = Read("commerce", "MILLC101");
            public static readonly byte[] Grove = Read("grove", "MILLg002");
            public static readonly byte[] Husbandry = Read("husbandry", "MILLh004");
            public static readonly byte[] Valley = Read("valley", "MILLv008");
            public static readonly byte[] Biome = Read("biome", "MILLB201");
            public static readonly byte[] Basin = Read("basin", "MILLb004");
            public static readonly byte[] Tracks = Read("tracks", "MILLr010");

            static ulong[] Catalogue()
            {
                var r = new Cursor(Read("worlds", "MILLW001"));
                if (r.Remaining != 38 * 8) throw new InvalidDataException("Unexpected release catalogue.");
                var seeds = new ulong[r.Remaining / 8];
                for (int i = 0; i < seeds.Length; ++i)
                {
                    seeds[i] = r.U64();
                    if (i > 0 && seeds[i] <= seeds[i - 1]) throw new InvalidDataException("Invalid island order.");
                }
                return seeds;
            }
        }

        public static IReadOnlyList<ulong> Seeds => Array.AsReadOnly(Source.Seeds);
        public static IIsland Load(ulong seed)
        {
            int i = Array.BinarySearch(Source.Seeds, seed);
            if (i < 0) throw new InvalidDataException($"Absent chart {seed}.");
            return new LegacyIsland(i, seed);
        }

        ReadOnlyMemory<byte> Page(byte[] bank, int i, int stride)
        {
            if (bank.Length - 40 != Source.Seeds.Length * stride)
                throw new InvalidDataException("Unexpected page width.");
            ReadOnlyMemory<byte> page = bank.AsMemory(8 + i * stride, stride);
            if (new Cursor(page.Span).U64() != Seed) throw new InvalidDataException("Island page mismatch.");
            return page;
        }

        LegacyIsland(int index, ulong seed)
        {
            Seed = seed;
            inlet = Page(Source.Inlet, index, InletPage);
            var site = new Cursor(inlet.Span[8..]);
            Point center = site.Point(), landing = site.Point(), beacon = site.Point(), wheel = site.Point();
            Point span = site.Point(), across = site.Point(), well = site.Point(), market = site.Point(), exit = site.Point();
            Frame = new Geography(site.Point(), site.Point());
            town = Page(Source.Town, index, TownPage);
            var t = new Cursor(town.Span[24..]);
            float length = t.F32(), top = t.F32();
            Block bridge = Bridge(span, across, length, top);
            var trade = Commerce(index);
            Port = new Port(center, landing, beacon, wheel, well, market, exit, bridge, trade.stand,
                trade.seller, trade.kind, trade.price, trade.stores, trade.abandoned);
            Plots = ReadPlots();
            Road = ReadRoad(index);
            Trees = ReadTrees(index);
            Farm = ReadFarm(index);
            Climate = ReadClimate(index);
            (Walls, Works) = ReadWorks(index);
        }
    }

    internal static partial class Program
    {
        public static void LegacyChecks(string[] args)
        {
            int visited = 0;
            foreach (ulong seed in LegacyIsland.Seeds)
            {
                var island = LegacyIsland.Load(seed);
                Require(island.Seed == seed && island.Plots.Count >= 2 &&
                    island.Road[0].Equals(island.Port.Landing) && island.Walls.Count > 0,
                    $"Missing island facts for {seed}");
                Require(island.Plots[0].Use == Trade.Mill && island.Plots[1].Use == Trade.Inn,
                    $"Plot order for {seed}");
                Require(island.Sample(island.Port.Bridge.Center).Y < island.Port.Bridge.Top,
                    $"Bridge ground for {seed}");
                ++visited;
            }
            Console.WriteLine($"Read {visited} original islands from verified receipts.");
        }
    }
}

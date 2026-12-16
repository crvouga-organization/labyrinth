using System;
using System.Collections.Generic;
using System.IO;
using Labyrinth.Contracts;
using Labyrinth.Persistence;
using static Labyrinth.Checks.Banks;

namespace Labyrinth.Checks
{
    public sealed partial class LegacyIsland : IArchivedSurvey, ISettlement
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
        public SurveyField Field { get; }
        public MillDrive Drive { get; }
        public IReadOnlyList<Residence> Homes { get; }
        public int Attendant { get; }
        public IReadOnlyList<Point> ToCounter { get; }
        public Point FarmTrailhead { get; }
        public IReadOnlyList<Point> Grazing { get; }
        public uint SurveyRevision => 1;
        public string SourceSha256 => source.Digest;
        public Surface Sample(Point p) => Field.Sample(p);

        readonly Source source;
        readonly ReadOnlyMemory<byte> inlet, town;
        static readonly Lazy<Source> Release = new Lazy<Source>(Source.Release);
        public static IReadOnlyList<ulong> Seeds => Array.AsReadOnly(Release.Value.Seeds);
        public static IIsland Load(ulong seed) => Load(Release.Value, seed);

        internal static LegacyIsland Load(Source banks, ulong seed)
        {
            int i = Array.BinarySearch(banks.Seeds, seed);
            if (i < 0) throw new InvalidDataException($"Absent chart {seed}.");
            return new LegacyIsland(banks, i, seed);
        }

        ReadOnlyMemory<byte> Page(byte[] bank, int i, int stride, int skip = 0)
        {
            if (bank.Length - 40 - skip != source.Seeds.Length * stride)
                throw new InvalidDataException("Unexpected page width.");
            ReadOnlyMemory<byte> page = bank.AsMemory(8 + skip + i * stride, stride);
            if (new Cursor(page.Span).U64() != Seed) throw new InvalidDataException("Island page mismatch.");
            return page;
        }

        LegacyIsland(Source banks, int index, ulong seed)
        {
            Seed = seed;
            source = banks;
            inlet = Page(source.Inlet, index, InletPage);
            var site = new Cursor(inlet.Span[8..]);
            Point center = site.Point(), landing = site.Point(), beacon = site.Point(), wheel = site.Point();
            Point span = site.Point(), across = site.Point(), well = site.Point(), market = site.Point(), exit = site.Point();
            Frame = new Geography(site.Point(), site.Point());
            town = Page(source.Town, index, TownPage);
            var t = new Cursor(town.Span[24..]);
            float length = t.F32(), top = t.F32();
            Block bridge = Bridge(span, across, length, top);
            var trade = Commerce(index);
            Port = new Port(center, landing, beacon, wheel, well, market, exit, bridge, trade.stand,
                trade.seller, trade.kind, trade.price, trade.stores, trade.abandoned);
            Plots = ReadPlots();
            var paths = new List<Footway>();
            Road = ReadRoad(index, paths);
            Trees = ReadTrees(index);
            (Farm, FarmTrailhead, Grazing) = ReadFarm(index, paths);
            Climate = ReadClimate(index);
            Field = ReadField(index, paths.ToArray());
            (Walls, Works) = ReadWorks(index);
            Drive = DriveAt(index);
            Homes = ReadHomes(index);
            (Attendant, ToCounter) = ReadDuty(index);
        }
    }
}

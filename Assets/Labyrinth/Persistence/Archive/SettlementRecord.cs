using System;
using System.Collections.Generic;
using System.IO;
using Labyrinth.Contracts;
using static Labyrinth.Persistence.ArchiveFormat;

namespace Labyrinth.Persistence
{
    // Records follow the page directory in the same ID order. They describe
    // the working port independently of the larger, reusable geometry pages.
    internal sealed class SettlementRecord
    {
        const int Residents = 12, Pastures = 6, MaxWalk = 1025;
        readonly MillDrive drive;
        readonly Point trailhead;
        readonly Residence[] homes = new Residence[Residents];
        readonly Point[] grazing = new Point[Pastures];
        readonly int attendant;
        readonly Point[] walk;

        internal static byte[] Encode(ISettlement source)
        {
            using var stream = new MemoryStream();
            using var w = new BinaryWriter(stream);
            void P(Point p) => Place(w, p);
            var d = source.Drive;
            P(d.Center);
            w.Write(d.Axle); w.Write(d.Radius); w.Write(d.HalfSpan);
            P(d.Flow);
            w.Write(d.RadiansPerSecond); w.Write(d.Entry); w.Write(d.Exit); w.Write(d.Start);
            w.Write(d.Paddles);
            P(source.FarmTrailhead);
            Count(source.Grazing.Count, Pastures, Pastures);
            Count(source.Homes.Count, Residents, Residents);
            for (int i = 0; i < Pastures; ++i) P(source.Grazing[i]);
            for (int i = 0; i < Residents; ++i)
            {
                var h = source.Homes[i];
                w.Write((byte)Count(h.Plot, 0, 127));
                P(h.Approach); P(h.Door); P(h.Outward); P(h.Bed);
                w.Write(h.Sill); w.Write(h.Floor); w.Write((byte)h.Work);
                P(h.Workplace);
                w.Write(h.Founded); w.Write(h.Residents); w.Write(h.WorkMetres); w.Write(h.Income);
                w.Write(h.Shortfall); w.Write(h.Stores); w.Write(h.Trips);
            }
            w.Write(source.Attendant);
            int n = Count(source.ToCounter.Count, 0, MaxWalk);
            w.Write((ushort)n);
            for (int i = 0; i < n; ++i) P(source.ToCounter[i]);
            return stream.ToArray();
        }

        internal SettlementRecord(BinaryReader r)
        {
            Point P() => Place(r);
            drive = new MillDrive(P(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), P(),
                r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadInt32());
            trailhead = P();
            for (int i = 0; i < Pastures; ++i) grazing[i] = P();
            var occupied = new HashSet<int>();
            for (int i = 0; i < Residents; ++i)
            {
                int lot = Count(r.ReadByte(), 0, 127);
                if (!occupied.Add(lot)) throw new InvalidDataException("Duplicate dwelling.");
                homes[i] = new Residence(lot, P(), P(), P(), P(), r.ReadSingle(), r.ReadSingle(),
                    (Trade)r.ReadByte(), P(), r.ReadByte(), r.ReadByte(), r.ReadUInt16(), r.ReadUInt16(),
                    r.ReadByte(), r.ReadUInt16(), r.ReadUInt16());
            }
            attendant = Count(r.ReadInt32(), -1, Residents - 1);
            walk = new Point[Count(r.ReadUInt16(), 0, MaxWalk)];
            if (attendant < 0 ? walk.Length != 0 : walk.Length < 2)
                throw new InvalidDataException("Inconsistent counter assignment.");
            for (int i = 0; i < walk.Length; ++i)
            {
                walk[i] = P();
                if (i == 0) continue;
                float sq = (walk[i] - walk[i - 1]).Squared;
                if (sq != 0.25f && sq != 0.5f) throw new InvalidDataException("Interrupted seller path.");
            }
        }

        internal IArchivedSurvey Bind(IArchivedSurvey page, IslandIndex catalogue = null)
        {
            if (!drive.Center.Equals(page.Port.Wheel) || page.Farm.Farmer >= homes.Length ||
                (page.Port.Abandoned || page.Port.Supplier == Supplier.TradingBoat) != (attendant < 0))
                throw new InvalidDataException("Settlement differs from the site.");
            foreach (var home in homes)
            {
                if (home.Plot >= page.Plots.Count || !page.Plots[home.Plot].Walls.Contains(home.Bed) ||
                    MathF.Abs((home.Approach - home.Door).Dot(home.Outward.Right)) + 0.265f >= 0.566f)
                    throw new InvalidDataException("Resident cannot use the assigned dwelling.");
            }
            if (attendant >= 0 && (!walk[0].Equals(homes[attendant].Approach) ||
                !walk[walk.Length - 1].Equals(page.Port.Seller)))
                throw new InvalidDataException("Seller path misses home or work.");
            return catalogue == null ? new OccupiedIsland(page, this) : new IndexedIsland(page, this, catalogue);
        }

        // Only Mount has verified a complete directory and its selected
        // geometry. The builder's isolated page has no catalogue membership.
        sealed class IndexedIsland : OccupiedIsland, IIslandCatalogue
        {
            readonly IslandIndex catalogue;
            public IndexedIsland(IArchivedSurvey page, SettlementRecord record, IslandIndex catalogue)
                : base(page, record) => this.catalogue = catalogue;

            public bool Contains(ulong seed) => catalogue.Contains(seed);
        }

        class OccupiedIsland : IArchivedSurvey, ISettlement, IStonework
        {
            readonly IArchivedSurvey page;
            public MillDrive Drive { get; }
            public Point FarmTrailhead { get; }
            public IReadOnlyList<Point> Grazing { get; }
            public IReadOnlyList<Residence> Homes { get; }
            public int Attendant { get; }
            public IReadOnlyList<Point> ToCounter { get; }

            public OccupiedIsland(IArchivedSurvey page, SettlementRecord record)
            {
                this.page = page;
                Drive = record.drive;
                FarmTrailhead = record.trailhead;
                Grazing = Array.AsReadOnly(record.grazing);
                Homes = Array.AsReadOnly(record.homes);
                Attendant = record.attendant;
                ToCounter = Array.AsReadOnly(record.walk);
            }

            public ulong Seed => page.Seed;
            public uint SurveyRevision => page.SurveyRevision;
            public string SourceSha256 => page.SourceSha256;
            public SurveyField Field => page.Field;
            public Geography Frame => page.Frame;
            public Port Port => page.Port;
            public IReadOnlyList<Plot> Plots => page.Plots;
            public IReadOnlyList<Block> Walls => page.Walls;
            public IReadOnlyList<Block> FinishedWalls => page.FittedWalls();
            public IReadOnlyList<Stem> Trees => page.Trees;
            public IReadOnlyList<Point> Road => page.Road;
            public Works Works => page.Works;
            public Farm Farm => page.Farm;
            public Climate Climate => page.Climate;
            public Surface Sample(Point p) => page.Sample(p);
            float IIslandLevels.Elevation(Point p, out float water) => page.Elevation(p, out water);
        }
    }
}

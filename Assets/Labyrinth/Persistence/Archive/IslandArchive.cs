using System;
using System.Collections.Generic;
using System.IO;
using Labyrinth.Contracts;
using static Labyrinth.Persistence.ArchiveFormat;

namespace Labyrinth.Persistence
{
    // A page can be mounted without its neighbours. The index binds it to a
    // particular collection. No generator or fallback participates in loading.
    public static class IslandArchive
    {
        const string Tag = "LABISL01";
        public const int PageLimit = 12 * 1024 * 1024;
        const int MaxPlots = 128, MaxWalls = 8192, MaxStems = 65536, MaxRoad = 2048;

        public static IIsland Read(byte[] bytes, ulong expectedSeed) =>
            Decode(bytes, Tag, PageLimit, reader => new Island(reader, expectedSeed));

        public static byte[] Write(IIsland island)
        {
            if (!(island is IArchivedSurvey survey))
                throw new ArgumentException("An immutable field and source identity are required.");
            return Encode(Tag, PageLimit, writer => WritePage(writer, survey));
        }

        static void WritePage(BinaryWriter w, IArchivedSurvey s)
        {
            void P(Point at) => Place(w, at);
            void B(Block block)
            {
                P(block.Center); P(block.Half); w.Write(block.Top);
            }
            void Door(Portal portal)
            {
                P(portal.Center); P(portal.Outward); w.Write(portal.Base); w.Write(portal.HalfWidth);
            }
            void List<T>(IReadOnlyList<T> items, int min, int max, Action<T> append)
            {
                int count = Count(items.Count, min, max);
                w.Write(count);
                for (int i = 0; i < count; ++i) append(items[i]);
            }

            w.Write(s.Seed);
            if (s.SurveyRevision == 0) throw new InvalidDataException("Unversioned survey.");
            w.Write(s.SurveyRevision);
            PutHash(w, s.SourceSha256);
            P(s.Frame.Origin); P(s.Frame.North);
            Port port = s.Port;
            P(port.Center); P(port.Landing); P(port.Beacon); P(port.Wheel);
            P(port.Well); P(port.Market); P(port.Exit); B(port.Bridge);
            P(port.Counter); P(port.Seller);
            w.Write((byte)port.Supplier); w.Write(port.Price); w.Write(port.Stock); w.Write(port.Abandoned);
            List(s.Plots, 2, MaxPlots, plot => { B(plot.Walls); P(plot.Door); w.Write((byte)plot.Use); });
            List(s.Walls, 1, MaxWalls, B);
            List(s.Trees, 0, MaxStems, tree => { P(tree.At); w.Write(tree.Height); w.Write(tree.Identity); });
            List(s.Road, 2, MaxRoad, P);

            Works works = s.Works;
            Door(works.Entrance); Door(works.Lock); Door(works.Shortcut);
            P(works.Pan); P(works.Ballast); Door(works.Sluice);
            P(works.Plate); P(works.Barrel); P(works.Fruit); P(works.Pen);
            P(works.Den); P(works.Latch); P(works.Chest);
            Farm farm = s.Farm;
            w.Write(farm.Farmer);
            P(farm.Gate); P(farm.Near); P(farm.Crop); P(farm.Far); P(farm.Pasture);
            P(farm.Shelter); P(farm.Drink); P(farm.Water); P(farm.Outward);
            Climate climate = s.Climate;
            w.Write(climate.RainMm); w.Write(climate.Latitude); w.Write(climate.DaylightHours);
            w.Write(climate.Humidity); w.Write(climate.HeatC);
            s.Field.Write(w, port.Center);
        }

        sealed class Island : IArchivedSurvey, IStonework
        {
            public ulong Seed { get; }
            public uint SurveyRevision { get; }
            public string SourceSha256 { get; }
            public Geography Frame { get; }
            public Port Port { get; }
            public IReadOnlyList<Plot> Plots { get; }
            public IReadOnlyList<Block> Walls { get; }
            public IReadOnlyList<Block> FinishedWalls { get; }
            public IReadOnlyList<Stem> Trees { get; }
            public IReadOnlyList<Point> Road { get; }
            public Works Works { get; }
            public Farm Farm { get; }
            public Climate Climate { get; }
            public SurveyField Field { get; }
            readonly Foundations foundations;
            public Surface Sample(Point at) => foundations.Apply(at, Field.Sample(at));

            float IIslandLevels.Elevation(Point at, out float water)
            {
                var raw = Field.Sample(at, levelsOnly: true);
                water = raw.Water;
                return foundations.Apply(at, raw).Y;
            }

            public Island(BinaryReader r, ulong expectedSeed)
            {
                Point P() => Place(r);
                Block B() => new Block(P(), P(), r.ReadSingle());
                Portal Door() => new Portal(P(), P(), r.ReadSingle(), r.ReadSingle());
                IReadOnlyList<T> List<T>(int min, int max, Func<T> take)
                {
                    var values = new T[Count(r.ReadInt32(), min, max)];
                    for (int i = 0; i < values.Length; ++i) values[i] = take();
                    return Array.AsReadOnly(values);
                }

                Seed = r.ReadUInt64();
                SurveyRevision = r.ReadUInt32();
                if (Seed != expectedSeed || SurveyRevision == 0) throw new InvalidDataException("Wrong survey identity.");
                SourceSha256 = GetHash(r);
                Frame = new Geography(P(), P());
                Port = new Port(P(), P(), P(), P(), P(), P(), P(), B(), P(), P(),
                    (Supplier)r.ReadByte(), r.ReadByte(), r.ReadByte(), Flag(r));
                Plots = List(2, MaxPlots, () => new Plot(B(), P(), (Trade)r.ReadByte()));
                Walls = List(1, MaxWalls, B);
                Trees = List(0, MaxStems, () => new Stem(P(), r.ReadSingle(), r.ReadUInt64()));
                Road = List(2, MaxRoad, P);
                if (!Road[0].Equals(Port.Landing) || Plots[0].Use != Trade.Mill || Plots[1].Use != Trade.Inn)
                    throw new InvalidDataException("Incomplete port.");
                Works = new Works(Door(), Door(), Door(), P(), P(), Door(), P(), P(), P(), P(), P(), P(), P());
                Farm = new Farm(Count(r.ReadInt32(), 0, MaxPlots - 1), P(), P(), P(), P(), P(), P(), P(), P(), P());
                Climate = new Climate(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                Field = SurveyField.Read(r, Port.Center);
                foundations = new Foundations(Works, Field.Sample(Works.Chest).Y, Field.Sample(Works.Plate).Y);
                FinishedWalls = Stonework.Fit(this);
            }
        }
    }
}

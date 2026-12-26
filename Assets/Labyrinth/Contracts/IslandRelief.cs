using System;
using System.Collections.Generic;
using static System.MathF;

namespace Labyrinth.Contracts
{
    public interface IIslandRelief
    {
        IslandRelief Relief { get; }
    }

    // The dry land height field still describes the bank above a cut.
    // A query at a known altitude can instead meet the tunnel underneath.
    // The authority, presentation, residents and portable contact fixture
    // use the same finite supports and the same geographic transform.
    public sealed class IslandRelief
    {
        readonly List<Cavern> cuts = new List<Cavern>();
        readonly List<RockProfile> stones = new List<RockProfile>();
        readonly List<HistoricalSlab> blocks = new List<HistoricalSlab>();
        readonly List<LogCrossing> trunks = new List<LogCrossing>();
        public GateWatch Watch { get; }
        public IReadOnlyList<LogCrossing> Timber { get; }
        public IReadOnlyList<Cavern> Caves { get; }
        public IReadOnlyList<RockProfile> Rocks { get; }
        public IReadOnlyList<HistoricalSlab> Masonry { get; }
        public static readonly IslandRelief Empty = new IslandRelief(null, default);
        public static IslandRelief For(IIsland island) =>
            island is IIslandRelief fitted ? fitted.Relief : Empty;

        public IslandRelief(IslandAtlas survey, Geography frame) : this(survey, frame, null) { }

        public IslandRelief(IslandAtlas survey, Geography frame, Func<Point, Surface> bank)
        {
            Caves = cuts.AsReadOnly();
            Rocks = stones.AsReadOnly();
            Masonry = blocks.AsReadOnly();
            Timber = trunks.AsReadOnly();
            if (survey == null) return;
            var sites = survey.Land.Sites;
            for (int i = 0; i < sites.Count; i++)
            {
                var s = sites[i];
                if (s.Kind == Feature.Cavern) cuts.Add(new Cavern(s, frame, survey.Land, survey.JointedRock, survey.BeddedRock));
                else if ((s.Kind == Feature.Boulder || s.Kind == Feature.Outcrop) && survey.Exposed(i))
                    stones.Add(new RockProfile(s, frame, survey.Land, survey.JointedRock, bank, survey.BeddedRock));
            }
            foreach (var s in survey.Ancients.Sites)
                if (s.Kind == Feature.Watchtower && bank != null)
                {
                    Watch = new GateWatch(s, frame, survey.Ancients.Sites, bank(frame.ToWorld(s.At)).Y);
                    blocks.Add(new HistoricalSlab(s, frame, Watch));
                }
                else if (s.Kind is Feature.Shrine or Feature.Watchtower or Feature.Bridge)
                    blocks.Add(new HistoricalSlab(s, frame));
            foreach (var s in survey.Ruins.Sites)
                if (s.Kind == Feature.Roof) blocks.Add(new HistoricalSlab(s, frame));
                else if (LogCrossing.Lodged(s))
                {
                    if ((uint)(s.Parent - 1) >= survey.Plants.Sites.Count)
                        throw new ArgumentException("Missing tree for lodged stem", nameof(survey));
                    var log = new LogCrossing(s, frame, survey.Plants.Sites[s.Parent - 1]);
                    if (bank != null && !log.Seated(bank(log.Root), bank(log.Tip)))
                        throw new ArgumentException("Missing bank under lodged stem", nameof(survey));
                    trunks.Add(log);
                }
        }

        public bool OnTimber(Point p, out float top)
        {
            for (int i = 0; i < trunks.Count; i++)
                if (trunks[i].Supports(p, out top)) return true;
            top = 0;
            return false;
        }

        public bool Cut(Point p, out Cavern cave)
        {
            for (int j = 0; j < cuts.Count; j++)
            {
                cave = cuts[j];
                if (cave.Contains(p)) return true;
            }
            cave = default;
            return false;
        }

        public float Bed(Point p, float feet, float ground)
        {
            if (Watch != null && Watch.Inside(p)) return Max(ground, Watch.Bearing(p, feet));
            if (Cut(p, out var c) && feet < c.Roof(p) && (c.Along(p) < 0 || ground <= c.Roof(p) ||
                feet < ground - .02f)) return c.FloorAt(p, ground);
            return ground;
        }

        public bool InsideRock(Point p, float feet, float pad)
        {
            for (int i = 0; i < stones.Count; i++)
            {
                var r = stones[i];
                float span = r.Radius * 1.42f + pad;
                if ((p - r.Center).Squared > span * span || !r.Contains(p, pad)) continue;
                if (r.Roof(p, pad) > feet) return true;
            }
            return false;
        }

        public bool TimberBlocks(Point a, float y, Point b, float target, float radius, float height, bool step = false)
        {
            for (int i = 0; i < trunks.Count; i++)
                if (trunks[i].Blocks(a, y, b, target, radius, height, step)) return true;
            return false;
        }

        public bool Blocked(Point a, float y, Point b, float target, float radius, float height, bool step = false)
        {
            if (TimberBlocks(a, y, b, target, radius, height, step)) return true;
            for (int i = 0; i < blocks.Count; i++)
                if (blocks[i].Blocks(a, y, b, target, radius, height, step)) return true;
            return false;
        }

        public bool Obscures(Point p, float y, float bank, float radius)
        {
            if (InsideRock(p, y - radius, radius)) return true;
            if (!Cut(p, out var cave)) return bank > y - radius;
            float floor = cave.FloorAt(p, bank);
            if (y - radius < floor) return true;
            if (cave.Along(p) < 0) return false;
            return y - radius < bank && !cave.Open(p, y - radius, radius, radius * 2, bank);
        }

        // Conservative motion at a recess edge. A walker already on
        // top can still cross the roof. A walker under it may not cross
        // the rear stop or the sides just because the centre ray fits.
        public bool HitsEdge(Point p, float y, float ground, float radius, float height)
        {
            if (!Cut(p, out var cave) || cave.Along(p) < 0 || y > ground - .015f) return false;
            float floor = cave.FloorAt(p, ground, radius);
            if (y < floor - .22f) return true;
            return !cave.Open(p, Max(floor, y), radius, height, ground);
        }
    }
}

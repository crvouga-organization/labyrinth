using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Labyrinth.Contracts
{
    // The running water of one island, worked out from the surveyed channels
    // on every host. The survey knows a brook as a chain of cells four metres
    // apart. This runs a line through them that keeps to the deep of the
    // channel, with the level, the width and the speed at every step. The
    // chart itself never changes.
    public sealed class Brook
    {
        public const float Pace = .4f;      // metres between two stations
        const float Widest = 9, Reach = 14; // of a bank, and of a mouth into the sea

        public readonly struct Station
        {
            public readonly Point At, Way;
            // Level of the surface, metres to the left and right bank, m/s, metres
            // along, seconds of travel from the head, fall per metre, the share
            // that stands in white water below a step, and how much is left of
            // the brook where it ends in still water.
            public readonly float Level, Left, Right, Speed, Along, Travel, Slope, White, Share;
            internal Station(Point at, Point way, float level, float left, float right, float speed, float along,
                             float travel, float slope, float white, float share)
            {
                At = at; Way = way; Level = level; Left = left; Right = right; Speed = speed; Along = along;
                Travel = travel; Slope = slope; White = white; Share = share;
            }
            public float Half => (Left + Right) * .5f;
        }

        // A stone that breaks the surface.
        public readonly struct Stone
        {
            public readonly Point At;
            public readonly float Y, Radius, Rise, Turn;
            public readonly ulong Key;
            internal Stone(Point at, float y, float radius, float rise, float turn, ulong key)
            {
                At = at; Y = y; Radius = radius; Rise = rise; Turn = turn; Key = key;
            }
        }

        readonly List<Station[]> reaches = new List<Station[]>();
        readonly List<Stone> stones = new List<Stone>();
        readonly Dictionary<(int, int), List<(short Reach, int At)>> near = new Dictionary<(int, int), List<(short, int)>>();
        const float Bin = 6;
        public IReadOnlyList<Station[]> Reaches => reaches;
        public IReadOnlyList<Stone> Stones => stones;

        static readonly ConditionalWeakTable<IIsland, Brook> charts = new ConditionalWeakTable<IIsland, Brook>();
        static readonly ConditionalWeakTable<IIsland, Brook>.CreateValueCallback mount = island => new Brook(island);
        public static Brook For(IIsland island) => charts.GetValue(island, mount);

        Brook(IIsland island)
        {
            if (!(island is ILayeredIsland layered) || layered.Atlas?.Land == null) return;
            foreach (var chain in Chains(layered.Atlas.Land))
            {
                var line = Line(island, layered, chain);
                if (line == null) continue;
                reaches.Add(line);
                Dress(island, line, reaches.Count - 1);
            }
            for (int r = 0; r < reaches.Count; r++)
            for (int i = 0; i < reaches[r].Length; i += 3)
            {
                var key = Key(reaches[r][i].At);
                if (!near.TryGetValue(key, out var list)) near.Add(key, list = new List<(short, int)>());
                list.Add(((short)r, i));
            }
        }

        static (int, int) Key(Point p) => ((int)MathF.Floor(p.X / Bin), (int)MathF.Floor(p.Z / Bin));

        // Longest run first, so that a side stream ends where it joins.
        static List<int[]> Chains(LayerMap<LandCell> land)
        {
            const int count = SurveyGrid.Count;
            bool Runs(int i) => (land[i].Form & Landform.Channel) != 0 && land[i].Depth > 0;
            var fed = new bool[count];
            for (int i = 0; i < count; i++)
                if (Runs(i) && (uint)land[i].Downstream < count) fed[land[i].Downstream] = true;
            var heads = new List<(int Length, int Cell)>();
            for (int i = 0; i < count; i++)
            {
                if (!Runs(i) || fed[i]) continue;
                int length = 0;
                for (int at = i; (uint)at < count && Runs(at) && length < 4000; at = land[at].Downstream) length++;
                heads.Add((length, i));
            }
            heads.Sort((a, b) => a.Length != b.Length ? b.Length - a.Length : a.Cell - b.Cell);
            var taken = new bool[count];
            var all = new List<int[]>();
            foreach (var head in heads)
            {
                var cells = new List<int>();
                int at = head.Cell;
                while ((uint)at < count && Runs(at) && !taken[at])
                {
                    taken[at] = true;
                    cells.Add(at);
                    at = land[at].Downstream;
                }
                // The water it runs into, a sea, a pool or a larger brook.
                if ((uint)at < count && land[at].Depth > 0) cells.Add(at);
                if (cells.Count > 2) all.Add(cells.ToArray());
            }
            return all;
        }

        Station[] Line(IIsland island, ILayeredIsland layered, int[] cells)
        {
            var land = layered.Atlas.Land;
            Point World(int cell) => layered.Frame.ToWorld(SurveyGrid.At(cell));
            int last = cells[cells.Length - 1];
            bool sea = (land[last].Form & Landform.Sea) != 0, joins = (land[last].Form & Landform.Channel) != 0;
            var path = new List<Point>();
            var speed = new List<float>();
            foreach (int cell in cells)
            {
                path.Add(World(cell));
                speed.Add(MathF.Max(.25f, land[cell].Current.Length));
            }
            if (sea)
            {
                // The jet runs on into the sea and spreads.
                Point way = (path[path.Count - 1] - path[path.Count - 2]).Unit;
                path.Add(path[path.Count - 1] + way * Reach);
                speed.Add(.15f);
            }
            // Take the corners off the grid, no further than the channel is wide.
            for (int pass = 0; pass < 2; pass++)
            {
                Point before = path[0];
                for (int i = 1; i + 1 < path.Count; i++)
                {
                    Point here = path[i], pull = (before + path[i + 1]) * .5f - here;
                    before = here;
                    path[i] = here + pull * MathF.Min(.30f, .34f / MathF.Max(.01f, pull.Length));
                }
            }
            ulong dice = Rules.Stream(island.Seed ^ 0x42524f4f4bUL, (ulong)cells[0]);

            var at = new List<Point>();
            var pace = new List<float>();
            for (int i = 0; i + 1 < path.Count; i++)
            {
                Point a = path[Math.Max(0, i - 1)], b = path[i], c = path[i + 1], d = path[Math.Min(path.Count - 1, i + 2)];
                int steps = Math.Max(1, (int)MathF.Round(b.Distance(c) / Pace));
                for (int k = 0; k < steps; k++)
                {
                    float t = k / (float)steps, t2 = t * t, t3 = t2 * t;
                    at.Add((b * 2 + (c - a) * t + (a * 2 - b * 5 + c * 4 - d) * t2 + (b * 3 - a - c * 3 + d) * t3) * .5f);
                    pace.Add(speed[i] + (speed[i + 1] - speed[i]) * t);
                }
            }
            int n = at.Count;
            if (n < 8) return null;
            // The level only ever falls.
            var level = new float[n];
            float lowest = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var s = island.Sample(at[i]);
                float stage = s.Depth > 0 ? s.Water : MathF.Min(lowest, s.Y + .12f);
                lowest = level[i] = MathF.Max(Harbor.Sea, MathF.Min(lowest, stage));
            }
            for (int pass = 0; pass < 6; pass++)
                for (int i = 1; i + 1 < n; i++) level[i] = (level[i - 1] + 2 * level[i] + level[i + 1]) * .25f;

            var line = new Station[n];
            float travel = 0, beat = Rules.Unit(dice, 1), white = 0;
            for (int i = 0; i < n; i++)
            {
                Point way = (at[Math.Min(n - 1, i + 2)] - at[Math.Max(0, i - 2)]).Unit;
                int lo = Math.Max(0, i - 4), hi = Math.Min(n - 1, i + 4);
                float slope = MathF.Max(0, (level[lo] - level[hi]) / (Pace * (hi - lo)));
                // Where the bed drops the water goes down in steps: a sill, a
                // short fall and a pool. The mean level stays the survey's.
                float steps = Rules.Ease((slope - .025f) / .05f);
                float stride = Rules.Clamp(.30f / MathF.Max(.02f, slope), .9f, 5.5f);
                stride *= .75f + .5f * Rules.Unit(dice, 100 + (ulong)MathF.Floor(beat));
                float before = beat - MathF.Floor(beat);
                beat += Pace / stride;
                float drop = slope * stride, fall = Rules.Ease((before - .70f) / .30f);
                float y = level[i] + steps * drop * (before - fall - .40f);
                // The bed rises through a level lowered too far.
                y = MathF.Max(y, MathF.Min(level[i], island.Sample(at[i]).Y + .16f));
                y = MathF.Max(Harbor.Sea + .004f, y);
                float quick = pace[i] * (1 + steps * (1.1f * Rules.Ease((before - .55f) / .3f) - .45f * Rules.Ease(1 - before / .5f)));
                quick = MathF.Max(.15f, quick);
                float made = steps * Rules.Ease((before - .74f) / .2f) * Rules.Clamp(drop * 3.4f, 0, 1);
                made = MathF.Max(made, .5f * Rules.Ease((slope - .22f) / .25f));
                white = MathF.Max(made, white * MathF.Exp(-Pace / (.55f + .5f * quick)));
                float left = Bank(island, at[i], way.Right * -1, y), right = Bank(island, at[i], way.Right, y);
                float share = Rules.Ease(i * Pace / 2.5f);
                float end = (n - 1 - i) * Pace;
                if (sea)
                {
                    float out_ = Rules.Clamp(1 - end / (Reach + 2), 0, 1);
                    left = MathF.Min(left, 1.3f + 4.5f * out_ + (left < Widest ? left : 0));
                    right = MathF.Min(right, 1.3f + 4.5f * out_ + (right < Widest ? right : 0));
                    share *= Rules.Ease(end / (Reach * .8f));
                }
                else share *= Rules.Ease(end / (joins ? 1.2f : 3.5f));
                line[i] = new Station(at[i], way, y, left, right, quick, i * Pace, travel, slope, white, share);
                // Ripples bunch up in slow water, within reason.
                travel += Pace / Rules.Clamp(quick, .45f, 2.2f);
            }
            return line;
        }

        // Metres to the side before the ground comes up through the surface.
        static float Bank(IIsland island, Point p, Point side, float level)
        {
            const float step = .2f;
            float before = level - island.Sample(p).Y;
            if (before <= 0) return .1f;
            for (float d = step; d <= Widest; d += step)
            {
                float deep = level - island.Sample(p + side * d).Y;
                if (deep <= 0) return d - step * deep / (deep - before);
                before = deep;
            }
            return Widest;
        }

        // Stones lie thickest on the sills and where the water is quick.
        void Dress(IIsland island, Station[] line, int reach)
        {
            ulong dice = Rules.Stream(island.Seed ^ 0x53544f4e45UL, (ulong)reach);
            var wheel = island.Port.Wheel;
            for (int i = 6; i + 6 < line.Length; i++)
            {
                ref readonly var s = ref line[i];
                if (s.Share < .9f || s.At.Distance(wheel) < 4) continue;
                ulong key = Rules.Stream(dice, (ulong)i);
                float many = .10f + .55f * Rules.Ease((s.Slope - .01f) / .09f) + .5f * s.White;
                for (int k = 0; k < 2; k++)
                {
                    ulong id = Rules.Stream(key, (ulong)k);
                    if (Rules.Unit(id, 1) > many * .62f) continue;
                    float big = Rules.Unit(id, 2);
                    float across = Rules.Unit(id, 3) * 2 - 1;
                    // The middle stays open. Banks collect.
                    across = MathF.Sign(across) * MathF.Pow(MathF.Abs(across), .6f);
                    Point p = s.At + s.Way.Right * (across > 0 ? across * s.Right : across * s.Left) + s.Way * (.4f * (Rules.Unit(id, 4) - .5f));
                    var ground = island.Sample(p);
                    float deep = s.Level - ground.Y;
                    if (deep < -.10f || deep > .8f || island.Port.Bridge.Contains(p, .6f)) continue;
                    float radius = .10f + .34f * big * big * big + .05f * big;
                    // Some show, some only trouble the surface.
                    float rise = MathF.Max(radius * .55f, deep + (Rules.Unit(id, 5) - .42f) * radius);
                    if (rise > radius * 1.5f) { radius = MathF.Min(.52f, rise / 1.5f); if (rise > radius * 1.6f) continue; }
                    stones.Add(new Stone(p, ground.Y, radius, rise, Rules.Unit(id, 6) * 2 * MathF.PI, id));
                }
            }
        }

        // The station abreast of a place, and how far off the line it lies as
        // a share of the bank on that side.
        public bool Abreast(Point p, out Station station, out float across)
        {
            float best = float.MaxValue;
            int reach = -1, at = 0;
            var (x, z) = Key(p);
            for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++)
            {
                if (!near.TryGetValue((x + i, z + j), out var list)) continue;
                foreach (var (r, k) in list)
                {
                    float d = (reaches[r][k].At - p).Squared;
                    if (d >= best) continue;
                    best = d; reach = r; at = k;
                }
            }
            station = default;
            across = 0;
            if (reach < 0) return false;
            var line = reaches[reach];
            int lo = Math.Max(0, at - 2), hi = Math.Min(line.Length - 1, at + 2);
            for (int k = lo; k <= hi; k++)
            {
                float d = (line[k].At - p).Squared;
                if (d < best) { best = d; at = k; }
            }
            station = line[at];
            float side = (p - station.At).Dot(station.Way.Right);
            across = side > 0 ? side / MathF.Max(.1f, station.Right) : side / MathF.Max(.1f, station.Left);
            return MathF.Abs(across) <= 1.05f && MathF.Abs((p - station.At).Dot(station.Way)) < 2;
        }

        // Metres a second. Fast in the middle, slack along the banks.
        public Point Current(Point p)
        {
            if (!Abreast(p, out var s, out float across)) return default;
            return s.Way * (s.Speed * s.Share * (1 - .8f * across * across));
        }
    }
}

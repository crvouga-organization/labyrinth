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
                float y = Ground(island, at[i], out float water);
                float stage = water > y ? water : MathF.Min(lowest, y + .12f);
                lowest = level[i] = MathF.Max(Harbor.Sea, MathF.Min(lowest, stage));
            }
            for (int pass = 0; pass < 8; pass++)
                for (int i = 1; i + 1 < n; i++) level[i] = (level[i - 1] + 2 * level[i] + level[i + 1]) * .25f;
            float Slope(int i)
            {
                int lo = Math.Max(0, i - 4), hi = Math.Min(n - 1, i + 4);
                return MathF.Max(0, (level[lo] - level[hi]) / (Pace * (hi - lo)));
            }
            float Read(float[] of, float s)
            {
                float f = Rules.Clamp(s / Pace, 0, n - 1.001f);
                int i = (int)f;
                return of[i] + (of[i + 1] - of[i]) * (f - i);
            }
            var paces = pace.ToArray();

            // Where the bed drops the water goes down in steps: a pool, a sill
            // and a short fall. The level on average stays the survey's.
            var lips = new List<Lip>();
            float length = (n - 1) * Pace, from = 0;
            for (int guard = 0; from < length && guard < 4000; guard++)
            {
                float slope = Slope((int)(from / Pace)), stride = 1.6f;
                if (slope > .022f)
                {
                    float want = Rules.Clamp(.10f + 1.15f * slope, .12f, .62f) * (.7f + .6f * Rules.Unit(dice, 100 + (ulong)guard));
                    stride = Rules.Clamp(want / slope, 1.0f, 8);
                }
                float to = MathF.Min(length, from + stride), drop = Read(level, from) - Read(level, to);
                lips.Add(new Lip { From = from, To = to, Level = Read(level, (from + to) * .5f), Steps = Rules.Ease((drop / MathF.Max(.5f, to - from) - .016f) / .02f) });
                from = to;
            }
            var stops = new List<float>();
            for (int i = 0; i < n; i++) stops.Add(i * Pace);
            for (int k = 0; k + 1 < lips.Count; k++)
            {
                var lip = lips[k];
                lip.Drop = (lip.Level - lips[k + 1].Level) * lip.Steps * lips[k + 1].Steps;
                lip.Face = .22f + .30f * lip.Drop;
                lips[k] = lip;
                if (lip.Drop < .05f) continue;
                for (int j = -1; j <= 5; j++) stops.Add(lip.To + lip.Face * j * .25f);
            }
            stops.Sort();

            var line = new List<Station>();
            float travel = 0, white = 0, past = -1;
            int step = 0;
            foreach (float s in stops)
            {
                if (s < 0 || s > length || s - past < .035f) continue;
                float gone = past < 0 ? 0 : s - past;
                past = s;
                while (step + 1 < lips.Count && s >= lips[step].To) step++;
                int i = Math.Min(n - 1, (int)(s / Pace));
                float t = s / Pace - i;
                Point p = i + 1 < n ? at[i] * (1 - t) + at[i + 1] * t : at[i];
                Point way = (at[Math.Min(n - 1, i + 2)] - at[Math.Max(0, i - 2)]).Unit;
                var own = lips[step];
                float mean = Read(level, s), y = mean + (own.Level - mean) * own.Steps, quick = Read(paces, s), made = 0;
                if (step > 0)
                {
                    // Still going over the sill behind.
                    var over = lips[step - 1];
                    float down = (s - over.To) / over.Face;
                    if (over.Drop > .05f && down < 1)
                    {
                        float fall = down * down * (3 - 2 * down);
                        y = own.Level + over.Drop * (1 - fall);
                        quick = MathF.Sqrt(quick * quick + 14 * over.Drop * fall);
                    }
                    if (over.Drop > .05f && down > .35f && down < 1.5f) made = Rules.Clamp(.25f + over.Drop * 2.2f, 0, 1);
                }
                // It gathers pace towards a sill and rests in a pool.
                float room = own.To - s;
                quick *= 1 + own.Steps * (.55f * Rules.Ease(1 - room / .8f) - .35f * Rules.Ease((s - own.From - 1.2f) / 1.5f) * Rules.Ease(room / 1.2f));
                y = MathF.Max(y, MathF.Min(mean, Ground(island, p, out _) + .16f));
                y = MathF.Max(Harbor.Sea + .004f, y);
                quick = MathF.Max(.15f, quick);
                float slope = Slope(i);
                made = MathF.Max(made, .42f * Rules.Ease((slope - .16f) / .3f));
                white = MathF.Max(made, white * MathF.Exp(-gone / (.5f + .55f * quick)));
                float share = Rules.Ease(s / 2.5f), end = length - s, left, right;
                if (line.Count % 2 == 1 && gone < .5f) { left = line[line.Count - 1].Left; right = line[line.Count - 1].Right; }
                else { left = Bank(island, p, way.Right * -1, y); right = Bank(island, p, way.Right, y); }
                if (sea)
                {
                    float spread = Rules.Clamp(1 - end / (Reach + 2), 0, 1);
                    left = MathF.Min(left, 1.3f + 4.5f * spread + (left < Widest ? left : 0));
                    right = MathF.Min(right, 1.3f + 4.5f * spread + (right < Widest ? right : 0));
                    share *= Rules.Ease(end / (Reach * .8f));
                }
                else share *= Rules.Ease(end / (joins ? 1.2f : 3.5f));
                line.Add(new Station(p, way, y, left, right, quick, s, travel, slope, white, share));
                // Ripples bunch up in slow water, within reason.
                travel += gone / Rules.Clamp(quick, .45f, 3.2f);
            }
            foreach (var lip in lips) if (lip.Drop > .05f) sills.Add((reaches.Count, lip.To, lip.Drop));
            return line.ToArray();
        }

        struct Lip { public float From, To, Level, Steps, Drop, Face; }
        readonly List<(int Reach, float Along, float Drop)> sills = new List<(int, float, float)>();
        // Where the water falls: which reach, metres along it, metres down.
        public IReadOnlyList<(int Reach, float Along, float Drop)> Sills => sills;

        static float Ground(IIsland island, Point p, out float water)
        {
            if (island is IIslandLevels levels) return levels.Elevation(p, out water);
            var s = island.Sample(p);
            water = s.Water;
            return s.Y;
        }

        // Metres to the side before the ground comes up through the surface.
        static float Bank(IIsland island, Point p, Point side, float level)
        {
            const float step = .3f;
            float before = level - Ground(island, p, out _);
            if (before <= 0) return .1f;
            for (float d = step; d <= Widest; d += step)
            {
                float deep = level - Ground(island, p + side * d, out _);
                if (deep <= 0) return d - step * deep / (deep - before);
                before = deep;
            }
            return Widest;
        }

        // Stones lie across every sill, and thickest where the water is quick.
        void Dress(IIsland island, Station[] line, int reach)
        {
            ulong dice = Rules.Stream(island.Seed ^ 0x53544f4e45UL, (ulong)reach);
            var wheel = island.Port.Wheel;
            void Lay(Point p, float level, float radius, float proud, ulong id)
            {
                float ground = Ground(island, p, out _), rise = level - ground + proud;
                if (rise < radius * .35f || rise > 1.35f || p.Distance(wheel) < 4 || island.Port.Bridge.Contains(p, .6f)) return;
                stones.Add(new Stone(p, ground, MathF.Max(radius, rise * .52f), rise, Rules.Unit(id, 6) * 2 * MathF.PI, id));
            }
            foreach (var sill in sills)
            {
                if (sill.Reach != reach) continue;
                int i = 0;
                while (i + 1 < line.Length && line[i].Along < sill.Along - .12f) i++;
                ref readonly var s = ref line[i];
                if (s.Share < .9f) continue;
                ulong key = Rules.Stream(dice, 7000 + (ulong)(sill.Along * 16));
                float x = -s.Left;
                for (int k = 0; x < s.Right && k < 40; k++)
                {
                    ulong id = Rules.Stream(key, (ulong)k);
                    float radius = .13f + .24f * Rules.Unit(id, 2) * (.5f + sill.Drop * 1.4f);
                    x += radius;
                    // Now and then a gap, where most of the water goes over.
                    float proud = (Rules.Unit(id, 5) - .50f) * .34f;
                    Lay(s.At + s.Way.Right * x + s.Way * (.30f * (Rules.Unit(id, 4) - .5f)), s.Level, radius, proud, id);
                    x += radius * (.8f + .7f * Rules.Unit(id, 7));
                }
            }
            for (int i = 6; i + 6 < line.Length; i++)
            {
                ref readonly var s = ref line[i];
                if (s.Share < .9f) continue;
                ulong key = Rules.Stream(dice, (ulong)i);
                float many = .08f + .5f * Rules.Ease((s.Slope - .01f) / .09f) + .3f * s.White;
                if (Rules.Unit(key, 1) > many * .8f) continue;
                float big = Rules.Unit(key, 2), across = Rules.Unit(key, 3) * 2 - 1;
                // The middle stays open. Banks collect.
                across = MathF.Sign(across) * MathF.Pow(MathF.Abs(across), .55f);
                float radius = .10f + .05f * big + .30f * big * big * big;
                Lay(s.At + s.Way.Right * (across > 0 ? across * s.Right : across * s.Left), s.Level, radius, (Rules.Unit(key, 5) - .45f) * radius, key);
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

        // Loudness of running water, and the bank it comes from. Falls carry
        // further than a riffle.
        public float Heard(Point ear, out Point bank)
        {
            float sum = 0;
            bank = default;
            var (x, z) = Key(ear);
            const int reach = 5;
            for (int j = -reach; j <= reach; j++) for (int i = -reach; i <= reach; i++)
            {
                if (!near.TryGetValue((x + i, z + j), out var list)) continue;
                foreach (var (r, k) in list)
                {
                    ref readonly var s = ref reaches[r][k];
                    float loud = s.Share * (.05f * s.Speed * MathF.Sqrt(s.Slope) + .30f * s.White) / (2 + (s.At - ear).Squared * .16f);
                    sum += loud;
                    bank += s.At * loud;
                }
            }
            bank = sum > 0 ? bank * (1 / sum) : ear;
            return sum / (.6f + sum) * 1.2f;
        }

        // Metres a second. Fast in the middle, slack along the banks.
        public Point Current(Point p)
        {
            return Abreast(p, out var s, out float across) ? Current(s, across) : default;
        }

        public static Point Current(in Station s, float across) => s.Way * (s.Speed * s.Share * MathF.Max(0, 1 - .8f * across * across));
    }
}

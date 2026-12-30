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
            // 1 where no bank holds the water on that side.
            public readonly float LeftOpen, RightOpen;
            internal Station(Point at, Point way, float level, float left, float right, float speed, float along,
                             float travel, float slope, float white, float share, float leftOpen = 0, float rightOpen = 0)
            {
                LeftOpen = leftOpen; RightOpen = rightOpen;
                At = at; Way = way; Level = level; Left = left; Right = right; Speed = speed; Along = along;
                Travel = travel; Slope = slope; White = white; Share = share;
            }
            public float Half => (Left + Right) * .5f;
        }

        // A stone that breaks the surface.
        public readonly struct Stone
        {
            public readonly Point At;
            // The bed under it, its half width, how far it stands up from the
            // bed, the level of the water beside it and metres down the reach.
            public readonly float Y, Radius, Rise, Turn, Level, Along;
            public readonly int Reach;
            public readonly ulong Key;
            internal Stone(Point at, float y, float radius, float rise, float turn, float level, float along, int reach, ulong key)
            {
                At = at; Y = y; Radius = radius; Rise = rise; Turn = turn; Level = level; Along = along; Reach = reach; Key = key;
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

        Brook(IIsland island) { foreach (object _ in Shape(island)) { } }

        Brook() { }

        // The same for a host with one thread, a reach at a time. For answers
        // at once afterwards.
        public static IEnumerable<object> Steps(IIsland island)
        {
            if (charts.TryGetValue(island, out _)) yield break;
            var made = new Brook();
            foreach (object _ in made.Shape(island)) yield return null;
            charts.GetValue(island, _ => made);
        }

        IEnumerable<object> Shape(IIsland island)
        {
            if (!(island is ILayeredIsland layered) || layered.Atlas?.Land == null) yield break;
            foreach (var chain in Chains(layered.Atlas.Land))
            {
                yield return null;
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
                // A pond drains from its last wet cell. Without that cell
                // the outgoing brook starts a whole survey step below it.
                int outlet = -1;
                for (int k = 0; k < 9; k++)
                {
                    int cell = head.Cell + k % 3 - 1 + (k / 3 - 1) * SurveyGrid.Side;
                    if ((uint)cell >= count || land[cell].Downstream != head.Cell || land[cell].Depth <= 0 ||
                        (land[cell].Form & (Landform.Pond | Landform.Lake)) == 0) continue;
                    if (outlet < 0 || land[cell].Catchment > land[outlet].Catchment) outlet = cell;
                }
                if (outlet >= 0) cells.Add(outlet);
                int at = head.Cell;
                while ((uint)at < count && Runs(at) && !taken[at])
                {
                    taken[at] = true;
                    cells.Add(at);
                    at = land[at].Downstream;
                }
                // The water it runs into, a sea, a pool or a larger brook.
                if ((uint)at < count && land[at].Depth > 0) cells.Add(at);
                if (cells.Count >= 2) all.Add(cells.ToArray());
            }
            return all;
        }

        Station[] Line(IIsland island, ILayeredIsland layered, int[] cells)
        {
            var land = layered.Atlas.Land;
            Point World(int cell) => layered.Frame.ToWorld(SurveyGrid.At(cell));
            int last = cells[cells.Length - 1];
            bool sea = (land[last].Form & Landform.Sea) != 0, joins = (land[last].Form & Landform.Channel) != 0;
            var path = new List<Point>(cells.Length + (sea ? 1 : 0));
            var speed = new List<float>(path.Capacity);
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
            var surveyed = path.ToArray();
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

            // Count the same rounded intervals used by the spline.
            // Reserve the last station for the receiving water itself.
            int Steps(int i) => Math.Max(1, (int)MathF.Round(path[i].Distance(path[i + 1]) / Pace));
            int n = 1;
            for (int i = 0; i + 1 < path.Count; i++) n += Steps(i);
            if (n < 8) return null;
            var at = new Point[n];
            var paces = new float[n];
            var thread = new Point[n];
            int index = 0;
            for (int i = 0; i + 1 < path.Count; i++)
            {
                Point a = path[Math.Max(0, i - 1)], b = path[i], c = path[i + 1], d = path[Math.Min(path.Count - 1, i + 2)];
                int steps = Steps(i);
                for (int k = 0; k < steps; k++, index++)
                {
                    float t = k / (float)steps, t2 = t * t, t3 = t2 * t;
                    at[index] = (b * 2 + (c - a) * t + (a * 2 - b * 5 + c * 4 - d) * t2 + (b * 3 - a - c * 3 + d) * t3) * .5f;
                    thread[index] = surveyed[i] + (surveyed[i + 1] - surveyed[i]) * t;
                    paces[index] = speed[i] + (speed[i + 1] - speed[i]) * t;
                }
            }
            // Include the actual receiving point. Stopping one pace short
            // leaves a gap where a tributary meets a narrow channel.
            at[index] = path[path.Count - 1];
            thread[index] = surveyed[surveyed.Length - 1];
            paces[index] = speed[speed.Count - 1];
            // Keep to the deep of the channel. The survey's own chain runs from
            // the middle of one cell to the next and cuts across the bank.
            var aside = new float[n];
            for (int i = 0; i < n; i++)
            {
                Point way = (at[Math.Min(n - 1, i + 3)] - at[Math.Max(0, i - 3)]).Unit;
                float best = float.MaxValue;
                for (int k = -6; k <= 6; k++)
                {
                    float o = k * .45f, y = Ground(island, at[i] + way.Right * o, out _) + .035f * o * o;
                    if (y < best) { best = y; aside[i] = o; }
                }
            }
            for (int pass = 0; pass < 24; pass++)
            {
                float before = aside[0];
                for (int i = 1; i + 1 < n; i++) { float own = aside[i]; aside[i] = (before + 2 * own + aside[i + 1]) * .25f; before = own; }
            }
            var middle = new Point[n];
            for (int i = 0; i < n; i++)
                middle[i] = at[i] + (at[Math.Min(n - 1, i + 3)] - at[Math.Max(0, i - 3)]).Unit.Right * (aside[i] * Rules.Ease(MathF.Min(i, n - 1 - i) / 8f));
            at = middle;
            // The level only ever falls. Quick water is shallow: on a slope it
            // stays well under the survey's stage, which has no bank there.
            var level = aside; // The cross-stream shifts are finished.
            var bed = new float[n];
            float lowest = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                bed[i] = Ground(island, at[i], out float water);
                // A bend can shortcut across dry gravel, especially where a
                // feeder is narrower than the smoothing radius. Keep as much
                // of the turn as fits inside the surveyed wet cross-section.
                if (water - bed[i] < .06f && bed[i] > Harbor.Sea)
                {
                    Point wet = thread[i], dry = at[i];
                    float depth = water - bed[i], centre = Ground(island, wet, out float stageAtCentre);
                    if (stageAtCentre - centre > MathF.Max(0, depth))
                    {
                        float keep = MathF.Min(.06f, stageAtCentre - centre);
                        for (int k = 0; k < 5; k++)
                        {
                            Point test = (wet + dry) * .5f;
                            float bottom = Ground(island, test, out float top);
                            if (top - bottom >= keep) wet = test;
                            else dry = test;
                        }
                        at[i] = wet;
                        bed[i] = Ground(island, wet, out water);
                    }
                }
                float stage = water > bed[i] ? water : MathF.Min(lowest, bed[i] + .12f);
                lowest = level[i] = MathF.Max(Harbor.Sea, MathF.Min(lowest, stage));
            }
            for (int i = n - 1; i >= 0; i--)
            {
                float steep = (level[Math.Max(0, i - 8)] - level[Math.Min(n - 1, i + 8)]) / (Pace * 16) / .11f;
                float most = MathF.Max(bed[i] + .30f + .40f / (1 + steep * steep), Harbor.Sea);
                // What lies further down holds it up.
                if (i + 1 < n) most = MathF.Max(most, level[i + 1]);
                level[i] = MathF.Min(level[i], most);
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

            // Where the bed drops the water goes down in steps: a pool, a sill
            // and a short fall. The level on average stays the survey's.
            var lips = new List<Lip>();
            float length = (n - 1) * Pace, from = 0;
            for (int guard = 0; from < length && guard < 4000; guard++)
            {
                float slope = Slope((int)(from / Pace)), stride = 1.6f;
                if (slope > .04f)
                {
                    // Some are a knee high, most only a hand.
                    float draw = Rules.Unit(dice, 100 + (ulong)guard);
                    float want = Rules.Clamp(.08f + 1.25f * slope, .12f, .62f) * (.35f + .5f * draw + .9f * draw * draw * draw);
                    stride = Rules.Clamp(want / slope, .9f, 9);
                }
                float to = MathF.Min(length, from + stride), drop = Read(level, from) - Read(level, to);
                lips.Add(new Lip { From = from, To = to, // It lies in its bed, so it is the sill below that holds it.
                    Level = Read(level, to) + .22f * drop, Steps = Rules.Ease((drop / MathF.Max(.5f, to - from) - .035f) / .035f) });
                from = to;
            }
            var stops = new List<float>(n + lips.Count * 7);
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

            // A sill can add several nearly coincident stops. Retain the
            // first in each gap before allocating the finished stations.
            int count = 0;
            float past = -1;
            for (int k = 0; k < stops.Count; k++)
            {
                float s = stops[k];
                if (s < 0 || s > length || s - past < .035f) continue;
                stops[count++] = past = s;
            }
            var line = new Station[count];
            float travel = 0;
            int step = 0;
            for (int pos = 0; pos < count; pos++)
            {
                float s = stops[pos];
                while (step + 1 < lips.Count && s >= lips[step].To) step++;
                int i = Math.Min(n - 1, (int)(s / Pace));
                float t = s / Pace - i;
                Point p = i + 1 < n ? at[i] * (1 - t) + at[i + 1] * t : at[i];
                Point way = (at[Math.Min(n - 1, i + 2)] - at[Math.Max(0, i - 2)]).Unit;
                var own = lips[step];
                float mean = Read(level, s), y = mean + (own.Level - mean) * own.Steps, quick = Read(paces, s);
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
                }
                // It gathers pace towards a sill and rests in a pool.
                float room = own.To - s;
                quick *= 1 + own.Steps * (.55f * Rules.Ease(1 - room / .8f) - .35f * Rules.Ease((s - own.From - 1.2f) / 1.5f) * Rules.Ease(room / 1.2f));
                float bottom = Ground(island, p, out _);
                y = MathF.Max(y, MathF.Min(mean, bottom + .16f));
                y = MathF.Max(Harbor.Sea + .004f, y);
                quick = MathF.Max(.15f, quick);
                float slope = Slope(i);
                // The first surveyed cross-section already carries water.
                // Only the receiving water at the far end takes the flow away.
                float share = 1, end = length - s, left, right;
                if (pos % 2 == 1 && s - line[pos - 1].Along < .5f)
                {
                    left = line[pos - 1].Left;
                    right = line[pos - 1].Right;
                }
                else
                {
                    // Both banks start at the same measured riverbed.
                    float brim = MathF.Min(y, mean) - .07f, holds = 4.2f / (.6f + Read(paces, s));
                    left = Bank(island, p, way.Right * -1, brim, bottom, holds);
                    right = Bank(island, p, way.Right, brim, bottom, holds);
                }
                if (sea)
                {
                    float spread = Rules.Clamp(1 - end / (Reach + 2), 0, 1);
                    left = MathF.Min(left, 1.3f + 4.5f * spread + (left < Widest ? left : 0));
                    right = MathF.Min(right, 1.3f + 4.5f * spread + (right < Widest ? right : 0));
                    share *= Rules.Ease(end / (Reach * .8f));
                }
                else share *= Rules.Ease(end / (joins ? 1.2f : 3.5f));
                // Seconds of travel to this section, including the first step.
                if (pos > 0) travel += line[pos - 1].At.Distance(p) / Rules.Clamp(quick, .45f, 3.2f);
                line[pos] = new Station(p, way, y, left, right, quick, s, travel, slope, 0, share);
            }
            // A downstream sill backs water up. Work uphill so neither
            // smoothing nor the transition from a fall to a pool can make
            // the current climb or bury a wet cross-section under gravel.
            float held = Harbor.Sea;
            var wetness = new float[line.Length];
            for (int i = line.Length - 1; i >= 0; i--)
            {
                var s = line[i];
                float bottom = Ground(island, s.At, out float stage);
                held = MathF.Max(held, MathF.Max(s.Level, MathF.Min(stage, bottom + .06f)));
                wetness[i] = Rules.Ease((MathF.Min(held, stage) - bottom) / .12f);
                line[i] = new Station(s.At, s.Way, held, s.Left, s.Right, s.Speed, s.Along, s.Travel, s.Slope, 0, s.Share);
            }
            // No bank jumps out and back within a few steps.
            var sides = new[] { new float[line.Length], new float[line.Length] };
            var raw = new float[line.Length];
            var some = new float[9];
            for (int side = 0; side < 2; side++)
            {
                for (int i = 0; i < raw.Length; i++) raw[i] = side == 0 ? line[i].Left : line[i].Right;
                for (int i = 0; i < raw.Length; i++)
                {
                    for (int k = 0; k < 9; k++) some[k] = raw[Math.Min(raw.Length - 1, Math.Max(0, i + (k - 4) * 2))];
                    Array.Sort(some);
                    sides[side][i] = MathF.Min(some[3], raw[i] + .5f);
                }
                for (int pass = 0; pass < 6; pass++)
                    for (int i = 1; i + 1 < raw.Length; i++)
                        sides[side][i] = (sides[side][i - 1] + 2 * sides[side][i] + sides[side][i + 1]) * .25f;
            }
            var open = new[] { new float[line.Length], new float[line.Length] };
            for (int side = 0; side < 2; side++)
            {
                for (int i = 0; i < line.Length; i++)
                {
                    float hang = line[i].Level - Ground(island, line[i].At + line[i].Way.Right * (side == 0 ? -sides[0][i] : sides[1][i]), out _);
                    open[side][i] = line[i].Level < Harbor.Sea + .15f ? 0 : Rules.Ease((hang - .12f) / .22f);
                }
                for (int pass = 0; pass < 4; pass++)
                    for (int i = 1; i + 1 < line.Length; i++)
                        open[side][i] = MathF.Max(open[side][i], (open[side][i - 1] + 2 * open[side][i] + open[side][i + 1]) * .25f);
            }
            // Spray and sill stones belong to the fall that remains after
            // backwater, not the initial estimate of the drop.
            int edge = 0;
            var broken = new float[line.Length];
            foreach (var lip in lips)
            {
                if (lip.Drop <= .05f) continue;
                while (edge + 1 < line.Length && line[edge + 1].Along <= lip.To) edge++;
                int foot = edge;
                while (foot + 1 < line.Length && line[foot].Along < lip.To + lip.Face) foot++;
                float drop = line[edge].Level - line[foot].Level;
                if (drop <= .05f) continue;
                sills.Add((reaches.Count, lip.To, drop));
                for (int k = edge + 1; k <= foot; k++)
                {
                    float fraction = (line[edge].Level - line[k].Level) / drop;
                    broken[k] = MathF.Min(.95f, drop * 2.1f) * Rules.Ease((fraction - .3f) / .5f);
                }
            }
            float white = 0;
            for (int i = 0; i < line.Length; i++)
            {
                var s = line[i];
                float gone = i == 0 ? 0 : s.At.Distance(line[i - 1].At);
                white = MathF.Max(broken[i], white * MathF.Exp(-gone / (.20f + .55f * white))) * wetness[i];
                line[i] = new Station(s.At, s.Way, s.Level, sides[0][i], sides[1][i], s.Speed, s.Along, s.Travel, s.Slope, white, s.Share, open[0][i], open[1][i]);
            }
            return line;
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

        // Metres to the side before the ground stays above the surface. A
        // stone's width of shoal is still the bed. Open ground takes no more
        // than the brook has to give: square metres of water on this side.
        static float Bank(IIsland island, Point p, Point side, float level, float bottom, float holds)
        {
            const float step = .3f;
            float before = level - bottom, edge = .3f;
            for (float d = step; d <= Widest; d += step)
            {
                float y = Ground(island, p + side * d, out float water), deep = level - y;
                // Nor does it spread where the survey found none.
                if (water < y - .06f && edge > .55f) break;
                holds -= step * MathF.Max(0, deep + .07f);
                if (holds < 0) break;
                if (deep > 0) edge = d;
                else if (before > 0) edge = d - step * deep / (deep - before);
                else if (d - edge > .9f) break;
                before = deep;
            }
            return edge;
        }

        // Stones lie across every sill, and thickest where the water is quick.
        void Dress(IIsland island, Station[] line, int reach)
        {
            ulong dice = Rules.Stream(island.Seed ^ 0x53544f4e45UL, (ulong)reach);
            var wheel = island.Port.Wheel;
            void Lay(Point p, float level, float along, float radius, float proud, ulong id)
            {
                float ground = Ground(island, p, out _);
                // It rests on the low side, not on its middle.
                for (int k = 0; k < 4; k++) ground = MathF.Min(ground, Ground(island, p + Point.Forward(k * MathF.PI / 2) * (radius * .8f), out _) + .05f);
                float rise = level - ground + proud;
                radius = MathF.Max(radius, rise * .58f);
                if (rise < radius * .35f || radius > .56f || p.Distance(wheel) < 4 || island.Port.Bridge.Contains(p, .6f)) return;
                stones.Add(new Stone(p, ground, radius, rise, Rules.Unit(id, 6) * 2 * MathF.PI, level, along, reach, id));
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
                    float radius = .15f + .30f * Rules.Unit(id, 2) * (.5f + sill.Drop * 1.4f);
                    x += radius;
                    // Now and then a gap, where most of the water goes over.
                    float proud = (Rules.Unit(id, 5) - .50f) * .34f;
                    if (Rules.Unit(id, 8) < .35f + sill.Drop) Lay(s.At + s.Way.Right * x + s.Way * (.30f * (Rules.Unit(id, 4) - .5f)), s.Level, s.Along, radius, proud, id);
                    x += radius * (.8f + .7f * Rules.Unit(id, 7));
                }
            }
            for (int i = 6; i + 6 < line.Length; i++)
            {
                ref readonly var s = ref line[i];
                if (s.Share < .9f) continue;
                ulong key = Rules.Stream(dice, (ulong)i);
                float many = .07f + .16f * Rules.Ease((s.Slope - .01f) / .09f) + .1f * s.White;
                if (Rules.Unit(key, 1) > many * .8f) continue;
                float big = Rules.Unit(key, 2), across = Rules.Unit(key, 3) * 2 - 1;
                // The middle stays open. Banks collect.
                across = MathF.Sign(across) * MathF.Pow(MathF.Abs(across), .55f);
                float radius = .10f + .05f * big + .30f * big * big * big;
                Lay(s.At + s.Way.Right * (across > 0 ? across * s.Right : across * s.Left), s.Level, s.Along, radius, (Rules.Unit(key, 5) - .45f) * radius, key);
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
                    // At a pond outlet the last faded station of an inflow
                    // can coincide with the first station carrying water out.
                    if (d > best || d == best && reach >= 0 && reaches[r][k].Share <= reaches[reach][at].Share) continue;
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

        // The survey stage spans a floodplain. The brook only fills
        // the part between its measured banks. A missed width test is
        // evidence of dry gravel, not a reason to reinstate that stage.
        internal bool Channel(IIsland island, Point p, in Surface survey, out Station run,
                              out float across, out float level)
        {
            level = survey.Water;
            bool abreast = Abreast(p, out run, out across);
            if (run.Share <= .5f) return false;
            if (!abreast)
            {
                // A neighbouring pond may also have a current at its
                // inlet. It keeps its own level, as does the open sea.
                if (!(island is ILayeredIsland layers) || layers.Atlas?.Land == null ||
                    MathF.Abs((p - run.At).Dot(run.Way)) >= 2) return false;
                int cell = SurveyGrid.Index(layers.Frame.ToGeographic(p));
                if ((uint)cell >= SurveyGrid.Count) return false;
                const Landform wet = Landform.Channel | Landform.Pond | Landform.Lake | Landform.Marsh | Landform.Sea;
                if ((layers.Atlas.Land[cell].Form & wet) != Landform.Channel) return false;
            }
            level = MathF.Abs(across) <= 1 ? Surface(run, across, run.Level, survey.Y) : -1e3f;
            return true;
        }

        // Metres of running water over a place, less than none beside it. The
        // survey's own stage floods the gravel next to a brook.
        public float Over(Point p, float ground)
        {
            Abreast(p, out var s, out float across);
            if (s.Share <= 0) return -.5f;
            float level = Surface(s, Rules.Clamp(across, -1, 1), s.Level, ground), beyond = MathF.Abs(across) - 1;
            return beyond <= 0 ? level - ground : MathF.Min(level - ground, .02f - beyond * (across < 0 ? s.Left : s.Right) * .5f);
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

        // The surface over a place this far across. Water has a level where a
        // bank holds it. On open ground it thins out along the slope.
        public static float Surface(in Station s, float across, float level, float ground)
        {
            float open = across < 0 ? s.LeftOpen : s.RightOpen;
            if (open <= 0) return level;
            float thin = ground + (.04f + .42f * MathF.Sqrt(MathF.Max(0, 1 - MathF.Abs(across))));
            return level + (MathF.Min(level, thin) - level) * open;
        }

        // Metres a second. Fast in the middle, slack along the banks.
        public Point Current(Point p)
        {
            return Abreast(p, out var s, out float across) ? Current(s, across) : default;
        }

        public static Point Current(in Station s, float across) => s.Way * (s.Speed * s.Share * MathF.Max(0, 1 - .8f * across * across));
    }
}

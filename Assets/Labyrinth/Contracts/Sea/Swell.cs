using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Labyrinth.Contracts
{
    // The sea of one island. A long swell comes in from open water, slows over
    // the surveyed bed, turns to face the shore, steepens and breaks. The
    // authority and every picture read the same waves: LabyrinthSurf.hlsl
    // holds the same words between the same marks. All in metres and seconds.
    public sealed class Swell
    {
        public const float Period = 7.6f, Omega = 2 * MathF.PI / Period, Gravity = 9.81f;
        public const float Sheet = .13f;    // metres of water that run up the sand
        public const float Offshore = Gravity * Period / (2 * MathF.PI); // crest speed over deep water
        // How far up a beach the field reaches, in metres walked from the sea.
        const float Inland = 28;

        static readonly ConditionalWeakTable<IIsland, Swell> charts = new ConditionalWeakTable<IIsland, Swell>();
        static readonly ConditionalWeakTable<IIsland, Swell>.CreateValueCallback mount = island =>
        {
            var made = new Swell(island);
            foreach (var _ in made.Shape(island)) { }
            return made;
        };
        public static Swell For(IIsland island) => charts.GetValue(island, mount);

        // Like Brook, the Web player can yield as it fits the water.
        // A cancelled load leaves no half-filled chart for other readers.
        public static IEnumerable<object> Steps(IIsland island)
        {
            if (charts.TryGetValue(island, out _)) yield break;
            var made = new Swell(island);
            foreach (var _ in made.Shape(island)) yield return null;
            charts.GetValue(island, _ => made);
        }

        readonly Geography frame;
        // Seconds later than over deep water, depth, share of the open swell
        // and metres to the still waterline, negative on land.
        readonly float[] late, depth, open, shore;
        public Point Heading { get; }  // the way the open swell travels
        public bool Charted => late != null;
        public const int Side = SurveyGrid.Side;

        Swell(IIsland island)
        {
            // It comes from the open side, the one the ship arrives from.
            Heading = Point.Forward((Rules.Unit(island.Seed, 0x5357454cUL) - .5f) * .7f);
            if (!(island is ILayeredIsland layered) || layered.Atlas?.Land == null) return;
            frame = layered.Frame;
            depth = new float[SurveyGrid.Count];
            late = new float[SurveyGrid.Count];
            shore = new float[SurveyGrid.Count];
            open = new float[SurveyGrid.Count];
        }

        IEnumerable<object> Shape(IIsland island)
        {
            if (!Charted) yield break;
            var land = ((ILayeredIsland)island).Atlas.Land;
            int count = SurveyGrid.Count;
            var wet = new bool[count];
            for (int i = 0; i < count; i++)
            {
                var cell = land[i];
                depth[i] = Harbor.Sea - cell.Height;
                wet[i] = depth[i] > 0 && (cell.Form & (Landform.Lake | Landform.Pond | Landform.Marsh)) == 0;
            }
            Shore(wet, shore);
            yield return null;
            foreach (var _ in Travel(wet)) yield return null;
            yield return null;
            Exposure(wet, open);
            yield return null;
            Calm(island.Port.Harbor);
        }

        // Piles, fenders and moored hulls take the strength out of the sea
        // round the landing, or crests would run over its deck.
        void Calm(Harbor harbor)
        {
            const float near = 1.5f, far = 9.5f, left = .42f;
            float length = harbor.PierLength + 2 * Harbor.BoatHalfLength;
            // Every point changed below is within the wharf search radius
            // of the pier axis. Add a grid cell to the box for roundoff.
            Point middle = frame.ToGeographic(harbor.Landing - new Point(0, length * .5f));
            float reach = length * .5f + far + PierHouse.Depth + Harbor.PierHalfWidth + SurveyGrid.Step;
            int Low(float x) => Math.Max(0, SurveyGrid.Half + (int)MathF.Floor((x - reach) / SurveyGrid.Step));
            int High(float x) => Math.Min(Side - 1, SurveyGrid.Half + (int)MathF.Ceiling((x + reach) / SurveyGrid.Step));
            int x0 = Low(middle.X), x1 = High(middle.X), z1 = High(middle.Z);
            for (int row = Low(middle.Z); row <= z1; row++)
            for (int col = x0; col <= x1; col++)
            {
                int i = row * Side + col;
                Point p = frame.ToWorld(SurveyGrid.At(i)) - harbor.Landing;
                float along = Rules.Clamp(p.Z, -length, 0), away = new Point(p.X, p.Z - along).Length;
                if (away < far + PierHouse.Depth + Harbor.PierHalfWidth)
                    for (int j = 0; j < harbor.Wharf.Count; j++)
                    {
                        var floor = harbor.Wharf.House(harbor, j).Floor;
                        Point delta = p - (floor.Center - harbor.Landing);
                        float x = MathF.Max(0, MathF.Abs(delta.X) - floor.Half.X);
                        float z = MathF.Max(0, MathF.Abs(delta.Z) - floor.Half.Z);
                        away = MathF.Min(away, MathF.Sqrt(x * x + z * z));
                    }
                if (away < far) open[i] *= left + (1 - left) * Rules.Ease(Rules.Clamp((away - near) / (far - near), 0, 1));
            }
        }

        // Distance to the waterline, by two sweeps of an octagonal metric.
        static void Shore(bool[] wet, float[] near)
        {
            const float far = 1e6f, straight = SurveyGrid.Step, across = SurveyGrid.Step * 1.41421356f;
            for (int i = 0; i < near.Length; i++)
            {
                int x = i % Side, z = i / Side;
                bool edge = x > 0 && wet[i - 1] != wet[i] || x + 1 < Side && wet[i + 1] != wet[i] ||
                            z > 0 && wet[i - Side] != wet[i] || z + 1 < Side && wet[i + Side] != wet[i];
                near[i] = edge ? straight * .5f : far;
            }
            for (int pass = 0; pass < 2; pass++)
            for (int k = 0; k < near.Length; k++)
            {
                int i = pass == 0 ? k : near.Length - 1 - k, s = pass == 0 ? -1 : 1;
                int x = i % Side + s, z = i / Side + s;
                bool a = (uint)x < Side, b = (uint)z < Side;
                float d = near[i];
                if (a) d = MathF.Min(d, near[i + s] + straight);
                if (b) d = MathF.Min(d, near[i + s * Side] + straight);
                if (a && b) d = MathF.Min(d, near[i + s + s * Side] + across);
                int o = i % Side - s;
                if (b && (uint)o < Side) d = MathF.Min(d, near[i - s + s * Side] + across);
                near[i] = d;
            }
            for (int i = 0; i < near.Length; i++) if (!wet[i]) near[i] = -near[i];
        }

        static float Speed(float depth) => MathF.Min(Offshore, MathF.Sqrt(Gravity * MathF.Max(.16f, depth)));

        float Plane(int cell)
        {
            Point p = frame.ToWorld(SurveyGrid.At(cell));
            return p.Dot(Heading) / Offshore;
        }

        // Fast marching: the first moment each crest could arrive. Sethian 1996.
        IEnumerable<object> Travel(bool[] wet)
        {
            int count = wet.Length;
            // Exposure writes the whole grid after the march, before
            // any wave can be sampled. Borrow it for arrival times.
            var when = open;
            var done = new bool[count];
            // The advancing front starts at the perimeter. Leave room
            // for two passes along each edge and grow on demand.
            var heap = new Heap(8 * Side);
            Array.Fill(when, float.PositiveInfinity);
            for (int i = 0; i < count; i++)
            {
                int x = i % Side, z = i / Side;
                if (!wet[i] || x > 0 && z > 0 && x + 1 < Side && z + 1 < Side) continue;
                when[i] = Plane(i);
                heap.Push(i, when[i]);
            }
            int visits = 0;
            while (heap.Pop(out int cell))
            {
                if (++visits == 4096) { visits = 0; yield return null; }
                if (done[cell]) continue;
                done[cell] = true;
                int cx = cell % Side, cz = cell / Side;
                if (cx + 1 < Side) Visit(cell + 1, cx + 1, cz);
                if (cx > 0) Visit(cell - 1, cx - 1, cz);
                if (cz + 1 < Side) Visit(cell + Side, cx, cz + 1);
                if (cz > 0) Visit(cell - Side, cx, cz - 1);
            }

            // Keep east, west, north, south order and the same four
            // trial arrivals, including neighbours still on the front.
            void Visit(int i, int x, int z)
            {
                if (done[i] || shore[i] < -Inland) return;
                float slow = SurveyGrid.Step / Speed(depth[i]);
                float a = MathF.Min(x > 0 ? when[i - 1] : float.PositiveInfinity, x + 1 < Side ? when[i + 1] : float.PositiveInfinity);
                float b = MathF.Min(z > 0 ? when[i - Side] : float.PositiveInfinity, z + 1 < Side ? when[i + Side] : float.PositiveInfinity);
                if (a > b) (a, b) = (b, a);
                float t = b - a >= slow ? a + slow : (a + b + MathF.Sqrt(MathF.Max(0, 2 * slow * slow - (a - b) * (a - b)))) * .5f;
                if (t >= when[i]) return;
                when[i] = t;
                heap.Push(i, t);
            }
            for (int i = 0; i < count; i++) late[i] = float.IsInfinity(when[i]) ? 0 : when[i] - Plane(i);
            // Dry ground past the reach of the sea repeats its neighbours, so
            // that reading between cells near the edge stays smooth.
            for (int i = 0; i < count; i++) if (float.IsInfinity(when[i])) late[i] = Beside(when, i);
        }

        float Beside(float[] when, int i)
        {
            float sum = 0;
            int n = 0;
            for (int z = -1; z <= 1; z++) for (int x = -1; x <= 1; x++)
            {
                int cx = i % Side + x, cz = i / Side + z;
                if ((uint)cx >= Side || (uint)cz >= Side) continue;
                int j = cz * Side + cx;
                if (float.IsInfinity(when[j])) continue;
                sum += late[j];
                n++;
            }
            return n == 0 ? 0 : sum / n;
        }

        // The share of the swell that still reaches a place past the headlands.
        void Exposure(bool[] wet, float[] share)
        {
            const int coarse = 4, side = Side / coarse + 1;
            var rough = new float[side * side];
            Point ahead = frame.ToGeographic(Heading) - frame.ToGeographic(default);
            // All rays on one bearing sample the same columns at a
            // given x and rows at a given z. Preserve rounding *after*
            // adding the origin, including positions near half a cell.
            const int samples = 60;
            var column = new int[side * samples];
            var row = new int[side * samples];
            float all = 0;
            for (int k = -3; k <= 3; k++)
            {
                float turn = k * .27f, weight = MathF.Cos(turn);
                Point way = (ahead * weight + ahead.Right * MathF.Sin(turn)) * -1f;
                all += weight;
                for (int i = 0; i < side; ++i)
                {
                    float origin = i * coarse;
                    int cols = samples, rows = samples;
                    for (int s = 1; s < samples; ++s)
                    {
                        int x = (int)MathF.Round(origin + way.X * 3 * s);
                        int z = (int)MathF.Round(origin + way.Z * 3 * s);
                        if ((uint)x >= Side && cols == samples) cols = s;
                        if ((uint)z >= Side && rows == samples) rows = s;
                        column[i * samples + s] = x;
                        row[i * samples + s] = z * Side;
                    }
                    // Sample zero is the origin. Store each axis's first
                    // missing sample there, outside the walk from 1 to end.
                    column[i * samples] = cols;
                    row[i * samples] = rows;
                }
                for (int z = 0; z < side; z++) for (int x = 0; x < side; x++)
                {
                    int left = x * samples, top = z * samples;
                    int end = Math.Min(column[left], row[top]);
                    float reach = weight;
                    int sea = 0;
                    for (int s = 1; s < end; s++)
                    {
                        if (wet[row[top + s] + column[left + s]]) sea++;
                        // The first few samples may still be on the beach.
                        else if (s > 4)
                        {
                            reach = weight * .35f * sea / (s + 8);
                            break;
                        }
                    }
                    rough[z * side + x] += reach;
                }
            }
            for (int i = 0; i < rough.Length; i++) rough[i] /= all;
            for (int z = 0; z < Side; ++z)
            {
                int b = Math.Min(z / coarse, side - 2), top = b * side;
                float v = z / (float)coarse - b;
                for (int x = 0; x < Side; ++x)
                {
                    int a = Math.Min(x / coarse, side - 2), i = top + a;
                    float u = x / (float)coarse - a;
                    share[z * Side + x] = .10f + .90f * ((rough[i] * (1 - u) + rough[i + 1] * u) * (1 - v) +
                                                         (rough[i + side] * (1 - u) + rough[i + side + 1] * u) * v);
                }
            }
        }

        // Four floats a cell, for the picture's own copy of the field.
        public void Copy(int cell, out float lag, out float deep, out float share, out float beach)
        {
            lag = late[cell];
            deep = Rules.Clamp(depth[cell], -6, 24);
            share = open[cell];
            beach = Rules.Clamp(shore[cell], -60, 200);
        }

        public readonly struct Place
        {
            public readonly float Arrival, Depth, Open, Shore;
            internal Place(float arrival, float depth, float open, float shore) { Arrival = arrival; Depth = depth; Open = open; Shore = shore; }
        }

        public Place At(Point p)
        {
            if (!Charted) return new Place(p.Dot(Heading) / Offshore, 20, 1, 200);
            Point g = frame.ToGeographic(p);
            float x = Rules.Clamp(g.X / SurveyGrid.Step + SurveyGrid.Half, 0, Side - 1.001f);
            float z = Rules.Clamp(g.Z / SurveyGrid.Step + SurveyGrid.Half, 0, Side - 1.001f);
            int a = (int)x, b = (int)z, i = b * Side + a;
            float u = x - a, v = z - b;
            float Mix(float[] f) => (f[i] * (1 - u) + f[i + 1] * u) * (1 - v) + (f[i + Side] * (1 - u) + f[i + Side + 1] * u) * v;
            return new Place(p.Dot(Heading) / Offshore + Mix(late), Rules.Clamp(Mix(depth), -6, 24), Mix(open), Mix(shore));
        }

        // Metres above still water. Size is the height of the open swell from
        // trough to crest.
        public float Height(Point p, float seconds, float size) => Height(At(p), p, seconds, size);

        public static float Height(in Place at, Point p, float seconds, float size)
        {
            Wave w = SwellWave(p.X, p.Z, seconds, at.Arrival, at.Depth, at.Open, size);
            return SwellLevel(w, w.part, at.Depth, at.Open, size, -at.Depth, Sheet);
        }

        // The way a crest travels here. It turns to face the shore.
        public Point Way(Point p)
        {
            if (!Charted) return Heading;
            const float reach = 3;
            float here = At(p).Arrival;
            return new Point(At(p + new Point(reach, 0)).Arrival - here, At(p + new Point(0, reach)).Arrival - here).Unit;
        }

        // Metres above still water, how fast the water itself goes the way of
        // the crest in m/s, and the share of it that is broken. Land is the
        // height of the ground there above still water.
        public static float Rush(in Place at, Point p, float land, float seconds, float size, out float push, out float white)
        {
            Wave w = SwellWave(p.X, p.Z, seconds, at.Arrival, at.Depth, at.Open, size);
            float level = SwellLevel(w, w.part, at.Depth, at.Open, size, land, Sheet), over = max(0, level);
            float d = max(.25f, at.Depth), speed = sqrt(Gravity * min(d + over, 14.7f));
            // Under a crest water goes with the wave, under a trough against
            // it. A roller carries what it catches.
            float roll = w.broken * smoothstep(-.10f, -.01f, w.part) * MathF.Exp(-7 * max(0, w.part));
            float orbit = speed * level / (d + over) + .35f * speed * roll;
            // On the sand it runs up and slides back.
            float climb = .46f * w.tall * (SwellRush(w.part + .02f) - SwellRush(w.part - .02f)) / (.04f * Period);
            push = lerp(clamp(orbit, -2.2f, 3.6f), clamp(climb * 9, -1.7f, 2.6f), w.wash);
            white = max(roll, w.wash * (1 - smoothstep(.1f, .4f, abs(w.part))));
            return level;
        }

        // The words of LabyrinthSurf.hlsl, so that one text serves both.
        static float sin(float x) => MathF.Sin(x);
        static float abs(float x) => MathF.Abs(x);
        static float floor(float x) => MathF.Floor(x);
        static float sqrt(float x) => MathF.Sqrt(x);
        static float pow(float x, float y) => MathF.Pow(x, y);
        static float min(float x, float y) => MathF.Min(x, y);
        static float max(float x, float y) => MathF.Max(x, y);
        static float clamp(float x, float low, float high) => MathF.Min(high, MathF.Max(low, x));
        static float saturate(float x) => clamp(x, 0, 1);
        static float lerp(float a, float b, float t) => a + (b - a) * t;
        static float smoothstep(float a, float b, float x) { x = saturate((x - a) / (b - a)); return x * x * (3 - 2 * x); }

        // <twin>
        // The crest of one wave as it passes a place. Lengths in metres, part in
        // cycles from the crest, negative while it is still on its way.
        public struct Wave { public float part, order, tall, high, sharp, lean, pitch, broken, wash; };

        // Crests are neither straight nor evenly spaced. In cycles, and slow.
        public static float SwellWander(float x, float z, float t)
        {
            return .095f * sin(x * .047f + z * .031f + t * .053f + 1.7f * sin(z * .023f - t * .031f)) +
                   .050f * sin(z * .103f - x * .087f - t * .083f + 1.3f * sin(x * .041f + .9f));
        }

        public static Wave SwellWave(float x, float z, float t, float arrival, float depth, float open, float size)
        {
            Wave w;
            float cycles = (t - arrival) / 7.6f + SwellWander(x, z, t);
            float n = floor(cycles);
            w.order = n;
            w.part = cycles - n - .5f;
            // Waves come in sets, and none is as tall all the way along.
            float set = .66f + .34f * sin(n * 1.27f) * sin(n * .37f + 1);
            float u = x * .058f + n * 2.39f, v = z * .058f + n * 1.71f;
            float along = .5f + .27f * sin(u * 1.7f + 1.3f * sin(v * 1.1f)) + .23f * sin(v * 1.9f + 1.7f * sin(u * .9f + 2));
            float d = max(depth, .05f);
            w.tall = size * open * set * (.46f + .92f * along) * min(1.75f, pow(12 / max(d, .6f), .25f));
            // It breaks where it is about as tall as the water is deep, and
            // goes on as a lower roller.
            float ratio = w.tall / (.78f * d);
            w.high = min(w.tall, .78f * d * lerp(1, .64f, smoothstep(1, 2.4f, ratio)));
            w.lean = smoothstep(.45f, 1, ratio);
            w.pitch = smoothstep(.78f, .98f, ratio) * (1 - smoothstep(1.12f, 1.75f, ratio));
            w.broken = smoothstep(.93f, 1.3f, ratio);
            // Over a shoal crests draw together and troughs lie flat, as in a
            // solitary wave of the same height.
            float run = 7.6f * sqrt(9.81f * clamp(d, .3f, 14.7f));
            w.sharp = clamp(.2f * run * sqrt(w.high / (d * d * d)), 1.5f, 8.5f);
            w.wash = 1 - smoothstep(0, .45f, depth);
            return w;
        }

        // 1 at the crest and 0 half a cycle away on either side.
        public static float SwellCrest(float part, float sharp, float lean)
        {
            float a = sharp * (part < 0 ? 1 + 1.7f * lean : 1 - .40f * lean);
            float s = a * sin(3.14159265f * part), q = 1 + s * s, m = 1 + a * a;
            q = 1 / (q * q);
            m = 1 / (m * m);
            return (q - m) / (1 - m);
        }

        // What is left of it climbs the sand quickly and slides back slowly.
        public static float SwellRush(float part)
        {
            float s = saturate((part + .17f) / .67f), x = pow(s, .56f);
            return 4 * x * (1 - x) * smoothstep(0, .12f, s);
        }

        // Metres above still water. Land is the height of the bed there. What runs
        // up the sand is a sheet about so thick at most. It follows the slope and
        // thins out to its edge, as in Shen and Meyer 1963.
        public static float SwellLevel(Wave w, float part, float depth, float open, float size, float land, float thick)
        {
            float level = w.high * SwellCrest(part, w.sharp, w.lean) - min(.20f * size * open, .12f * max(depth, 0));
            float sheet = .46f * w.tall * SwellRush(part) - .05f - land;
            float climb = land + sheet / (1 + max(0, sheet) / (thick + 1.2f * max(0, -land)));
            return lerp(level, climb, w.wash);
        }

        // Where a brook freezes: the share of the way from its middle to the
        // bank that stays open. Still water closes over, quick water keeps a
        // dark lead between two shelves of ice.
        public static float BrookOpen(float speed)
        {
            return .64f * smoothstep(.40f, 1.5f, speed);
        }
        // </twin>

        // The arrival time and survey cell form a single signed key.
        // Resolve simultaneous fronts by the lower cell on every host.
        internal sealed class Heap
        {
            long[] ranks;
            int count;
            internal Heap(int size) { ranks = new long[size]; }

            internal void Push(int cell, float key)
            {
                if (count == ranks.Length) Array.Resize(ref ranks, count * 2);
                // The finite times can start before zero. Reverse the
                // magnitude bits of negatives and give both zeros one rank.
                int bits = key == 0 ? 0 : BitConverter.SingleToInt32Bits(key);
                int order = bits ^ ((bits >> 31) & int.MaxValue);
                long entry = ((long)order << 32) | (uint)cell;
                int i = count++;
                while (i > 0)
                {
                    int up = (i - 1) >> 1;
                    if (ranks[up] <= entry) break;
                    ranks[i] = ranks[up];
                    i = up;
                }
                ranks[i] = entry;
            }

            internal bool Pop(out int cell)
            {
                cell = -1;
                if (count == 0) return false;
                cell = unchecked((int)ranks[0]);
                long last = ranks[--count];
                int i = 0;
                for (;;)
                {
                    int next = 2 * i + 1;
                    if (next >= count) break;
                    if (next + 1 < count && ranks[next + 1] < ranks[next]) ++next;
                    if (last <= ranks[next]) break;
                    ranks[i] = ranks[next];
                    i = next;
                }
                ranks[i] = last;
                return true;
            }
        }
    }
}

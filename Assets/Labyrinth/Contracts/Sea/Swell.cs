using System;
using System.Runtime.CompilerServices;

namespace Labyrinth.Contracts
{
    // The sea of one island. A long swell comes in from open water, slows over
    // the surveyed bed, turns to face the shore, steepens and breaks. The
    // authority and every picture read the same waves: LabyrinthSurf.hlsl is
    // the twin of Height. All in metres and seconds.
    public sealed class Swell
    {
        public const float Period = 7.6f, Omega = 2 * MathF.PI / Period, Gravity = 9.81f;
        public const float Offshore = Gravity * Period / (2 * MathF.PI); // crest speed over deep water
        public const float Breaking = .78f;                              // height over depth
        // How far up a beach the field reaches, in metres walked from the sea.
        const float Inland = 28;

        static readonly ConditionalWeakTable<IIsland, Swell> charts = new ConditionalWeakTable<IIsland, Swell>();
        static readonly ConditionalWeakTable<IIsland, Swell>.CreateValueCallback mount = island => new Swell(island);
        public static Swell For(IIsland island) => charts.GetValue(island, mount);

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
            var land = layered.Atlas.Land;
            int count = SurveyGrid.Count;
            depth = new float[count];
            var wet = new bool[count];
            for (int i = 0; i < count; i++)
            {
                var cell = land[i];
                depth[i] = Harbor.Sea - cell.Height;
                wet[i] = depth[i] > 0 && (cell.Form & (Landform.Lake | Landform.Pond | Landform.Marsh)) == 0;
            }
            late = new float[count];
            shore = Shore(wet);
            Travel(wet);
            open = Exposure(wet);
        }

        // Distance to the waterline, by two sweeps of an octagonal metric.
        static float[] Shore(bool[] wet)
        {
            const float far = 1e6f, straight = SurveyGrid.Step, across = SurveyGrid.Step * 1.41421356f;
            var near = new float[wet.Length];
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
            return near;
        }

        static float Speed(float depth) => MathF.Min(Offshore, MathF.Sqrt(Gravity * MathF.Max(.16f, depth)));

        float Plane(int cell)
        {
            Point p = frame.ToWorld(SurveyGrid.At(cell));
            return p.Dot(Heading) / Offshore;
        }

        // Fast marching: the first moment each crest could arrive. Sethian 1996.
        void Travel(bool[] wet)
        {
            int count = wet.Length;
            var when = new float[count];
            var done = new bool[count];
            var heap = new Heap(count);
            Array.Fill(when, float.PositiveInfinity);
            for (int i = 0; i < count; i++)
            {
                int x = i % Side, z = i / Side;
                if (!wet[i] || x > 0 && z > 0 && x + 1 < Side && z + 1 < Side) continue;
                when[i] = Plane(i);
                heap.Push(i, when[i]);
            }
            while (heap.Pop(out int cell))
            {
                if (done[cell]) continue;
                done[cell] = true;
                int cx = cell % Side, cz = cell / Side;
                for (int k = 0; k < 4; k++)
                {
                    int x = cx + (k == 0 ? 1 : k == 1 ? -1 : 0), z = cz + (k == 2 ? 1 : k == 3 ? -1 : 0);
                    if ((uint)x >= Side || (uint)z >= Side) continue;
                    int i = z * Side + x;
                    if (done[i] || shore[i] < -Inland) continue;
                    float slow = SurveyGrid.Step / Speed(depth[i]);
                    float a = MathF.Min(x > 0 ? when[i - 1] : float.PositiveInfinity, x + 1 < Side ? when[i + 1] : float.PositiveInfinity);
                    float b = MathF.Min(z > 0 ? when[i - Side] : float.PositiveInfinity, z + 1 < Side ? when[i + Side] : float.PositiveInfinity);
                    if (a > b) (a, b) = (b, a);
                    float t = b - a >= slow ? a + slow : (a + b + MathF.Sqrt(MathF.Max(0, 2 * slow * slow - (a - b) * (a - b)))) * .5f;
                    if (t >= when[i]) continue;
                    when[i] = t;
                    heap.Push(i, t);
                }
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
                sum += when[j] - Plane(j);
                n++;
            }
            return n == 0 ? 0 : sum / n;
        }

        // The share of the swell that still reaches a place past the headlands.
        float[] Exposure(bool[] wet)
        {
            const int coarse = 4, side = Side / coarse + 1;
            var rough = new float[side * side];
            Point ahead = frame.ToGeographic(Heading) - frame.ToGeographic(default);
            for (int z = 0; z < side; z++) for (int x = 0; x < side; x++)
            {
                float sum = 0, all = 0;
                for (int k = -3; k <= 3; k++)
                {
                    float turn = k * .27f, weight = MathF.Cos(turn);
                    Point way = (ahead * MathF.Cos(turn) + ahead.Right * MathF.Sin(turn)) * -1f;
                    float fx = x * coarse, fz = z * coarse;
                    int sea = 0, steps = 0;
                    bool blocked = false;
                    for (int s = 1; s < 60 && !blocked; s++)
                    {
                        int cx = (int)MathF.Round(fx + way.X * 3 * s), cz = (int)MathF.Round(fz + way.Z * 3 * s);
                        if ((uint)cx >= Side || (uint)cz >= Side) break;
                        steps++;
                        // Water starts a few steps away from a beach.
                        if (wet[cz * Side + cx]) sea++;
                        else blocked = s > 4;
                    }
                    all += weight;
                    if (!blocked) sum += weight;
                    else sum += weight * .35f * sea / MathF.Max(1, steps + 8);
                }
                rough[z * side + x] = sum / all;
            }
            var share = new float[wet.Length];
            for (int i = 0; i < share.Length; i++)
            {
                float x = i % Side / (float)coarse, z = i / Side / (float)coarse;
                int a = Math.Min((int)x, side - 2), b = Math.Min((int)z, side - 2);
                float u = x - a, v = z - b;
                share[i] = .10f + .90f * ((rough[b * side + a] * (1 - u) + rough[b * side + a + 1] * u) * (1 - v) +
                                          (rough[(b + 1) * side + a] * (1 - u) + rough[(b + 1) * side + a + 1] * u) * v);
            }
            return share;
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
        // trough to crest. Keep every line in step with LabyrinthSurf.hlsl.
        public float Height(Point p, float seconds, float size) => Height(At(p), p, seconds, size, out _);

        public static float Height(in Place at, Point p, float seconds, float size, out float broken)
        {
            float cycles = (seconds - at.Arrival) / Period, wave = MathF.Floor(cycles), part = cycles - wave;
            float along = Along(p, wave);
            float set = .62f + .38f * MathF.Sin(wave * 1.9f) * MathF.Sin(wave * .37f + 1);
            float tall = size * at.Open * set * (.72f + .56f * along);
            float deep = MathF.Max(at.Depth, .02f);
            tall *= MathF.Min(1.9f, MathF.Pow(12 / MathF.Max(.5f, deep), .25f));
            float most = Breaking * deep;
            broken = Rules.Ease((tall / most - .82f) / .5f);
            float height = MathF.Min(tall, most * 1.06f);
            float steep = Rules.Clamp(height / (deep * .7f), 0, 1);
            // Crests lean and sharpen as they slow. The front comes first.
            float lean = MathF.Pow(part, 1 - .42f * steep);
            float hump = MathF.Sin(MathF.PI * lean);
            float power = 2 + 7 * steep;
            float crest = MathF.Pow(hump, power), mean = .5f - .27f * steep;
            float level = height * (crest - mean);
            // The last of each wave runs up the sand and slides back.
            float rush = Rules.Clamp(1.55f * part, 0, 1);
            float climb = tall * .52f * (4 * rush * (1 - rush)) - .02f;
            return level + (climb - level) * Rules.Ease((.55f - at.Depth) / .55f);
        }

        // No two waves are the same height all the way along.
        static float Along(Point p, float wave)
        {
            float u = p.X * .031f + wave * 17.3f, v = p.Z * .031f + wave * 5.7f;
            float a = MathF.Sin(u * 1.7f + 1.3f * MathF.Sin(v * 1.1f)), b = MathF.Sin(v * 1.9f + 1.7f * MathF.Sin(u * .9f + 2));
            return .5f + .25f * (a + b);
        }

        sealed class Heap
        {
            int[] cells;
            float[] keys;
            int count;
            internal Heap(int size) { cells = new int[size]; keys = new float[size]; }

            internal void Push(int cell, float key)
            {
                if (count == cells.Length) { Array.Resize(ref cells, count * 2); Array.Resize(ref keys, count * 2); }
                int i = count++;
                while (i > 0)
                {
                    int up = (i - 1) >> 1;
                    // Ties go to the lower cell, so every host walks the same way.
                    if (keys[up] < key || keys[up] == key && cells[up] <= cell) break;
                    cells[i] = cells[up]; keys[i] = keys[up];
                    i = up;
                }
                cells[i] = cell; keys[i] = key;
            }

            internal bool Pop(out int cell)
            {
                cell = -1;
                if (count == 0) return false;
                cell = cells[0];
                int last = cells[--count];
                float key = keys[count];
                int i = 0;
                for (;;)
                {
                    int next = 2 * i + 1;
                    if (next >= count) break;
                    if (next + 1 < count && (keys[next + 1] < keys[next] || keys[next + 1] == keys[next] && cells[next + 1] < cells[next])) next++;
                    if (key < keys[next] || key == keys[next] && last <= cells[next]) break;
                    cells[i] = cells[next]; keys[i] = keys[next];
                    i = next;
                }
                cells[i] = last; keys[i] = key;
                return true;
            }
        }
    }
}

using System;
using Labyrinth.Contracts;

namespace Labyrinth.Rendering
{
    // What water is drawn with: foam, light on the bed, and a wind sea that
    // moves. Worked out on every machine, the same bytes each time.
    internal static class WaterTiles
    {
        public const int Foam = 512;

        // Red: a web of foam, evened out so that a threshold of a half covers
        // half the water. Green: bubbles. Blue: clouds, also even. Alpha: the
        // light that ripples gather on the bed.
        public static byte[] Lace()
        {
            const int n = Foam;
            var push = new float[n * n];
            Clouds(push, n, 5, 4, 71, .62f);
            for (int i = 0; i < push.Length; i++) push[i] = (push[i] - .5f) * 3.6f;
            var wide = NatureTiles.Cells(n, 11, 911, push);
            var lace = NatureTiles.Cells(n, 27, 377, push);
            var fine = NatureTiles.Cells(n, 63, 533, push);
            var light = NatureTiles.Cells(n, 15, 1207, push);
            var cloud = new float[n * n];
            Clouds(cloud, n, 4, 5, 19, .6f);
            var web = new float[n * n];
            for (int i = 0; i < web.Length; i++)
            {
                // Threads along the walls of three sizes of bubble raft,
                // thickest where the clouds are.
                float a = MathF.Exp(-wide[i] * 5.5f), b = MathF.Exp(-lace[i] * 4.6f), c = MathF.Exp(-fine[i] * 4f);
                web[i] = a * .9f + b * .75f + c * .42f + a * b * .5f + (cloud[i] - .5f) * 1.5f;
            }
            Even(web);
            Even(cloud);
            var rgba = new byte[n * n * 4];
            for (int i = 0; i < n * n; i++)
            {
                rgba[4 * i] = NatureTiles.Channel(web[i]);
                rgba[4 * i + 1] = NatureTiles.Channel(MathF.Exp(-fine[i] * 2.6f) * .7f + MathF.Exp(-lace[i] * 2.4f) * .3f);
                rgba[4 * i + 2] = NatureTiles.Channel(cloud[i]);
                float beam = Rules.Clamp(1 - light[i] * 2.6f, 0, 1);
                rgba[4 * i + 3] = NatureTiles.Channel(beam * beam * beam);
            }
            return rgba;
        }

        // Replace each value by the share of values below it.
        static void Even(float[] field)
        {
            const int bins = 4096;
            float low = float.MaxValue, high = float.MinValue;
            foreach (float v in field) { low = MathF.Min(low, v); high = MathF.Max(high, v); }
            var count = new int[bins + 1];
            float scale = (bins - 1) / (high - low);
            foreach (float v in field) count[(int)((v - low) * scale) + 1]++;
            for (int i = 1; i <= bins; i++) count[i] += count[i - 1];
            for (int i = 0; i < field.Length; i++)
            {
                float at = (field[i] - low) * scale;
                int b = (int)at;
                field[i] = (count[b] + (count[b + 1] - count[b]) * (at - b)) / field.Length;
            }
        }

        // Smooth noise that repeats with the tile, 0 to 1.
        static void Clouds(float[] field, int n, int cells, int octaves, ulong seed, float fall)
        {
            float weight = 1, all = 0;
            for (int octave = 0; octave < octaves; octave++, weight *= fall, all += weight / fall)
            {
                int c = cells << octave;
                for (int z = 0; z < n; z++)
                {
                    float v = z * c / (float)n;
                    int b = (int)v;
                    v = Rules.Ease(v - b);
                    ulong row = (ulong)(octave * 1000003 + b * c), next = (ulong)(octave * 1000003 + (b + 1) % c * c);
                    int last = -1;
                    float p = 0, q = 0, r = 0, s = 0;
                    for (int x = 0; x < n; x++)
                    {
                        float u = x * c / (float)n;
                        int a = (int)u;
                        if (a != last)
                        {
                            last = a;
                            ulong d = (ulong)((a + 1) % c);
                            p = Rules.Unit(seed, row + (ulong)a); q = Rules.Unit(seed, row + d);
                            r = Rules.Unit(seed, next + (ulong)a); s = Rules.Unit(seed, next + d);
                        }
                        u = Rules.Ease(u - a);
                        field[z * n + x] += weight * ((p * (1 - u) + q * u) * (1 - v) + (r * (1 - u) + s * u) * v);
                    }
                }
            }
            for (int i = 0; i < field.Length; i++) field[i] /= all;
        }

        // A patch of wind sea that repeats in both directions and in time.
        // Every wave runs at the speed its length gives it in deep water,
        // rounded to a whole number of turns in the loop. The loop is four
        // periods of the longest wave, so one tile serves every size.
        public const int Side = 128, Frames = 64, Waves = 44;
        const float Spread = .15f;  // what one standard deviation is written as
        // Metres of height, per metre of tile and unit of slope.
        public const float Rise = .0393f;

        readonly struct Train
        {
            public readonly int X, Z, Turns, Phase;
            public readonly float Tall, Along, Across, Steep;
            public Train(int i)
            {
                float size = MathF.Pow(15, (i + .5f) / Waves), turn = Rules.Unit(83, (ulong)i * 2) * 2 - 1;
                // Most of it runs with the wind, the short waves more loosely.
                turn *= MathF.Abs(turn) * (.75f + .03f * size) + .25f;
                X = (int)MathF.Round(size * MathF.Cos(turn));
                Z = (int)MathF.Round(size * MathF.Sin(turn));
                if (X == 0 && Z == 0) X = 1;
                float k = MathF.Sqrt(X * X + Z * Z);
                Turns = (int)MathF.Round(4 * MathF.Sqrt(k));
                Phase = (int)(Rules.Unit(83, (ulong)i * 2 + 1) * 256);
                // The same steepness in every octave.
                float steep = MathF.Sqrt(2f / Waves);
                Steep = steep;
                Along = steep * X / k;
                Across = steep * Z / k;
                Tall = steep / (2 * MathF.PI * k);
            }
        }

        static Train[] trains;
        static float[] turn;

        static Train[] Trains()
        {
            if (trains != null) return trains;
            turn = new float[256];
            for (int i = 0; i < 256; i++) turn[i] = MathF.Sin(2 * MathF.PI * i / 256);
            var all = new Train[Waves];
            for (int i = 0; i < Waves; i++) all[i] = new Train(i);
            return trains = all;
        }

        // The height in tiles that the loop holds at a place and a moment, all
        // three in shares of the loop. The longest waves come first.
        public static float Height(float x, float z, float moment, int waves = Waves)
        {
            var all = Trains();
            // A texel is filled for its corner and read at its middle.
            x -= .5f / Side; z -= .5f / Side; moment -= .5f / Frames;
            float tall = 0, fold = 0;
            for (int i = 0; i < waves; i++)
            {
                ref readonly var w = ref all[i];
                float part = w.X * x + w.Z * z - w.Turns * moment + w.Phase / 256f, s = MathF.Sin(2 * MathF.PI * (part - MathF.Floor(part)));
                tall += w.Tall * s; fold += w.Steep * s;
            }
            return tall + .012f * (fold * fold - 1);
        }

        // Metres the wind sea lifts the water over the swell. SeaChop in
        // LabyrinthSurf.hlsl draws it. The authority leaves it out: hulls and
        // waders do not feel it, but what swims just under it would show.
        public const float Tile = 47;
        public static float Chop(Point p, in Swell.Place at, Point wind, float seconds, int waves = Waves)
        {
            float size = Tile * (.018f + .0072f * wind.Length) * at.Open * Rules.Clamp(at.Depth * .45f, 0, 1);
            if (size < .01f) return 0;
            Point d = (wind + new Point(1e-3f, 1e-3f)).Unit;
            float beat = seconds / (4 * MathF.Sqrt(.6405f * Tile));
            return size * Height(p.Dot(d) / Tile, (d.X * p.Z - d.Z * p.X) / Tile, beat - MathF.Floor(beat), waves);
        }

        // One moment of the loop: slope along and across the wind, and apart
        // from it height and how far the surface is drawn together, where a
        // crest would spill. Every pixel of the sea reads slopes several times
        // and seldom needs the rest. Half floats: near the eye one step of a
        // byte shows as a ring in the sky.
        public static void Slice(int frame, Span<ushort> slopes, Span<ushort> heaves)
        {
            Trains();
            const int step = 256 / Side, beat = 256 / Frames;
            var sums = new float[Side * 4];
            for (int z = 0; z < Side; z++)
            {
                Array.Clear(sums, 0, sums.Length);
                foreach (var w in trains)
                {
                    int phase = w.Z * z * step - w.Turns * frame * beat + w.Phase, add = w.X * step;
                    for (int x = 0; x < sums.Length; x += 4, phase += add)
                    {
                        float s = turn[phase & 255], c = turn[(phase + 64) & 255];
                        sums[x] += w.Along * c;
                        sums[x + 1] += w.Across * c;
                        sums[x + 2] += w.Tall * s;
                        sums[x + 3] += w.Steep * s;
                    }
                }
                for (int x = 0; x < Side; x++)
                {
                    // Crests are sharper than troughs.
                    float fold = sums[4 * x + 3], keen = 1 / MathF.Max(.45f, 1 - .30f * fold);
                    int at = 2 * (z * Side + x);
                    slopes[at] = Half(Spread * sums[4 * x] * keen);
                    slopes[at + 1] = Half(Spread * sums[4 * x + 1] * keen);
                    heaves[at] = Half(Spread / Rise * (sums[4 * x + 2] + .012f * (fold * fold - 1)));
                    heaves[at + 1] = Half(Spread * fold);
                }
            }
        }

        // Small numbers only, rounded to the nearest.
        static ushort Half(float v)
        {
            int bits = BitConverter.SingleToInt32Bits(v), sign = bits >> 16 & 0x8000, rest = (bits & 0x7fffffff) + 0x1000;
            return (ushort)(sign | (rest < 0x38800000 ? 0 : Math.Min(0x7bff, (rest >> 13) - 0x1c000)));
        }

        public static (ushort[] Slopes, ushort[] Heaves) Loop()
        {
            const int page = Side * Side * 2;
            var all = (Slopes: new ushort[page * Frames], Heaves: new ushort[page * Frames]);
            for (int f = 0; f < Frames; f++) Slice(f, all.Slopes.AsSpan(f * page, page), all.Heaves.AsSpan(f * page, page));
            return all;
        }
    }
}

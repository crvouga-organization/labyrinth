using System;
using System.IO;
using System.Linq;
using System.Threading;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Rendering;
using Labyrinth.World;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // How much of the sky the clouds of LabyrinthDome.shader hide, for the
        // cover they are given. The same march through the same billows.
        sealed class Clouds
        {
            const int N = NatureTiles.Billow;
            readonly byte[] billows = NatureTiles.Billows();
            readonly byte[] halfSize = new byte[N * N * N / 2];

            public Clouds()
            {
                // Approximate the first generated 3D mip. Rounding in the
                // graphics driver can differ by one level of an 8-bit channel.
                const int m = N / 2;
                double sum = 0, square = 0;
                for (int z = 0; z < m; z++) for (int y = 0; y < m; y++) for (int x = 0; x < m; x++)
                {
                    int red = 0, green = 0;
                    for (int c = 0; c < 8; c++)
                    {
                        int i = 2 * x + (c & 1), j = 2 * y + (c >> 1 & 1), k = 2 * z + (c >> 2);
                        int start = 4 * ((k * N + j) * N + i);
                        red += billows[start];
                        green += billows[start + 1];
                        double curl = billows[start + 1] / 255d;
                        sum += curl;
                        square += curl * curl;
                    }
                    int offset = 4 * ((z * m + y) * m + x);
                    halfSize[offset] = (byte)((red + 4) / 8);
                    halfSize[offset + 1] = (byte)((green + 4) / 8);
                }
                double mean = sum / (N * N * N), sigma = Math.Sqrt(square / (N * N * N) - mean * mean);
                Require(Math.Abs(mean - .477) < .001 && Math.Abs(sigma - .118) < .001,
                    "cloud grain changed, remeasure its contribution to distant edges");
            }

            float Read(float u, float v, float w, int channel, bool coarse = false)
            {
                int size = coarse ? N / 2 : N;
                byte[] texels = coarse ? halfSize : billows;
                float x = (u - MathF.Floor(u)) * size - .5f, y = (v - MathF.Floor(v)) * size - .5f, z = (w - MathF.Floor(w)) * size - .5f;
                int i = (int)MathF.Floor(x), j = (int)MathF.Floor(y), k = (int)MathF.Floor(z);
                float fx = x - i, fy = y - j, fz = z - k, sum = 0;
                for (int c = 0; c < 8; c++)
                {
                    int a = (i + (c & 1)) & size - 1, b = (j + (c >> 1 & 1)) & size - 1, d = (k + (c >> 2)) & size - 1;
                    sum += texels[4 * ((d * size + b) * size + a) + channel] * ((c & 1) == 0 ? 1 - fx : fx) * ((c >> 1 & 1) == 0 ? 1 - fy : fy) * (c >> 2 == 0 ? 1 - fz : fz);
                }
                return sum / 255;
            }

            float Mass(float x, float y, float z, float cover, float t, bool reference)
            {
                float far = Rules.Ease((t - 10) / 20);
                float h = Rules.Clamp((y - 1.1f) / 1.6f, 0, 1);
                float round = Rules.Clamp(h * 7, 0, 1) * Rules.Clamp((1 - h) * 1.9f, 0, 1);
                float even = .16f * cover * cover * round;
                if (far >= 1 || round == 0) return even;
                // Keep every frequency in the 144-step reference.
                float mip = reference ? 0 : Rules.Clamp((t - 6) * .2f, 0, 1);
                float body = Read(x * .5f, y * .55f, z * .5f, 0);
                if (mip > 0) body += (Read(x * .5f, y * .55f, z * .5f, 0, true) - body) * mip;
                float grain = Read(x * .1f, .31f, z * .1f, 0) * .62f + body * .38f;
                float mass = Rules.Clamp((grain * (.42f + .58f * round) - (1 - cover) * .72f) * 3.1f, 0, 1) * round;
                if (mass > 0)
                {
                    float fade = reference ? 0 : Rules.Clamp((t - 4) * .25f, 0, 1);
                    float curl = Read(x * 1.5f, y * 1.5f, z * 1.5f, 1, !reference);
                    curl += (.477f - curl) * fade;
                    float d = mass - (1 - curl) * .42f * (1 - mass);
                    float width = .075f * fade, edge = MathF.Max(0, width - MathF.Abs(d));
                    mass = MathF.Max(0, d) + edge * edge * (.25f / MathF.Max(.0001f, width));
                }
                return mass * (1 - far) + even * far;
            }

            float Transmission(float rise, float turn, float dx, float dz, float cover, int referenceSteps)
            {
                const float earth = 6360;
                bool reference = referenceSteps > 0;
                float flat = MathF.Sqrt(1 - rise * rise), east = MathF.Cos(turn) * flat, north = MathF.Sin(turn) * flat;
                float b = earth * rise, near = -b + MathF.Sqrt(b * b + 2 * earth * 1.1f), far = -b + MathF.Sqrt(b * b + 2 * earth * 2.7f);
                float end = MathF.Min(far, near + 14);
                float first = MathF.Ceiling(MathF.Log(near + 1.4f) * 56 - .5f) + .5f;
                float rate = MathF.Exp(1f / 56), widthFactor = MathF.Exp(.5f / 56) - MathF.Exp(-.5f / 56);
                float radius = MathF.Exp(first / 56);
                int count = reference ? referenceSteps : (int)MathF.Ceiling(MathF.Log(end + 1.4f) * 56 - first);
                Require(reference || count <= 48, "dome loop cut off the top of a grazing cloud");
                float cut = 1;
                for (int k = 0; k < count && cut > (reference ? .001f : .02f); k++)
                {
                    float span = reference ? (end - near) / count : radius * widthFactor;
                    float t = reference ? near + (k + .5f) * span : radius - 1.4f;
                    radius *= rate;
                    float x = east * t, z = north * t;
                    float mass = Mass(x - dx, rise * t + (x * x + z * z) / (2 * earth), z - dz, cover, t, reference);
                    if (mass > .001f) cut *= MathF.Exp(-17 * span * mass);
                }
                return cut;
            }

            // Averaged over eight places in the ten kilometres of cloud.
            public float Share(float cover, int referenceSteps = 0)
            {
                const int rays = 220, places = 8;
                int hidden = 0;
                for (int n = 0; n < rays * places; n++)
                {
                    float rise = .05f + .95f * ((n % rays + .5f) / rays), turn = n * 2.39996f;
                    float dx = Rules.Unit(5, (ulong)(n / rays) * 2) * 10, dz = Rules.Unit(5, (ulong)(n / rays) * 2 + 1) * 10;
                    if (Transmission(rise, turn, dx, dz, cover, referenceSteps) < .5f) hidden++;
                }
                return hidden / (float)(rays * places);
            }

            public void CheckEdges()
            {
                // Neighbouring pixels and a 17 m drift of the same field.
                // Compare the change to the fine integral. A flat sky would
                // hide speckle too, so check the strength of the edges.
                const int count = 4096;
                double spatial = 0, motion = 0, signal = 0, measured = 0;
                for (int n = 0; n < count; n++)
                {
                    float rise = .0041f + .995f * Rules.Unit(71, (ulong)n);
                    float turn = n * 2.39996f, cover = .18f + .56f * Rules.Unit(72, (ulong)n);
                    float dx = 10 * Rules.Unit(73, (ulong)n), dz = 10 * Rules.Unit(74, (ulong)n);
                    double Difference(int steps, bool moving) =>
                        Transmission(rise, turn, dx, dz, cover, steps) - (moving
                            ? Transmission(rise, turn, dx + .017f, dz, cover, steps)
                            : Transmission(rise, turn + 2 * MathF.PI / 2048, dx, dz, cover, steps));
                    double edge = Difference(0, false), expected = Difference(144, false);
                    double drift = Difference(0, true) - Difference(144, true);
                    spatial += (edge - expected) * (edge - expected);
                    motion += drift * drift;
                    signal += expected * expected;
                    measured += edge * edge;
                }
                double contrast = Math.Sqrt(measured / signal);
                spatial = Math.Sqrt(spatial / count);
                motion = Math.Sqrt(motion / count);
                Console.WriteLine($"Cloud transmission RMS error across pixels {spatial:F4}, across 17 m {motion:F4}, edge contrast {contrast:P1}");
                Require(spatial < .02 && motion < .03 && contrast > .8 && contrast < 1.25,
                    "cloud edges flicker, smear or swim compared with fine integration");
            }
        }

        // What hangs over the islands, as the crew sees it. Clear is up to a
        // quarter of the sky under cloud, overcast is seven eighths or more.
        // Ash, snow and rain count before either.
        static void WeatherSurvey(string[] args)
        {
            ulong first = 0;
            int count = 20, days = 10;
            string charts = null;
            for (int i = 1; i < args.Length; i++)
                switch (args[i])
                {
                    case "--seed": first = Rules.ParseSeed(args[++i]); break;
                    case "--count": count = int.Parse(args[++i]); break;
                    case "--days": days = int.Parse(args[++i]); break;
                    case "--charts": charts = args[++i]; break;
                    default: throw new ArgumentException("Use weather [--seed ID] [--count N] [--days N] [--charts DIRECTORY]");
                }
            var clouds = new Clouds();
            clouds.CheckEdges();
            var hides = Enumerable.Range(0, 41).Select(i => clouds.Share(i / 40f)).ToArray();
            // Same sky and eye positions, with a much finer integral. In
            // particular, don't open holes near the horizon on broken days.
            float worst = 0;
            for (int i = 0; i <= 40; i += 4)
                worst = MathF.Max(worst, MathF.Abs(hides[i] - clouds.Share(i / 40f, 144)));
            Console.WriteLine($"Largest change in cloud cover against 144 samples {worst:P2}");
            Require(worst < .01f, "cloud sampling changed the obscured share of the sky");
            float Hidden(float cover)
            {
                float at = Rules.Clamp(cover, 0, 1) * 40;
                int i = Math.Min(39, (int)at);
                return hides[i] + (hides[i + 1] - hides[i]) * (at - i);
            }
            Console.WriteLine("cover  " + string.Join(" ", Enumerable.Range(2, 17).Select(i => $"{i / 20f,4:F2}")));
            Console.WriteLine("hidden " + string.Join(" ", Enumerable.Range(2, 17).Select(i => $"{hides[2 * i],4:P0}")));
            string[] kinds = { "clear", "broken", "overcast", "rain", "snow", "ash" };
            string Shares(double[] of, int many) => string.Join(" ", of.Take(many).Select(x => $"{x,8:P0}"));
            Console.WriteLine($"{"",41} | Fair and Spells switched off{"",25} | the sky as it is{"",37} | without its fate, Fair off and on, then rain");
            Console.WriteLine("seed  fate               mm a month  damp | " + string.Join(" ", kinds.Select(k => $"{k,8}")) + " | " +
                string.Join(" ", kinds.Select(k => $"{k,8}")) + " | " + string.Join(" ", kinds.Take(3).Concat(kinds.Take(4)).Select(k => $"{k,8}")) + " | showers a day, seconds each");
            var total = new double[4][];
            for (int k = 0; k < 4; k++) total[k] = new double[6];
            for (int n = 0; n < count; n++)
            {
                ulong seed = unchecked(first + (ulong)n);
                string saved = charts == null ? null : Path.Combine(charts, seed + ".chart");
                var island = (saved != null && File.Exists(saved) ? Surveyor.Read(File.ReadAllBytes(saved), seed) : Surveyor.Create(seed, null, CancellationToken.None)).First;
                var card = RunPlan.For(island).Card;
                var ground = new Ground(island, false);
                float relief = MathF.Abs(ground.Height(island.Port.Exit) - ground.Height(island.Port.Landing));
                // Switched off and as it is, under the island's fate and without it.
                var facts = new[] { new FrameFacts { Fair = false, Spells = false }, new FrameFacts(), new FrameFacts { Fair = false }, new FrameFacts() };
                facts[0].Settle(card);
                facts[1].Settle(card);
                var spent = new double[4][];
                for (int k = 0; k < 4; k++) spent[k] = new double[6];
                int showers = 0, wet = 0, end = days * (Rules.Day / Rules.Hz);
                bool raining = false;
                for (int t = 0; t < end; t++)
                {
                    ulong tick = (ulong)t * Rules.Hz;
                    float own = new Conditions(island.Seed, island.Climate, relief, tick).Rain, low = Fronts.Low(island.Seed, tick, out _, out _);
                    for (int k = 0; k < 4; k++)
                    {
                        float rain = k < 2 ? MathF.Max(own, card.Rain) : own;
                        facts[k].Pass(rain, low);
                        int sky = Kind(Hidden(facts[k].Cover(island.Climate, rain, low)), rain);
                        bool falling = facts[k].Values[FrameFacts.Land].Z > .1f;
                        spent[k][!falling ? sky : k < 2 && card.Ash > 0 ? 5 : k < 2 && card.Snow > 0 ? 4 : sky] += 1.0 / end;
                    }
                    bool falls = own > .05f;
                    if (falls) wet++;
                    if (falls && !raining) showers++;
                    raining = falls;
                }
                for (int k = 0; k < 4; k++) for (int i = 0; i < 6; i++) total[k][i] += spent[k][i] / count;
                Console.WriteLine($"{seed,4}  {card.Name,-18}{island.Climate.RainMm,10:F0}{island.Climate.Humidity,7:F2} | {Shares(spent[0], 6)} | {Shares(spent[1], 6)} | " +
                    $"{Shares(spent[2], 3)} {Shares(spent[3], 4)} | {showers / (double)days:F1} {(showers == 0 ? 0 : wet / showers)}");
            }
            Console.WriteLine($"{"all",-41} | {Shares(total[0], 6)} | {Shares(total[1], 6)} | {Shares(total[2], 3)} {Shares(total[3], 4)}");
        }

        static int Kind(float hidden, float rain) => rain > .05f ? 3 : hidden >= .875f ? 2 : hidden > .25f ? 1 : 0;
    }
}

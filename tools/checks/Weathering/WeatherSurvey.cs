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

            float Read(float u, float v, float w, int channel)
            {
                float x = (u - MathF.Floor(u)) * N - .5f, y = (v - MathF.Floor(v)) * N - .5f, z = (w - MathF.Floor(w)) * N - .5f;
                int i = (int)MathF.Floor(x), j = (int)MathF.Floor(y), k = (int)MathF.Floor(z);
                float fx = x - i, fy = y - j, fz = z - k, sum = 0;
                for (int c = 0; c < 8; c++)
                {
                    int a = (i + (c & 1)) & N - 1, b = (j + (c >> 1 & 1)) & N - 1, d = (k + (c >> 2)) & N - 1;
                    sum += billows[4 * ((d * N + b) * N + a) + channel] * ((c & 1) == 0 ? 1 - fx : fx) * ((c >> 1 & 1) == 0 ? 1 - fy : fy) * (c >> 2 == 0 ? 1 - fz : fz);
                }
                return sum / 255;
            }

            // Far clouds fade into what they come to on the average.
            float Mass(float x, float y, float z, float cover, float t)
            {
                float far = Rules.Ease((t - 10) / 20);
                float h = Rules.Clamp((y - 1.1f) / 1.6f, 0, 1), body = Rules.Clamp(h * 7, 0, 1) * Rules.Clamp((1 - h) * 1.9f, 0, 1);
                return Near(x, y, z, cover) * (1 - far) + .16f * cover * cover * body * far;
            }

            float Near(float x, float y, float z, float cover)
            {
                float h = Rules.Clamp((y - 1.1f) / 1.6f, 0, 1);
                float grain = Read(x * .1f, .31f, z * .1f, 0) * .62f + Read(x * .5f, y * .55f, z * .5f, 0) * .38f;
                float round = Rules.Clamp(h * 7, 0, 1) * Rules.Clamp((1 - h) * 1.9f, 0, 1);
                float mass = Rules.Clamp((grain * (.42f + .58f * round) - (1 - cover) * .72f) * 3.1f, 0, 1) * round;
                return mass <= 0 ? 0 : Rules.Clamp(mass - (1 - Read(x * 1.5f, y * 1.5f, z * 1.5f, 1)) * .42f * (1 - mass), 0, 1);
            }

            // Averaged over eight places in the ten kilometres of cloud.
            public float Share(float cover, int referenceSteps = 0)
            {
                const int rays = 220, places = 8;
                const float earth = 6360;
                int hidden = 0;
                for (int n = 0; n < rays * places; n++)
                {
                    float rise = .05f + .95f * ((n % rays + .5f) / rays), flat = MathF.Sqrt(1 - rise * rise), turn = n * 2.39996f;
                    float dx = Rules.Unit(5, (ulong)(n / rays) * 2) * 10, dz = Rules.Unit(5, (ulong)(n / rays) * 2 + 1) * 10;
                    float b = earth * rise, near = -b + MathF.Sqrt(b * b + 2 * earth * 1.1f), far = -b + MathF.Sqrt(b * b + 2 * earth * 2.7f);
                    float end = MathF.Min(far, near + 14), run = end - near;
                    float steps = referenceSteps > 0 ? referenceSteps : Rules.Clamp(9 * run, 24, 44);
                    float span = run / steps, cut = 1;
                    for (int k = 0; k + .5f < steps && cut > .02f; k++)
                    {
                        float t = near + (k + .5f) * span, x = MathF.Cos(turn) * flat * t, z = MathF.Sin(turn) * flat * t;
                        float mass = Mass(x - dx, rise * t + (x * x + z * z) / (2 * earth), z - dz, cover, t);
                        if (mass > .001f) cut *= MathF.Exp(-17 * span * mass);
                    }
                    if (cut < .5f) hidden++;
                }
                return hidden / (float)(rays * places);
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

using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Labyrinth.Checks.Run;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using Labyrinth.World;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // The sea, the brooks and what floats in them. The picture draws the
        // waves with a copy of the authority's words, so the words must agree.
        static void WaterChecks(string[] args)
        {
            // The parts do not need each other: water twin, water ice, water
            // marks, water adrift, water 7, water 12 and water 40 side by side
            // check what water alone does.
            string only = args.Length == 2 ? args[1] : null;
            var islands = new[] { "7", "12", "40" };
            Require(args.Length < 3 && (only == null || only == "ice" || only == "marks" || only == "twin" || only == "adrift" || islands.Contains(only)),
                    "Use check water [twin|ice|marks|adrift|7|12|40]");
            bool Asked(string part) => only == null || only == part;
            if (Asked("twin")) CheckTwin();
            if (Asked("marks")) CheckMarks();
            if (Asked("ice")) CheckIce();
            foreach (string name in islands)
            {
                if (!Asked(name)) continue;
                ulong seed = ulong.Parse(name);
                var chart = Surveyor.Create(seed, null, CancellationToken.None);
                CheckSea(chart.First);
                CheckBrook(chart.First, Surveyor.Create(seed, null, CancellationToken.None).First);
                CheckLaunch(chart.First);
                CheckVoices(chart.First);
            }
            if (Asked("adrift")) CheckAdrift(Surveyor.Create(7, null, CancellationToken.None));
        }

        static string FromRepository(string path)
        {
            for (var at = new DirectoryInfo(Directory.GetCurrentDirectory()); at != null; at = at.Parent)
                if (File.Exists(Path.Combine(at.FullName, path))) return File.ReadAllText(Path.Combine(at.FullName, path));
            throw new FileNotFoundException("Run the check inside the repository", path);
        }

        static void CheckTwin()
        {
            string code = FromRepository("Assets/Labyrinth/Contracts/Sea/Swell.cs");
            string shader = FromRepository("Assets/Labyrinth/Rendering/Resources/LabyrinthSurf.hlsl");
            string[] Words(string text)
            {
                var m = Regex.Match(text, @"// <twin>(.*?)// </twin>", RegexOptions.Singleline);
                Require(m.Success, "lost the marks round the shared waves");
                return m.Groups[1].Value.Split('\n').Select(l => Regex.Replace(l.Trim(), @"\b(public|static) ", "")).Where(l => l.Length > 0).ToArray();
            }
            string[] a = Words(code), b = Words(shader);
            for (int i = 0; i < Math.Max(a.Length, b.Length); i++)
                Require(i < a.Length && i < b.Length && a[i] == b[i], $"the picture's waves differ from the authority's in line {i + 1}:\n  {(i < a.Length ? a[i] : "")}\n  {(i < b.Length ? b[i] : "")}");
            float Defined(string name) => float.Parse(Regex.Match(shader, $@"#define {name} ([\d.]+)").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
            Require(Defined("SWELL_PERIOD") == Swell.Period && Defined("SWELL_SHEET") == Swell.Sheet && MathF.Abs(Defined("SWELL_SPEED") - Swell.Offshore) < .001f, "the picture's swell runs at another pace");
            for (int i = 0; i <= 4; i++) Require(FrameFacts.Sea(i * .25f) == Waters.Size(i * .25f), "the picture's swell has another size");
            // The wind sea on the processor is the one in the texture.
            Require(Defined("TILE_A") == WaterTiles.Tile && Defined("RISE") == WaterTiles.Rise && shader.Contains(".018 + .0072 * u,") && shader.Contains("coast.z * saturate(coast.y * .45)"), "the picture's wind sea has another size");
            var slice = new ushort[WaterTiles.Side * WaterTiles.Side * 4];
            WaterTiles.Slice(17, slice);
            for (int i = 0; i < WaterTiles.Side * WaterTiles.Side; i += 37)
            {
                float drawn = (float)BitConverter.UInt16BitsToHalf(slice[4 * i + 2]) * WaterTiles.Rise * 6.667f, own = WaterTiles.Height((i % WaterTiles.Side + .5f) / WaterTiles.Side, (i / WaterTiles.Side + .5f) / WaterTiles.Side, 17.5f / WaterTiles.Frames);
                Require(MathF.Abs(drawn - own) < .004f, $"the wind sea at texel {i} is {drawn:F3} tiles high in the texture and {own:F3} on the processor");
            }
            Console.WriteLine($"{a.Length} lines of waves agree");
        }

        // The picture reads the coast from half floats and mixes four of them.
        // Everything after that is the same words.
        static void CheckSea(IIsland island)
        {
            var waters = Waters.For(island);
            var swell = waters.Swell;
            Require(swell.Charted, "no chart of the coast");
            var field = new float[Swell.Side * Swell.Side * 4];
            for (int i = 0; i < Swell.Side * Swell.Side; i++) swell.Copy(i, out field[4 * i], out field[4 * i + 1], out field[4 * i + 2], out field[4 * i + 3]);
            var frame = ((ILayeredIsland)island).Frame;
            double sum = 0;
            float high = 0, low = 0, worst = 0;
            int n = 0;
            for (int k = 0; k < 20000; k++)
            {
                ulong dice = Rules.Stream(77, (ulong)k);
                Point geo = new Point(Rules.Unit(dice, 1) - .5f, Rules.Unit(dice, 2) - .5f) * (SurveyGrid.Step * (Swell.Side - 8)), p = frame.ToWorld(geo);
                var at = swell.At(p);
                if (at.Shore < -8) continue;
                float seconds = 20000 * Rules.Unit(dice, 3), size = Waters.Size(Rules.Unit(dice, 4)), h = swell.Height(p, seconds, size);
                Require(float.IsFinite(h), $"no height of the sea at {p}");
                // As the vertex shader does it.
                float x = geo.X / SurveyGrid.Step + SurveyGrid.Half, z = geo.Z / SurveyGrid.Step + SurveyGrid.Half;
                int a = (int)x, b = (int)z;
                var c = new float[4];
                for (int j = 0; j < 4; j++)
                {
                    float Texel(int u, int v) => (float)(Half)field[4 * (v * Swell.Side + u) + j];
                    float u = x - a, v = z - b;
                    c[j] = (Texel(a, b) * (1 - u) + Texel(a + 1, b) * u) * (1 - v) + (Texel(a, b + 1) * (1 - u) + Texel(a + 1, b + 1) * u) * v;
                }
                var drawn = new Swell.Place(p.Dot(swell.Heading) / Swell.Offshore + c[0], c[1], c[2], c[3]);
                worst = MathF.Max(worst, MathF.Abs(Swell.Height(drawn, p, seconds, size) - h));
                high = MathF.Max(high, h); low = MathF.Min(low, h); sum += h; n++;
            }
            Require(worst < .05f, $"the picture's sea is {worst:F3} m off");
            Require(high < 3 && low > -1.6f && Math.Abs(sum / n) < .16, $"seed {island.Seed}: a sea from {low:F2} to {high:F2} m, {sum / n:F2} on average");
            Console.WriteLine($"seed {island.Seed}: sea from {low:F2} to {high:F2} m over {n} places, the picture at most {worst * 1000:F0} mm off");
        }

        static void CheckBrook(IIsland island, IIsland again)
        {
            var brook = Brook.For(island);
            var twin = Brook.For(again);
            Require(brook.Reaches.Count == twin.Reaches.Count && brook.Stones.Count == twin.Stones.Count, "one island made two brooks");
            var atlas = ((ILayeredIsland)island).Atlas;
            var frame = ((ILayeredIsland)island).Frame;
            int channel = 0, missed = 0;
            float length = 0, fall = 0;
            for (int r = 0; r < brook.Reaches.Count; r++)
            {
                var line = brook.Reaches[r];
                Require(line.Length == twin.Reaches[r].Length, "one island made two brooks");
                length += line[line.Length - 1].Along;
                float before = float.MaxValue;
                for (int i = 0; i < line.Length; i++)
                {
                    ref readonly var s = ref line[i];
                    Require(s.Level == twin.Reaches[r][i].Level && s.At.Equals(twin.Reaches[r][i].At), "one island made two brooks");
                    Require(float.IsFinite(s.Level) && s.Way.Finite && s.Left > 0 && s.Right > 0 && s.Speed > 0 && s.Speed < 6 && s.White is >= 0 and <= 1, "a broken brook");
                    // It may stand a hand high behind a stone, never more.
                    Require(s.Level <= before + .20f, $"seed {island.Seed}: a brook climbs {s.Level - before:F2} m at {s.At}");
                    before = MathF.Min(before, s.Level);
                    if (i > 0) fall = MathF.Max(fall, line[i - 1].Level - s.Level);
                }
            }
            for (int i = 0; i < SurveyGrid.Count; i++)
            {
                if ((atlas.Land[i].Form & Landform.Channel) == 0 || atlas.Land[i].Depth <= 0 || atlas.Land[i].WaterCm < Harbor.Sea * 100 + 10) continue;
                channel++;
                Point p = frame.ToWorld(SurveyGrid.At(i));
                bool found = false;
                for (int k = 0; k < 25 && !found; k++) found = brook.Abreast(p + new Point(k % 5 - 2, k / 5 - 2) * 1.2f, out _, out _);
                if (!found) missed++;
            }
            Require(missed <= channel / 12 + 2, $"seed {island.Seed}: {missed} of {channel} places in the channels have no brook");
            Console.WriteLine($"seed {island.Seed}: {length:F0} m of brook, {brook.Sills.Count} falls, {brook.Stones.Count} stones, {missed} of {channel} surveyed cells without one");
        }

        static void CheckLaunch(IIsland island)
        {
            var waters = Waters.For(island);
            var harbor = new Harbor(island.Port.Landing);
            float heave = 0, tilt = 0, jump = 0;
            Ride before = default;
            for (int k = 0; k < 6000; k++)
            {
                float seconds = k * Rules.Seconds;
                int phase = k % (2 * Harbor.Journey);
                var ride = waters.Aboard(harbor.Boat(phase), Harbor.BoatHalfLength, Harbor.BoatHalfWidth, seconds, k / 6000f);
                heave = MathF.Max(heave, MathF.Abs(ride.Heave));
                tilt = MathF.Max(tilt, MathF.Max(MathF.Abs(ride.Pitch), MathF.Abs(ride.Roll)));
                if (k > 0) jump = MathF.Max(jump, MathF.Abs(ride.Heave - before.Heave));
                before = ride;
            }
            // In the worst storm, over the bar.
            Require(heave is > .02f and < 1.15f && tilt < .17f && jump < .12f, $"seed {island.Seed}: the launch heaves {heave:F2} m and tilts {tilt:F2}, {jump:F2} m at once");
            Console.WriteLine($"seed {island.Seed}: the launch heaves up to {heave:F2} m and tilts up to {tilt * 57.3f:F0} degrees");
        }

        static void CheckVoices(IIsland island)
        {
            var waters = Waters.For(island);
            var harbor = new Harbor(island.Port.Landing);
            var beach = waters.Heard(harbor.Landing, 40, 0);
            var maze = waters.Heard(island.Works.Entrance.Center, 40, 0);
            var brook = waters.Brook;
            var sill = brook.Sills.OrderByDescending(s => s.Drop).First();
            Point by = brook.Reaches[sill.Reach].OrderBy(s => MathF.Abs(s.Along - sill.Along)).First().At;
            var falls = waters.Heard(by, 40, 0);
            Require(beach.Surf > .15f && beach.Surf > maze.Surf + .1f && falls.Brook > .3f && falls.Brook > maze.Brook, $"seed {island.Seed}: surf {beach.Surf:F2} on the beach and {maze.Surf:F2} at the maze, brook {falls.Brook:F2} at a fall");
            Console.WriteLine($"seed {island.Seed}: surf {beach.Surf:F2} on the beach, {maze.Surf:F2} at the maze. Brook {falls.Brook:F2} at a fall, {maze.Brook:F2} at the maze");
        }

        // A foot leaves rings where water was laid, at its level, and nowhere else.
        static void CheckMarks()
        {
            var island = Surveyor.Create(7, null, CancellationToken.None).First;
            Point court = island.Road.First(at => island.Sample(at).Y > Harbor.Sea + 5 && island.Sample(at).Depth <= 0);
            float floor = island.Sample(court).Y, level = floor + .12f;
            int Wade(bool cold, float y, Point from)
            {
                var marks = new WaterMarks(Waters.For(island), cold);
                marks.Lay(court, 6, level);
                for (int i = 0; i < 120; i++) marks.Body(1, from + new Point(i * .02f, 0), y, 1.8f, .2f, 1 + i / 60.0, 0);
                marks.Strike(from, y, .5f, 3, 0);
                int rings = 0;
                foreach (var c in marks.Corners) if (c.Kind == WaterMarks.Ring) { rings++; Require(MathF.Abs(c.Position.Y - level) < .001f, "a ring off the water it lies on"); }
                return rings / 4;
            }
            int wet = Wade(false, floor, court), high = Wade(false, level + .4f, court), past = Wade(false, floor, court + new Point(-9, 0)), ice = Wade(true, floor, court);
            Require(wet > 3 && high == 0 && past == 0 && ice == 0, $"{wet} rings in the court, {high} over it, {past} beside it, {ice} on ice");
            Console.WriteLine($"two seconds of wading in 12 cm of laid water leave {wet} rings, and none over it, beside it or on ice");
        }

        // The first island from the seventh on whose first run is a cold one.
        static void CheckIce()
        {
            ulong seed = 7;
            while (!Themes.Card((Theme)new RunPlan.Dice(seed, 0x52554e).Below((int)Theme.Count)).Cold) seed++;
            using var trials = new HuntTrials(Surveyor.Create(seed, null, CancellationToken.None));
            float under = trials.Ice(out float off, out int places);
            Console.WriteLine($"seed {seed}: somebody stood {MathF.Abs(off) * 100:F0} cm off the ice over {under * 100:F0} cm of water, one of {places} such places");
        }

        // Things put down in the water come ashore or run down with the brook.
        static void CheckAdrift(Chart chart)
        {
            using var trials = new HuntTrials(chart);
            trials.Drift(out float ashore, out float ends, out float down, out float waded, out float dry);
            Console.WriteLine($"a pack left in the surf last moved after {ashore:F0} s and lies {ends:F2} m over the still sea, one in the brook went {down:F0} m, a wader made {waded:F2} m/s against {dry:F2} on land");
        }
    }
}

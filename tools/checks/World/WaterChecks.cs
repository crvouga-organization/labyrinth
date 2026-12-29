using System;
using System.IO;
using System.Linq;
using System.Numerics;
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
            // marks, water adrift, water sight, water 7, water 12 and water 40 side by side
            // check what water alone does.
            if (args.Length == 3 && args[1] == "brook" && ulong.TryParse(args[2], out ulong id))
            {
                CheckBrookSurface(Surveyor.Create(id, null, CancellationToken.None).First);
                return;
            }
            string only = args.Length == 2 ? args[1] : null;
            var islands = new[] { "7", "12", "40" };
            Require(args.Length < 3 && (only == null || only == "ice" || only == "marks" || only == "twin" || only == "adrift" || only == "sight" || islands.Contains(only)),
                    "Use check water [twin|ice|marks|adrift|sight|7|12|40|brook SEED]");
            bool Asked(string part) => only == null || only == part;
            if (Asked("twin")) { CheckTwin(); CheckCrestOrder(); }
            if (Asked("marks")) CheckMarks();
            if (Asked("ice")) CheckIce();
            if (Asked("sight")) CheckSight();
            foreach (string name in islands)
            {
                if (!Asked(name)) continue;
                ulong seed = ulong.Parse(name);
                var chart = Surveyor.Create(seed, null, CancellationToken.None);
                CheckSea(chart.First);
                CheckSwellSteps(chart.First, Surveyor.Read(chart.Encode(), seed).First);
                CheckBrook(chart.First, Surveyor.Create(seed, null, CancellationToken.None).First);
                CheckLaunch(chart.First);
                CheckVoices(chart.First);
            }
            if (Asked("adrift")) CheckAdrift(Surveyor.Create(7, null, CancellationToken.None));
        }

        static string FromRepository(string path) => File.ReadAllText(PathInRepository(path));

        static string PathInRepository(string path)
        {
            for (var at = new DirectoryInfo(Directory.GetCurrentDirectory()); at != null; at = at.Parent)
                if (File.Exists(Path.Combine(at.FullName, path))) return Path.Combine(at.FullName, path);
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
            Require(Defined("WIND_FRAMES") == WaterTiles.Frames, "the wind loop has another length");
            const int side = WaterTiles.Side, page = 2 * side * side, frames = WaterTiles.Frames;
            var loop = WaterTiles.Loop();
            var slopes = new ushort[page];
            var heaves = new ushort[page];
            foreach (int frame in new[] { 0, 17, frames - 1 })
            {
                // The first and last slope layers are consecutive at the
                // seam. Check the packing and the same phase one loop later.
                WaterTiles.Slice(frame + frames, slopes, heaves);
                Require(loop.Slopes.AsSpan(frame * page, page).SequenceEqual(slopes) &&
                        loop.Heaves.AsSpan(frame * page, page).SequenceEqual(heaves),
                        $"the wind loop lost phase or packed another slice at frame {frame}");
                for (int i = 0; i < side * side; i += 37)
                {
                    float drawn = (float)BitConverter.UInt16BitsToHalf(heaves[2 * i]) * WaterTiles.Rise * 6.667f;
                    float own = WaterTiles.Height((i % side + .5f) / side, (i / side + .5f) / side, (frame + .5f) / frames);
                    Require(MathF.Abs(drawn - own) < .004f,
                            $"wind frame {frame}, texel {i} is {drawn:F3} tiles high in the texture and {own:F3} on the processor");
                }
            }
            Console.WriteLine($"{a.Length} lines of waves agree");
        }

        static void CheckCrestOrder()
        {
            // The offshore plane reaches some cells before time zero.
            // Mix entries from both sides of the origin, tied arrivals
            // and revisions to a cell while the heap is still growing.
            var queue = new Swell.Heap(2);
            float[] seconds = { -431.2f, -17, -16.999f, -.01f, -0f, 0, .001f, 4, 210.6f };
            var offered = Enumerable.Range(0, 1409)
                .Select(i => (Cell: (i * 337) % 673, Time: seconds[(i * 7) % seconds.Length])).ToArray();
            foreach (var entry in offered) queue.Push(entry.Cell, entry.Time);
            foreach (var entry in offered.OrderBy(x => x.Time).ThenBy(x => x.Cell))
                Require(queue.Pop(out int next) && next == entry.Cell, "swell changed arrival order");
            Require(!queue.Pop(out _), "left an extra crest on the front");
        }

        // Trace the seven full rays directly in the chart. Check every
        // fourth station outside the sheltered landing, where the pier
        // cannot change the measured share of offshore swell.
        static void CheckOpenSea(IIsland island, Swell field)
        {
            var survey = (ILayeredIsland)island;
            var frame = survey.Frame;
            var harbor = island.Port.Harbor;
            float clear = harbor.PierLength + 2 * Harbor.BoatHalfLength + PierHouse.Depth + Harbor.PierHalfWidth + 10;
            Point wind = frame.ToGeographic(field.Heading) - frame.ToGeographic(default);
            int seen = 0;
            for (int z = 0; z < Swell.Side; z += 4)
            for (int x = 0; x < Swell.Side; x += 4)
            {
                int cell = z * Swell.Side + x;
                if (frame.ToWorld(SurveyGrid.At(cell)).Distance(harbor.Landing) < clear) continue;
                float all = 0, share = 0;
                for (int k = -3; k <= 3; ++k)
                {
                    float angle = k * .27f, weight = MathF.Cos(angle);
                    Point way = (wind * weight + wind.Right * MathF.Sin(angle)) * -1;
                    int wet = 0;
                    all += weight;
                    for (int step = 1; step < 60; ++step)
                    {
                        int u = (int)MathF.Round(x + way.X * 3 * step);
                        int v = (int)MathF.Round(z + way.Z * 3 * step);
                        if ((uint)u >= Swell.Side || (uint)v >= Swell.Side) break;
                        var point = survey.Atlas.Land[v * Swell.Side + u];
                        if (point.Height < Harbor.Sea && (point.Form & (Landform.Lake | Landform.Pond | Landform.Marsh)) == 0)
                            ++wet;
                        else if (step > 4)
                        {
                            weight = weight * .35f * wet / (step + 8);
                            break;
                        }
                    }
                    share += weight;
                }
                field.Copy(cell, out _, out _, out float open, out _);
                Require(open == .10f + .90f * (share / all), "wave exposure disagrees with the surveyed rays");
                ++seen;
            }
            Require(seen > 0, "missing open sea");
        }

        static void CheckSwellSteps(IIsland direct, IIsland guest)
        {
            // Abandon the first shore survey. A new fit must still run
            // the wave front to completion before the first water query.
            using (var partial = Swell.Steps(guest).GetEnumerator())
                Require(partial.MoveNext(), "missing first water batch");
            Require(Swell.Steps(guest).Count() > 3, "published a partial wave chart");
            var b = Waters.For(guest).Swell;
            Require(!Swell.Steps(guest).Any() && ReferenceEquals(b, Swell.For(guest)), "refit the waves");
            var a = Waters.For(direct).Swell;
            Require(a.Heading.Equals(b.Heading), "yield changed the offshore heading");
            CheckOpenSea(direct, a);
            for (int i = 0; i < SurveyGrid.Count; ++i)
            {
                a.Copy(i, out float lag, out float depth, out float share, out float beach);
                b.Copy(i, out float time, out float deep, out float open, out float shore);
                Require(float.IsFinite(lag) && share >= 0 && share <= 1.00001f,
                        "arrival times leaked into the final swell exposure");
                Require(time == lag && depth == deep && share == open && beach == shore,
                        "coast, shelter or crest changed between batches");
            }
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

        // Inspect the actual indexed surface. A wet first sounding used to
        // be sunk and faded exactly like the far end of a reach.
        // Across the running channel, gravel can share the flood
        // survey's water level without being under today's current.
        static void CheckGravel(IIsland island)
        {
            if (!(island is ILayeredIsland layers) || layers.Atlas?.Land == null) return;
            var water = Waters.For(island);
            int banks = 0, pools = 0, runs = 0;
            foreach (var line in water.Brook.Reaches)
            for (int i = 0; i < line.Length; i += 5)
            for (int n = -4; n <= 4; n++)
            {
                var section = line[i];
                var p = section.At + section.Way.Right * (n * .55f * (n < 0 ? section.Left : section.Right));
                var ground = island.Sample(p);
                if (ground.Depth <= .01f || ground.Water <= Harbor.Sea + .06f || ground.Flow.Squared <= .01f) continue;
                var live = water.At(p, 0, 0);
                if (live.Marine) continue;
                bool inReach = water.Brook.Abreast(p, out var stream, out float share);
                if (stream.Share <= .5f || MathF.Abs((p - stream.At).Dot(stream.Way)) >= 2) continue;
                int cell = SurveyGrid.Index(layers.Frame.ToGeographic(p));
                if ((uint)cell >= SurveyGrid.Count) continue;
                var form = layers.Atlas.Land[cell].Form;
                if (MathF.Abs(share) < .8f && stream.Level > ground.Y + .05f)
                {
                    Require(!live.Dry, $"{island.Seed} dried the middle of the brook at {p}");
                    runs++;
                }
                if (inReach) continue;
                if ((form & (Landform.Lake | Landform.Pond | Landform.Marsh | Landform.Sea)) != 0)
                {
                    Require(live.Level == ground.Water, $"{island.Seed} drained a neighbouring pool at {p}");
                    pools++;
                }
                else if ((form & Landform.Channel) != 0)
                {
                    var frost = water.At(p, 0, 0, true);
                    Require(live.Dry && live.Current.Squared == 0 && live.White == 0 && !frost.Frozen,
                        $"{island.Seed} current or ice outside the channel at {p}, {share:F2} half-widths");
                    banks++;
                }
            }
            Console.WriteLine($"Brook {island.Seed} retained {runs} wet sections and {pools} pool levels, {banks} dry bank readings");
        }

        static void CheckBrookSurface(IIsland island)
        {
            CheckGravel(island);
            var brook = Brook.For(island);
            var heads = new System.Collections.Generic.HashSet<Point>();
            int seams = 0, wet = 0, seeps = 0, most = 0;
            foreach (var piece in WaterBrook.Build(island))
            {
                int detail = 0;
                foreach (var v in piece.Cobbles)
                {
                    if (v.Spare == 0) continue;
                    Point at = new Point(v.Position.X, v.Position.Z);
                    float rise = v.Position.Y - island.Sample(at).Y;
                    Require(rise >= -.036f && rise <= (v.Spare == 1 ? .171f : .431f) &&
                            at.Distance(island.Port.Wheel) >= 4 && !island.Port.Bridge.Contains(at),
                            $"seep detail outside the bed or in the works at {at}");
                    detail++;
                }
                if (detail > 0)
                {
                    foreach (var index in piece.CobbleFaces) Require(index < piece.Cobbles.Length, "broken gravel mesh");
                    Require(detail <= 1500, "excessive headwater detail");
                    most = Math.Max(most, detail);
                    seeps++;
                }
                foreach (var index in piece.Faces)
                {
                    ref readonly var c = ref piece.Corners[index];
                    if (c.Speed <= 0 || c.Across != 0) continue;
                    var p = new Point(c.Position.X, c.Position.Z);
                    Require(c.White == 0 || c.Deep > 0, $"foam off the water at {p}");
                    if (c.Travel < 0)
                    {
                        Require(c.Share == 0 && c.White == 0, $"exposed upstream edge at {p}");
                        seams++;
                    }
                    if (c.Travel == 0 && c.Share > 127 && c.Deep > 0 && c.Position.Y > island.Sample(p).Y) heads.Add(p);
                }
            }
            foreach (var line in brook.Reaches)
            {
                var head = line[0];
                var ground = island.Sample(head.At);
                if (ground.Depth > .01f && ground.Water > Harbor.Sea + .06f)
                {
                    Require(head.White == 0 && heads.Contains(head.At), $"seed {island.Seed}: missing head at {head.At}");
                    // Move just the bank sample above the surface. The
                    // current stays fixed while the gravel dries.
                    Point flow = brook.Current(head.At);
                    Require(brook.Over(head.At, ground.Y) > 0 && brook.Over(head.At, head.Level + .1f) < 0 &&
                            flow.Equals(brook.Current(head.At)), $"wet bank contact disagrees at {head.At}");
                    wet++;
                }
                for (int i = 1; i < line.Length; i++)
                {
                    var a = line[i - 1]; var b = line[i];
                    Require(b.Along - a.Along >= .035f, $"seed {island.Seed}: duplicate brook station at {b.At}");
                    Require(b.Level <= a.Level && (b.Travel > a.Travel || a.At.Equals(b.At)),
                            $"seed {island.Seed}: stalled or uphill current at {b.At}");
                    if (b.White > 0) Require(island.Sample(b.At).Depth > 0, $"dry fall at {b.At}");
                }
            }
            Require(wet > 0 && seams > 0, $"seed {island.Seed}: no upstream water to inspect");
            Console.WriteLine($"seed {island.Seed}: {wet} inland starts meet water, {brook.Reaches.Count} reaches run downhill, {seeps} seep beds (max {most} vertices)");
        }

        static void CheckBrook(IIsland island, IIsland again)
        {
            var brook = Brook.For(island);
            CheckBrookSurface(island);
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
                    Require(s.Level <= before, $"seed {island.Seed}: a brook climbs {s.Level - before:F2} m at {s.At}");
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
            var harbor = island.Port.Harbor;
            float heave = 0, tilt = 0, jump = 0;
            Ride before = default;
            for (int k = 0; k < 6000; k++)
            {
                float seconds = k * Rules.Seconds;
                int phase = k % (2 * harbor.Crossing);
                var pose = harbor.Passage(phase);
                var ride = pose.Davits ? waters.Aboard(harbor,pose,seconds,k/6000f) :
                    waters.Aboard(pose.Center, LaunchLayout.HalfHull, Harbor.BoatHalfWidth, seconds, k / 6000f);
                if (pose.Davits && pose.Gathered == 0)
                    Require(ride.Heave == 0 && ride.Roll == 0 && ride.Pitch == 0, "waves tugged a suspended tender");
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
            var harbor = island.Port.Harbor;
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
                var marks = new WaterMarks(island, cold);
                marks.Lay(court, 6, level);
                for (int i = 0; i < 120; i++) marks.Body(1, from + new Point(i * .02f, 0), y, 1.8f, .2f, 1 + i / 60.0, 0);
                marks.Strike(from, y, .5f, 3, 0);
                int rings = 0;
                foreach (var c in marks.Corners) if (c.Kind == WaterMarks.Ring) { rings++; Require(MathF.Abs(c.Position.Y - level) < .001f, "a ring off the water it lies on"); }
                return rings / 4;
            }
            // A lower-deck walker is below the waterline. The same
            // contact in the channel must still scatter water.
            var harbor = island.Port.Harbor;
            Point inside = harbor.Ship + new Point(-.75f, 0);
            var clothes = new Labyrinth.Motion.Drench();
            clothes.Observe(island, inside, ShipLayout.Floor, 1);
            Require(clothes.Amount == 0, "the hold soaked a dry coat");
            clothes.Observe(island, harbor.Boat(harbor.Crossing/2), ShipLayout.Floor, 1);
            Require(clothes.Amount == 1, "a coat ignored the open water");
            clothes.Observe(island, inside, ShipLayout.Floor, 1);
            Require(clothes.Amount > .9f && clothes.Amount < 1, "the hold must let a wet coat dry gradually");
            var wake = new WaterMarks(island);
            for (int j = 0; j < 60; ++j)
                wake.Body(1, inside + new Point(0, -.02f*j), ShipLayout.Floor, 1.76f, .3f, 1 + j/60.0, 0);
            wake.Strike(inside, ShipLayout.Floor, .65f, 2, 0);
            Require(!wake.Fresh, "water spray in dry cargo space");
            wake.Strike(harbor.Boat(harbor.Crossing/2), ShipLayout.Floor, .65f, 2, 0);
            Require(wake.Fresh, "hull suppressed a splash in the fairway");

            if (harbor.Davits)
            {
                CheckBilge(island);
                var launch = harbor.Passage(Tender.UnderWay+10);
                var coat = new Labyrinth.Motion.Drench();
                var dry = new WaterMarks(island) { Cutter = launch };
                for (int j = 0; j < 60; ++j)
                {
                    coat.Observe(island,launch.Center,launch.Sole,1f/60,launch);
                    dry.Body(1,launch.Center,launch.Sole,1.76f,.3f,1+j/60.0,0);
                }
                dry.Strike(launch.Center,launch.Sole,.64f,2,0);
                Require(!dry.Fresh && coat.Amount == 0,"a dry passenger was wading");
                dry.Cutter = harbor.Passage(0);
                dry.Strike(launch.Center,launch.Sole,.64f,2.1,0);
                coat.Observe(island,launch.Center,launch.Sole,1,dry.Cutter);
                Require(dry.Fresh && coat.Amount > 0,"moving the tender left a dry patch");

                var pool = new WaterMarks(island);
                int contacts = 0;
                for (int k = 0; k <= 2*harbor.Crossing; ++k)
                {
                    double now = 1+k/(double)Rules.Hz;
                    var pose = harbor.Passage(k);
                    pool.Cutter = pose;
                    pool.Hull(pose.Center,default,now,0);
                    if (!pool.Take()) continue;
                    for (int j = 0; j < pool.Corners.Length; j += 4)
                    {
                        var c = pool.Corners[j];
                        if (c.Kind != WaterMarks.Ring || c.Motion.Z != (float)now) continue;
                        var at = new Point(c.Position.X,c.Position.Z);
                        int side = pose.Local(at).X > 0 ? 1 : -1;
                        Require(at.Distance(pose.World(Tender.Oar(pose,side).Blade)) < .379f &&
                            MathF.Abs(c.Position.Y-Harbor.Sea) < .001f,"oar pool detached from a blade");
                        contacts++;
                    }
                }
                Require(contacts == 8*Tender.Strokes,"missing or duplicate blade catches or releases");
                Console.WriteLine($"{contacts} distinct wet blade contacts, dry seats and wet fairway");
            }

            // Move just the hull. A fallen sailor's low eye should meet
            // the very same wave it was protected from a moment earlier.
            var eye = new Vector3(inside.X, ShipLayout.Floor + .56f, inside.Z);
            var facts = new FrameFacts();
            var sea = Waters.For(island);
            float before = sea.Sea(inside, 2, .45f);
            facts.Moor(harbor);
            Require(facts.Under(sea, eye, 2, .45f) == 0, "submerged camera in the hold");
            facts.Moor(new Harbor(harbor.Landing + new Point(0, 20), harbor.Bays));
            Require(facts.Under(sea, eye, 2, .45f) > 0 && before == sea.Sea(inside, 2, .45f),
                "moving the ship changed the sea");
            int wet = Wade(false, floor, court), high = Wade(false, level + .4f, court), past = Wade(false, floor, court + new Point(-9, 0)), ice = Wade(true, floor, court);
            Require(wet > 3 && high == 0 && past == 0 && ice == 0, $"{wet} rings in the court, {high} over it, {past} beside it, {ice} on ice");
            Console.WriteLine($"two seconds of wading in 12 cm of laid water leave {wet} rings, and none over it, beside it or on ice");
        }

        // Water is left out only where walls close off every way to it.
        static void CheckSight()
        {
            const int all = (1 << SeaGrid.Parts) - 1;
            Block Wall(float x, float z, float along, float across, float top = 6) => new Block(new Point(x, z), new Point(along, across), top);
            Block[] Court(float gate, float south = 6) => new[]
            {
                Wall(-5, 0, .65f, 6), Wall(5, 0, .65f, 6), Wall(0, -5, 6, .65f, south),
                Wall(-3 - gate / 4, 5, 3 - gate / 4, .65f), Wall(3 + gate / 4, 5, 3 - gate / 4, .65f)
            };
            int Seen(Block[] walls, Vector3 eye, Func<Point, bool> wet = null) => new WaterSight(walls, wet ?? (p => p.Length > 200)).Open(eye);
            var middle = new Vector3(0, 1.6f, 0);
            int Bit(float degrees) => 2 << (int)(degrees / 360 * SeaGrid.Sectors);
            int closed = Seen(Court(-1.4f), middle), gate = Seen(Court(1), middle), low = Seen(Court(-1.4f, 2), middle), over = Seen(Court(-1.4f), middle + new Vector3(0, 4, 0)),
                pool = Seen(Court(-1.4f), middle, p => p.Distance(new Point(2, 2)) < 3);
            Require(closed == 0, $"a closed court still draws parts {closed:x} of the sea");
            Require((gate & Bit(1)) != 0 && (gate & Bit(359)) != 0 && (gate & Bit(180)) == 0, $"a gate to the north shows parts {gate:x}");
            Require((low & Bit(180)) != 0 && (low & Bit(1)) == 0, $"a low wall to the south shows parts {low:x}");
            Require(over == all && pool == all, "an eye above the walls, or water inside them, has to see all of it");
            // Every way a finer look finds open on real islands has to be drawn.
            foreach (ulong seed in new ulong[] { 7, 40 })
            {
                var island = Surveyor.Create(seed, null, CancellationToken.None).First;
                var walls = island.FittedWalls().ToArray();
                var sight = new WaterSight(island);
                int places = 0, dry = 0;
                float parts = 0;
                foreach (var bay in Maze.For(island).Bays)
                {
                    var eye = new Vector3(bay.At.X, island.Sample(bay.At).Y + 1.62f, bay.At.Z);
                    int open = sight.Open(eye);
                    // A little aside: the answer is kept until the eye has gone a stride.
                    var at = bay.At + new Point(.17f, -.17f);
                    var near = walls.Where(w => w.Top > eye.Y && w.Contains(at, 80)).ToArray();
                    for (int k = 0; k < 720; k++)
                    {
                        float turn = (k + .5f) * MathF.PI / 360;
                        if ((open & Bit(k / 2f)) != 0) continue;
                        var way = new Point(MathF.Sin(turn), MathF.Cos(turn));
                        Require(near.Any(w => Crosses(w, at, way)), $"seed {seed}: no wall hides the sea at {k / 2f:F1} degrees from {at.X:F1}, {at.Z:F1}");
                    }
                    places++;
                    if (open == 0) dry++;
                    parts += System.Numerics.BitOperations.PopCount((uint)open);
                }
                Point deck = island.Port.Harbor.Boat(0);
                Require(sight.Open(new Vector3(deck.X, 3, deck.Z)) == all, "part of the sea is missing from the deck");
                Require(dry > places / 10, $"seed {seed}: only {dry} of {places} courts hide the sea");
                Console.WriteLine($"seed {seed}: {dry} of {places} courts draw no sea, {parts / places:F1} of {SeaGrid.Parts} parts on average");
            }

            static bool Crosses(Block w, Point from, Point way)
            {
                float a = 0, b = 100;
                bool Cut(float to, float half, float along)
                {
                    if (MathF.Abs(along) < 1e-6f) return MathF.Abs(to) <= half;
                    float s = (to - half) / along, e = (to + half) / along;
                    a = MathF.Max(a, MathF.Min(s, e));
                    b = MathF.Min(b, MathF.Max(s, e));
                    return a <= b;
                }
                return Cut(w.Center.X - from.X, w.Half.X, way.X) && Cut(w.Center.Z - from.Z, w.Half.Z, way.Z);
            }
        }

        // One surveyed cold brook, then the same brook in a mild winter.
        static void CheckIce()
        {
            const ulong seed = 18;
            var chart = Surveyor.Create(seed, null, CancellationToken.None);
            CheckColdSpell(chart.First);
            using var trials = new HuntTrials(chart);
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

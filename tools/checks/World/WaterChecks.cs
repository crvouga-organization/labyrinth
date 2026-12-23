using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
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
            // marks, water adrift, water sight, water decks, water pools, water 7,
            // water 12 and water 40 side by side check what water alone does.
            string only = args.Length == 2 ? args[1] : null;
            var islands = new[] { "7", "12", "40" };
            Require(args.Length < 3 && (only == null || only == "ice" || only == "marks" || only == "twin" || only == "adrift" || only == "sight" || only == "decks" || only == "pools" || islands.Contains(only)),
                    "Use check water [twin|ice|marks|adrift|sight|decks|pools|7|12|40]");
            bool Asked(string part) => only == null || only == part;
            if (Asked("twin")) CheckTwin();
            if (Asked("marks")) CheckMarks();
            if (Asked("ice")) CheckIce();
            if (Asked("sight")) CheckSight();
            if (Asked("decks")) foreach (ulong seed in new ulong[] { 3, 7, 21, 40 }) CheckDecks(Surveyor.Create(seed, null, CancellationToken.None).First);
            if (Asked("pools")) foreach (ulong seed in new ulong[] { 5, 7, 21, 40 }) CheckPools(Surveyor.Create(seed, null, CancellationToken.None).First);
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

        // A pool is drawn as a sheet that its banks cut. Where a brook leaves or
        // the land falls away there is no bank, and its rim must not hang in the air.
        static void CheckPools(IIsland island)
        {
            var brook = Brook.For(island);
            var sides = new System.Collections.Generic.Dictionary<(int, int), (Vector3 At, int Uses)>();
            float rim = 0, seen = 0, worst = 0;
            foreach (var piece in WaterBrook.Build(island))
            {
                // Pools alone stand still from bank to bank.
                if (!piece.Corners.All(c => c.Speed == 0 && c.Bank == 255)) continue;
                for (int i = 0; i < piece.Faces.Length; i++)
                {
                    ref readonly var a = ref piece.Corners[piece.Faces[i]];
                    ref readonly var b = ref piece.Corners[piece.Faces[i - i % 3 + (i + 1) % 3]];
                    var middle = (a.Position + b.Position) * .5f;
                    var key = ((int)MathF.Round(middle.X * 20), (int)MathF.Round(middle.Z * 20));
                    // It may end over a brook where it has faded out.
                    sides[key] = (middle, sides.TryGetValue(key, out var side) ? side.Uses + 1 : a.Share + b.Share == 0 ? 2 : 1);
                }
            }
            foreach (var (at, uses) in sides.Values)
            {
                if (uses != 1) continue;
                var p = new Point(at.X, at.Z);
                float under = ((IIslandLevels)island).Elevation(p, out _);
                if (brook.Abreast(p, out var s, out float across) && MathF.Abs(across) <= 1 && s.Share > .5f) under = MathF.Max(under, Brook.Surface(s, across, s.Level, under));
                // Sides are two metres long, or nearly three across a cell.
                rim += 2;
                if (at.Y - under < .05f) continue;
                seen += 2;
                worst = MathF.Max(worst, at.Y - under);
            }
            Console.WriteLine($"seed {island.Seed}: about {seen:F0} m of {rim:F0} m of the rims of pools hang in the air, at most {worst:F2} m up");
            Require(rim > 100 && seen <= rim * .004f, $"the rims of pools hang in the air for {seen:F0} m of {rim:F0} m on seed {island.Seed}");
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
            string[] Words(string text, string mark = "twin")
            {
                var m = Regex.Match(text, $"// <{mark}>(.*?)// </{mark}>", RegexOptions.Singleline);
                Require(m.Success, "lost the marks round the shared waves");
                return m.Groups[1].Value.Split('\n').Select(l => Regex.Replace(l.Trim(), @"\b(public|internal|static) ", "")).Where(l => l.Length > 0).ToArray();
            }
            string[] a = Words(code), b = Words(shader);
            for (int i = 0; i < Math.Max(a.Length, b.Length); i++)
                Require(i < a.Length && i < b.Length && a[i] == b[i], $"the picture's waves differ from the authority's in line {i + 1}:\n  {(i < a.Length ? a[i] : "")}\n  {(i < b.Length ? b[i] : "")}");
            string[] kept = Words(FromRepository("Assets/Labyrinth/Rendering/Nature/WaterHulls.cs"), "hulls"), drawnKept = Words(shader, "hulls");
            Require(kept.SequenceEqual(drawnKept), "the picture keeps the sea out of other hulls than WaterHulls.cs");
            float Defined(string name) => float.Parse(Regex.Match(shader, $@"#define {name} ([\d.]+)").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
            Require(Defined("SWELL_PERIOD") == Swell.Period && Defined("SWELL_SHEET") == Swell.Sheet && MathF.Abs(Defined("SWELL_SPEED") - Swell.Offshore) < .001f, "the picture's swell runs at another pace");
            for (int i = 0; i <= 4; i++) Require(FrameFacts.Sea(i * .25f) == Waters.Size(i * .25f), "the picture's swell has another size");
            Require(MathF.Abs(Defined("HULL_DECK") - WaterHulls.Deck) < 1e-4f && Defined("HULL_SPARE") == WaterHulls.HULL_SPARE, "the picture's decks lie at another height");
            Require(FromRepository("Assets/Labyrinth/Rendering/Resources/LabyrinthSea.shader").Contains("h = SeaKept(moved, h, cell);") &&
                    FromRepository("Assets/Labyrinth/Rendering/Resources/LabyrinthSpray.shader").Contains("SeaKept(p, y - _LabHaze.w, 0)"), "the sea or its foam is drawn through the hulls");
            // The wind sea on the processor is the one in the texture.
            Require(Defined("TILE_A") == WaterTiles.Tile && Defined("RISE") == WaterTiles.Rise && shader.Contains(".018 + .0072 * u,") && shader.Contains("coast.z * saturate(coast.y * .45)"), "the picture's wind sea has another size");
            var slopes = new ushort[WaterTiles.Side * WaterTiles.Side * 2];
            var heaves = new ushort[slopes.Length];
            WaterTiles.Slice(17, slopes, heaves);
            for (int i = 0; i < WaterTiles.Side * WaterTiles.Side; i += 37)
            {
                float drawn = (float)BitConverter.UInt16BitsToHalf(heaves[2 * i]) * WaterTiles.Rise * 6.667f, own = WaterTiles.Height((i % WaterTiles.Side + .5f) / WaterTiles.Side, (i / WaterTiles.Side + .5f) / WaterTiles.Side, 17.5f / WaterTiles.Frames);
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

        // An hour of the sea as it is drawn, fair and in a storm: no water stands
        // on the deck of the home ship or the launch, near by or far off, with
        // and without deck motion. Around them the waves keep their height.
        static void CheckDecks(IIsland island)
        {
            var waters = Waters.For(island);
            var harbor = new Harbor(island.Port.Landing);
            for (float z = -Harbor.ShipHalfLength; z <= Harbor.ShipHalfLength; z += .05f)
            {
                float spare = WaterHulls.HullBeam(z, 1) - Harbor.Beam(z);
                Require(spare is >= 0 and < .16f, $"the home ship is kept dry {spare:F2} m past its side at {z:F1}");
                if (MathF.Abs(z) <= Harbor.BoatHalfLength) Require(MathF.Abs(WaterHulls.HullBeam(z, 0) - Harbor.LaunchBeam(z)) < .001f, "the launch is kept dry in another shape");
            }
            const int moments = 7200;   // two a second
            foreach (float rain in new[] { 0f, 1f })
            {
                var wind = new Point(.78f, -.38f).Unit * (5.5f + 5 * rain);
                float size = Waters.Size(rain);
                float Drawn(Point p, float seconds)
                {
                    var at = waters.Swell.At(p);
                    return Swell.Height(at, p, seconds, size) + WaterTiles.Chop(p, at, wind, seconds);
                }
                // A corner of the grid as SeaVertex moves it: along its row to a lip
                // that leans over, and ahead with it.
                (Point At, float Level, bool Moved) Corner(Point p, float cell, float seconds)
                {
                    var swell = waters.Swell;
                    var at = swell.At(p);
                    var w = Swell.SwellWave(p.X, p.Z, seconds, at.Arrival, at.Depth, at.Open, size);
                    float level = Swell.Height(at, p, seconds, size), chop = WaterTiles.Chop(p, at, wind, seconds) * Rules.Clamp(1.5f - cell * .12f, 0, 1);
                    if (w.lean <= 0) return (p, level + chop, false);
                    Point late = new Point(swell.At(p + new Point(3, 0)).Arrival - at.Arrival, swell.At(p + new Point(0, 3)).Arrival - at.Arrival) * (1 / 3f);
                    float slow = MathF.Max(late.Length, 1e-3f);
                    Point way = late * (1 / slow);
                    float bend = Swell.SwellWander(p.X + way.X, p.Z + way.Z, seconds) - Swell.SwellWander(p.X, p.Z, seconds), gain = MathF.Max(.02f, slow / Swell.Period - bend);
                    bool eastward = MathF.Abs(way.X) > MathF.Abs(way.Z);
                    float lead = eastward ? way.X : way.Z, cells = w.part / (gain * cell * MathF.Abs(lead)), past = MathF.Max(0, MathF.Abs(cells) - .65f);
                    float stand = MathF.Floor(past) + Rules.Clamp((past - MathF.Floor(past)) * 2.857f, 0, 1), near = Rules.Ease(Rules.Clamp((7 - MathF.Abs(cells)) / 4.5f, 0, 1));
                    float pull = (cells - stand * MathF.Sign(cells)) * cell * MathF.Abs(lead) * near * w.lean * (1 - w.wash), part = w.part - pull * gain;
                    Point q = p + (eastward ? new Point(pull / lead, 0) : new Point(0, pull / lead));
                    float crest = Swell.SwellCrest(part, w.sharp, w.lean), lip = Rules.Clamp((crest - .30f) * 1.43f, 0, 1);
                    float fling = w.high * (1 - w.wash) * Rules.Clamp(1.35f - .9f * cell, 0, 1) * (.30f * w.lean * crest + .62f * w.pitch * lip * lip);
                    return (q + way * fling, Swell.SwellLevel(w, part, at.Depth, at.Open, size, -at.Depth, Swell.Sheet) + chop + .24f * w.high * w.broken, true);
                }
                // The highest the grid is drawn over a place, however its cells are cut.
                float Grid(in WaterHulls hulls, Point p, float cell, float seconds)
                {
                    Point low = new Point(MathF.Floor(p.X / cell), MathF.Floor(p.Z / cell)) * cell;
                    var at = new Point[36];
                    var level = new float[36];
                    bool moved = false;
                    void Fill(int from, int to)
                    {
                        for (int z = from; z <= to; z++) for (int x = from; x <= to; x++)
                        {
                            var c = Corner(low + new Point(x, z) * cell, cell, seconds);
                            int i = (z + 2) * 6 + x + 2;
                            at[i] = c.At; level[i] = c.Level; moved |= c.Moved;
                        }
                    }
                    Fill(0, 1);
                    int first = 0, last = 0;
                    if (moved) { Fill(-2, 3); first = -2; last = 2; }
                    for (int i = 0; i < 36; i++) level[i] = hulls.Kept(at[i], level[i], cell);
                    float top = -9;
                    void Face(int a, int b, int c)
                    {
                        Point u = at[b] - at[a], v = at[c] - at[a], q = p - at[a];
                        float whole = u.X * v.Z - u.Z * v.X;
                        if (MathF.Abs(whole) < 1e-9f) return;
                        float s = (q.X * v.Z - q.Z * v.X) / whole, t = (u.X * q.Z - u.Z * q.X) / whole;
                        if (s >= -1e-3f && t >= -1e-3f && s + t <= 1.001f) top = MathF.Max(top, level[a] + (level[b] - level[a]) * s + (level[c] - level[a]) * t);
                    }
                    for (int z = first; z <= last; z++) for (int x = first; x <= last; x++)
                    {
                        int a = (z + 2) * 6 + x + 2, b = a + 1, c = a + 6, d = a + 7;
                        Face(a, b, d); Face(a, d, c); Face(a, b, c); Face(b, d, c);
                    }
                    return top;
                }
                void Hour(string name, bool ship, Func<int, Point> middle, float held)
                {
                    float half = ship ? Harbor.ShipHalfLength : Harbor.BoatHalfLength, raw = -9, most = -9, moved = 0, steep = 0;
                    int awash = 0;
                    object gate = new object();
                    Parallel.For(0, moments, new ParallelOptions { MaxDegreeOfParallelism = 4 }, k =>
                    {
                        float seconds = k * .5f, above = -9, over = -9, shift = 0, slope = 0;
                        Point m = middle(k), launch = ship ? harbor.Boat(0) : m;
                        // Every other moment the launch lies as still as somebody may set it.
                        Ride ride = (k & 1) == 0 ? default : waters.Aboard(launch, Harbor.BoatHalfLength, Harbor.BoatHalfWidth, seconds, rain, held);
                        var hulls = new WaterHulls(harbor, launch, ride);
                        float Deck(Point off) => WaterHulls.Deck + (ship ? 0 : ride.Lift(off));
                        for (int i = 0; i < 27; i++)
                        {
                            float z = (i / 3 / 4f - 1) * half;
                            var off = new Point((i % 3 - 1) * (ship ? Harbor.Beam(z) : Harbor.LaunchBeam(z)), z);
                            above = MathF.Max(above, Drawn(m + off, seconds) - Deck(off));
                        }
                        if (above > -.2f)
                        {
                            for (int i = 0; i < 27; i++)
                            {
                                float z = (i / 3 / 4f - 1) * half;
                                var off = new Point((i % 3 - 1) * (ship ? Harbor.Beam(z) : Harbor.LaunchBeam(z)), z);
                                Point p = m + off;
                                // The foam round a hull is drawn at the place itself, the
                                // sea in triangles between corners of a grid.
                                over = MathF.Max(over, hulls.Kept(p, Drawn(p, seconds)) - Deck(off));
                                foreach (float cell in new[] { .18f, 1.44f, 5.76f }) over = MathF.Max(over, Grid(hulls, p, cell, seconds) - Deck(off));
                            }
                            // Out from the side: no step, and the whole wave again.
                            for (int side = -1; side <= 1; side += 2)
                            {
                                float last = 0, wild = 0;
                                for (int i = 0; i <= 48; i++)
                                {
                                    float beam = ship ? Harbor.Beam(0) : Harbor.LaunchBeam(0);
                                    var p = m + new Point(side * (beam + i * .25f), 0);
                                    float free = Drawn(p, seconds), given = hulls.Kept(p, free);
                                    if (i > 0) slope = MathF.Max(slope, (MathF.Abs(given - last) - MathF.Abs(free - wild)) / .25f);
                                    last = given;
                                    wild = free;
                                    if (i == 48) shift = MathF.Max(shift, free - given);
                                }
                            }
                            // Neither an eye close over the planks nor a foot on them is in the sea.
                            float deck = Harbor.Deck + (ship ? 0 : ride.Heave);
                            Require(FrameFacts.Under(waters, hulls, new Vector3(m.X, deck + .5f, m.Z), seconds, rain) == 0, $"seed {island.Seed}: an eye on the {name} is under water");
                            Require(hulls.Aboard(m, deck) && !hulls.Aboard(m, Harbor.Sea - .5f), "a foot on deck gets wet, or a swimmer under the hull does not");
                        }
                        lock (gate)
                        {
                            raw = MathF.Max(raw, above); most = MathF.Max(most, above > -.2f ? over : above); moved = MathF.Max(moved, shift); steep = MathF.Max(steep, slope);
                            if (above > 0) awash++;
                        }
                    });
                    string sky = rain > 0 ? "storm" : "fair";
                    Console.WriteLine($"seed {island.Seed}, {sky}, {name}: waves stand up to {raw:F2} m over the deck, {100f * awash / moments:F1} % of the hour. Drawn at most {most:F2} m, up to {steep:F2} steeper beside it, {moved * 1000:F0} mm lower 12 m off");
                    Require(most < -.02f, $"seed {island.Seed}, {sky}: water stands {most:F2} m over the deck of the {name}");
                    Require(steep < .75f && moved < .01f, $"seed {island.Seed}, {sky}: the sea round the {name} is {steep:F2} steeper or {moved:F2} m too low 12 m off");
                }
                Hour("home ship", true, _ => harbor.Ship, 1);
                Hour("launch beside it", false, _ => harbor.Boat(0), 1);
                Hour("launch under way", false, k => harbor.Boat(k * Rules.Hz / 2 % (2 * Harbor.Journey)), 0);
                Hour("launch at the quay", false, _ => harbor.Boat(Harbor.Journey), 1);
            }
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
                Point deck = new Harbor(island.Port.Landing).Boat(0);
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

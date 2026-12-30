using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using Labyrinth.World;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Unity takes no mesh without a surface, and nothing offline draws with
        // Unity. So ask for every part the way DistrictView and HuntScene do,
        // and name each one that has no triangle to show.
        sealed class Surfaces
        {
            readonly HashSet<string> seen = new HashSet<string>();
            readonly List<string> empty = new List<string>();
            public int Count => seen.Count;

            public void See(string name, int corners, int indices, int most = int.MaxValue)
            {
                if (!seen.Add(name)) return;
                if (indices == 0 || indices % 3 != 0 || corners < 3 || corners > most) empty.Add($"{name} ({corners} corners, {indices} indices)");
            }
            public void See(string name, Func<Fittings> make)
            {
                if (seen.Contains(name)) return;
                var part = make();
                See(name, part.Vertices.Count, part.Indices.Count);
            }
            public void See(string name, Flesh flesh) => See(name, flesh?.Corners.Length ?? 0, flesh?.Indices.Length ?? 0);

            public void Finish(string where)
            {
                Require(empty.Count == 0, $"{where}: {empty.Count} of {seen.Count} parts are no whole surface: {string.Join("; ", empty.Take(12))}");
                Console.WriteLine($"{where}: {seen.Count} parts, each a whole surface");
            }
        }

        // surfaces [--assets STREAMING_ASSETS INGREDIENT_DIGEST] [SEED ...]
        // With the finished art the houses and trees are the game's own, and
        // the land is looked at from afar too.
        static void CheckSurfaceNoise()
        {
            // The shader samples texel centres, with Repeat across the
            // origin. Compare with the old four explicit evaluations.
            const int side = SurfaceNoise.Side;
            byte[] table = SurfaceNoise.Table();
            Require(side == 512 && table.Length == side * side, "surface noise coordinates");
            static float Fraction(float f) => f - MathF.Floor(f);
            static float Corner(int x, int y)
            {
                float a = Fraction(x * .1031f), b = Fraction(y * .1031f);
                var q = new Vector3(a, b, a);
                q += new Vector3(Vector3.Dot(q, new Vector3(b, a, a) + new Vector3(33.33f)));
                return Fraction((q.X + q.Y) * q.Z);
            }
            float Read(int x, int y) => table[(x & (side - 1)) + (y & (side - 1)) * side] / 255f;
            float worst = 0;
            foreach (int y in new[] { -256, -231, -1, 0, 45, 209, 255 })
            for (int x = -256; x < 256; ++x)
            {
                float value = Read(x, y);
                worst = Math.Max(worst, Math.Abs(Corner(x, y) - value));
                Require(value == Read(x - side, y + side), "surface noise changed on wrap");
            }
            Require(worst <= .501f / 255, $"surface noise lost more than half a byte step: {worst}");
        }

        static void SurfaceChecks(string[] args)
        {
            IngredientLibrary library = null;
            var seeds = new List<ulong>();
            for (int i = 1; i < args.Length; i++)
            {
                if (args[i] != "--assets") { seeds.Add(Rules.ParseSeed(args[i])); continue; }
                string home = args[++i];
                library = IngredientLibrary.Open(file => File.ReadAllBytes(Path.Combine(home, file)), args[++i]);
            }
            if (seeds.Count == 0) seeds.Add(7);
            foreach (ulong seed in seeds)
            {
                var chart = Surveyor.Create(seed, null, CancellationToken.None);
                CheckSurfaces(chart.First, library);
                CheckSurfaces(chart.Second, library);
            }
        }

        internal static void CheckSurfaces(IIsland island, IngredientLibrary library = null)
        {
            var clock = Stopwatch.StartNew();
            var plan = RunPlan.For(island);
            var all = new Surfaces();
            SeeTables(all, plan);
            SeeFoes(all, plan, island);
            var maze = SeeRun(all, plan, island);
            if (library != null) SeeSent(maze, plan, island, library);
            SeeLand(all, plan, island, library);
            all.Finish($"seed {island.Seed} in {clock.Elapsed.TotalSeconds:F1} s");
        }

        // Every kind there is, whether this run has one or not.
        static void SeeTables(Surfaces all, RunPlan plan)
        {
            for (var k = (SpotKind)0; k < SpotKind.Count; k++)
            {
                if (Fittings.Elsewhere(k)) continue;
                var kind = k;
                if (kind == SpotKind.Person) { foreach (Person who in Enum.GetValues(typeof(Person))) if (who != Person.Sedge && who != Person.Count) all.See("stall of " + who, () => Fittings.Stall(who)); }
                else if (kind is SpotKind.Chest or SpotKind.TurnCoffer or SpotKind.KeyCoffer or SpotKind.RuneCoffer or SpotKind.BellCoffer or SpotKind.Prize) for (int i = 0; i < 2; i++) { bool lid = i == 1; all.See($"{kind} lid {lid}", () => Fittings.Casket(kind, lid)); }
                else if (kind == SpotKind.Wreck)
                {
                    foreach (Wreckage cargo in Enum.GetValues(typeof(Wreckage)))
                        all.See("Lost " + cargo, () => Fittings.Prop(kind, (int)cargo, plan));
                    all.See("Sea chest lid", Fittings.WreckCover);
                }
                else if (kind == SpotKind.Rune) { all.See("rune foot", Fittings.PillarFoot); all.See("rune", Fittings.Pillar); }
                else if (kind == SpotKind.Bell) for (int i = 0; i < 6; i++) { int size = i / 2; bool lit = i % 2 == 1; all.See($"bell {size} lit {lit}", () => Fittings.Bell(size, lit)); }
                else if (kind == SpotKind.Chime) all.See("chime", Fittings.Chime);
                else for (int i = 0; i < 2; i++) { int arg = i; all.See($"{kind} {arg}", () => Fittings.Prop(kind, arg, plan)); }
            }
            for (int i = 1; i <= (int)Ware.Count; i++)
            {
                var ware = (Ware)i;
                if (ware == Ware.Count || Wares.IsWeapon(ware)) all.See("weapon " + ware, () => Fittings.Weapon(ware));
                if (ware != Ware.Count) all.See("pile of " + ware, () => Fittings.Pile(ware));
            }
            for (int i = 1; i < 5; i++) { int kind = i; all.See("thrown " + i, () => Fittings.Thrown(kind)); }
            for (var k = (GlowKind)0; k < GlowKind.Count; k++) { var kind = k; all.See("glow " + k, () => Fittings.Glow(kind)); }
            for (var k = (Chattel)0; k < Chattel.Count; k++) { var kind = k; all.See("chattel " + k, () => Fittings.Daily(kind)); }
            for (int i = 0; i < Fittings.Marks; i++) { int mark = i; all.See("seal " + i, () => Fittings.Seal(mark)); }
            for (int i = 0; i < 3; i++) { int kind = i; all.See("flagstone " + i, () => Fittings.Flagstone(kind)); }
            foreach (PuzzleMesh m in Enum.GetValues(typeof(PuzzleMesh))) { var mesh = m; all.See("part " + m, () => Fittings.PuzzlePart(mesh, mesh == PuzzleMesh.Stele ? (int)PuzzleKind.Lamps : 0)); }
            for (var k = (AirKind)0; k < AirKind.Count; k++)
            {
                var corners = new List<MarkCorner>(); var faces = new List<int>();
                PuzzleAir.Write(k, corners, faces);
                all.See("air " + k, corners.Count, faces.Count);
            }
            foreach (var (name, make) in new (string, Func<Fittings>)[]
            {
                ("hung rope", Fittings.HungRope), ("spike plate", Fittings.SpikePlate), ("spike teeth", Fittings.SpikeTeeth), ("rubble", () => Fittings.Rubble(plan.Seed)),
                ("lamp", Fittings.HandLamp), ("brazier", Fittings.Brazier), ("toll pole", Fittings.TollPole),
                ("snare", Fittings.Noose), ("songbird", Fittings.Songbird), ("apple", Fittings.Apple), ("cask", Fittings.Barrel),
                ("draw irons", Fittings.DrawIrons), ("lever", Fittings.Lever), ("drawbar", Fittings.Drawbar), ("coffer", () => Fittings.Coffer(false)),
                ("hood", () => Fittings.Coffer(true)), ("spear", Fittings.Spear), ("camp coals", Fittings.CampCoals), ("Tideglass", Fittings.Tideglass), ("transfer wheels", Fittings.TransferWheel)
            }) all.See(name, make);
            for (int l = 0; l < CoverBlades.Levels; l++) { CoverBlades.Build(l, out var corners, out var faces); all.See("blades " + l, corners.Length, faces.Length, ushort.MaxValue); }
            for (int l = 0; l < CoverBlades.TuftLevels; l++) { CoverBlades.BuildTufts(l, out var corners, out var faces); all.See("tufts " + l, corners.Length, faces.Length, ushort.MaxValue); }
            for (int i = 0; i < CoverPlants.Levels * CoverPlants.Count; i++)
            {
                CoverPlants.Build((PlantKind)(i / CoverPlants.Levels), i % CoverPlants.Levels, out var corners, out var faces);
                all.See($"{(PlantKind)(i / CoverPlants.Levels)} {i % CoverPlants.Levels}", corners.Length, faces.Length, ushort.MaxValue);
            }
            SeaGrid.Build(out var points, out var sea, out var starts);
            for (int i = 0; i < SeaGrid.Parts; i++) all.See("sea " + i, points.Length, starts[i + 1] - starts[i]);
            FallGrid.Build(out points, out sea);
            all.See("rain", points.Length, sea.Length);
        }

        static void SeeFoes(Surfaces all, RunPlan plan, IIsland island)
        {
            for (var kind = (FoeKind)0; kind < FoeKind.Count; kind++)
                if (FoesForms.Has(kind)) { all.See(kind.ToString(), FoesForms.Grown(kind)); all.See(kind + " far off", FoesForms.Distant(kind)); }
            foreach (var kind in FoesForms.Cast(plan)) Require(FoesForms.Has(kind), $"seed {island.Seed}: {kind} walks here and has no body");
            for (int i = 0; i < 3; i++) { all.See("spores " + i, FoesForms.Spores(i)); all.See("heave " + i, FoesForms.Heave(i)); all.See("uprush " + i, FoesForms.Uprush(i)); all.See("ripple " + i, FoesForms.Ripple(1.1f + i * 3)); }
            all.See("falling shadow", FoesForms.Shadow()); all.See("gob", FoesForms.Gob()); all.See("splash", FoesForms.Splash());
            all.See("slime", FoesForms.Slime()); all.See("web", FoesForms.Web()); all.See("chain", FoesForms.Chain());
            foreach (var den in plan.Lairs)
                if (den.Kind == FoeKind.Lurker) all.See($"eel water at {den.At}", FoesForms.Sump((x, z) => island.Sample(den.At + new Point(x, z)).Y - island.Sample(den.At).Y, plan.Seed));
        }

        // What this run has laid out: HuntScene and its parts.
        static MazeDrawing SeeRun(Surfaces all, RunPlan plan, IIsland island)
        {
            for (int i = 0; i < plan.Spots.Count; i++)
            {
                var spot = plan.Spots[i];
                if (spot.Kind == SpotKind.Person && !spot.InShop && (Person)spot.Arg != Person.Sedge)
                {
                    var cart = plan.Keeper(spot);
                    all.See($"stall {i}", () => (cart == null ? Fittings.Stall((Person)spot.Arg) :
                        Fittings.TradeCart(cart)).Footed(IslandPieces.Fall(island, spot)));
                }
                if (spot.Kind == SpotKind.Hearth && plan.SupportAt(spot).Lift > 0)
                    all.See($"high hearth {i}", () => Fittings.FireStand(plan.SupportAt(spot)));
                if (spot.Kind == SpotKind.Bell) all.See($"bell {spot.Arg}", () => Fittings.Bell(spot.Arg, false));
                if (spot.Kind is SpotKind.Mural or SpotKind.Fallen) all.See($"{spot.Kind} {spot.Arg}", () => Fittings.Prop(spot.Kind, spot.Arg, plan));
                if (spot.Kind == SpotKind.Riddle && spot.Arg == 1) all.See($"riddle {spot.Link}", () => Fittings.Slab(plan.Puzzles[spot.Link], 1));
            }
            foreach (var piece in IslandPieces.For(plan, island)) all.See("island piece " + piece.Key, piece.Shape);
            for (int i = 0; i < plan.Puzzles.Count; i++)
            {
                var stage = new PuzzleStage(plan, i, island);
                string name = $"court {i} {stage.Puzzle.Kind}";
                all.See(name, () => stage.Still);
                if (stage.Puzzle.Lamps.Length > 0) all.See(name + " milestones", () => stage.Milestones(island));
                foreach (var (mesh, kind) in stage.Shapes())
                {
                    Require(kind >= 0 && kind < (int)PuzzleKind.Count, $"seed {island.Seed}: {mesh} {kind} has no place on the shelf");
                    all.See($"part {mesh} {kind}", () => Fittings.PuzzlePart(mesh, kind));
                }
            }
            for (int i = 0; i < plan.Bars.Count; i++) { var bar = plan.Bars[i]; all.See($"bar jambs {i}", () => Fittings.BarFrame(bar.Wall, island, plan.Puzzles[bar.Puzzle])); all.See($"bars {i}", () => Fittings.Bars(bar.Wall, island)); }

            var maze = new MazeDrawing(plan, island).Finish();
            CheckCrockery(plan, maze.Live);
            CheckSweep(plan);
            for (int i = 0; i < maze.Live.Shapes.Count; i++) { var shape = maze.Live.Shapes[i]; all.See("maze piece " + i, () => shape); }
            for (int i = 0; i < maze.Live.Waters.Count; i++) { var water = maze.Live.Waters[i]; all.See("flood " + i, water.Corners.Length, water.Faces.Length, ushort.MaxValue); }
            for (int i = 0; i < maze.Beds.Count; i++)
            {
                var bed = maze.Beds[i];
                // Nothing at all may grow or stand there. What does is whole.
                if (bed.Core.Indices.Count > 0) SeePieces(all, $"maze court {i}", bed.Core.Vertices.Select(v => new DistrictCorner(v, null)).ToArray(), bed.Core.Indices.ToArray());
                if (bed.Fine.Indices.Count > 0) SeePieces(all, $"maze detail {i}", bed.Fine.Vertices.Select(v => new DistrictCorner(v, null)).ToArray(), bed.Fine.Indices.ToArray());
                foreach (var (name, grown) in new[] { ("solid", bed.Solid), ("leaves", bed.Cards), ("sprigs", bed.Close), ("distant", bed.Distant) })
                    if (!grown.Empty) all.See($"growth {i} {name}", grown.Corners.Count, grown.Faces.Count);
            }
            return maze;
        }

        static void CheckSweep(RunPlan plan)
        {
            if (plan.Edition < 3) return;
            var run = new RunState(plan);
            var view = new PlaySnapshot { HuntPlan = plan, Hunt = run };
            const int period = 108;
            foreach (var blade in plan.Hazards.Where(h => h.Kind == HazardKind.Axe))
            {
                int passes = 0;
                for (int t = 0; t < period; ++t)
                {
                    if (!blade.Passing(blade.Beat(t, false), period, true)) continue;
                    ++passes;
                    int low = t + Hazard.BladeLead;
                    float speed = MathF.Abs(blade.Swing(low - 1, false) - blade.Swing(low + 1, false)) * Rules.Hz / 2;
                    Require(MathF.Abs(blade.Swing(low, false)) < .001f && MathF.Abs(blade.BladeSpeed - speed) < .01f,
                        "Swing sound misplaced or unrelated to speed");
                }
                Require(passes == 2, "Lost a direction of swing");
                var scene = new Audio.AcousticScene(blade.At, blade.Y + 1.6f, 0);
                float y = blade.Y + Hazard.EdgeOver;
                var hit = new PlayContact(17, 91, ContactKind.Click, -1, blade.At, y, blade.BladeSpeed / 6);
                run.Ticks = 71;
                run.Awake = true;
                Require(Player.ContactSource.Blade(view, scene, hit, out var sound) && sound.Kind == Audio.Cue.Blade &&
                    sound.Id == hit.Sequence && sound.At.Equals(blade.At) && sound.Y == y &&
                    MathF.Abs(sound.Tone * .1f - blade.BladeSpeed) <= .051f, "Delayed crossing lost its edge or speed");
                var latch = new PlayContact(17, 92, ContactKind.Click, 0, blade.At, y, 1);
                Require(!Player.ContactSource.Blade(view, scene, latch, out _), "A sailor's latch sounded like an axe");
            }
        }

        static void CheckCrockery(RunPlan plan, MazePieces live)
        {
            if (plan.Edition < 3) return;
            var pots = live.Pieces.Where(p => p.Kind == PieceKind.Pot).ToArray();
            Require(!live.Pieces.Any(p => p.Kind == PieceKind.Shade) &&
                    pots.Length == plan.Hazards.Count(h => h.Kind == HazardKind.Window),
                    $"missing crock or painted target on {plan.Seed}");
            if (pots.Length == 0) return;
            var run = new RunState(plan);
            var shade = new ContactShade();
            var view = new PlaySnapshot { HuntPlan = plan, Hunt = run };
            // Fill all ground pressures. A bowl dipping into the last
            // metre must leave the crew and wildlife's actual feet alone.
            Vector3 first = pots[0].At;
            shade.Begin(first + Vector3.UnitY * 1.6f);
            for (int i = 0; i < ContactShade.Most; i++)
            {
                float a = i * 2 * MathF.PI / ContactShade.Most;
                shade.Foot(first + new Vector3(MathF.Cos(a), 0, MathF.Sin(a)) * 2, Vector3.UnitZ, Vector3.UnitY, 1);
            }
            var loads = shade.Loads.ToArray();
            shade.Crockery(Matrix4x4.CreateTranslation(first + Vector3.UnitY * .4f), first.Y);
            Require(shade.Weights == ContactShade.Most && loads.SequenceEqual(shade.Loads),
                    "crockery displaced a planted foot");
            foreach (var vessel in pots)
            {
                var h = plan.Hazards[vessel.Index];
                CheckBreak(view, h);
                foreach (bool awake in new[] { false, true })
                {
                    run.Awake = awake;
                    int hit = Hazard.Period(h.Kind, false) * 4 - h.Phase - Hazard.Crash;
                    int Peak(int tick)
                    {
                        run.Ticks = tick;
                        shade.Begin(vessel.At + Vector3.UnitY * 1.6f);
                        if (!live.Pose(vessel, run, run, 1, tick * Rules.Seconds, out _, out var pose)) return 0;
                        shade.Crockery(pose, vessel.At.Y);
                        Require(shade.Weights == 0, "a pot displaced a planted foot");
                        int peak = 0;
                        for (int k = 3; k < shade.Rgba.Length; k += 4) peak = Math.Max(peak, shade.Rgba[k]);
                        return peak;
                    }
                    int high = Peak(hit - Hazard.Lean), low = Peak(hit - 1);
                    Require(high > 0 && high < low / 3 && low > 160 && Peak(hit) == 0,
                            $"pot lost its landing contrast on {plan.Seed} at {h.At}: {high} to {low}");
                }
            }
        }

        static void CheckBreak(PlaySnapshot view, Hazard h)
        {
            var direct = new Audio.AcousticScene(h.At, h.Y + 1.6f, 0);
            var impact = new PlayContact(19, 301, ContactKind.Impact, -1, h.At, h.BrokenAt, .22f);
            bool Mistaken(ulong id, ContactKind kind, int source, Point at, float y) =>
                Player.ContactSource.Crockery(view, direct, new PlayContact(19, id, kind, source, at, y, .22f), out _);
            Require(Player.ContactSource.Crockery(view, direct, impact, out var heard) &&
                    heard.Kind == Audio.Cue.Break && heard.At.Equals(impact.At) && heard.Y == impact.Y &&
                    heard.Id == impact.Sequence && heard.Obstruction == 0 &&
                    !Mistaken(302, ContactKind.Impact, 0, h.At, impact.Y) &&
                    !Mistaken(303, ContactKind.Mechanism, -1, h.At, impact.Y) &&
                    !Mistaken(304, ContactKind.Impact, -1, h.At, impact.Y + .1f) &&
                    !Mistaken(305, ContactKind.Impact, -1, h.At + h.Along * .03f, impact.Y),
                    $"ambiguous contact under a casement on {view.HuntPlan.Seed} at {h.At}");

            // A listener across a shutter or wall can still hear the fall.
            var side = new Audio.AcousticScene(h.At - h.Along * 3.13f, direct.Y, 0);
            if (!view.HuntPlan.Built.Crosses(side.Listener, side.Y, h.At, impact.Y, view.Hunt, view.Hunt.Ticks)) return;
            Require(Player.ContactSource.Crockery(view, side, impact, out var muffled) &&
                    muffled.Gain(3.13f) > 0 && muffled.Gain(3.13f) < heard.Gain(3.13f),
                    $"no distinction behind the sill on {view.HuntPlan.Seed} at {h.At}");
        }

        // Stands for the graphics card. What arrives is known by its indices.
        sealed class Sent : ICarrier
        {
            public int Live { get; private set; }
            public object Carry(Shape shape)
            {
                Live++;
                return shape.Faces.Length;
            }
            public void Drop(object carried) => Live--;
        }

        // A browser sends each court off once it is cut, before anything grows
        // there. The same courts have to arrive with every triangle, the same
        // has to grow, and all of it has to be seen from the same places.
        static void SeeSent(MazeDrawing whole, RunPlan plan, IIsland island, IngredientLibrary library)
        {
            // Cancel after one piece has reached the card, before the
            // remaining parts of the same surface have been cut.
            var hill = Hills(49, 1, 0);
            var chunk = new Chunk(0, hill.Corners.Select(c => new Vertex(c.Position, c.Normal, 0x808080, 0)).ToArray(), hill.Faces);
            var sent = new Sent();
            using (var upload = new DistrictModels(island, library, sent))
            {
                using (var steps = upload.Steps(chunk).GetEnumerator())
                {
                    while (sent.Live == 0 && steps.MoveNext()) { }
                    Require(sent.Live > 0 && upload.Left == 0, "the first upload did not precede the complete surface");
                }
                Require(sent.Live == 0 && upload.Left == 0, "cancelling a cut left pieces on the card");
                foreach (var _ in upload.Steps(chunk)) { }
                Require(sent.Live > 0 && upload.Left == 1, "a cancelled upload prevented a retry");
            }
            Require(sent.Live == 0, "discarding the district left a carried level or released it twice");
            using var cut = new DistrictModels(island, library, new Sent());
            var maze = new MazeDrawing(plan, island);
            string where = $"seed {island.Seed}, sent while loading: ";
            int seen = 0;
            foreach (var _ in maze.Steps(cut))
            {
                while (seen + 1 < maze.Beds.Count)
                {
                    var bed = maze.Beds[seen];
                    Require(bed.Core.Vertices.Capacity + bed.Core.Indices.Capacity +
                            bed.Fine.Vertices.Capacity + bed.Fine.Indices.Capacity == 0,
                            $"{where}court {seen} still holds its vertices when the next court arrives");
                    seen++;
                }
            }
            Require(maze.Beds.Count == whole.Beds.Count, $"{where}{maze.Beds.Count} beds instead of {whole.Beds.Count}");
            Require(maze.Glows.SequenceEqual(whole.Glows), $"{where}lamps changed order or position");
            Require(whole.Paving == null ? maze.Paving == null : maze.Paving != null && maze.Paving.SequenceEqual(whole.Paving),
                    $"{where}paving changed");
            Require(maze.Sight.Count == whole.Sight.Count, $"{where}sight lost a court");
            for (int i = 0; i < maze.Beds.Count; i++)
            {
                Fittings.Bed a = whole.Beds[i], b = maze.Beds[i];
                Require(a.At.Equals(b.At) && a.Y == b.Y, $"{where}court {i} moved");
                foreach (var (name, all, left) in new[] { ("court", a.Core, b.Core), ("detail", a.Fine, b.Fine) })
                {
                    int came = cut.Take(left)?.Sum(piece => (int)piece.Carried[0]) ?? 0;
                    Require(came == all.Indices.Count, $"{where}{came} of {all.Indices.Count} indices of {name} {i} arrived");
                    Require(left.Vertices.Capacity + left.Indices.Capacity == 0, $"{where}{name} {i} is still in memory");
                }
                foreach (var (name, all, same) in new[] { ("solid", a.Solid, b.Solid), ("leaves", a.Cards, b.Cards), ("sprigs", a.Close, b.Close), ("distant", a.Distant, b.Distant) })
                    Require(all.Corners.Count == same.Corners.Count && all.Faces.Count == same.Faces.Count, $"{where}other {name} grow in {i}");
            }
            foreach (var bay in plan.Maze.Bays)
            {
                var eye = new Vector3(bay.At.X, bay.Y + 1.6f, bay.At.Z);
                for (int i = 0; i < maze.Sight.Count; i++)
                    Require(maze.Sight.At(i, eye, MantleSight.Part.Nothing) == whole.Sight.At(i, eye, MantleSight.Part.Nothing) && maze.Sight.Stands(i, eye) == whole.Sight.Stands(i, eye) &&
                            maze.Sight.Throws(i) == whole.Sight.Throws(i), $"{where}court {i} is seen differently from {bay.At}");
            }
        }

        static void SeePieces(Surfaces all, string name, DistrictCorner[] corners, int[] faces, bool far = false)
        {
            var reducer = new Reducer();
            var pieces = Levels.Cut(new Shape(corners, faces), reducer).ToArray();
            all.See(name, corners.Length, pieces.Length == 0 ? 0 : faces.Length);
            for (int i = 0; i < pieces.Length; i++)
            {
                all.See($"{name}, piece {i}", pieces[i].Corners.Length, pieces[i].Faces.Length);
                if (!far) continue;
                // A level without faces is none. Any other goes up like the whole.
                var levels = Levels.Of(pieces[i], reducer);
                for (int k = 1; k < levels.Length; k++) if (levels[k].Faces.Length > 0) all.See($"{name}, piece {i} from afar {k}", levels[k].Corners.Length, levels[k].Faces.Length);
            }
        }

        static void SeeLand(Surfaces all, RunPlan plan, IIsland island, IngredientLibrary library)
        {
            var chunks = (library == null ? District.Build(island) : District.Build(island, library, wildlife: new WildlifeRoutes(island))).ToArray();
            // The cut below releases the indices needed to fit the skyline.
            var hills = new Skyline(GroundHeights.Fit(chunks));
            for (int i = 0; i < chunks.Length; i++)
            {
                var chunk = chunks[i];
                Require(chunk != null && chunk.Group <= 3, $"seed {island.Seed}: land {i} belongs to nobody");
                if (chunk.Group == 2) continue; // SeaAndSky draws all water.
                string name = $"land {i} of {chunks.Length}, group {chunk.Group}";
                all.See(name, chunk.Vertices.Length, chunk.Indices.Length);
                if (chunk.Group == 0 && chunk.LeafCorners.Length == 0 && !chunk.Bark && !chunk.PlantDetail && chunk.Indices.Length > 0)
                    SeePieces(all, name + " in pieces", chunk.Vertices.Select(v => new DistrictCorner(default(DistrictCorner), new Vector3(v.X, v.Y, v.Z))).ToArray(), chunk.Indices, library != null);
                // The launch is the library's own and serves the next island too,
                // so nobody lets go of it.
                if (chunk.Group == 1) continue;
                // Once it is cut a browser keeps next to nothing of it, but the
                // lamps are hung from what is left.
                var lamps = Lantern.In(chunk.Vertices).Select(lamp => (lamp.Center, lamp.Radius)).ToArray();
                chunk.LetGo();
                Require(lamps.SequenceEqual(Lantern.In(chunk.Vertices).Select(lamp => (lamp.Center, lamp.Radius))), $"seed {island.Seed}: {name} lost one of its {lamps.Length} lamps when it was let go of");
            }
            var works = island.Works;
            foreach (var (gate, size) in new[] { (works.Entrance, GateSize.Outer), (works.Lock, GateSize.Grille), (works.Shortcut, GateSize.Grille), (works.Sluice, GateSize.Sluice) })
            {
                var hoist = new Hoist(island, gate, size);
                string name = $"gate at {gate.Center} ";
                all.See(name + "bearings", () => Fittings.Bearings(hoist)); all.See(name + "leaf", () => Fittings.Leaf(hoist)); all.See(name + "windlass", () => Fittings.Windlass(hoist));
                all.See(name + "lines", () => Fittings.Lines(hoist)); all.See(name + "sheave", () => Fittings.Sheave(hoist));
                if (hoist.Follower) all.See("follower", Fittings.Follower);
            }
            all.See("ballast", () => Fittings.Ballast(island.Sample(works.Ballast).Moisture));
            all.See("pan", () => Fittings.Pan(true, island.Sample(works.Pan).Moisture));
            all.See("scale", () => Fittings.Pan(false, island.Sample(works.Plate).Moisture));

            var water = new WaterDrawing(island, plan).Finish();
            var deck = island.Port.Harbor.Seat(0);
            var eye = new Vector3(deck.X, Harbor.Deck + 1.66f, deck.Z);
            var rise = .1f * Vector3.UnitY;
            for (int i = 0; i < water.Pieces.Count; i++)
            {
                var piece = water.Pieces[i];
                var low = piece.DrawLow;
                var high = piece.DrawHigh;
                bool Inside(Vector3 at) => Vector3.Min(at, low) == low && Vector3.Max(at, high) == high;
                Require(piece.Corners.All(c => Inside(c.Position - rise) && Inside(c.Position + rise)) &&
                        piece.Cobbles.All(c => Inside(c.Position)), $"water or stone outside the skyline box of brook {i}");
                hills.Look(eye);
                if (hills.Hides(low, high))
                {
                    var at = piece.Corners.Length > 0 ? piece.Corners[0].Position : piece.Cobbles[0].Position;
                    hills.Look(at + 1.66f * Vector3.UnitY);
                    Require(!hills.Hides(low, high), $"brook {i} stays hidden on approach");
                }
                if (piece.Faces.Length != 0) all.See("brook " + i, piece.Corners.Length, piece.Faces.Length, ushort.MaxValue);
                if (piece.CobbleFaces.Length != 0) all.See("stones " + i, piece.Cobbles.Length, piece.CobbleFaces.Length, ushort.MaxValue);
            }
            if (water.HemFaces.Count > 0) all.See("foam", water.Hems.Count, water.HemFaces.Count);

            if (library == null) return;
            var baked = library.Load("trees");
            var stock = Forest.MountedStock(run => baked.Runs[run]);
            foreach (int build in stock.Prepare(Enumerable.Range(0, TreeSpecies.Count).ToArray()))
                if (build >= 0)
                    for (int l = 0; l < 3; l++) all.See($"tree {stock[build].Habit.Kind} {build} {l}", stock[build].Levels[l].Corners.Count, stock[build].Levels[l].Faces.Count, ushort.MaxValue);
            CheckForestDraws(new Forest(island, plan.Woods, stock));
        }
    }
}

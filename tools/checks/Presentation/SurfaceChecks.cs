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
            CheckWarmth(plan);
            SeeTables(all, plan);
            SeeFoes(all, plan, island);
            var maze = SeeRun(all, plan, island);
            if (library != null) { SeeSent(maze, plan, island, library); SeeLandSent(island, library); }
            SeeLand(all, plan, island, library);
            all.Finish($"seed {island.Seed} in {clock.Elapsed.TotalSeconds:F1} s");
        }

        // Snow keeps off whatever a fire burns on, and lies on the far side of
        // the stones round it. A basket that waits for its fire has snow in it.
        static void CheckWarmth(RunPlan plan)
        {
            static int Heat(Fittings.Vertex v) => v.Material > 2 || (v.Detail & 60) > 4 ? 0 : (v.Detail & 3) switch { 0 => 0, 1 => 1, 3 => 2, _ => 3 };
            var hearth = Fittings.Prop(SpotKind.Hearth, 0, plan).Vertices;
            float Far(Fittings.Vertex v) => new Point(v.Position.X, v.Position.Z).Length;
            Require(hearth.Where(v => v.Material != 0).All(v => Heat(v) == 3), "snow lies on the bed or the logs of a camp fire");
            var ring = hearth.Where(v => v.Material == 0).ToArray();
            Require(ring.Where(v => Far(v) > .65f).All(v => Heat(v) == 0) && ring.Where(v => Far(v) < .42f).All(v => Heat(v) == 3), "the stones round a camp fire thaw on the wrong side");
            Require(Fittings.Brazier(false).Vertices.All(v => Heat(v) == 0) && Fittings.Brazier(true).Vertices.Any(v => Heat(v) == 3), "a basket is warm before it burns, or cold after");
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
                ("stake", Fittings.Stake), ("lamp", Fittings.HandLamp), ("brazier", Fittings.Brazier), ("toll pole", Fittings.TollPole),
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
                if (spot.Kind == SpotKind.Person && (Person)spot.Arg != Person.Sedge) all.See($"stall {i}", () => Fittings.Stall((Person)spot.Arg).Footed(IslandPieces.Fall(island, spot)));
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
            if (plan.Maze.Spire != null) all.See("spire", () => Fittings.Spire(plan.Maze.Spire, island.Seed));

            var maze = new MazeDrawing(plan, island).Finish();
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

        // Stands for the graphics card. What arrives is known by its indices.
        sealed class Sent : ICarrier
        {
            public object Carry(Shape shape) => shape.Faces.Length;
            public object Carry(Mantle part) => (part.Corners.Count, part.Faces.Count);
            public void Drop(object carried) { }
        }

        // A browser sends each court off once it is cut, and what grows there
        // after it. Every triangle of both has to arrive, and all of it has to
        // be seen from the same places.
        static void SeeSent(MazeDrawing whole, RunPlan plan, IIsland island, IngredientLibrary library)
        {
            var cut = new DistrictModels(island, library, new Sent());
            var maze = new MazeDrawing(plan, island);
            foreach (var _ in maze.Steps(cut)) { }
            string where = $"seed {island.Seed}, sent while loading: ";
            Require(maze.Beds.Count == whole.Beds.Count, $"{where}{maze.Beds.Count} beds instead of {whole.Beds.Count}");
            for (int i = 0; i < maze.Beds.Count; i++)
            {
                Fittings.Bed a = whole.Beds[i], b = maze.Beds[i];
                foreach (var (name, all, left) in new[] { ("court", a.Core, b.Core), ("detail", a.Fine, b.Fine) })
                {
                    int came = cut.Take(left)?.Sum(piece => (int)piece.Carried[0]) ?? 0;
                    Require(came == all.Indices.Count, $"{where}{came} of {all.Indices.Count} indices of {name} {i} arrived");
                    Require(left.Vertices.Capacity + left.Indices.Capacity == 0, $"{where}{name} {i} is still in memory");
                }
                foreach (var (name, all, same) in new[] { ("solid", a.Solid, b.Solid), ("leaves", a.Cards, b.Cards), ("sprigs", a.Close, b.Close), ("distant", a.Distant, b.Distant) })
                {
                    var came = ((int, int)?)cut.Take(same) ?? (0, 0);
                    Require(came == (all.Corners.Count, all.Faces.Count), $"{where}{came} of {all.Corners.Count} corners and {all.Faces.Count} indices of the {name} in {i} arrived");
                    Require(same.Corners.Capacity + same.Faces.Capacity == 0, $"{where}the {name} in {i} are still in memory");
                }
            }
            Require(cut.Left == 0, $"{where}{cut.Left} parts belong to no court");
            foreach (var bay in plan.Maze.Bays)
            {
                var eye = new Vector3(bay.At.X, bay.Y + 1.6f, bay.At.Z);
                for (int i = 0; i < maze.Sight.Count; i++)
                    Require(maze.Sight.At(i, eye, MantleSight.Part.Nothing) == whole.Sight.At(i, eye, MantleSight.Part.Nothing) && maze.Sight.Stands(i, eye) == whole.Sight.Stands(i, eye) &&
                            maze.Sight.Throws(i) == whole.Sight.Throws(i), $"{where}court {i} is seen differently from {bay.At}");
            }
        }

        // It cuts each piece of land as soon as that is made, too, and lets go
        // of it before the next. Nothing made later may ask for it again.
        static void SeeLandSent(IIsland island, IngredientLibrary library)
        {
            IEnumerable<Chunk> Made(Action<Chunk> next)
            {
                foreach (var batch in District.Build(island, library, groupByStreet: true, wildlife: new WildlifeRoutes(island), supports: new WildSupports(), undergrowth: false))
                {
                    next(batch);
                    foreach (var chunk in District.VisibleSections(batch)) yield return chunk;
                }
            }
            static (int, int, int) Told(Chunk chunk)
            {
                var sum = new HashCode();
                sum.AddBytes(System.Runtime.InteropServices.MemoryMarshal.AsBytes(chunk.Vertices.AsSpan()));
                sum.AddBytes(System.Runtime.InteropServices.MemoryMarshal.AsBytes(chunk.Indices.AsSpan()));
                return (chunk.Vertices.Length, chunk.Indices.Length, sum.ToHashCode());
            }
            var kept = Made(_ => { }).ToArray();
            var whole = kept.Select(Told).ToArray();
            var cut = new DistrictModels(island, library, new Sent());
            var left = new List<Chunk>();
            string where = $"seed {island.Seed}, land sent while loading: ";
            int at = 0, sent = 0;
            foreach (var chunk in Made(cut.Next))
            {
                left.Add(chunk);
                Require(at < whole.Length && Told(chunk) == whole[at], $"{where}piece {at} of {whole.Length} came out differently once the ones before it were let go of");
                at++;
                int faces = chunk.Indices.Length;
                foreach (var _ in cut.Steps(chunk)) { }
                cut.LetGo(chunk);
                if (!cut.Holds(chunk)) continue;
                int came = cut.Take(chunk).Sum(piece => (int)piece.Carried[0]);
                Require(came == faces, $"{where}{came} of {faces} indices of piece {at - 1} arrived");
                sent++;
            }
            Require(at == whole.Length && sent > 0 && cut.Left == 0, $"{where}{at} pieces instead of {whole.Length}, {sent} sent, {cut.Left} left");
            // The water reads the height of the ground, and a guardian stands on it.
            GroundHeights then = GroundHeights.Fit(kept), now = cut.Heights;
            Require(now != null && then.Scale.Equals(now.Scale) && then.Offset.Equals(now.Offset) && then.Metres.AsSpan().SequenceEqual(now.Metres), $"{where}the heights of the ground differ");
            foreach (var home in Guardians.For(island))
            {
                Func<Point, float> before = Workshop.GuardianSupport(island, home, kept), after = Workshop.GuardianSupport(island, home, left);
                for (int i = 0; i < 400; i++)
                {
                    var p = home.At + new Point(i % 20 - 9.5f, i / 20 - 9.5f) * (home.Radius / 9.5f);
                    Require(before(p) == after(p), $"{where}{home.Kind} stands on other ground at {p}");
                }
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
            for (int i = 0; i < chunks.Length; i++)
            {
                var chunk = chunks[i];
                Require(chunk != null && chunk.Group <= 3, $"seed {island.Seed}: land {i} belongs to nobody");
                if (chunk.Group == 2) continue; // SeaAndSky draws all water.
                if (chunk.Quarry != 0) CheckLedges(island, chunk);
                string name = $"land {i} of {chunks.Length}, group {chunk.Group}";
                all.See(name, chunk.Vertices.Length, chunk.Indices.Length);
                if (chunk.Group == 0 && chunk.LeafCorners.Length == 0 && !chunk.Bark && !chunk.PlantDetail && chunk.Indices.Length > 0)
                    SeePieces(all, name + " in pieces", chunk.Vertices.Select(v => new DistrictCorner(default(DistrictCorner), new Vector3(v.X, v.Y, v.Z))).ToArray(), chunk.Indices, library != null);
                // Once it is cut a browser keeps next to nothing of it, but the
                // lamps are hung from what is left. What moves is never cut, and
                // the launch is the library's own.
                if (chunk.Group != 0) continue;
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
            for (int i = 0; i < water.Pieces.Count; i++)
            {
                var piece = water.Pieces[i];
                if (piece.Faces.Length != 0) all.See("brook " + i, piece.Corners.Length, piece.Faces.Length, ushort.MaxValue);
                if (piece.CobbleFaces.Length != 0) all.See("stones " + i, piece.Cobbles.Length, piece.CobbleFaces.Length, ushort.MaxValue);
            }
            if (water.HemFaces.Count > 0) all.See("foam", water.Hems.Count, water.HemFaces.Count);

            if (library == null) return;
            var baked = library.Load("trees");
            var stock = new TreeStock(run => baked.Runs[run]);
            foreach (int build in stock.Prepare(Enumerable.Range(0, TreeSpecies.Count).ToArray()))
                if (build >= 0)
                    for (int l = 0; l < 3; l++) all.See($"tree {stock[build].Habit.Kind} {build} {l}", stock[build].Levels[l].Corners.Count, stock[build].Levels[l].Faces.Count, ushort.MaxValue);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using Vector3 = System.Numerics.Vector3;
using Matrix = System.Numerics.Matrix4x4;
using Court = Labyrinth.Rendering.Fittings;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Work each inlet from empty. Watch the other wheels, then mount
        // the settled state as a guest would. No replayed hand on the valve.
        static void CheckFloat(IIsland island, RunPlan plan, int index)
        {
            var p = plan.Puzzles[index];
            var stage = new PuzzleStage(plan, index, island);
            var parts = new List<(PuzzleMesh Mesh, int Kind, Matrix At)>();
            var cue = new List<PuzzleCue>();
            Matrix[] Show(PuzzleLive live)
            {
                parts.Clear();
                stage.Pose(plan, live, 0, 0, parts);
                return parts.Where(x => x.Mesh == PuzzleMesh.Valve).Select(x => x.At).ToArray();
            }
            for (int i = 0; i < Puzzles.Valves; i++)
            {
                if (Puzzles.Pour(p, i) <= 0) continue;
                var live = new PuzzleLive(p);
                stage.Settle(live);
                var still = Show(live);
                float dry = parts.Single(x => x.Mesh == PuzzleMesh.Float).At.M42;
                Puzzles.Use(p, live, i, cue);
                stage.Follow(live, .01f);
                stage.Follow(live, .18f);
                var moving = Show(live);
                Require(moving.Length == Puzzles.Valves && Enumerable.Range(0, moving.Length)
                    .All(k => (moving[k] != still[k]) == (k == i)), $"seed {island.Seed} moved the wrong valve for {i}");
                stage.Settle(live);
                Require(Show(live).SequenceEqual(still), "A resumed basin replayed the last stroke");
                var surface = parts.Single(x => x.Mesh == PuzzleMesh.Water).At;
                Require(surface == parts.Single(x => x.Mesh == PuzzleMesh.Float).At &&
                    MathF.Abs(surface.M42 - dry - Court.Hand * Puzzles.Pour(p, i)) < .0001f,
                    $"seed {island.Seed} has a float detached from the water");
            }
        }

        static void CheckHeads(IIsland island, RunPlan plan, int index)
        {
            var riddle = plan.Puzzles[index];
            var run = new RunState(plan);
            var live = run.Puzzles[index];
            PuzzleStage Mount()
            {
                var court = new PuzzleStage(plan, index, island);
                if (riddle.Lamps.Length != 0) court.Milestones(island);
                return court;
            }
            var stage = Mount();
            var parts = new List<(PuzzleMesh Mesh, int Kind, Matrix At)>();
            Matrix At(PuzzleMesh mesh, int i) => parts.Single(m => m.Mesh == mesh && m.Kind == i).At;
            void Pose()
            {
                parts.Clear();
                stage.Pose(plan, live, 0, 0, parts);
            }
            stage.Settle(live, run);
            Pose();
            var words = new int[Puzzles.HeadCount];
            foreach (var (mesh, kind, _) in parts)
                Require(stage.Shapes().Contains((mesh, kind)), "undelivered head fitting");
            for (int i = 0; i < words.Length; i++)
            {
                int speaker = words[i] = Enumerable.Range(0, plan.Spots.Count).Single(k =>
                    plan.Spots[k].Kind == SpotKind.Riddle && plan.Spots[k].Link == index && plan.Spots[k].Arg == i + 2);
                var head = plan.Spots[speaker];
                var pull = plan.Spots[riddle.First + i];
                var stone = At(PuzzleMesh.Head, i);
                var chain = At(PuzzleMesh.Chain, i);
                Require(MathF.Abs(stone.M42 - head.Y) < .001f && MathF.Abs(chain.M42 - pull.Y) < .001f &&
                    new Point(stone.M41, stone.M43).Distance(head.At) < .001f &&
                    new Point(chain.M41, chain.M43).Distance(pull.At) < .001f, "a head or pull missed its footing");
                run.Crew[1].Speaker = (short)speaker;
                stage.Follow(live, .2f, run);
                Pose();
                for (int k = 0; k < words.Length; k++)
                {
                    float lift = parts.Where(a => a.Mesh == PuzzleMesh.Lids).ElementAt(k).At.M42 - At(PuzzleMesh.Head, k).M42;
                    Require((At(PuzzleMesh.Tongue, k).M22 < .91f) == (i == k) &&
                        (lift > .06f) == (i == k), "a different stone answered");
                }
                run.Crew[1].Speaker = -1;
                stage.Follow(live, .2f, run);
                Pose();
            }

            int correct = riddle.Answer(0), wrong = (correct + 1) % words.Length;
            var handle = plan.Spots[riddle.First + wrong];
            bool Click(int who, Point at) => stage.Pull(plan,
                new PlayContact(1, 1, ContactKind.Click, who, at, handle.Y + Puzzles.Grip, .6f));
            Require(!Click(-1, handle.At) && !Click(1, handle.At + new Point(.1f, 0)) && Click(1, handle.At),
                "a head took the wrong contact");
            var cues = new List<PuzzleCue>();
            Puzzles.Use(riddle, live, wrong, cues);
            live.Timer -= 6;
            Pose();
            for (int i = 0; i < words.Length; ++i)
                Require((At(PuzzleMesh.Chain, i).M42 < plan.Spots[riddle.First + i].Y - .15f) == (i == wrong),
                    "all chains shook for one hand");
            stage = Mount();
            stage.Settle(live, run);
            Pose();
            Require(!live.Solved && MathF.Abs(At(PuzzleMesh.Chain, wrong).M42 - handle.Y) < .001f,
                "rejoining repeated the missed pull");
            live.Timer = 0;
            Puzzles.Use(riddle, live, correct, cues);
            live.Timer = PuzzleLive.Settling;
            stage.Settle(live, run);
            Pose();
            for (int i = 0; i < words.Length; ++i)
            {
                var head = plan.Spots[words[i]];
                var (turn, rise) = Puzzles.HeadPose(riddle, live, i);
                var mouth = At(PuzzleMesh.Tongue, i);
                var lip = head.At + Point.Forward(riddle.Ahead.Yaw + turn) * Puzzles.Lip(i);
                Require((At(PuzzleMesh.Chain, i).M42 < plan.Spots[riddle.First + i].Y - .2f) == (i == correct) &&
                    new Point(mouth.M41, mouth.M43).Distance(lip) < .001f &&
                    MathF.Abs(mouth.M42 - (head.Y + rise + Puzzles.Mouth)) < .001f, "the sound left the mouth");
            }
        }

        // Read the relief on each face and on the pins of its opening.
        // Compare the stems, turned lips and full oil measures in play.
        static void CheckLampCasting(IIsland island, RunPlan plan, int index)
        {
            var p = plan.Puzzles[index];
            var stone = Court.PuzzlePart(PuzzleMesh.Stele, (int)p.Kind);
            var bowls = Enumerable.Range(0, 4).Select(i => Court.OilBowl(i, 0).Vertices).ToArray();
            float Rim(int size) => bowls[size].Where(v => v.Position.Y > 1 && v.Position.Y < 1.05f).Max(v => v.Position.X);
            int Bands(int size)
            {
                float last = 0;
                int count = 0;
                foreach (float y in bowls[size].Where(v => v.Material == 2 && v.Position.Y > .3f && v.Position.Y < .65f)
                    .Select(v => v.Position.Y).OrderBy(y => y))
                {
                    if (y - last > .04f) count++;
                    last = y;
                }
                return count;
            }
            var rings = Enumerable.Range(0, 4).Select(Bands).ToArray();

            void Read(Court mesh, Vector3 at, Point face, float scale, bool back = false)
            {
                var n = new Vector3(face.X, 0, face.Z);
                var across = Vector3.Cross(Vector3.UnitY, n);
                Vector3 Offset(Court.Vertex v)
                {
                    Vector3 d = (v.Position - at) / scale;
                    return new Vector3(Vector3.Dot(d, across), d.Y, Vector3.Dot(d, n));
                }
                var die = mesh.Vertices.Select(Offset).Where(q => MathF.Abs(q.X) < .28f && MathF.Abs(q.Y) < .245f
                    && q.Z >= -.0001f && (scale == 1 || q.LengthSquared() < .335f * .335f)).ToArray();
                Require(die.Length > 0 && die.Max(q => q.Z) < .014f, "lamp relief is missing or fouls the guide");
                for (int i = 0; i < 4; ++i)
                {
                    float x = .066f * (3 - 2 * i);
                    float spread = back ? .5f : 1;
                    if (back) x = x * spread + (i < 2 ? .146f : -.146f);
                    var lamp = die.Where(q => MathF.Abs(q.X - x) < .064f * spread).ToArray();
                    // Count distinct edges on the folded crest of each ring.
                    int edges = lamp.Where(q => q.Y > -.20f && q.Y < -.08f && q.Z > .008f)
                        .Select(q => MathF.Round(q.Y * 1000)).Distinct().Count();
                    Require(rings[i] == 4 - i && edges == 2 * rings[i], "a lamp stem does not show its bands");
                    float rim = lamp.Where(q => q.Y > -.015f && q.Y < .009f).Max(q => MathF.Abs(q.X - x));
                    float flame = lamp.Max(q => q.Y) - .030f;
                    Require(MathF.Abs(rim * Rim(0) - .060f * spread * Rim(i)) < .0001f &&
                        MathF.Abs(flame * Puzzles.Burn(0) - .204f * Puzzles.Burn(i)) < .01f,
                        $"lamp {i} at {at} has a mismatched rim {rim:F4} or flame {flame:F4}");
                }
            }

            foreach (int face in new[] { 1, -1 })
                Read(stone, new Vector3(0, .675f, face * .140f), new Point(0, face), 1, face < 0);
            Read(stone, new Vector3(0, -.30f, .121f), new Point(0, 1), .25f * .68f / .28f);
            Require(stone.Vertices.Where(v => v.Position.Y < 0).Max(v => v.Position.Z) < .129f,
                "the raised lamp bearing binds in its slot");
            if (p.Gift != PuzzleGift.Gate) return;
            var bars = plan.Bars.Where(b => b.Puzzle == index).ToArray();
            var pull = Court.PuzzlePart(PuzzleMesh.DrawLine, 0);
            float wide = pull.Vertices.Max(v => MathF.Abs(v.Position.X)) + (bars.Length - 1) * Court.PurchasePitch / 2;
            float clear = stone.Vertices.Where(v => v.Position.Y > .7f && v.Position.Z < -.13f).Min(v => MathF.Abs(v.Position.X));
            Require(clear - wide > .002f, "a through-bolt clips the clue");
            Read(Court.Slab(p, 0), new Vector3(0, .36f, .305f), new Point(0, 1), .16f * .68f / .28f);
            foreach (var bar in bars)
            {
                var wall = bar.Wall;
                var frame = Court.BarFrame(wall, island, p);
                foreach (int jamb in new[] { 1, -1 })
                foreach (int side in new[] { 1, -1 })
                {
                    Point off = wall.Normal.Right * (jamb * (Fall.Half + .1f)), face = wall.Normal * side;
                    Point pin = off + face * 1.07f;
                    float y = island.Sample(wall.At + off).Y - wall.Y + 1.48f;
                    Read(frame, new Vector3(pin.X, y, pin.Z), face, .36f * .68f / .28f);
                }
            }
        }

        // Work against every phase of the four-tick clock. Feeding the bowl
        // must not postpone a beat, even if the visitor saves just before it.
        static void CheckWicks(IIsland island, RunPlan plan, int index)
        {
            CheckLampCasting(island, plan, index);
            var p = plan.Puzzles[index];
            var stage = new PuzzleStage(plan, index, island);
            if (p.Lamps.Length > 0) stage.Milestones(island);
            var parts = new List<(PuzzleMesh Mesh, int Kind, Matrix At)>();
            var air = new List<(AirKind Kind, Matrix At, float Size, float Age, float Strength)>();
            var cue = new List<PuzzleCue>();
            void Frame(PuzzleLive live, int i, float fuel)
            {
                parts.Clear();
                air.Clear();
                stage.Settle(live);
                stage.Pose(plan, live, 0, 0, parts);
                stage.Airs(plan, live, 0, air);
                var foot = plan.Spots[p.First + i];
                bool Here(Matrix m) => new Point(m.M41, m.M43).Distance(foot.At) < .001f;
                Matrix tip = parts.Single(x => x.Mesh == PuzzleMesh.Wick && Here(x.At)).At;
                Require(MathF.Abs(tip.M42 - foot.Y - Puzzles.Wick(fuel)) < .001f &&
                    MathF.Abs(Puzzles.Fuel(p, live, i) - fuel) < .00001f, "wick leaves its oil");
                bool lit = fuel > 0;
                Require(air.Count(x => x.Kind == AirKind.Fire && Here(x.At)) == (lit ? 1 : 0) &&
                    parts.Count(x => x.Mesh == PuzzleMesh.Oil && Here(x.At)) == (lit ? 1 : 0), "flame outlasts the oil");
                if (!lit) return;
                Matrix oil = parts.Single(x => x.Mesh == PuzzleMesh.Oil && Here(x.At)).At;
                var fire = air.Single(x => x.Kind == AirKind.Fire && Here(x.At));
                Require(MathF.Abs(oil.M42 + Puzzles.WickLift - tip.M42) < .001f &&
                    MathF.Abs(fire.At.M42 - tip.M42) < .001f, "lamp fire floats above its wick");
            }
            for (int i = 0; i < 4; i++)
            {
                var live = new PuzzleLive(p) { Timer = (short)i };
                int capacity = Puzzles.Burn(p.Fact(i)) * 4;
                var foot = plan.Spots[p.First + i];
                // Check the bottom corners actually drawn on the downhill
                // side. A centred point on the ground alone cannot seat it.
                int buried = 0;
                foreach (var corner in stage.Still.Vertices)
                {
                    var v = corner.Position + stage.Origin;
                    Point atFoot = new Point(v.X, v.Z);
                    if (v.Y > foot.Y - .04f || atFoot.Distance(foot.At) > foot.Solid) continue;
                    Require(v.Y < island.Sample(atFoot).Y, "the lamp plinth hangs above the slope");
                    buried++;
                }
                Require(buried > 0, "no footing below the bowl");
                var at = foot.At + Point.Forward(0) * .5f;
                var spark = new PlayContact(4, 0, ContactKind.Burst, i, foot.At, foot.Y + Puzzles.Wick(1), .14f);
                var salt = new PlayContact(4, 1, ContactKind.Burst, i, at, foot.Y + 1, .85f);
                var crossing = new[] { new Missile { Kind = 3, Owner = (sbyte)i, At = at, Y = salt.Y } };
                Require(PuzzleAir.Projectile(plan, Array.Empty<Missile>(), spark) == 0 &&
                    PuzzleAir.Projectile(plan, crossing, spark) == 0 && PuzzleAir.Projectile(plan, crossing, salt) == 3,
                    "lighting the lamp borrowed the neighbouring salt burst");
                float area = Court.Bore(p.Fact(i)) / Court.Bore(0);
                Require(MathF.Abs(area * area * Puzzles.Burn(0) * 4 - capacity) < .001f, "measures disagree");
                Frame(live, i, 0);
                Puzzles.Use(p, live, i, cue);
                for (int left = capacity - i; left > 0; left--)
                {
                    if (left == capacity - i || left == capacity / 2 || left == 1)
                        Frame(live, i, left / (float)capacity);
                    cue.Clear();
                    Puzzles.Step(p, live, capacity - left, default, cue);
                    Require((live.Cells[i] == 0) == (left == 1), "lamp ran out at the wrong beat");
                }
                Frame(live, i, 0);
                Require(cue.Any(c => c.Sound == PuzzleSound.Click && c.Part == i), "snuffed wick made no sound");
                Puzzles.Use(p, live, i, cue);
                Puzzles.Step(p, live, capacity, default, cue);
                Puzzles.Use(p, live, i, cue);
                Frame(live, i, (capacity - 1f) / capacity);
                for (int j = 0; j < 4; j++) Puzzles.Use(p, live, j, cue);
                Require(live.Solved, "four burning lamps left the door shut");
                live.Timer = PuzzleLive.Settling;
                Frame(live, i, 1);
            }
        }

        // The centre of the cutting edge follows the same clock as a
        // blow. Test both clocks and the brake against the actual pose.
        static void CheckBlades(IIsland island, RunPlan plan)
        {
            int count = plan.Hazards.Count(h => h.Kind == HazardKind.Axe);
            if (count == 0) return;
            var live = new MazePieces(plan, island);
            var run = new RunState(plan);
            var held = new RunState(plan);
            held.Learn(Mark.WorksHeld);
            foreach (var piece in live.Pieces)
            {
                if (piece.Kind != PieceKind.Blade) continue;
                count--;
                var h = plan.Hazards[piece.Index];
                float arm = Hazard.Arm(h.Hang);
                var vertices = live.Shapes[piece.Shape].Vertices;
                float radius = 0, width = 0, edge = 0;
                foreach (var vertex in vertices)
                {
                    var p = vertex.Position;
                    radius = MathF.Max(radius, MathF.Sqrt(p.Z * p.Z + p.Y * p.Y));
                    width = MathF.Max(width, MathF.Abs(p.Z));
                    edge = MathF.Max(edge, -p.Y);
                }
                Require(MathF.Abs(arm - radius) < .0001f && arm - edge < .0001f && MathF.Abs(width - Hazard.AxeHalf) < .0001f,
                    $"seed {island.Seed} court {h.Bay} blade misses its lowest point or strike width");

                for (int e = -1; e <= 1; e += 2)
                {
                    var (at, top) = Court.AxeSeat(island, plan, h, e);
                    bool onStone = island.MasonryBlocks().Any(w => w.Wall.Contains(at) && w.Wall.Top == top) ||
                        plan.Built.All.Any(b => b.Kind == BuiltKind.Column && b.At.Equals(at) && b.Top == top);
                    Require(onStone && e * (at - h.At).Dot(h.Along) > h.Throw + Hazard.AxeHalf,
                        $"seed {island.Seed} court {h.Bay} blade has no safe bearing at {at}");
                }

                float miss = 0;
                void Measure(RunState state, float expected)
                {
                    if (!live.Pose(piece, state, state, 1, 0, out _, out var pose)) throw new InvalidOperationException("Missing blade");
                    var cutting = System.Numerics.Vector3.Transform(-System.Numerics.Vector3.UnitY * edge, pose);
                    miss = MathF.Max(miss, new Point(cutting.X, cutting.Z).Distance(h.At + h.Along * expected));
                    miss = MathF.Max(miss, h.Y + Hazard.EdgeOver - cutting.Y);
                }
                foreach (bool awake in new[] { false, true })
                {
                    run.Awake = awake;
                    bool fast = plan.Edition < 3 && awake;
                    for (run.Ticks = 0; run.Ticks < Hazard.Period(h.Kind, fast); run.Ticks++)
                        Measure(run, h.Swing(run.Ticks, fast));
                }
                Measure(held, h.Throw);
                Require(miss < .0002f, $"seed {island.Seed} court {h.Bay} blade leaves its sweep by {miss * 1000:F2} mm");
            }
            Require(count == 0, $"seed {island.Seed} blade count does not match the mechanisms");
        }

        static void CheckCourtDetails(IIsland island, RunPlan plan)
        {
            for (int i = 0; i < plan.Puzzles.Count; i++)
                if (plan.Puzzles[i].Kind == PuzzleKind.Basin) CheckFloat(island, plan, i);
                else if (plan.Puzzles[i].Kind == PuzzleKind.Heads) CheckHeads(island, plan, i);
                else if (plan.Puzzles[i].Kind == PuzzleKind.Lamps) CheckWicks(island, plan, i);
            Point entry = plan.Maze.Bays[plan.Maze.Entry].At;
            float floor = island.Sample(entry).Y;
            Require(!Court.LintelClear(island, entry, Maze.Ways[0], 1.5f, floor + 2) &&
                    Court.LintelClear(island, entry, Maze.Ways[0], 1.5f, floor + 4) &&
                    island.Sample(entry).Y == floor, $"seed {plan.Seed} misread lintel clearance");
            foreach (var b in plan.Built.All)
            {
                if (b.Kind != BuiltKind.Ruin) continue;
                float width = 2 * MathF.Max(b.Half.X, b.Half.Z);
                if (width < 1.3f) continue;
                ulong seed = Court.Seeded(plan, b.Bay);
                for (ulong i = 0; i < 8; i++)
                {
                    ulong key = Rules.Stream(seed, i);
                    var left = Court.Spall(width, -width / 2, key);
                    var right = Court.Spall(width, width / 2, key);
                    Require(left.Along < right.Along && left.Size == right.Size && left.Away == right.Away &&
                            left.Along - left.Size >= -width / 2 - .0001f && right.Along + right.Size <= width / 2 + .0001f &&
                            left.Away + left.Size <= .2001f && left.Size * .57f < .081f,
                        $"seed {plan.Seed} spills a collapsed jamb into the opening in court {b.Bay}");
                }
            }
            foreach (int teeth in new[] { 14, 18 })
            {
                float angle = Rules.Unit(plan.Seed, (ulong)teeth) * MathF.PI;
                var a = Court.Pinion(1, teeth, 9, angle);
                var b = Court.Pinion(1, teeth, 9, angle + .4f);
                Require(a.Offset == b.Offset && a.Radius == b.Radius && MathF.Abs(b.Turn - a.Turn - .4f) < .0001f &&
                        MathF.Abs(a.Radius * teeth - 9) < .0001f && a.Offset < 1 + a.Radius &&
                        a.Offset > 1 + a.Radius * (1 - 1.6f / 9) &&
                        MathF.Abs(a.Turn + 1.5f * MathF.PI / 9 - angle - MathF.PI) < .0001f,
                    $"seed {plan.Seed} misses the socket on a {teeth}-tooth wheel");
            }

            var rims = new Dictionary<Point, BrookCorner>();
            for (int i = 0; i < plan.Maze.Bays.Count; i++)
            {
                var bay = plan.Maze.Bays[i];
                if (bay.Depth < 0 || plan.AreaOf(i) != AreaKind.Flood) continue;
                var water = Court.Torrent(plan, i, island);
                int n = (int)Maze.Pitch;
                Require(water.Corners.Length == (n + 1) * (n + 1) && water.Faces.Length == 6 * n * n,
                        $"seed {plan.Seed} has an incomplete flood in court {i}");
                int face = 0;
                for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                {
                    int a = z * (n + 1) + x, b = a + n + 1;
                    Require(water.Faces[face] == a && water.Faces[face + 1] == b && water.Faces[face + 2] == a + 1 &&
                            water.Faces[face + 3] == a + 1 && water.Faces[face + 4] == b && water.Faces[face + 5] == b + 1,
                            $"seed {plan.Seed} left a gap at {x},{z} of flood {i}");
                    face += 6;
                }
                float Y(float x, float z) => island.Sample(bay.At + new Point(x, z)).Y;
                Point down = new Point(Y(-1, 0) - Y(1, 0), Y(0, -1) - Y(0, 1));
                Point push = down.Squared < .002f ? Maze.Ways[i & 3] : down.Unit;
                foreach (var c in water.Corners)
                {
                    Point off = new Point(c.Position.X, c.Position.Z);
                    float level = Y(off.X, off.Z);
                    Require(c.Position.Y == level - bay.Y, $"seed {plan.Seed} altered the bed of flood {i}");
                    // Read the original boxes, including the last 20 cm
                    // beyond the one-metre contact margin.
                    if (off.X == 0 || off.Z == 0)
                    {
                        Point world = bay.At + off;
                        float gap = 1.2f;
                        foreach (var box in plan.Built.All)
                            if (box.Bay == i && box.Top > level + RunRules.SurgeDeep)
                                gap = MathF.Min(gap, box.Gap(world));
                        float wild = Rules.Unit(plan.Seed ^ 0x746f7272656e74,
                            (ulong)((int)MathF.Round(world.X) * 4096 + (int)MathF.Round(world.Z) + (1 << 24)));
                        float rim = MathF.Max(MathF.Abs(off.X), MathF.Abs(off.Z));
                        float foam = .12f + .38f * wild * wild + .5f * (1.2f - gap) / 1.2f + (rim > 5.4f ? .2f : 0);
                        Require(c.White == (byte)(255 * Rules.Clamp(foam, 0, 1)), $"seed {plan.Seed} misplaced foam at {world}");
                    }
                    if (off.Squared == 0)
                        Require(new Point(c.WayX - 128, c.WayZ - 128).Unit.Dot(push) > .999f &&
                                MathF.Abs(c.Position.Y + bay.Y + c.Deep - Y(0, 0) - RunRules.SurgeDeep) < .0001f,
                            $"seed {plan.Seed} draws a different flood from the push in court {i}");
                    if (MathF.Max(MathF.Abs(off.X), MathF.Abs(off.Z)) < Maze.Pitch / 2) continue;
                    Point p = bay.At + off;
                    if (rims.TryGetValue(p, out var other))
                        Require(MathF.Abs(other.Travel - c.Travel) < .0001f && MathF.Abs(other.Across - c.Across) < .0001f &&
                                c.WayX == other.WayX && c.WayZ == other.WayZ, $"seed {plan.Seed} breaks the current at {p}");
                    rims[p] = c;
                }
            }
        }

        // Each area of the maze has stone of its own. The shader finds it in a
        // map, and whoever fights under the king has to find the wall where
        // the rules put it.
        static void CheckStone(IIsland island, RunPlan plan, IReadOnlyList<Labyrinth.Rendering.Fittings.Bed> beds)
        {
            CheckCourtDetails(island, plan);
            CheckBlades(island, plan);
            byte[] map = MazeStone.Map(plan, island);
            var rocks = MazeStone.Beds(plan, island);
            int known = 0;
            for (int i = 0; i < plan.Maze.Bays.Count; i++)
            {
                var bay = plan.Maze.Bays[i];
                int at = 4 * ((int)MathF.Floor(bay.At.Z / Maze.Pitch + .5f + MazeStone.Side / 2) * MazeStone.Side + (int)MathF.Floor(bay.At.X / Maze.Pitch + .5f + MazeStone.Side / 2));
                float floor = map[at + 1] + map[at + 2] / 256f - 16;
                Require((map[at] & 15) == (int)plan.AreaOf(i) && (map[at + 3] & 135) == 128 + (int)rocks[map[at] & 15] && MathF.Abs(floor - bay.Y) < .005f,
                    $"seed {island.Seed} reads court {i} as {(AreaKind)(map[at] & 15)} with its floor at {floor:F2} instead of {bay.Y:F2}");
                known++;
            }
            Require(Enumerable.Range(0, map.Length / 4).Count(i => map[4 * i + 3] != 0) == known, $"seed {island.Seed} has stone where nobody built");
            // A court is dim where the survey left a roof on it, and nowhere else.
            int roofed = 0;
            foreach (var slab in IslandRelief.For(island).Masonry)
            {
                if (slab.Kind != Feature.Roof) continue;
                int i = plan.Maze.Find(slab.Center);
                if (i < 0) continue;
                Point p = plan.Maze.Bays[i].At;
                int at = 4 * ((int)MathF.Floor(p.Z / Maze.Pitch + .5f + MazeStone.Side / 2) * MazeStone.Side + (int)MathF.Floor(p.X / Maze.Pitch + .5f + MazeStone.Side / 2));
                Require((map[at + 3] & 8) != 0 && slab.Center.Distance(p) < .1f && MathF.Abs(slab.Half.X - Maze.Pitch / 2) < .01f,
                    $"seed {island.Seed} lights court {i} as if it had no roof");
                float hangs = 3.2f + .4f * (map[at] >> 4), soffit = slab.Bottom - plan.Maze.Bays[i].Y;
                Require(hangs > soffit - .01f && hangs < soffit + .41f, $"seed {island.Seed} hangs the roof of court {i} at {hangs:F2} m instead of {soffit:F2}");
                roofed++;
            }
            Require(Enumerable.Range(0, map.Length / 4).Count(i => (map[4 * i + 3] & 8) != 0) == roofed, $"seed {island.Seed} keeps the light out of a court without a roof");
            Require(rocks[(int)AreaKind.Halls] is Lithology.Limestone or Lithology.Sandstone or Lithology.Tuff, $"seed {island.Seed} sawed {rocks[(int)AreaKind.Halls]} for its halls");

            // Boots stand on the ground and not on the drawing of a floor.
            float proud = 0, sunk = 0, offset = 0;
            int paved = 0;
            for (int i = 0; i < plan.Maze.Bays.Count; i++)
            {
                for (int d = 0; d < 4; d++)
                    if (Fittings.Threshold(plan, island, i, d) is { } sill) CheckFlags(sill);
                var floor = Fittings.Levelled(plan, island, i);
                if (floor == null) continue;
                paved++;
                CheckFlags(floor);
                for (float x = -5.4f; x <= 5.4f; x += .137f)
                for (float z = -5.4f; z <= 5.4f; z += .137f)
                {
                    var at = plan.Maze.Bays[i].At + new Point(x, z);
                    float over = floor.Over(at) - island.Sample(at).Y;
                    proud = MathF.Max(proud, over); sunk = MathF.Min(sunk, over);
                }
            }
            Require(offset < .0005f, $"seed {island.Seed} moves a mark {offset * 1000:F2} mm off its flag");
            Require(proud <= .0405f && sunk >= -.02f, $"seed {island.Seed} draws the flags of {paved} courts up to {proud * 100:F1} cm over the ground and {-sunk * 100:F1} cm under it");

            void CheckFlags(Fittings.Terrace floor)
            {
                // Measure the actual top faces too. Moving a joint inward
                // or turning a board may change its height or diagonal.
                var flags = new Fittings();
                floor.Lay(flags, default, null, 0);
                for (int k = 0; k < flags.Indices.Count; k += 3)
                {
                    var a = flags.Vertices[flags.Indices[k]];
                    if (a.Normal.Y <= 0) continue;
                    var b = flags.Vertices[flags.Indices[k + 1]];
                    var c = flags.Vertices[flags.Indices[k + 2]];
                    var mid = (a.Position + b.Position + c.Position) / 3;
                    float gap = mid.Y - island.Sample(new Point(mid.X, mid.Z)).Y;
                    proud = MathF.Max(proud, gap); sunk = MathF.Min(sunk, gap);
                    offset = MathF.Max(offset, MathF.Abs(floor.Over(new Point(mid.X, mid.Z)) - mid.Y));
                }
                foreach (var v in flags.Vertices)
                {
                    if (v.Normal.Y <= 0) continue;
                    var p = v.Position;
                    float over = p.Y - island.Sample(new Point(p.X, p.Z)).Y;
                    proud = MathF.Max(proud, over); sunk = MathF.Min(sunk, over);
                }

                // A loaded traveller looking up or down a grade sees the
                // side of the higher stone. Each open span needs a face
                // down to its bed, pointing away from the top.
                var edges = new HashSet<(Vector3, Vector3)>();
                var vtx = flags.Vertices;
                for (int j = 0; j < vtx.Count; j += 4)
                {
                    if (vtx[j].Normal.Y != 0) continue;
                    edges.Add((vtx[j + 3].Position, vtx[j + 2].Position));
                    for (int k = 0; k < 2; k++)
                    {
                        var foot = vtx[j + k].Position;
                        Require(foot.Y <= island.Sample(new Point(foot.X, foot.Z)).Y,
                                $"seed {island.Seed} leaves a gap under stone at {foot}");
                    }
                }
                for (int j = 0; j < vtx.Count; j += 4)
                {
                    if (vtx[j].Normal.Y <= 0) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        var a = vtx[j + k].Position;
                        var b = vtx[j + (k + 1) % 4].Position;
                        if (edges.Contains((a, b))) continue;
                        var step = Vector3.Normalize(Vector3.Cross(b - a, Vector3.UnitY)) * .0002f;
                        for (int n = 1; n <= 7; n++)
                        {
                            var q = Vector3.Lerp(a, b, n / 8f) + step;
                            float drop = q.Y - floor.Over(new Point(q.X, q.Z));
                            Require(drop < .001f, $"seed {island.Seed} leaves a {drop * 1000:F2} mm edge open at {q}");
                        }
                    }
                }
            }

            // Up to six metres over the ground nothing in his court stands
            // further out than a hand is wide, and his crown hangs over seven.
            float reach = float.MaxValue, crown = float.MaxValue, relief = 0;
            foreach (var bed in beds)
            foreach (var f in new[] { bed.Core, bed.Fine })
            foreach (var v in f.Vertices)
            {
                var at = new Point(v.Position.X + bed.At.X, v.Position.Z + bed.At.Z);
                int i = plan.Maze.Find(at);
                if (i < 0 || plan.AreaOf(i) != AreaKind.Heart) continue;
                // The gear of his gate hangs on the piers that carry it, and a lamp over its lever.
                if (at.Distance(island.Works.Latch) < .8f) continue;
                var gate = at - island.Works.Sluice.Center;
                if (gate.Dot(island.Works.Sluice.Outward) < 1.8f && MathF.Abs(gate.Dot(island.Works.Sluice.Outward.Right)) < 2.7f) continue;
                var off = at - plan.Maze.Bays[i].At;
                float side = MathF.Max(MathF.Abs(off.X), MathF.Abs(off.Z)), over = v.Position.Y + bed.Y - island.Sample(at).Y;
                if (over < 2.2f) continue;
                if (side < 5.2f) reach = MathF.Min(reach, over);
                if (side < 4) crown = MathF.Min(crown, over);
                if (over > 3 && over < 6 && side < 5.34f) relief = MathF.Max(relief, 5.34f - side);
            }
            Require(reach >= 6 && relief <= .12f, $"seed {island.Seed} hangs stone {reach:F2} m over the king's court and cuts it {relief:F2} m deep below that");
            Require(crown >= 7, $"seed {island.Seed} hangs the crown {crown:F2} m over the king's court");
        }
    }
}

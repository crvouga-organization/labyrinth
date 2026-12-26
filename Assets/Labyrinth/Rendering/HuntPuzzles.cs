using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // Pieces that a puzzle moves or lights. Some come in several sizes or
    // shapes, told apart by a number of their own.
    internal enum PuzzleMesh
    {
        Flame, Beam, Pan, King, Stone, Water, Valve, Tile, Embers, Lever, Lantern, Figure, Shadow, Standing,
        Drumskin, Pad, Mirror, Ray, Eye, Straight, Bend, WetStraight, WetBend, Collar, Glow, Bellows, Star, Hand, Moon, Chain,
        Watcher, Thread, Crystal, Knock, Stele, Leaf, Bell, Lid, Head, Cap, Riser, Float, DrawLine, Tongue, Lids, Wick, Oil
    }

    // One court. It is built once from the plan, then posed each frame from
    // the live state alone. The game and the offline pictures share it.
    internal sealed class PuzzleStage
    {
        const int Side = 11;
        const float Step = 1, Edge = Side / 2 * Step;
        readonly Puzzle p;
        readonly float yaw, floor;
        readonly float[] ground = new float[Side * Side];
        readonly float[] shown;       // turns and levels, eased towards the live ones
        readonly Point slab;          // where the stone stands that rises once it is solved
        readonly float slabYaw;
        readonly int lines;
        int observedLevel, valve = -1;
        float stroke;
        float since = -1;             // seconds since it was solved, for the moment itself and nothing else
        public readonly Vector3 Origin;
        public readonly Fittings Still;
        public Puzzle Puzzle => p;


        // A bell pull and its head can stand on different steps. Use the
        // original hand/speech contacts for both centres and their heights.
        internal readonly struct HeadRig
        {
            public readonly int Speaker;
            public readonly Vector3 Pull, Stone;
            public readonly float Axle, Sill;

            public HeadRig(IIsland island, Puzzle puzzle, float floor, int speaker, in Spot pull, in Spot head)
            {
                Speaker = speaker;
                Point a = puzzle.Local(pull.At), b = puzzle.Local(head.At);
                Pull = new Vector3(a.X, pull.Y - floor, a.Z);
                Stone = new Vector3(b.X, head.Y - floor, b.Z);
                float high = Max(Pull.Y, Stone.Y), low = Stone.Y;
                Point across = (head.At - pull.At).Unit.Right;
                for (int i = 0; i <= 11; ++i)
                {
                    Point at = pull.At + (head.At - pull.At) * (i / 11f);
                    for (int s = -1; s <= 1; ++s)
                        high = Max(high, island.Sample(at + across * (.32f * s)).Y - floor);
                }
                for (int j = 0; j < 8; ++j)
                    low = Min(low, island.Sample(head.At + Point.Forward(j * PI / 4) * .48f).Y - floor);
                Axle = high + 2.45f;
                Sill = low - .15f;
            }
        }

        readonly HeadRig[] rigs;
        int pulled = -1;

        // The room stores the refusal timer but never the last hand.
        // Only a confirmed strike at this handle identifies the one that
        // recoils. Joining partway through a refusal cannot repeat a pull.
        public bool Pull(RunPlan plan, in PlayContact e)
        {
            if (rigs == null || e.Kind != ContactKind.Click || (uint)e.Source >= Rules.Crew) return false;
            for (int i = 0; i < rigs.Length; i++)
            {
                Spot s = plan.Spots[p.First + i];
                if (e.At.Equals(s.At) && Abs(e.Y - (s.Y + Puzzles.Grip)) < .005f)
                {
                    pulled = i;
                    return true;
                }
            }
            return false;
        }

        void Listening(RunState run, float travel)
        {
            if (rigs == null) return;
            for (int i = 0; i < rigs.Length; i++)
            {
                float open = 0;
                if (run != null)
                    foreach (var visitor in run.Crew)
                        if (visitor.Speaker == rigs[i].Speaker) { open = 1; break; }
                shown[i] += Rules.Clamp(open - shown[i], -travel, travel);
            }
        }

        public PuzzleStage(RunPlan plan, int index, IIsland island)
        {
            p = plan.Puzzles[index];
            yaw = p.Ahead.Yaw;
            floor = island.Sample(p.At).Y;
            Origin = new Vector3(p.At.X, floor, p.At.Z);
            if (p.Kind == PuzzleKind.Heads)
            {
                rigs = new HeadRig[Puzzles.HeadCount];
                for (int i = 0; i < plan.Spots.Count; ++i)
                {
                    var s = plan.Spots[i];
                    if (s.Link != index || s.Kind != SpotKind.Riddle || s.Arg < 2) continue;
                    int head = s.Arg - 2;
                    rigs[head] = new HeadRig(island, p, floor, i, plan.Spots[p.First + head], s);
                }
            }
            for (int i = 0; i < ground.Length; i++) ground[i] = island.Sample(p.Place(i % Side * Step - Edge, i / Side * Step - Edge)).Y - floor;
            shown = new float[Math.Max(12, p.Parts + 2)];
            foreach (var s in plan.Spots)
                if (s.Kind == SpotKind.Riddle && s.Link == index && s.Arg == 0) { slab = p.Local(s.At); slabYaw = s.Facing.Yaw - yaw; }
            foreach (var bar in plan.Bars) if (bar.Puzzle == index) lines++;
            Still = Build(plan, index, island);
        }

        // No grass through the floors, the bowls or the slabs.
        public static void Clear(CoverSurvey cover, RunPlan plan)
        {
            foreach (var s in plan.Spots) if (s.Kind is SpotKind.Part or SpotKind.Riddle or SpotKind.Prize or SpotKind.Brazier) cover.Mark(s.At, MathF.Max(.3f, s.Solid));
            foreach (var p in plan.Puzzles)
            {
                if (p.Kind is PuzzleKind.Path or PuzzleKind.Model or PuzzleKind.Channels) cover.Mark(p.At, 4.1f);
                for (int i = 0; p.Kind == PuzzleKind.Drum && i < Puzzles.Pads; i++) { Point q = Puzzles.Pad(i); cover.Mark(p.Place(q.X, q.Z), .7f); }
            }
        }

        // Local metres above the middle of the court.
        float Level(float x, float z)
        {
            float a = Rules.Clamp((x + Edge) / Step, 0, Side - 1.001f), b = Rules.Clamp((z + Edge) / Step, 0, Side - 1.001f);
            int i = (int)a, j = (int)b;
            a -= i; b -= j;
            float At(int u, int v) => ground[v * Side + u];
            return (At(i, j) * (1 - a) + At(i + 1, j) * a) * (1 - b) + (At(i, j + 1) * (1 - a) + At(i + 1, j + 1) * a) * b;
        }

        Vector3 Up(float x, float z) =>
            Vector3.Normalize(new Vector3(Level(x - .5f, z) - Level(x + .5f, z), 1, Level(x, z - .5f) - Level(x, z + .5f)));

        // Local places, with x to the right of the way out and z along it.
        Matrix4x4 Stand(float x, float z, float turn = 0, float lift = 0) =>
            Matrix4x4.CreateRotationY(turn) * Matrix4x4.CreateTranslation(x, Level(x, z) + lift, z);

        // Lying as the ground lies, and above the paving that an area lays on it.
        Matrix4x4 Lie(float x, float z, float turn = 0, float lift = 0)
        {
            Vector3 up = Up(x, z), side = Vector3.Normalize(Vector3.UnitX - up * up.X), ahead = Vector3.Cross(side, up);
            return Matrix4x4.CreateRotationY(turn) * new Matrix4x4(side.X, side.Y, side.Z, 0, up.X, up.Y, up.Z, 0, ahead.X, ahead.Y, ahead.Z, 0,
                x, Level(x, z) + .045f + lift, z, 1);
        }

        Matrix4x4 World(in Matrix4x4 local) => local * Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateTranslation(Origin);

        // The floor of the small maze keeps to the compass instead.
        Matrix4x4 North(Point at, float lift)
        {
            Point q = p.Local(p.At + at);
            return Matrix4x4.CreateRotationY(-yaw) * Lie(q.X, q.Z, 0, lift);
        }

        // The contact lies on the measured floor, including the bowls
        // between grid samples. Use it for the cup, its fuel and its light.
        Matrix4x4 Bowl(RunPlan plan, int i, float lift = 0)
        {
            var s = plan.Spots[p.First + i];
            Point q = p.Local(s.At);
            return Matrix4x4.CreateTranslation(q.X, s.Y - floor + lift, q.Z);
        }

        static float Turned(int part) => -part * PI / 2;

        // ------------------------------------------------------------ still

        Fittings Build(RunPlan plan, int index, IIsland island)
        {
            var f = new Fittings();
            void Put(Fittings part, Matrix4x4 at) => f.Add(part, at * Matrix4x4.CreateRotationY(yaw));
            Put(Fittings.Slab(p, 0), Stand(slab.X, slab.Z, slabYaw));
            switch (p.Kind)
            {
                case PuzzleKind.Lamps:
                    for (int i = 0; i < 4; i++)
                    {
                        var foot = plan.Spots[p.First + i];
                        float bottom = -.06f;
                        for (int k = 0; k < 16; k++)
                        {
                            Point edge = foot.At + Point.Forward(k * PI / 8) * foot.Solid;
                            bottom = Min(bottom, island.Sample(edge).Y - foot.Y - .045f);
                        }
                        Put(Fittings.OilBowl(p.Fact(i), bottom), Bowl(plan, i));
                    }
                    Put(Fittings.Paving(1.1f, 9), Lie(0, 0));
                    break;
                case PuzzleKind.Scales: Put(Fittings.ScalePost(), Stand(0, -2.3f)); break;
                case PuzzleKind.Basin:
                    Put(Fittings.Cistern(Puzzles.Notch(p)), Stand(0, -1.8f));
                    for (int i = 0; i < Puzzles.Valves; i++)
                    {
                        Point q = Part(plan, i);
                        Put(Fittings.ValvePost(Puzzles.Pour(p, i)), Stand(q.X, q.Z));
                        // Bury the run between the actual sockets. The brass
                        // joints follow the walking surface even on a camber.
                        Point centre = new Point(0, -1.8f), way = (centre - q).Unit;
                        Point start = q + way * .16f, end = centre - way * 1.14f;
                        Vector3 Bed(Point at) => new Vector3(at.X, island.Sample(p.Place(at.X, at.Z)).Y - floor - .024f, at.Z);
                        int joints = (int)Ceiling(start.Distance(end) / .4f);
                        Vector3 last = Bed(start);
                        for (int j = 1; j <= joints; j++)
                        {
                            Vector3 next = Bed(start + (end - start) * (j / (float)joints));
                            Put(Fittings.Pipe(last, next), Matrix4x4.Identity);
                            last = next;
                        }
                    }
                    break;
                case PuzzleKind.Path:
                    for (int i = 0; i < 16; i++) { Point q = Puzzles.PathTile(i); Put(Fittings.FloorSlab(Puzzles.PathPitch - .14f, 0x6a6258u, i), Lie(q.X, q.Z)); }
                    Put(Fittings.LeverPost(), Stand(3.2f, 3.55f));
                    break;
                case PuzzleKind.Shadow:
                    Put(Fittings.LampRail(), Stand(0, 2.4f));
                    Put(Fittings.Screen(p), Stand(0, -4));
                    for (int i = 1; i < p.Facts; i++) { Point q = Part(plan, i); Put(Fittings.Turntable(), Stand(q.X, q.Z)); }
                    break;
                case PuzzleKind.Kings:
                    for (int i = 0; i < 4; i++)
                    {
                        Point q = Part(plan, i), to = Part(plan, p.Fact(i));
                        Put(Fittings.Plinth(), Stand(q.X, q.Z));
                        Point d = (to - q).Unit;
                        for (float at = .7f; at < to.Distance(q) - .62f; at += .36f)
                        {
                            Point a = q + d * at + d.Right * .13f;
                            Put(Fittings.Thread(at + .36f >= to.Distance(q) - .62f), Lie(a.X, a.Z, d.Yaw));
                        }
                    }
                    break;
                case PuzzleKind.Model:
                    for (int i = 0; i < 25; i++)
                        if (Puzzles.ModelCourt(p, i)) Put(Fittings.FloorSlab(Puzzles.ModelPitch - .1f, i == Puzzles.ModelGoal(p) ? 0x9c3a2bu : i == Puzzles.ModelHere ? 0xc6b27au : 0xbdb096u, i), North(Puzzles.ModelTile(i), 0));
                    break;
                case PuzzleKind.Drum:
                    Put(Fittings.DrumFrame(), Stand(0, -.3f));
                    for (int i = 0; i < Puzzles.Pads; i++) { Point q = Puzzles.Pad(i); Put(Fittings.PadStone(), Lie(q.X, q.Z)); }
                    break;
                case PuzzleKind.Mirrors:
                    for (int i = 0; i < p.Parts; i++) { Point q = Part(plan, i); Put(Fittings.MirrorPost(), Stand(q.X, q.Z)); }
                    for (int i = 0; i < 3; i++)
                    {
                        Point q = Puzzles.Slot(p.Fact(i), Puzzles.MirrorPitch, Puzzles.SlotReach);
                        Put(Fittings.LightPost(i), Stand(q.X, q.Z, Inward(p.Fact(i))));
                    }
                    break;
                case PuzzleKind.Channels:
                    for (int i = 0; i < 2; i++)
                    {
                        Point q = Puzzles.Slot(p.Fact(i), Puzzles.ChannelPitch, Puzzles.ChannelReach), to = Puzzles.Slot(p.Fact(i), Puzzles.ChannelPitch, 2.95f);
                        Put(i == 0 ? Fittings.Spout() : Fittings.Font(), Stand(q.X, q.Z, Inward(p.Fact(i))));
                        Put(Fittings.Gutter(), Lie(to.X, to.Z, Inward(p.Fact(i))));
                    }
                    break;
                case PuzzleKind.Organ:
                    for (int i = 0; i < Puzzles.Pipes; i++) { Point q = Part(plan, i); Put(Fittings.OrganPipe(i), Stand(q.X, q.Z)); }
                    { Point q = Part(plan, Puzzles.Fork); Put(Fittings.TuningFork(), Stand(q.X, q.Z, .5f)); q = Part(plan, Puzzles.Bellows); Put(Fittings.BellowsBed(), Stand(q.X, q.Z, -.5f)); }
                    break;
                case PuzzleKind.Stars:
                    for (int i = 0; i < Puzzles.Sky; i++) { Point q = Puzzles.Star(p, i); Put(Fittings.StarStump(i), Stand(q.X, q.Z, i * 1.3f)); }
                    break;
                case PuzzleKind.Clock:
                    Put(Fittings.ClockTower(), Stand(0, -3.6f));
                    for (int i = 0; i < 2; i++) { Point q = Part(plan, i); Put(Fittings.WheelPost(), Stand(q.X, q.Z)); }
                    { Point q = Part(plan, 2); Put(Fittings.LeverPost(), Stand(q.X, q.Z)); }
                    break;
                case PuzzleKind.Heads:
                    foreach (var rig in rigs) Put(Fittings.HeadStand(rig), Matrix4x4.Identity);
                    break;
                case PuzzleKind.Echo: Put(Fittings.EarShrine(), Stand(0, -2.4f)); break;
                case PuzzleKind.Watchers:
                    Put(Fittings.Altar(), Stand(0, -3.6f));
                    for (int i = 0; i < 3; i++) { Point q = Puzzles.Watcher(i); Put(Fittings.WatchPost(), Stand(q.X, q.Z)); }
                    break;
            }
            return f;
        }

        Point Part(RunPlan plan, int i) => p.Local(plan.Spots[p.First + i].At);
        static float Inward(int slot) => (slot / Puzzles.Grid) switch { 0 => PI / 2, 1 => -PI / 2, 2 => 0, _ => PI };

        // ----------------------------------------------------------- moving

        float Wanted(PuzzleLive live, int i)
        {
            switch (p.Kind)
            {
                case PuzzleKind.Scales: return i == 0 ? Rules.Clamp(Puzzles.Lean(p, live) * .055f, -.34f, .34f) : 0;
                case PuzzleKind.Basin: return i == 0 ? live.Cells[0] : 0;
                case PuzzleKind.Shadow: case PuzzleKind.Kings: case PuzzleKind.Mirrors: case PuzzleKind.Channels: case PuzzleKind.Organ: case PuzzleKind.Clock:
                    return i < live.Cells.Length ? live.Cells[i] : 0;
                default: return 0;
            }
        }

        // How many steps bring a dial back to where it began.
        int Round(int i) => p.Kind switch
        {
            PuzzleKind.Shadow => i == 0 ? 0 : Puzzles.Turns, PuzzleKind.Kings => 4, PuzzleKind.Mirrors => 4, PuzzleKind.Channels => 4,
            PuzzleKind.Clock => i == 0 ? 12 : 0, _ => 0
        };

        public void Settle(PuzzleLive live, RunState run = null)
        {
            for (int i = 0; i < shown.Length; i++) shown[i] = Wanted(live, i);
            Listening(run, 1);
            if (p.Kind == PuzzleKind.Basin)
            {
                observedLevel = live.Cells[0];
                valve = -1;
                stroke = 0;
            }
            since = !live.Solved ? -1 : live.Settled >= 1 ? 99 : live.Settled * PuzzleLive.Settling * Rules.Seconds;
        }

        public void Follow(PuzzleLive live, float dt, RunState run = null)
        {
            since = !live.Solved ? -1 : since < 0 ? 0 : Min(99, since + dt);
            if (rigs != null)
            {
                if (live.Timer == 0 || live.Solved) pulled = -1;
                Listening(run, dt * 6);
                return;
            }
            if (p.Kind == PuzzleKind.Basin)
            {
                stroke = Max(0, stroke - dt * 2.5f);
                if (observedLevel != live.Cells[0])
                {
                    // The checkpoint records the water, not the last hand.
                    // Only show a stroke when exactly one valve explains it.
                    valve = -1;
                    for (int i = 0; i < Puzzles.Valves; i++)
                    {
                        int level = observedLevel + Puzzles.Pour(p, i);
                        if ((level > Puzzles.BasinDepth ? 0 : Math.Max(0, level)) != live.Cells[0]) continue;
                        if (valve >= 0) { valve = -1; break; }
                        valve = i;
                    }
                    observedLevel = live.Cells[0];
                    stroke = 1;
                }
            }
            float speed = p.Kind == PuzzleKind.Scales ? .5f : p.Kind == PuzzleKind.Basin ? 8 : 3.2f;
            for (int i = 0; i < shown.Length; i++)
            {
                float want = Wanted(live, i), gap = want - shown[i];
                int round = Round(i);
                if (round > 0) gap -= round * Floor(gap / round + .5f);
                float go = Rules.Clamp(gap, -speed * dt, speed * dt);
                shown[i] += go;
                if (round > 0) shown[i] -= round * Floor(shown[i] / round);
            }
        }

        // Every shape this one may ask for, so that all are ready before play.
        public IEnumerable<(PuzzleMesh Mesh, int Kind)> Shapes()
        {
            (PuzzleMesh, int)[] Of(params PuzzleMesh[] some) => Array.ConvertAll(some, m => (m, 0));
            IEnumerable<(PuzzleMesh, int)> Each(PuzzleMesh mesh, int from, int count) { for (int i = 0; i < count; i++) yield return (mesh, from + i); }
            var list = new List<(PuzzleMesh, int)> { (PuzzleMesh.Stele, (int)p.Kind) };
            switch (p.Kind)
            {
                case PuzzleKind.Lamps: list.AddRange(Of(PuzzleMesh.Wick, PuzzleMesh.Oil)); break;
                case PuzzleKind.Scales:
                    list.AddRange(Of(PuzzleMesh.Beam, PuzzleMesh.Pan, PuzzleMesh.King));
                    for (int i = 0; i < Puzzles.ScaleStones; i++) list.Add((PuzzleMesh.Stone, p.Fact(i)));
                    break;
                case PuzzleKind.Basin: list.AddRange(Of(PuzzleMesh.Water, PuzzleMesh.Valve, PuzzleMesh.Float)); break;
                case PuzzleKind.Path: list.AddRange(Of(PuzzleMesh.Tile, PuzzleMesh.Embers, PuzzleMesh.Lever)); break;
                case PuzzleKind.Shadow: list.AddRange(Of(PuzzleMesh.Lantern, PuzzleMesh.Figure, PuzzleMesh.Glow)); list.AddRange(Each(PuzzleMesh.Shadow, 0, Puzzles.Turns)); break;
                case PuzzleKind.Kings: list.AddRange(Of(PuzzleMesh.Standing, PuzzleMesh.Glow, PuzzleMesh.Riser)); break;
                case PuzzleKind.Model: list.AddRange(Of(PuzzleMesh.Tile, PuzzleMesh.Embers)); break;
                case PuzzleKind.Drum: list.AddRange(Of(PuzzleMesh.Drumskin, PuzzleMesh.Pad, PuzzleMesh.Knock)); break;
                case PuzzleKind.Mirrors: list.AddRange(Of(PuzzleMesh.Mirror, PuzzleMesh.Ray)); list.AddRange(Each(PuzzleMesh.Eye, 0, 2)); break;
                case PuzzleKind.Channels: list.AddRange(Of(PuzzleMesh.Straight, PuzzleMesh.Bend, PuzzleMesh.WetStraight, PuzzleMesh.WetBend)); break;
                case PuzzleKind.Organ: list.AddRange(Of(PuzzleMesh.Collar, PuzzleMesh.Glow, PuzzleMesh.Bellows)); break;
                case PuzzleKind.Clock: list.AddRange(Of(PuzzleMesh.Hand, PuzzleMesh.Valve, PuzzleMesh.Lever, PuzzleMesh.Cap)); list.AddRange(Each(PuzzleMesh.Moon, 0, 4)); break;
                case PuzzleKind.Heads:
                    list.AddRange(Each(PuzzleMesh.Head, 0, Puzzles.HeadCount));
                    list.AddRange(Each(PuzzleMesh.Chain, 0, Puzzles.HeadCount));
                    list.AddRange(Each(PuzzleMesh.Tongue, 0, Puzzles.HeadCount));
                    list.Add((PuzzleMesh.Lids, 0));
                    break;
                case PuzzleKind.Echo: list.AddRange(Of(PuzzleMesh.Knock, PuzzleMesh.Bell, PuzzleMesh.Flame)); list.AddRange(Each(PuzzleMesh.Leaf, 0, 2)); break;
                case PuzzleKind.Watchers: list.AddRange(Of(PuzzleMesh.Crystal, PuzzleMesh.Lid)); list.AddRange(Each(PuzzleMesh.Watcher, 0, 3)); list.AddRange(Each(PuzzleMesh.Thread, 0, 2)); break;
            }
            if (lines > 0) list.Add((PuzzleMesh.DrawLine, 0));
            if (p.Kind == PuzzleKind.Stars) list.Add((PuzzleMesh.Ray, 0));
            if (p.Kind == PuzzleKind.Stars || p.Lamps.Length > 0) list.Add((PuzzleMesh.Star, 0));
            return list;
        }

        // How far something has got that starts so long after the solving, 0 to 1.
        float Go(float from, float over) => since < 0 ? 0 : Rules.Ease(Rules.Clamp((since - from) / over, 0, 1));
        // Up quickly and slowly down again.
        float Surge(float from, float up, float down) => Go(from, up) * (1 - Go(from + up, down));

        const float SteleRise = 1.25f, KingRise = .34f;

        // The part of it that gives way, and where its light comes from.
        Point Heart => p.Kind switch
        {
            PuzzleKind.Scales => new Point(0, -2.3f), PuzzleKind.Basin => new Point(0, -1.8f), PuzzleKind.Shadow => new Point(0, -3.2f), PuzzleKind.Kings => new Point(0, -.4f),
            PuzzleKind.Drum => new Point(0, -.3f), PuzzleKind.Mirrors => Puzzles.Slot(p.Fact(1), Puzzles.MirrorPitch, Puzzles.SlotReach),
            PuzzleKind.Channels => Puzzles.Slot(p.Fact(1), Puzzles.ChannelPitch, Puzzles.ChannelReach), PuzzleKind.Organ => new Point(0, -1.9f),
            PuzzleKind.Clock => new Point(0, -2.9f), PuzzleKind.Heads => new Point(0, -2.9f), PuzzleKind.Echo => new Point(0, -2.1f), PuzzleKind.Watchers => new Point(0, -3.6f), _ => default
        };
        public float Since => since;
        public Vector3 HeartAt { get { Point h = Heart; return Vector3.Transform(new Vector3(h.X, Level(h.X, h.Z) + 1.5f, h.Z), World(Matrix4x4.Identity)); } }
        // How brightly a solved court is lit: a surge, then a hearth's worth that stays.
        public float Warmth => since < 0 ? 0 : 1.9f * Go(.3f, 1.2f) + 5 * Surge(.35f, .5f, 3.2f);

        // Its fires and its jets of water, and the dust, sparks and spray of
        // the few seconds after it gives way.
        public void Airs(RunPlan plan, PuzzleLive live, float time, List<(AirKind Kind, Matrix4x4 At, float Size, float Age, float Strength)> to)
        {
            void Stay(AirKind kind, Matrix4x4 at, float size, float tall, int nth) =>
                to.Add((kind, World(Matrix4x4.CreateScale(size, tall, size) * at), size, time + nth * 3.7f, 1));
            switch (p.Kind)
            {
                case PuzzleKind.Lamps:
                    for (int i = 0; i < 4; i++)
                    {
                        float left = Puzzles.Fuel(p, live, i);
                        if (left <= 0) continue;
                        float roar = Surge(.12f * i, .3f, 2.2f);
                        float width = (.9f - .16f * p.Fact(i)) * (.36f + .64f * Sqrt(left) + .55f * roar);
                        Stay(AirKind.Fire, Bowl(plan, i, Puzzles.Wick(left)), width, .26f + .86f * left + .8f * roar, i);
                    }
                    break;
                case PuzzleKind.Basin:
                    for (int i = 0; i < 3 && since > .2f; i++)
                    {
                        float a = i * 2 * PI / 3 + .5f;
                        Stay(AirKind.Jet, Stand(Sin(a) * .55f, -1.8f + Cos(a) * .55f, 0, Fittings.CisternFloor + shown[0] * Fittings.Hand), 1, .62f * Go(.2f, .5f) + .55f * Surge(.2f, .5f, 1.8f), i);
                    }
                    break;
                case PuzzleKind.Channels:
                    if (since > .1f) { Point font = Heart; Stay(AirKind.Jet, Stand(font.X, font.Z, 0, .5f), 1.1f, .8f * Go(.1f, .5f) + 1.1f * Surge(.1f, .5f, 2), 0); }
                    break;
                case PuzzleKind.Echo:
                    if (since > .6f) foreach (int s in new[] { -1, 1 })
                        Stay(AirKind.Fire, Matrix4x4.CreateTranslation(s * .3f, .42f, -.2f) * Stand(0, -2.4f), .32f, (.36f + .5f * Surge(.7f, .4f, 1.5f)) * Go(.6f, .5f), s + 1);
                    break;
            }
            if (since < 0 || since > PuzzleAir.Lasts + 2) return;
            void Put(AirKind kind, float x, float z, float lift, float size, float wait, float strength = 1, float tall = 1)
            {
                if (since > wait) to.Add((kind, World(Matrix4x4.CreateScale(size, size * tall, size) * Stand(x, z, 0, lift)), size, since - wait, strength));
            }
            Point h = Heart;
            Put(AirKind.Spark, h.X, h.Z, p.Kind == PuzzleKind.Watchers ? 1 : .1f, 1, .5f);
            Put(AirKind.Roll, slab.X, slab.Z, 0, 1, .1f);
            Put(AirKind.Fall, slab.X, slab.Z, .1f, .9f, .2f);
            switch (p.Kind)
            {
                case PuzzleKind.Basin: for (int i = 0; i < 3; i++) { float a = i * 2 * PI / 3 + .5f; Put(AirKind.Plume, Sin(a) * .55f, -1.8f + Cos(a) * .55f, .8f, .9f, .25f + .12f * i, .4f); } break;
                case PuzzleKind.Channels: Put(AirKind.Plume, h.X, h.Z, .5f, 1, .3f, .4f); break;
                case PuzzleKind.Kings: for (int i = 0; i < 4; i++) { Point q = Part(plan, i); Put(AirKind.Roll, q.X, q.Z, .1f, .6f, .1f + .15f * i, .8f); } break;
                case PuzzleKind.Organ: for (int i = 0; i < Puzzles.Pipes; i++) { Point q = Part(plan, i); Put(AirKind.Plume, q.X, q.Z, 2.4f - .13f * i, 1.1f, .2f + .35f * i); } break;
                case PuzzleKind.Clock: Put(AirKind.Fall, 0, -3f, .1f, 1.3f, .2f, 1, 2.2f); Put(AirKind.Roll, 0, -3.2f, .1f, 1, .7f, .8f); break;
                case PuzzleKind.Heads: for (int i = 0; i < 3; i++) { Point q = Part(plan, i); Put(AirKind.Roll, q.X, -3.6f, .5f, .7f, .2f, .8f); } break;
                case PuzzleKind.Echo: Put(AirKind.Fall, 0, -1.95f, .1f, 1.1f, 0, 1, 2.1f); Put(AirKind.Roll, 0, -1.9f, .05f, 1.15f, .35f); break;
                case PuzzleKind.Watchers:
                    for (int i = 0; i < 3; i++) { Point q = Puzzles.Watcher(i); Put(AirKind.Fall, q.X, q.Z, .2f, .95f, .1f + .15f * i, 1, 2); Put(AirKind.Roll, q.X, q.Z, .2f, 1.05f, .4f + .15f * i); }
                    Put(AirKind.Roll, 0, -3.6f, .9f, .5f, .4f, .7f);
                    break;
                case PuzzleKind.Lamps: case PuzzleKind.Stars: case PuzzleKind.Path: case PuzzleKind.Model: break;
                default: Put(AirKind.Roll, h.X, h.Z, .1f, .9f, .15f, .8f); break;
            }
        }

        // Tick is the authority's own, for whatever moves by its clock. Time
        // only makes a flame flicker.
        public void Pose(RunPlan plan, PuzzleLive live, float tick, float time, List<(PuzzleMesh Mesh, int Kind, Matrix4x4 At)> to)
        {
            void Put(PuzzleMesh mesh, Matrix4x4 at, int kind = 0) => to.Add((mesh, kind, World(at)));
            static Matrix4x4 Size(float x, float y, float z) => Matrix4x4.CreateScale(x, y, z);
            float beat = .5f + .5f * Sin(time * 4), rest = live.Settled;
            // The stone with the tale on it climbs out of the ground, and stays.
            // The lock stone is the counterweight. Its four-part purchase
            // follows the saved stroke, even on the first frame after a join.
            bool lockStone = lines > 0;
            float rise = lockStone ? Fittings.BarDrop * rest / 4 : SteleRise * Go(.1f, 1.9f);
            var seat = Stand(slab.X, slab.Z, slabYaw, .1f);
            if (!lockStone) seat = Matrix4x4.CreateRotationX(-.07f) * seat;
            var stone = Matrix4x4.CreateTranslation(0, rise, 0) * seat;
            Put(PuzzleMesh.Stele, stone, (int)p.Kind);
            // One tail behind the stone for each opening on the same cut.
            // The emergency release at the gate pays out independently.
            for (int line = 0; line < lines; line++)
                Put(PuzzleMesh.DrawLine, Matrix4x4.CreateTranslation((line - (lines - 1) * .5f) * Fittings.PurchasePitch, .81f, -.21f) * stone);
            switch (p.Kind)
            {
                case PuzzleKind.Lamps:
                    for (int i = 0; i < 4; i++)
                    {
                        float left = Puzzles.Fuel(p, live, i);
                        Put(PuzzleMesh.Wick, Bowl(plan, i, Puzzles.Wick(left)));
                        if (left <= 0) continue;
                        float bore = Fittings.Bore(p.Fact(i));
                        Put(PuzzleMesh.Oil, Size(bore, 1, bore) * Bowl(plan, i, Puzzles.Wick(left) - Puzzles.WickLift));
                    }
                    break;
                case PuzzleKind.Scales:
                {
                    // The far arm drops as the stones outweigh him.
                    float lean = shown[0] + (since >= 0 && since < 6 ? .2f * Sin(since * 4.2f) * Exp(-since * .9f) : 0), reach = 1.25f, top = 2.02f, drop = Sin(lean) * reach;
                    Put(PuzzleMesh.Beam, Matrix4x4.CreateRotationZ(-lean) * Stand(0, -2.3f, 0, top));
                    var king = Stand(-reach * Cos(lean), -2.3f, 0, 0);
                    king.M42 = Level(0, -2.3f) + top + drop;
                    var pan = Stand(reach * Cos(lean), -2.3f, 0, 0);
                    pan.M42 = Level(0, -2.3f) + top - drop;
                    Put(PuzzleMesh.Pan, king); Put(PuzzleMesh.King, king); Put(PuzzleMesh.Pan, pan);
                    int laid = 0;
                    for (int i = 0; i < Puzzles.ScaleStones; i++)
                    {
                        Point q = Part(plan, i);
                        if ((live.Mask & 1 << i) == 0) { Put(PuzzleMesh.Stone, Stand(q.X, q.Z, .2f * i - .4f), p.Fact(i)); continue; }
                        float a = laid * 2.3f, r = laid == 0 ? 0 : .22f;
                        Put(PuzzleMesh.Stone, Size(.72f, .72f, .72f) * Matrix4x4.CreateRotationY(a) * Matrix4x4.CreateTranslation(Sin(a) * r, -1.28f + .16f * (laid / 3), Cos(a) * r) * pan, p.Fact(i));
                        laid++;
                    }
                    break;
                }
                case PuzzleKind.Basin:
                {
                    float wave = shown[0] > .02f ? .008f * Sin(time * 3) : 0;
                    var surface = Stand(0, -1.8f, 0, Fittings.CisternFloor + shown[0] * Fittings.Hand + wave);
                    if (shown[0] > .02f) Put(PuzzleMesh.Water, surface);
                    Put(PuzzleMesh.Float, surface);
                    for (int i = 0; i < Puzzles.Valves; i++)
                    {
                        Point q = Part(plan, i);
                        float turn = i == valve ? Sign(Puzzles.Pour(p, i)) * .86f * Sin(stroke * PI) : 0;
                        Put(PuzzleMesh.Valve, Matrix4x4.CreateRotationZ(turn + i) * Stand(q.X, q.Z, 0, .98f));
                    }
                    break;
                }
                case PuzzleKind.Path:
                    for (int i = 0; i < 16; i++)
                    {
                        Point q = Puzzles.PathTile(i);
                        if (live.Mood == 3) Put(PuzzleMesh.Embers, Lie(q.X, q.Z, 0, .078f));
                        else if (Puzzles.Lit(p, live, i) || Surge(.13f * (3 - i / 4) + .03f * (i % 4), .15f, .7f) > .3f) Put(PuzzleMesh.Tile, Lie(q.X, q.Z, 0, .078f));
                    }
                    Put(PuzzleMesh.Lever, Matrix4x4.CreateRotationX(live.Mood == 1 ? .7f : -.7f) * Stand(3.2f, 3.55f, 0, .78f));
                    break;
                case PuzzleKind.Shadow:
                    Put(PuzzleMesh.Lantern, Stand(0, 2.4f - .55f + .36f * (3 - shown[0]), 0, 0));
                    for (int i = 1; i < p.Facts; i++)
                    {
                        Point q = Part(plan, i);
                        // Both dance one full turn, and their shadows with them.
                        float dance = 8 * Go(.2f, 2.4f);
                        Put(PuzzleMesh.Figure, Stand(q.X, q.Z, (shown[i] + dance) * PI / 4, .34f));
                        float size = Fittings.Larger(shown[0]), x = Fittings.ScreenAt(p, i);
                        Put(PuzzleMesh.Shadow, Size(size, size, 1) * Stand(0, -4, 0, 0) * Matrix4x4.CreateTranslation(x, Fittings.ScreenFoot, .215f), (live.Cells[i] + (int)(dance + .5f)) % Puzzles.Turns);
                        if (live.Solved) Put(PuzzleMesh.Glow, Stand(0, -4) * M4(x, 2.92f));
                    }
                    break;
                case PuzzleKind.Kings:
                    for (int i = 0; i < 4; i++)
                    {
                        Point q = Part(plan, i);
                        // Their plinths push them up, and each bows to the next.
                        float up = KingRise * Go(.1f + .15f * i, 1.1f);
                        if (since >= 0) Put(PuzzleMesh.Riser, Stand(q.X, q.Z, 0, .02f + up));
                        Put(PuzzleMesh.Standing, Matrix4x4.CreateRotationX(.24f * Surge(1.2f + .15f * i, .5f, .9f)) * Stand(q.X, q.Z, -Turned(1) * shown[i], .42f + up));
                        if (live.Solved) Put(PuzzleMesh.Glow, Size(.8f, .9f, .8f) * Stand(q.X, q.Z, 0, 1.7f + up));
                    }
                    break;
                case PuzzleKind.Model:
                    for (int i = 0; i < 25; i++)
                        if (Puzzles.ModelCourt(p, i) && (Puzzles.Lit(p, live, i) || Surge(.28f * Puzzles.ModelTile(i).Distance(Puzzles.ModelTile(Puzzles.ModelGoal(p))) / Puzzles.ModelPitch, .15f, .7f) > .3f)) Put(PuzzleMesh.Tile, Size(.8f, 1, .8f) * North(Puzzles.ModelTile(i), .078f));
                        else if (live.Mood == 3 && Puzzles.ModelCourt(p, i)) Put(PuzzleMesh.Embers, Size(.8f, 1, .8f) * North(Puzzles.ModelTile(i), .078f));
                    break;
                case PuzzleKind.Drum:
                {
                    float knock = live.Mood == 1 ? live.Timer / (float)Puzzles.DrumPeriod(p) : 0;
                    float hop = since < 0 || since > 5 ? 0 : Abs(Sin(since * 8)) * Exp(-since * .9f);
                    Put(PuzzleMesh.Drumskin, Size(1 + .05f * hop, 1 - .25f * Max(0, knock - .8f) + .13f * hop, 1 + .05f * hop) * Stand(0, -.3f));
                    for (int i = 0; i < Puzzles.Pads; i++)
                        if (Puzzles.Lit(p, live, i)) { Point q = Puzzles.Pad(i); Put(PuzzleMesh.Pad, Size(1, 1 + beat + 5 * hop, 1) * Lie(q.X, q.Z, 0, .05f)); }
                    // A light on the rim for each beat kept so far.
                    for (int i = 0; i < live.Cells[0]; i++) { float a = i * 2 * PI / Puzzles.DrumNeed(p); Put(PuzzleMesh.Knock, Stand(Sin(a) * .42f, -.3f + Cos(a) * .42f, 0, .92f)); }
                    break;
                }
                case PuzzleKind.Mirrors:
                {
                    for (int i = 0; i < p.Parts; i++) { Point q = Part(plan, i); Put(PuzzleMesh.Mirror, Stand(q.X, q.Z, -PI / 4 * (1 + shown[i]), 1.3f)); }
                    corners.Clear();
                    int slot = Puzzles.Beam(p, live.Cells, corners);
                    for (int i = 0; i + 1 < corners.Count; i++)
                    {
                        Vector3 a = new Vector3(corners[i].X, Level(corners[i].X, corners[i].Z) + 1.3f, corners[i].Z), b = new Vector3(corners[i + 1].X, Level(corners[i + 1].X, corners[i + 1].Z) + 1.3f, corners[i + 1].Z);
                        Put(PuzzleMesh.Ray, Between(a, b, 1 + .12f * Sin(time * 9 + i) + 2.4f * Surge(.05f * i, .25f, 1.8f)));
                    }
                    for (int i = 1; i < 3; i++)
                    {
                        Point q = Puzzles.Slot(p.Fact(i), Puzzles.MirrorPitch, Puzzles.SlotReach);
                        float wide = 1 + .5f * Surge(.2f, .3f, 2);
                        if (slot == p.Fact(i)) Put(PuzzleMesh.Eye, Size(wide, wide, 1) * Stand(q.X, q.Z, Inward(p.Fact(i)), 1.3f), i - 1);
                    }
                    break;
                }
                case PuzzleKind.Channels:
                {
                    int slot = Puzzles.Flow(p, live.Cells, out int wet);
                    for (int i = 0; i < 9; i++)
                    {
                        Point q = Puzzles.Cell(i, Puzzles.ChannelPitch);
                        bool bend = p.Fact(2 + i) != 0;
                        Put(bend ? PuzzleMesh.Bend : PuzzleMesh.Straight, Lie(q.X, q.Z, Turned(1) * shown[i]));
                        if ((wet & 1 << i) != 0) Put(bend ? PuzzleMesh.WetBend : PuzzleMesh.WetStraight, Lie(q.X, q.Z, Turned(1) * shown[i], .004f * Sin(time * 5 + i)));
                    }
                    for (int i = 0; i < (slot == p.Fact(1) ? 2 : 1); i++)
                    {
                        Point q = Puzzles.Slot(p.Fact(i), Puzzles.ChannelPitch, 2.95f);
                        Put(PuzzleMesh.WetStraight, Size(.42f, 1, 1) * Lie(q.X, q.Z, Inward(p.Fact(i)) + PI / 2, .004f * Sin(time * 5)));
                    }
                    break;
                }
                case PuzzleKind.Organ:
                {
                    int note = Puzzles.Sounding(p, live, out int part);
                    for (int i = 0; i < Puzzles.Pipes; i++)
                    {
                        Point q = Part(plan, i);
                        Put(PuzzleMesh.Collar, Stand(q.X, q.Z, 0, Fittings.CollarAt(shown[i])));
                        if (live.Solved || part == i) Put(PuzzleMesh.Glow, Stand(q.X, q.Z, 0, 2.5f - .13f * i));
                    }
                    Point fork = Part(plan, Puzzles.Fork);
                    if (part == Puzzles.Fork) Put(PuzzleMesh.Collar, Size(.62f, 1.6f, .62f) * Stand(fork.X, fork.Z, 0, Fittings.CollarAt(note)));
                    Point air = Part(plan, Puzzles.Bellows);
                    Put(PuzzleMesh.Bellows, Size(1, live.Mood == 2 ? .5f + .5f * Abs(Cos(live.Timer * .16f)) : since >= 0 && since < 2.4f ? .55f + .45f * Abs(Cos(since * 4)) : 1, 1) * Stand(air.X, air.Z, -.5f, .3f));
                    break;
                }
                case PuzzleKind.Stars:
                    for (int i = 0; i < Puzzles.Sky; i++)
                        if (Puzzles.Lit(p, live, i)) { Point q = Puzzles.Star(p, i); Put(PuzzleMesh.Star, Stand(q.X, q.Z, time * .4f + i, .98f + StarLift(i, time))); }
                    // They climb over everybody's head and find each other there.
                    if (since > 1.2f)
                    {
                        int last = -1;
                        for (int i = 0; i < Puzzles.Sky; i++)
                        {
                            if (!Puzzles.Lit(p, live, i)) continue;
                            if (last >= 0) { Vector3 from = StarAt(last, time), way = StarAt(i, time) - from; Put(PuzzleMesh.Ray, Between(from, from + way * Max(.02f, Go(1.2f, 1)), .22f)); }
                            last = i;
                        }
                    }
                    break;
                case PuzzleKind.Clock:
                    Put(PuzzleMesh.Hand, Matrix4x4.CreateRotationZ(shown[0] * PI / 6 + 2 * PI * Go(.1f, 1.8f)) * Stand(0, -3.6f) * Matrix4x4.CreateTranslation(0, Fittings.DialAt, .55f));
                    Put(PuzzleMesh.Moon, Stand(0, -3.6f) * Matrix4x4.CreateTranslation(0, Fittings.MoonAt, .56f), (live.Cells[1] + (int)(4 * Go(.1f, 1.8f))) % 4);
                    Put(PuzzleMesh.Cap, Stand(0, -3.6f, 0, .62f * Go(.3f, 1.5f)));
                    for (int i = 0; i < 2; i++) { Point q = Part(plan, i); Put(PuzzleMesh.Valve, Matrix4x4.CreateRotationZ(shown[i] * PI / 3) * Stand(q.X, q.Z, 0, .98f)); }
                    { Point q = Part(plan, 2); Put(PuzzleMesh.Lever, Matrix4x4.CreateRotationX(live.Timer > 30 || live.Solved ? .7f : -.7f) * Stand(q.X, q.Z, 0, .78f)); }
                    break;
                case PuzzleKind.Heads:
                {
                    int open = Puzzles.Opened(p, live);
                    float stroke = Rules.Ease(Min(1, live.Timer / 6f));
                    float recoil = (Puzzles.Refusal - live.Timer) * Rules.Seconds;
                    for (int i = 0; i < rigs.Length; i++)
                    {
                        var rig = rigs[i];
                        bool chosen = open == i;
                        float drop = chosen ? .26f * stroke : 0;
                        if (!live.Solved && live.Timer > 0 && pulled == i && recoil < .7f)
                            drop = .21f * Rules.Ease(Min(1, recoil / .14f)) * Rules.Ease(Min(1, (.7f - recoil) / .56f));
                        Put(PuzzleMesh.Chain, Matrix4x4.CreateTranslation(rig.Pull - Vector3.UnitY * drop), i);
                        var (turn, headRise) = Puzzles.HeadPose(p, live, i);
                        var head = Matrix4x4.CreateRotationY(turn) *
                            Matrix4x4.CreateTranslation(rig.Stone + Vector3.UnitY * headRise);
                        Put(PuzzleMesh.Head, head, i);
                        Put(PuzzleMesh.Lids, Matrix4x4.CreateTranslation(0, .069f * shown[i], 0) * head);
                        float answer = shown[i] * (.55f + .035f * Sin(tick * 1.3f));
                        Put(PuzzleMesh.Tongue, Matrix4x4.CreateRotationX(-answer) *
                            Matrix4x4.CreateTranslation(Fittings.Hinge(i)) * head, i);
                    }
                    break;
                }
                case PuzzleKind.Echo:
                {
                    var shrine = Stand(0, -2.4f);
                    // The ear splits down the middle, and what listened hangs behind it.
                    float open = Go(.25f, 1.7f);
                    foreach (int s in new[] { 0, 1 })
                        Put(PuzzleMesh.Leaf, Matrix4x4.CreateRotationY((s == 0 ? 1 : -1) * 1.62f * open) * Matrix4x4.CreateTranslation((s == 0 ? -1 : 1) * Fittings.LeafWide, 0, Fittings.LeafAt) * shrine, s);
                    float ring = since < .6f ? 0 : since > 30 ? .02f * Sin(time * 1.3f) : .5f * Sin((since - .6f) * 4.4f) * Exp(-(since - .6f) * .28f);
                    if (open > .02f)
                    {
                        Put(PuzzleMesh.Bell, Matrix4x4.CreateRotationZ(ring) * Matrix4x4.CreateTranslation(0, Fittings.BellAt, -.2f) * shrine);
                        foreach (int s in new[] { -1, 1 }) Put(PuzzleMesh.Flame, Size(.3f, .3f * Go(.6f, .5f) + .001f, .3f) * Matrix4x4.CreateTranslation(s * .3f, .42f, -.2f) * shrine);
                    }
                    for (int i = 0; i < (live.Solved ? 9 : live.Step); i++) Put(PuzzleMesh.Knock, Size(1.9f, 1.9f, 1.4f) * Matrix4x4.CreateTranslation(Fittings.EarLamp(i)) * shrine);
                    break;
                }
                case PuzzleKind.Watchers:
                {
                    for (int i = 0; i < 3; i++)
                    {
                        Point q = Puzzles.Watcher(i);
                        bool cross = live.Timer > 0;
                        float look = live.Solved ? (i == 1 ? -PI / 2 : PI / 2) : Puzzles.Gaze(p, i, tick);
                        // Solved, they bow their heads one after another and their eyes go out.
                        float bow = Go(.1f + .2f * i, 1.5f);
                        Put(PuzzleMesh.Watcher, Matrix4x4.CreateRotationX(.62f * bow) * Matrix4x4.CreateTranslation(0, 0, .05f * bow) * Stand(q.X, q.Z, look, Fittings.NeckAt), live.Solved && since > .5f + .2f * i ? 2 : cross && !live.Solved ? 1 : 0);
                        if (live.Solved) continue;
                        // Two threads of light on the ground, and all between them is seen.
                        foreach (int s in new[] { -1, 1 })
                        {
                            var edge = Point.Forward(look + s * (Puzzles.GazeHalf + .02f));
                            Vector3? last = null;
                            for (float d = .75f; d <= Puzzles.GazeReach + .01f; d += (Puzzles.GazeReach - .75f) / 6)
                            {
                                Point at = q + edge * d + edge.Right * (s * .16f);
                                bool on = Abs(at.X) < 4.9f && at.Z < Puzzles.Ward && at.Z > Puzzles.Lee;
                                var here = new Vector3(at.X, Level(at.X, at.Z) + .07f, at.Z);
                                if (on && last is Vector3 from) Put(PuzzleMesh.Thread, Between(from, here, 1), cross ? 1 : 0);
                                last = on ? here : (Vector3?)null;
                            }
                        }
                    }
                    // The table of the altar parts, and the cold light goes down into it.
                    float part = Go(.3f, 1.6f);
                    foreach (int s in new[] { -1, 1 }) Put(PuzzleMesh.Lid, Matrix4x4.CreateRotationY(s < 0 ? PI : 0) * Matrix4x4.CreateTranslation(s * .3f * part, 0, 0) * Stand(0, -3.6f));
                    if (since < 2) Put(PuzzleMesh.Crystal, Stand(0, -3.6f, time * .5f, 1.12f - .75f * Go(.5f, 1.2f)));
                    break;
                }
            }
            if (p.Lamps.Length > 0 && live.Solved)
                for (int i = 0; i < Math.Min(p.Lamps.Length, (int)(rest * p.Lamps.Length + .5f)); i++)
                    to.Add((PuzzleMesh.Star, 0, Matrix4x4.CreateScale(.8f) * Matrix4x4.CreateTranslation(lamps[i])));
        }

        float StarLift(int i, float time) => since < 0 ? 0 : (1.75f + .12f * Sin(time * .8f + i)) * Go(.15f + .08f * i, 1.4f);
        Vector3 StarAt(int i, float time) { Point q = Puzzles.Star(p, i); return new Vector3(q.X, Level(q.X, q.Z) + 1.1f + StarLift(i, time), q.Z); }

        readonly List<Point> corners = new List<Point>();
        Vector3[] lamps = Array.Empty<Vector3>();

        // Stones that will show the way, dull until then.
        public Fittings Milestones(IIsland island)
        {
            lamps = new Vector3[p.Lamps.Length];
            var f = new Fittings();
            for (int i = 0; i < lamps.Length; i++)
            {
                float y = island.Sample(p.Lamps[i]).Y;
                lamps[i] = new Vector3(p.Lamps[i].X, y + .2f, p.Lamps[i].Z);
                f.Lay(Fittings.Milestone(), p.Lamps[i] - p.At, y - floor, i);
            }
            return f;
        }

        static Matrix4x4 M4(float x, float y) => Matrix4x4.CreateTranslation(x, y, 0);
        static Matrix4x4 Between(Vector3 a, Vector3 b, float wide)
        {
            Vector3 way = b - a, ahead = Vector3.Normalize(way), side = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, ahead)), up = Vector3.Cross(ahead, side);
            side *= wide; up *= wide;
            return new Matrix4x4(side.X, side.Y, side.Z, 0, up.X, up.Y, up.Z, 0, way.X, way.Y, way.Z, 0, a.X, a.Y, a.Z, 1);
        }
    }

    internal sealed partial class Fittings
    {
        const uint Lit = 0xffb64e, Cold = 0x9fd8ee, Gold = 0xd9a441, Ochre = 0xb0532c, Paint = 0x8e3b2a, Pool = 0x3f8fa0, Stream = 0x2a6a78, Whin = 0x504b46;
        // Warm, because a mason's grey with any green in it is taken for moss.
        const uint Dressed = 0xb59f7c, Footing = 0x8c7b62;
        // What a chisel has smoothed. Ordinary stone splits along its beds, and that breaks up a face.
        const byte Carved = Finishes.FiredClad;

        public static Fittings PuzzlePart(PuzzleMesh mesh, int kind)
        {
            var f = new Fittings();
            switch (mesh)
            {
                case PuzzleMesh.Wick: f.FloatingWick(); break;
                case PuzzleMesh.Oil: f.FuelSurface(); break;
                case PuzzleMesh.Flame: f.Coals(-Y * .06f, .30f, 13, true, 5); break; // what burns over them is air
                case PuzzleMesh.Beam:
                    f.Block(default, 2.62f, .11f, .12f, Bronze, Metal, .03f);
                    foreach (int s in Sides) f.Lump(new Vector3(s * 1.25f, 0, 0), new Vector3(.08f, .08f, .08f), Bright, Metal, 8, 6);
                    f.Rod(-Z * .1f, Z * .1f, .1f, .1f, Bright, Metal, 12);
                    f.Rod(Y * .05f, Y * .4f, .03f, .008f, Bright, Metal, 6); // the tongue shows how near it is
                    break;
                case PuzzleMesh.Pan:
                    for (int i = 0; i < 3; i++) { float a = i * 2 * PI / 3; f.Rod(default, new Vector3(Sin(a) * .5f, -1.28f, Cos(a) * .5f), .012f, .012f, Iron, Metal, 4); }
                    f.Rod(-Y * 1.36f, -Y * 1.28f, .3f, .54f, Bronze, Metal, 16);
                    f.Rod(-Y * 1.29f, -Y * 1.275f, .5f, .5f, 0x6b4a28, Metal, 16);
                    break;
                case PuzzleMesh.King: { var king = new Fittings(); king.Crowned(.62f); f.Add(king, -Y * 1.28f); break; }
                case PuzzleMesh.Stone:
                {
                    float size = .12f + .021f * kind;
                    f.Lump(Y * size * .8f, new Vector3(size * 1.15f, size * .85f, size), kind % 2 == 0 ? 0x8d877cu : 0x9b927cu, Matte, 9, 6, .16f, (ulong)kind);
                    // One bright notch for each measure of weight.
                    for (int i = 0; i < kind; i++)
                    {
                        float a = (i - (kind - 1) * .5f) * .34f, r = size * 1.1f;
                        f.Rod(new Vector3(Sin(a) * r, size * 1.15f, Cos(a) * r * .8f), new Vector3(Sin(a) * r * 1.04f, size * .62f, Cos(a) * r * .95f), .014f, .014f, Lit, Matte, 5);
                    }
                    break;
                }
                case PuzzleMesh.Water: f.Rod(-Y * .02f, default, 1.02f, 1.02f, Stream, Glass, 24); f.Finish(DistrictPanels.Rill); break;
                case PuzzleMesh.Float:
                    // A hollow float lifts a copper index above the parapet.
                    // Leave the centre free for the fixed, graduated spindle.
                    f.Band(.012f, .17f, .065f, Oxide, 14);
                    f.Band(FloatRise, .13f, .018f, 0x47a193, 14);
                    foreach (int side in Sides)
                        f.Rod(X * (.13f * side) + Y * .04f, X * (.13f * side) + Y * FloatRise, .011f, .009f, Brass, Metal, 6);
                    break;
                case PuzzleMesh.Valve:
                    f.Hoop(default, .21f, .024f, Ochre);
                    for (int i = 0; i < 3; i++) { float a = i * PI / 3; var d = new Vector3(Cos(a), Sin(a), 0) * .2f; f.Rod(-d, d, .014f, .014f, Ochre, Metal, 5); }
                    f.Rod(-Z * .1f, Z * .05f, .035f, .045f, Iron, Metal, 8);
                    break;
                case PuzzleMesh.Tile: f.Plate(.6f, Lit); break;
                case PuzzleMesh.Embers: f.Plate(.6f, 0xc2381a); break;
                case PuzzleMesh.Lever:
                    f.Rod(default, Y * .62f, .03f, .024f, Iron, Metal, 7);
                    f.Lump(Y * .66f, new Vector3(.06f, .07f, .06f), Ochre, Metal, 8, 6);
                    break;
                case PuzzleMesh.Lantern:
                    f.Block(Y * .74f, .3f, .06f, .26f, Oak, Wood);
                    f.Lamp(Y * .77f, 1.5f);
                    f.Block(new Vector3(0, .95f, .17f), .34f, .34f, .02f, Bronze, Metal, .005f);
                    break;
                case PuzzleMesh.Figure: f.Dancer(); break;
                case PuzzleMesh.Shadow: f.Outline(kind, 0x1d2024, Matte); break;
                case PuzzleMesh.Standing: f.Crowned(1.05f); f.Rod(new Vector3(0, .86f, .2f), new Vector3(0, .95f, .78f), .03f, .012f, Bright, Metal, 6); break;
                case PuzzleMesh.Drumskin:
                    f.Rod(Y * .78f, Y * .86f, .47f, .45f, 0xd9c49a, Weave, 18);
                    f.Rod(Y * .86f, Y * .868f, .16f, .16f, Paint, Weave, 12);
                    break;
                case PuzzleMesh.Pad: f.Rod(default, Y * .03f, .66f, .6f, Lit, Glass, 18); break;
                case PuzzleMesh.Mirror:
                    f.Rod(-Y * .3f, -Y * .24f, .1f, .06f, Bronze, Metal, 10);
                    f.Block(default, .78f, .56f, .05f, 0xb9cdd2, Metal, .015f);
                    foreach (int s in Sides) { f.Block(new Vector3(0, s * .29f, 0), .84f, .05f, .08f, Bronze, Metal); f.Block(new Vector3(s * .4f, 0, 0), .05f, .56f, .08f, Bronze, Metal); }
                    break;
                case PuzzleMesh.Ray: f.Block(Z * .5f, .05f, .05f, 1, 0xfff0b8, Glass, .012f); break;
                case PuzzleMesh.Eye: f.Lump(Z * .22f, new Vector3(.24f, .15f, .1f), kind == 0 ? Lit : 0xff3a1au, Glass, 12, 8); break;
                case PuzzleMesh.Straight: case PuzzleMesh.Bend: f.Channel(mesh == PuzzleMesh.Bend); break;
                case PuzzleMesh.WetStraight: f.Race(X * -.97f, X * .97f, .1f, kind); break;
                case PuzzleMesh.WetBend: f.Race(default, X * .97f, .1f, 1); f.Race(-Z * .14f, Z * .97f, .101f, 2); break;
                case PuzzleMesh.Collar:
                    f.Rod(-Y * .05f, Y * .05f, .27f, .27f, Lit, Metal, 16);
                    f.Rod(Y * .05f, Y * .08f, .27f, .2f, Bright, Metal, 16);
                    break;
                case PuzzleMesh.Glow: f.Lump(default, new Vector3(.13f, .16f, .13f), Lit, Glass, 10, 7); break;
                case PuzzleMesh.Bellows:
                    for (int i = 0; i < 4; i++)
                    {
                        f.Rod(Y * (.12f * i), Y * (.12f * i + .06f), .26f, .34f, 0x6b4028, Weave, 14);
                        f.Rod(Y * (.12f * i + .06f), Y * (.12f * i + .12f), .34f, .26f, 0x7c4b30, Weave, 14);
                    }
                    f.Block(Y * .51f, .74f, .06f, .5f, Oak, Wood);
                    f.Rod(new Vector3(-.3f, .56f, 0), new Vector3(.3f, .56f, 0), .03f, .03f, Ash, Wood, 7);
                    break;
                case PuzzleMesh.Star: f.Crystal(.17f, .3f, Lit, Glass); break;
                case PuzzleMesh.Hand:
                    f.Rod(-Y * .1f, Y * .5f, .03f, .012f, Paint, Metal, 6);
                    f.Rod(-Z * .03f, Z * .03f, .06f, .06f, Paint, Metal, 10);
                    break;
                case PuzzleMesh.Moon:
                {
                    // Dark, young, half and full: how much of the face is bright.
                    f.Rod(-Z * .02f, default, .27f, .27f, 0x23292e, Matte, 24);
                    float lit = kind switch { 0 => 0, 1 => .28f, 2 => .5f, _ => 1 };
                    for (int i = 0; i < 14 && lit > 0; i++)
                    {
                        float y0 = -.25f + .5f * i / 14, y1 = y0 + .5f / 14, w0 = Sqrt(Max(0, .0625f - y0 * y0)), w1 = Sqrt(Max(0, .0625f - y1 * y1));
                        float s = 1 - 2 * lit;
                        f.Face(new Vector3(w0 * s, y0, .012f), new Vector3(w0, y0, .012f), new Vector3(w1, y1, .012f), 0xf3ecd2, Matte, new Vector3(w1 * s, y1, .012f));
                    }
                    break;
                }
                case PuzzleMesh.Chain: f.PullChain(kind); break;
                case PuzzleMesh.Tongue: f.SoundingTongue(kind); break;
                case PuzzleMesh.Lids: f.Lids(); break;
                case PuzzleMesh.Watcher: f.Cowl(kind); break;
                case PuzzleMesh.Thread: f.Block(Z * .5f, .07f, .02f, 1.02f, kind == 0 ? Cold : 0xff5a30u, Glass, .004f); break;
                case PuzzleMesh.Crystal: f.Crystal(.13f, .34f, Cold, Glass); f.Rod(-Y * .09f, Y * .01f, .08f, .16f, Bronze, Metal, 12); break;
                case PuzzleMesh.Knock: f.Lump(default, new Vector3(.034f, .034f, .034f), Lit, Glass, 7, 5); break;
                case PuzzleMesh.Stele: f.Stele((PuzzleKind)kind); break;
                case PuzzleMesh.DrawLine:
                    // Through-bolt and crimp, then the exposed pull down
                    // into the shoe. Keep the buried end below full stroke.
                    f.Rod(Z * .13f, -Z * .04f, CrimpHead, .046f, Bronze, Metal, 8);
                    f.Rod(-Y * .14f, default, .035f, .046f, Oxide, Metal, 8);
                    f.Rod(-Y * (1.1f + BarDrop / 4), -Y * .14f, .019f, .019f, Rope, Wood, 6);
                    for (int i = 1; i <= 8; i++)
                    {
                        float h = -.23f * i;
                        f.Rod(Y * h, Y * (h + .032f), .026f, .026f, Rub, Metal, 6);
                    }
                    break;
                case PuzzleMesh.Leaf: f.EarLeaf(kind == 0 ? -1 : 1); break;
                case PuzzleMesh.Bell:
                {
                    // Hangs from its yoke, so that it swings about nothing.
                    f.Block(Y * .02f, .5f, .07f, .09f, Oak, Wood, .015f);
                    float[] wide = { .235f, .205f, .165f, .15f, .14f, .1f, .03f };
                    for (int i = 0; i + 1 < wide.Length; i++) f.Rod(Y * (-.56f + .085f * i), Y * (-.56f + .085f * (i + 1)), wide[i], wide[i + 1], i == 0 || i == 3 ? Bright : Gold, Metal, 20, i == 0, false);
                    // It glows where the sound goes round it.
                    foreach (float y in new[] { -.47f, -.3f }) f.Rod(Y * (y - .011f), Y * (y + .011f), y < -.4f ? .211f : .156f, y < -.4f ? .208f : .154f, Lit, Glass, 20, false, false);
                    f.Rod(-Y * .56f, -Y * .4f, .02f, .02f, Iron, Metal, 6);
                    f.Lump(-Y * .6f, new Vector3(.05f, .06f, .05f), Iron, Metal, 8, 6);
                    break;
                }
                case PuzzleMesh.Lid:
                    f.Masonry(new Vector3(.25f, .97f, 0), .5f, .13f, .78f, Dressed, .035f);
                    foreach (int s in Sides) f.Block(new Vector3(.25f, .97f, s * .392f), .4f, .035f, .012f, Gold, Metal, .003f);
                    break;
                case PuzzleMesh.Head: f.Add(GreatHead(kind), Vector3.Zero); break;
                case PuzzleMesh.Cap:
                {
                    // A belfry that was let down into its tower.
                    f.Masonry(Y * 2.98f, 1.4f, .18f, 1.14f, Footing, .06f);
                    f.Masonry(Y * 3.2f, 1, .3f, .8f, Dressed, .06f, .3f);
                    f.Lump(Y * 3.42f, new Vector3(.11f, .13f, .11f), Bronze, Metal, 10, 7);
                    foreach (int s in Sides) foreach (int e in Sides) f.Rod(new Vector3(s * .46f, 2.2f, e * .34f), new Vector3(s * .46f, 2.9f, e * .34f), .055f, .055f, Bronze, Metal, 8);
                    float[] wide = { .3f, .25f, .2f, .18f, .11f };
                    for (int i = 0; i + 1 < wide.Length; i++) f.Rod(Y * (2.38f + .1f * i), Y * (2.38f + .1f * (i + 1)), wide[i], wide[i + 1], i == 0 ? Bright : Brass, Metal, 18, i == 0, false);
                    f.Rod(Y * 2.76f, Y * 2.9f, .03f, .03f, Iron, Metal, 6);
                    foreach (int s in Sides) f.Lump(new Vector3(s * .34f, 2.42f, .26f), new Vector3(.05f, .07f, .05f), Lit, Glass, 8, 6);
                    break;
                }
                case PuzzleMesh.Riser:
                    f.Rod(default, Y * .4f, .31f, .31f, 0x9b8f78, Matte, 16);
                    for (int i = 0; i < 12; i++) { float a = i * PI / 6; f.Rod(new Vector3(Sin(a) * .31f, .05f, Cos(a) * .31f), new Vector3(Sin(a) * .31f, .38f, Cos(a) * .31f), .016f, .016f, Gold, Metal, 5); }
                    break;
            }
            if (mesh != PuzzleMesh.Flame) f.Finish(DistrictPanels.Glow);
            return f;
        }

        // ---------------------------------------------------------- helpers

        void Hoop(Vector3 at, float radius, float cord, uint color)
        {
            const int count = 18, sides = 5;
            Vector3 On(int i, int j)
            {
                float a = 2 * PI * i / count, b = 2 * PI * j / sides;
                return at + (X * Cos(a) + Y * Sin(a)) * (radius + cord * Cos(b)) + Z * (cord * Sin(b));
            }
            for (int i = 0; i < count; i++) for (int j = 0; j < sides; j++) Face(On(i, j), On(i + 1, j), On(i + 1, j + 1), color, Metal, On(i, j + 1));
        }

        // A sheet of light on a slab.
        void Plate(float half, uint color)
        {
            Face(new Vector3(-half, 0, half), new Vector3(half, 0, half), new Vector3(half, 0, -half), color, Glass, new Vector3(-half, 0, -half));
        }

        void Flat(Vector3 a, Vector3 b, float wide, float y, uint color, byte kind = Glass)
        {
            var side = Vector3.Normalize(Vector3.Cross(Y, b - a)) * (wide * .5f);
            Face(a - side + Y * y, b - side + Y * y, b + side + Y * y, color, kind, a + side + Y * y);
        }

        // What is lit without burning, and water. Glass is a flame until told otherwise.
        void Finish(byte panel, int first = 0)
        {
            for (int i = first; i < Vertices.Count; i++)
            {
                var v = Vertices[i];
                if (v.Material == Glass && (v.Detail & 60) == DistrictPanels.Flame)
                    Vertices[i] = new Vertex(v.Position, v.Normal, v.Color, v.Material, (byte)(panel | v.Detail & 3));
            }
        }

        // Water on its way, with the foam drawn out along it.
        void Race(Vector3 a, Vector3 b, float y, int seed)
        {
            Vector3 way = Vector3.Normalize(b - a), side = Vector3.Cross(Y, way);
            float far = (b - a).Length();
            int first = Vertices.Count;
            Flat(a, b, .28f, y, Stream);
            Finish(DistrictPanels.Rill, first);
            for (int i = 0; i < 5; i++)
            {
                float at = far * (i + Rules.Unit(31, (ulong)(seed * 8 + i))) / 5.6f, off = (Rules.Unit(32, (ulong)(seed * 8 + i)) - .5f) * .2f;
                Vector3 from = a + way * at + side * off;
                Flat(from, from + way * MathF.Min(.34f, far - at), .008f + .01f * (i % 2), y + .004f, 0xcfe0dc, Weave);
            }
        }

        void Crystal(float wide, float tall, uint color, byte kind)
        {
            Rod(default, Y * tall * .45f, wide * .2f, wide, color, kind, 6);
            Rod(Y * tall * .45f, Y * tall, wide, wide * .05f, color, kind, 6);
        }

        // An iron basket on a stem, cold until somebody earns the fire.
        public static Fittings Brazier()
        {
            var f = new Fittings();
            f.Masonry(Y * .04f, .7f, .2f, .7f, Footing, .06f);
            f.Rod(Y * .12f, Y * .62f, .07f, .05f, Iron, Metal, 8);
            f.Rod(Y * .6f, Y * .645f, .10f, .24f, Wrought, Metal, 12);
            f.Grate(default, .64f, .98f, .28f, .38f, 12);
            f.Coals(Y * .69f, .27f, 9, false, 2);
            for (int i = 0; i < 5; i++) { float a = i * 1.26f; var d = new Vector3(Sin(a), 0, Cos(a)) * .22f; f.Rod(Y * .72f - d, Y * (.86f + .02f * i) + d, .045f, .04f, i % 2 == 0 ? Cedar : Ash, Wood, 7); }
            return f;
        }

        public static Fittings Milestone()
        {
            var f = new Fittings();
            f.Lump(Y * .08f, new Vector3(.2f, .16f, .2f), Footing, Matte, 8, 5, .2f, 4);
            f.Lump(Y * .23f, new Vector3(.09f, .1f, .09f), 0x6d7f86, Metal, 6, 5);
            return f;
        }

        public static Fittings Paving(float radius, int count)
        {
            var f = new Fittings();
            for (int i = 0; i < count; i++) { float a = 2 * PI * i / count; f.Add(Flagstone(i % 3), new Vector3(Sin(a) * radius, .01f, Cos(a) * radius), a); }
            f.Rod(-Y * .2f, Y * .05f, radius * .62f, radius * .6f, Footing, Matte, 16);
            f.Symbol(3, Y * .055f, X, .01f, Paint);
            return f;
        }

        public static Fittings FloorSlab(float width, uint color, int nth)
        {
            var f = new Fittings();
            f.Masonry(-Y * .08f, width, .3f, width, color, .035f);
            return f;
        }

        // The slab that says how it works, and those that tell what it asks.
        public static Fittings Slab(Puzzle p, int arg)
        {
            var f = new Fittings();
            f.Masonry(Y * .1f, .8f, .24f, .5f, Footing, .05f);
            var face = new Fittings();
            if (arg == 0)
            {
                // Bronze cheeks guide the counterweight. The same bearing
                // caps are visible at the remote opening before it moves.
                if (p.Gift == PuzzleGift.Gate)
                {
                    foreach (int side in Sides)
                    {
                        float x = side * .39f;
                        f.Block(new Vector3(x, .55f, 0), .068f, .88f, .34f, Oxide, Metal, .012f);
                        f.Block(new Vector3(x, .59f, .17f), .036f, .72f, .014f, Rub, Metal);
                    }
                    f.Block(new Vector3(0, .34f, .193f), .84f, .16f, .09f, Iron, Metal, .018f);
                    f.BearingCap(p.Kind, new Vector3(0, .36f, .24f), .16f);
                }
                foreach (int s in Sides) f.Masonry(new Vector3(0, .24f, s * .19f), .86f, .1f, .12f, Dressed, .03f);
                foreach (int s in Sides) f.Lump(new Vector3(s * .4f, .24f, 0), new Vector3(.07f, .09f, .15f), Iron, Metal, 8, 6);
            }
            else if (p.Kind == PuzzleKind.Stars)
            {
                // The far side uppermost, the left of whoever comes in on the left.
                face.Masonry(Y * .78f, .86f, 1.24f, .16f, 0x39424a, .04f, .04f);
                for (int i = 0; i < 9; i++)
                {
                    bool on = (Puzzles.Constellation(p) & 1 << i) != 0;
                    var at = new Vector3((i % 3 - 1) * .24f, 1.14f - i / 3 * .28f, .08f);
                    face.Lump(at, on ? new Vector3(.055f, .055f, .03f) : new Vector3(.02f, .02f, .015f), on ? Gold : 0x6f7a80u, Metal, 8, 5);
                }
            }
            else if (p.Kind == PuzzleKind.Echo)
            {
                face.Masonry(Y * .66f, .8f, .98f, .16f, Dressed, .05f, .06f);
                face.Rod(new Vector3(0, 1.1f, -.07f), new Vector3(0, 1.1f, .08f), .37f, .37f, Dressed, Matte, 18);
                int count = p.Answer(0);
                for (int i = 0; i < count; i++)
                {
                    float x = (i - (count - 1) * .5f) * .115f;
                    face.Block(new Vector3(x, .62f, .08f), .05f, .2f, .02f, 0x4c4a42, Matte, .004f);
                    face.Lump(new Vector3(x, .77f, .08f), new Vector3(.032f, .036f, .02f), 0x4c4a42, Matte, 7, 5);
                }
            }
            else
            {
                face.Masonry(Y * .74f, .84f, 1.14f, .15f, 0xb0a88e, .04f, .04f);
                for (int i = 0; i < 4; i++) face.Block(new Vector3(.03f * (i % 2), 1.14f - i * .1f, .075f), .56f - .08f * (i % 3), .024f, .01f, 0x5c5a4e, Matte, .002f);
                face.Symbol(0, new Vector3(0, .52f, .07f), X, .26f, 0x2f6a78);
            }
            f.Add(face, new Vector3(0, .1f, .02f), 0, -.1f);
            f.Lump(new Vector3(-.38f, .05f, .16f), new Vector3(.13f, .09f, .12f), Moss, Matte, 7, 5, .3f, 5);
            return f;
        }

        internal const float PurchasePitch = .16f;
        const float CrimpHead = .056f;
        const float RearSeat = PurchasePitch * .5f + CrimpHead + .003f;
        static float LampRim(int size) => Bore(size) + .066f;
        static int LampBands(int size) => 4 - size;

        // Four bowls on one yoke. Set the die by capacity, independent
        // of the order in which the visitor will encounter the stems.
        void LampFace(bool back)
        {
            void Tile(float x, float y, float w, float h)
            {
                Block(new Vector3(x, y, .129f), w, h, .016f, Bronze, Metal, .005f);
                Block(new Vector3(x, y, .136f), w - .014f, h - .018f, .008f, 0x283531, Fired, .003f);
            }
            if (back)
            {
                // The rear is struck in two leaves, with the wide seat for
                // a pair of lines and a common sill below the through-bolts.
                const float edge = .283f;
                foreach (int side in Sides) Tile(side * (edge + RearSeat) / 2, .675f, edge - RearSeat, .56f);
                Tile(0, .458f, RearSeat * 2, .126f);
            }
            else Tile(0, .675f, .568f, .56f);
            LampSeal(new Vector3(0, .675f, .140f), 1, back);
        }

        // A low folded section, bedded in the face, with a highlight on
        // its arris. Carry the same die to the pin and both sides of the bar.
        void LampSeal(Vector3 at, float scale, bool back = false)
        {
            void Cast(float x, float y, float half, float top, float end, uint tone,
                      float high = .010f)
            {
                if (back && x != 0) { half *= .5f; end *= .5f; }
                Vector3 p = at + new Vector3(x, y, 0) * scale;
                Vector3 q = at + new Vector3(x, top, 0) * scale;
                Vector3 a = p - X * (half * scale), b = p + X * (half * scale);
                Vector3 c = q + X * (end * scale), d = q - X * (end * scale);
                Vector3 r = p + Z * (high * scale), s = q + Z * (high * scale);
                Face(a, r, s, tone, Metal, d);
                Face(r, b, c, tone, Metal, s);
                Face(a, b, r, tone, Metal);
                Face(d, s, c, tone, Metal);
            }

            // An amber slip in two facets turns back on itself. Only the
            // wick in the actual bowl throws light.
            void Flame(float x, int size)
            {
                float h = .204f * Puzzles.Burn(size) / Puzzles.Burn(0);
                float w = (back ? .021f : .042f) * Bore(size) / Bore(0);
                Vector3 Enamel(float u, float v, float depth = 0)
                    => at + new Vector3(x + w * u, .030f + h * v, depth) * scale;
                Vector3 a = Enamel(-.2f, 0), b = Enamel(0, 0, .005f), c = Enamel(.2f, 0);
                Face(a, c, b, Gold, Fired);
                void Lap(float level, float left, float fold, float right, float rise, uint tint)
                {
                    Vector3 d = Enamel(left, level), e = Enamel(fold, level, rise), f = Enamel(right, level);
                    Face(a, b, e, tint, Fired, d);
                    Face(b, c, f, 0xd7702c, Fired, e);
                    a = d; b = e; c = f;
                }
                Lap(.15f, -.78f, .09f, .81f, .009f, Wax);
                Lap(.33f, -.94f, .04f, .98f, .012f, Wax);
                Lap(.52f, -.82f, -.37f, .61f, .011f, Gold);
                Lap(.72f, -.91f, -.42f, .11f, .008f, Gold);
                Lap(.86f, -.65f, -.33f, -.12f, .005f, Gold);
                var tip = Enamel(.19f, 1);
                Face(a, b, tip, Gold, Fired);
                Face(b, c, tip, 0xd7702c, Fired);
            }

            Cast(0, -.231f, .234f, -.207f, .258f, Rub);
            for (int i = 0; i < 4; i++)
            {
                float x = .066f * (3 - 2 * i);
                if (back) x = x * .5f + (i < 2 ? 1 : -1) * (RearSeat + .007f);
                float rim = .060f * LampRim(i) / LampRim(0);
                Cast(x, -.209f, .015f, -.072f, .010f, Bright, .006f);
                for (int k = 0; k < LampBands(i); k++)
                {
                    float y = -.191f + .029f * k;
                    Cast(x, y, .031f, y + .016f, .029f, Wax, .011f);
                }
                Cast(x, -.074f, .015f, -.034f, rim * .82f, Rub);
                Cast(x, -.034f, rim * .82f, -.013f, rim * .92f, Bronze);
                Cast(x, -.013f, rim, .006f, rim, Wax, .012f);
                Cast(x, .006f, .007f, .031f, .006f, Rub, .005f);
                Flame(x, i);
            }
        }

        // Its lower half waits in the ground with a sign in gold, and lines of
        // light that nobody sees before the puzzle is solved.
        void Stele(PuzzleKind kind)
        {
            Masonry(Y * .58f, .7f, .86f, .26f, 0xa8a18b, .05f, .04f);
            Masonry(Y * 1.04f, .52f, .1f, .24f, 0x9b927c, .04f, .25f);
            if (kind == PuzzleKind.Lamps)
            {
                LampFace(false);
                var back = new Fittings();
                back.LampFace(true);
                Add(back, default(Vector3), PI);
            }
            else
                for (int i = 0; i < 6; i++)
                    Block(new Vector3(-.02f + .03f * (i % 3 - 1), .9f - i * .12f, .134f - i * .0006f),
                        .48f - .07f * (i % 3), .026f, .01f, 0x5c5a4e, Matte, .002f);
            Masonry(-Y * .52f, .66f, 1.34f, .24f, 0x9b8f78, .04f);
            Block(Y * .13f, .72f, .05f, .28f, Gold, Metal, .012f);
            if (kind == PuzzleKind.Lamps)
            {
                // The iron seat on the jamb is repeated here in flush inlay.
                // The whole mark must still pass the stone lip at 130 mm.
                Vector3 die = new Vector3(0, -.30f, .121f);
                Rod(die - Z * .002f, die, .25f, .207f, Bronze, Metal, 16, false, false);
                Rod(die - Z * .002f, die, .207f, .207f, Iron, Metal, 16, false);
                LampSeal(die, .25f * .68f / .28f);
            }
            else Emblem(kind, new Vector3(0, -.3f, .125f), .21f);
            foreach (int s in Sides) Block(new Vector3(s * .275f, -.36f, .121f), .028f, .82f, .012f, Lit, Glass, .003f);
            Block(new Vector3(0, -.74f, .121f), .52f, .028f, .012f, Lit, Glass, .003f);
        }

        // ------------------------------------------------------ one of each

        // Equal depth in every lamp. Match the area of the cylinder to its
        // burn time, allowing for the cork by treating it as a surface float.
        internal static float Bore(int size) => .287f * Sqrt(Puzzles.Burn(size) / (float)Puzzles.Burn(0));

        public static Fittings OilBowl(int size, float bottom)
        {
            var f = new Fittings();
            float r = Bore(size), rim = LampRim(size);
            f.Masonry(Y * ((bottom + .18f) / 2), .56f, .18f - bottom, .56f, Footing, .05f);
            f.Turned(default, 12, Dressed, Carved, (.19f,.16f), (.19f,.23f), (.135f,.26f), (.098f,.68f),
                (.146f,.716f), (.16f,.75f), (.16f,.78f), (.10f,.78f));
            f.Rod(Y * .755f, Y * .814f, .155f, .13f, Bronze, Metal, 12);
            f.Turned(default, 20, 0x426264, Fired, (0,.79f), (.118f,.80f), (r + .029f,.918f),
                (rim - .022f,1.009f), (rim,1.012f));
            // Rolled bronze lip around a vertical oil well. The dark lining is
            // gradually uncovered as oil is drawn into the flame.
            f.Turned(default, 20, Bright, Metal, (rim - .016f,1.004f), (rim,1.012f), (rim,1.039f),
                (rim - .009f,1.046f), (r + .009f,1.046f), (r,1.035f), (r,1.012f));
            f.Turned(default, 20, 0x392521, Fired, (r,1.012f), (r,Puzzles.OilBottom), (0,Puzzles.OilBottom));
            f.Hoop(Y * .916f, r + .028f, .009f, Bronze, Metal, 20);
            // The same count can be read from above, or across the court.
            int rings = LampBands(size);
            for (int i = 0; i < rings; i++)
            {
                float h = .324f + .092f * i;
                f.Band(h, .128f - .008f * i, .019f, Bright, 16);
                for (int j = 0; j < 4; j++)
                {
                    float a = j * PI / 2 + (i - (rings - 1) * .5f) * .16f;
                    var pin = new Vector3(Sin(a), 0, Cos(a)) * (r + .033f);
                    f.Rod(pin + Y * 1.043f, pin + Y * 1.052f, .022f, .020f, Soot, Fired, 8);
                    f.Rod(pin + Y * 1.051f, pin + Y * 1.057f, .013f, .011f, Wax, Fired, 8);
                }
            }
            return f;
        }

        void FloatingWick()
        {
            // Origin is the point from which fire and sound rise. The foot of
            // the cork comes to rest against the floor of an empty lamp.
            Vector3 cork = -Y * Puzzles.WickLift;
            Turned(cork, 12, Crumb, Wood, (0,0), (.065f,0), (.072f,.009f), (.072f,.019f), (.062f,.027f), (.024f,.027f));
            Turned(cork, 12, Gold, Metal, (.048f,.022f), (.048f,.034f), (.029f,.041f), (.022f,.059f), (.013f,.059f));
            Rod(cork + Y * .054f, Y * -.016f, .015f, .012f, Wax, Fired, 7);
            Rod(Y * -.018f, default, .013f, .011f, Soot, Fired, 7);
        }

        void FuelSurface()
        {
            // A very shallow meniscus catches light at the rim. The well and
            // cork hide the edges of this disc, even at the last drop.
            Turned(default, 20, 0x9a510f, Metal, (1,.006f), (.95f,.001f), (.83f,0), (.17f,0));
            Turned(default, 20, 0xd78012, Metal, (.17f,0), (0,.002f));
        }

        void Crowned(float tall)
        {
            var f = new Fittings();
            f.Rod(default, Y * .52f, .3f, .2f, 0xa8977a, Carved, 12);
            f.Rod(Y * .52f, Y * .72f, .21f, .25f, 0xb0a083, Carved, 12);
            f.Rod(Y * .72f, Y * .8f, .25f, .1f, 0xb0a083, Carved, 12);
            f.Lump(Y * .93f, new Vector3(.12f, .15f, .13f), 0xc0b192, Carved, 10, 8);
            f.Lump(new Vector3(0, .92f, .13f), new Vector3(.025f, .045f, .035f), 0xc0b192, Carved, 6, 5);
            f.Lump(new Vector3(0, .83f, .09f), new Vector3(.085f, .11f, .06f), 0x8b7d66, Carved, 8, 6);
            f.Rod(Y * 1.01f, Y * 1.08f, .135f, .15f, Gold, Metal, 12);
            for (int i = 0; i < 6; i++) { float a = i * PI / 3; f.Rod(new Vector3(Sin(a) * .14f, 1.07f, Cos(a) * .14f), new Vector3(Sin(a) * .16f, 1.18f, Cos(a) * .16f), .028f, .006f, Gold, Metal, 5); }
            foreach (int s in Sides) f.Rod(new Vector3(s * .22f, .68f, 0), new Vector3(s * .06f, .56f, .22f), .06f, .045f, 0xa8977a, Carved, 7);
            f.Block(new Vector3(0, .3f, .235f), .09f, .5f, .03f, Paint, Carved, .008f); // a stripe down his front
            Add(f, Matrix4x4.CreateScale(tall));
        }

        public static Fittings ScalePost()
        {
            var f = new Fittings();
            f.Masonry(Y * .1f, 1.1f, .3f, .9f, Footing, .06f);
            f.Masonry(Y * .5f, .42f, .6f, .42f, Dressed, .04f, .1f);
            f.Rod(Y * .8f, Y * 2.02f, .1f, .07f, Bronze, Metal, 10);
            f.Block(new Vector3(0, 2.3f, -.09f), .36f, .5f, .02f, Footing, Metal, .01f);
            for (int i = -3; i <= 3; i++) f.Rod(new Vector3(i * .045f, 2.48f, -.075f), new Vector3(i * .05f, i == 0 ? 2.58f : 2.53f, -.075f), .006f, .006f, i == 0 ? Gold : Dressed, Metal, 4);
            return f;
        }

        public const float CisternFloor = .16f, Hand = .058f, FloatRise = .96f;
        public static Fittings Cistern(int notch)
        {
            var f = new Fittings();
            const int sides = 18;
            const float wall = 1.02f;
            Vector3 On(int i, float r, float y) { float a = 2 * PI * i / sides; return new Vector3(Sin(a) * r, y, Cos(a) * r); }
            for (int i = 0; i < sides; i++)
            {
                f.Face(On(i, 1.3f, -.3f), On(i + 1, 1.3f, -.3f), On(i + 1, 1.24f, wall - .1f), i % 2 == 0 ? Dressed : 0x8f8775u, Matte, On(i, 1.24f, wall - .1f), DistrictPanels.Stone);
                f.Face(On(i, 1.28f, wall - .1f), On(i + 1, 1.28f, wall - .1f), On(i + 1, 1.28f, wall), Footing, Matte, On(i, 1.28f, wall));
                f.Face(On(i, 1.28f, wall), On(i + 1, 1.28f, wall), On(i + 1, 1.04f, wall), Footing, Matte, On(i, 1.04f, wall));
                f.Face(On(i + 1, 1.04f, .1f), On(i, 1.04f, .1f), On(i, 1.04f, wall), 0x5d5446, Matte, On(i + 1, 1.04f, wall));
            }
            f.Rod(Y * .05f, Y * .1f, 1.04f, 1.04f, 0x443d34, Matte, sides);
            // The staff in the middle. A ring for each hand, and the mark.
            float zero = CisternFloor + FloatRise, head = zero + Hand * Puzzles.BasinDepth + .08f;
            f.Rod(Y * .1f, Y * head, .05f, .045f, Dressed, Matte, 8);
            for (int i = 0; i <= Puzzles.BasinDepth; i++)
            {
                float h = zero + Hand * i, r = i == notch ? .092f : i % 3 == 0 ? .075f : .06f;
                float cut = i == notch ? .016f : .006f;
                f.Rod(Y * (h - cut), Y * (h + cut), r, r, i == notch ? Bright : 0x3a4144u, Metal, 12);
            }
            float mark = CisternFloor + Hand * notch;
            for (int i = 0; i < sides; i += 3) f.Block(On(i, 1.02f, mark), .12f, .035f, .12f, Bright, Metal, .01f);
            return f;
        }

        public static Fittings ValvePost(int pour)
        {
            var f = new Fittings();
            f.Masonry(Y * .06f, .56f, .24f, .5f, Footing, .05f);
            f.Masonry(Y * .5f, .34f, .72f, .3f, Dressed, .04f, .06f);
            f.Masonry(new Vector3(0, .98f, -.13f), .4f, .5f, .1f, Dressed, .03f);
            uint color = pour > 0 ? 0x2f7f9cu : Ochre;
            // Back the enamel with the same upright that holds the wheel.
            f.Masonry(new Vector3(0, 1.33f, -.175f), .235f, .26f, .09f, Footing, .017f);
            // An arrow in or out over as many notches as it moves.
            f.Rod(new Vector3(0, pour > 0 ? 1.44f : 1.3f, -.13f), new Vector3(0, pour > 0 ? 1.3f : 1.44f, -.13f), .09f, .005f, color, Metal, 4);
            int count = Math.Abs(pour);
            for (int i = 0; i < count; i++) f.Rod(new Vector3((i - (count - 1) * .5f) * .048f, .56f, .15f), new Vector3((i - (count - 1) * .5f) * .048f, .7f, .148f), .013f, .013f, color, Metal, 5);
            return f;
        }

        public static Fittings Pipe(Vector3 a, Vector3 b)
        {
            var f = new Fittings();
            f.Rod(a, b, .07f, .07f, Bronze, Metal, 9, false, false);
            Vector3 d = Vector3.Normalize(b - a) * .024f;
            f.Rod(b - d, b + d, .082f, .082f, Brass, Metal, 9);
            return f;
        }

        public static Fittings LeverPost()
        {
            var f = new Fittings();
            f.Masonry(Y * .06f, .5f, .24f, .5f, Footing, .05f);
            foreach (int s in Sides) f.Masonry(new Vector3(s * .11f, .46f, 0), .1f, .64f, .34f, Dressed, .02f, .05f);
            f.Rod(new Vector3(-.17f, .78f, 0), new Vector3(.17f, .78f, 0), .035f, .035f, Bronze, Metal, 8);
            return f;
        }

        // ------------------------------------------------- lamp and shadow

        public const float ScreenFoot = .46f;
        public static float Larger(float lamp) => .92f + .2f * lamp;
        public static float ScreenAt(Puzzle p, int figure) => p.Facts == 2 ? 0 : figure == 1 ? -.92f : .92f;

        public static Fittings LampRail()
        {
            var f = new Fittings();
            f.Block(new Vector3(0, .66f, .05f), .12f, .08f, 1.5f, Oak, Wood);
            foreach (int s in Sides) { f.Rod(new Vector3(0, -.1f, .05f + s * .6f), new Vector3(0, .64f, .05f + s * .6f), .05f, .04f, Oak, Wood, 7); f.Block(new Vector3(0, .05f, .05f + s * .6f), .4f, .1f, .14f, Footing, Matte, .03f); }
            for (int i = 0; i < 4; i++) f.Block(new Vector3(0, .705f, -.55f + .36f * i), .16f, .02f, .03f, Bright, Metal, .003f);
            return f;
        }

        public static Fittings Screen(Puzzle p)
        {
            var f = new Fittings();
            f.Masonry(Y * .14f, 4.1f, .5f, .62f, Footing, .06f);
            f.Masonry(Y * 1.46f, 3.9f, 2.3f, .38f, 0xd8cfb4, .03f);
            f.Masonry(Y * 2.7f, 4.1f, .2f, .56f, Footing, .06f);
            for (int i = 1; i < p.Facts; i++)
            {
                var drawn = new Fittings();
                drawn.Outline(p.Fact(i), Paint, Matte);
                float size = Larger(p.Fact(0));
                f.Add(drawn, Matrix4x4.CreateScale(size * 1.05f, size * 1.05f, 1) * Matrix4x4.CreateTranslation(ScreenAt(p, i), ScreenFoot - .02f, .2f));
            }
            return f;
        }

        public static Fittings Turntable()
        {
            var f = new Fittings();
            f.Masonry(Y * .06f, .74f, .3f, .74f, Footing, .06f);
            f.Rod(Y * .2f, Y * .34f, .3f, .3f, Bronze, Metal, 16);
            for (int i = 0; i < 8; i++) { float a = i * PI / 4; f.Lump(new Vector3(Sin(a) * .3f, .27f, Cos(a) * .3f), new Vector3(.03f, .03f, .03f), Bright, Metal, 6, 4); }
            return f;
        }

        // One arm holds a sickle high and the other a lantern low, a quarter
        // turn apart, so that every one of eight turns throws another shadow.
        void Dancer()
        {
            Rod(default, Y * .62f, .15f, .09f, 0x59483a, Wood, 9);
            Rod(Y * .62f, Y * .82f, .1f, .12f, 0x6d5846, Wood, 9);
            Lump(Y * .96f, new Vector3(.085f, .11f, .085f), 0x8b7257, Wood, 9, 7);
            Rod(Y * .78f, new Vector3(.42f, 1.06f, 0), .035f, .025f, 0x6d5846, Wood, 6);
            Rod(new Vector3(.42f, 1.06f, 0), new Vector3(.4f, 1.34f, 0), .03f, .008f, Bright, Metal, 6);
            Rod(Y * .76f, new Vector3(0, .56f, .38f), .035f, .025f, 0x6d5846, Wood, 6);
            Lump(new Vector3(0, .44f, .4f), new Vector3(.07f, .09f, .07f), Bronze, Metal, 8, 6);
        }

        // What the lamp makes of it from straight ahead.
        void Outline(int turn, uint color, byte kind)
        {
            float a = turn * PI / 4, high = Cos(a) * .42f, low = Sin(a) * .38f;
            void Quad(Vector3 p, Vector3 q, float wide, float thin)
            {
                var side = Vector3.Normalize(new Vector3(-(q - p).Y, (q - p).X, 0));
                Face(p - side * wide, p + side * wide, q + side * thin, color, kind, q - side * thin);
                Face(p + side * wide, p - side * wide, q - side * thin, color, kind, q + side * thin);
            }
            void Disc(Vector3 at, float r, float tall)
            {
                for (int i = 0; i < 12; i++) { float s = 2 * PI * i / 12, t = 2 * PI * (i + 1) / 12; Face(at, at + new Vector3(Cos(s) * r, Sin(s) * tall, 0), at + new Vector3(Cos(t) * r, Sin(t) * tall, 0), color, kind); }
            }
            Quad(default, Y * .62f, .15f, .09f); Quad(Y * .6f, Y * .84f, .1f, .12f);
            Disc(Y * .96f, .085f, .11f);
            Quad(Y * .78f, new Vector3(high, 1.06f, 0), .035f, .03f); Quad(new Vector3(high, 1.05f, 0), new Vector3(high * .95f, 1.34f, 0), .035f, .01f);
            Quad(Y * .76f, new Vector3(low, .56f, 0), .035f, .03f); Disc(new Vector3(low * 1.05f, .44f, 0), .07f, .09f);
        }

        // ------------------------------------------------------------ kings

        public static Fittings Plinth()
        {
            var f = new Fittings();
            f.Masonry(Y * .06f, .9f, .3f, .9f, Footing, .07f);
            f.Rod(Y * .2f, Y * .42f, .37f, .34f, Dressed, Matte, 16);
            f.Rod(Y * .3f, Y * .34f, .375f, .37f, Bronze, Metal, 16);
            return f;
        }

        public static Fittings Thread(bool tip)
        {
            var f = new Fittings();
            f.Block(new Vector3(0, .012f, .1f), .055f, .04f, .22f, Gold, Metal, .01f);
            if (tip) foreach (int s in Sides) f.Block(new Vector3(s * .07f, .014f, .12f), .05f, .04f, .16f, Gold, Metal, .01f);
            return f;
        }

        // ------------------------------------------------------------- drum

        public static Fittings DrumFrame()
        {
            var f = new Fittings();
            f.Masonry(Y * .02f, 1, .2f, 1, Footing, .1f);
            f.Rod(Y * .1f, Y * .44f, .38f, .48f, Heart, Wood, 18);
            f.Rod(Y * .44f, Y * .8f, .48f, .42f, Heart, Wood, 18);
            f.Rod(Y * .74f, Y * .8f, .47f, .47f, Iron, Metal, 18);
            f.Rod(Y * .14f, Y * .2f, .43f, .44f, Iron, Metal, 18);
            for (int i = 0; i < 12; i++) { float a = i * PI / 6, b = (i + .5f) * PI / 6; f.Rod(new Vector3(Sin(a) * .44f, .2f, Cos(a) * .44f), new Vector3(Sin(b) * .47f, .76f, Cos(b) * .47f), .011f, .011f, Rope, Weave, 4); }
            return f;
        }

        public static Fittings PadStone()
        {
            var f = new Fittings();
            f.Rod(-Y * .25f, Y * .04f, .74f, .72f, Whin, Matte, 18);
            f.Rod(Y * .04f, Y * .048f, .66f, .66f, 0x5f686b, Matte, 18);
            return f;
        }

        // ----------------------------------------------------------- light

        public static Fittings MirrorPost()
        {
            var f = new Fittings();
            f.Masonry(Y * .05f, .56f, .24f, .56f, Footing, .06f);
            f.Rod(Y * .15f, Y * 1, .13f, .09f, Dressed, Matte, 10);
            f.Rod(Y * .96f, Y * 1.02f, .16f, .16f, Bronze, Metal, 14);
            return f;
        }

        // Where the light comes from, the golden eye and the black one.
        public static Fittings LightPost(int kind)
        {
            var f = new Fittings();
            f.Masonry(Y * .05f, .7f, .26f, .7f, Footing, .06f);
            f.Masonry(Y * .56f, .44f, .8f, .44f, kind == 2 ? Whin : Dressed, .04f, .08f);
            if (kind == 0)
            {
                f.Masonry(Y * 1.02f, .54f, .12f, .54f, Footing, .04f);
                foreach (int s in Sides) f.Masonry(new Vector3(s * .22f, 1.3f, 0), .1f, .44f, .46f, Dressed, .02f);
                f.Masonry(Y * 1.58f, .62f, .12f, .56f, Footing, .05f);
                f.Rod(new Vector3(0, 1.3f, -.08f), new Vector3(0, 1.3f, .2f), .12f, .16f, 0xfff0b8, Glass, 12);
                f.Finish(DistrictPanels.Glow);
                return f;
            }
            uint stone = kind == 1 ? Gold : Whin;
            byte make = kind == 1 ? Metal : Matte;
            f.Masonry(Y * 1.3f, .62f, .62f, .26f, stone, .08f);
            f.Lump(new Vector3(0, 1.3f, .14f), new Vector3(.27f, .17f, .06f), kind == 1 ? 0xf2e3b4u : 0x15181au, Matte, 14, 8);
            f.Lump(new Vector3(0, 1.3f, .19f), new Vector3(.08f, .09f, .03f), kind == 1 ? 0x7a4d17u : 0x4a1a12u, Metal, 10, 6);
            f.Masonry(new Vector3(0, 1.66f, 0), .72f, .1f, .34f, stone == Gold ? Brass : Footing, .03f);
            _ = make;
            return f;
        }

        // ----------------------------------------------------------- water

        void Channel(bool bend)
        {
            // A round slab in low relief: two banks, and the cut between.
            Rod(-Y * .24f, Y * .05f, .95f, .94f, Footing, Matte, 24);
            const float bank = .13f, half = .14f;
            void Curb(Vector3 a, Vector3 b)
            {
                Vector3 mid = (a + b) * .5f, d = b - a;
                if (Abs(d.X) > Abs(d.Z)) Block(mid + Y * (.05f + bank * .5f), Abs(d.X), bank, .14f, Dressed, Matte, .03f);
                else Block(mid + Y * (.05f + bank * .5f), .14f, bank, Abs(d.Z), Dressed, Matte, .03f);
            }
            if (!bend) { foreach (int s in Sides) Curb(new Vector3(-.88f, 0, s * (half + .07f)), new Vector3(.88f, 0, s * (half + .07f))); return; }
            Curb(new Vector3(-half - .14f, 0, -half - .07f), new Vector3(.88f, 0, -half - .07f));
            Curb(new Vector3(-half - .07f, 0, -half), new Vector3(-half - .07f, 0, .88f));
            Curb(new Vector3(half, 0, half + .07f), new Vector3(.88f, 0, half + .07f));
            Curb(new Vector3(half + .07f, 0, half + .14f), new Vector3(half + .07f, 0, .88f));
        }

        public static Fittings Gutter()
        {
            var f = new Fittings();
            f.Masonry(-Y * .09f, .62f, .28f, .72f, Footing, .03f);
            foreach (int s in Sides) f.Block(new Vector3(s * .21f, .11f, 0), .14f, .13f, .72f, Dressed, Matte, .03f);
            return f;
        }

        public static Fittings Spout()
        {
            var f = new Fittings();
            f.Masonry(Y * .5f, .84f, 1.2f, .5f, Dressed, .05f, .06f);
            f.Masonry(Y * 1.16f, .96f, .14f, .6f, Footing, .05f);
            // A lion, more or less.
            f.Lump(new Vector3(0, .74f, .24f), new Vector3(.27f, .28f, .12f), Brass, Metal, 12, 8, .12f, 3);
            f.Lump(new Vector3(0, .7f, .36f), new Vector3(.13f, .11f, .12f), Bronze, Metal, 9, 7);
            foreach (int s in Sides) { f.Lump(new Vector3(s * .1f, .82f, .35f), new Vector3(.03f, .03f, .02f), Char, Matte, 6, 5); f.Lump(new Vector3(s * .19f, .97f, .25f), new Vector3(.06f, .07f, .04f), Brass, Metal, 7, 5); }
            f.Rod(new Vector3(0, .62f, .44f), new Vector3(0, .16f, .62f), .035f, .06f, Pool, Glass, 7);
            f.Finish(DistrictPanels.Rill);
            return f;
        }

        public static Fittings Font()
        {
            var f = new Fittings();
            f.Masonry(Y * .1f, .8f, .34f, .8f, Footing, .08f);
            f.Rod(Y * .26f, Y * .5f, .22f, .46f, Gold, Metal, 18);
            f.Rod(Y * .5f, Y * .54f, .46f, .47f, Bright, Metal, 18, true, false);
            f.Rod(Y * .44f, Y * .46f, .4f, .4f, 0x3f3a32, Matte, 18);
            return f;
        }

        // ------------------------------------------------------------ song

        public static float CollarAt(float note) => .72f + .27f * note;

        public static Fittings OrganPipe(int nth)
        {
            var f = new Fittings();
            f.Masonry(Y * .1f, .66f, .36f, .6f, Footing, .05f);
            float tall = 2.35f - .13f * nth;
            f.Rod(Y * .28f, Y * .5f, .06f, .2f, Bronze, Metal, 14);
            f.Rod(Y * .5f, Y * tall, .2f, .19f, Brass, Metal, 14);
            f.Rod(Y * (tall - .02f), Y * (tall + .05f), .22f, .22f, Bright, Metal, 14, true, false);
            f.Rod(Y * (tall + .02f), Y * (tall + .03f), .17f, .17f, Char, Matte, 14);
            f.Block(new Vector3(0, .6f, .185f), .16f, .05f, .04f, Char, Matte, .004f);
            for (int i = 0; i < Puzzles.Notes; i++) f.Block(new Vector3(.24f, CollarAt(i), 0), .1f, .018f, .03f, Dressed, Metal, .003f);
            return f;
        }

        // The same five marks as on the pipes, so that the song can be read as well as heard.
        public static Fittings TuningFork()
        {
            var f = new Fittings();
            f.Masonry(Y * .1f, .7f, .36f, .6f, Footing, .05f);
            f.Rod(Y * .28f, Y * .56f, .05f, .05f, 0xb7c4c8, Metal, 8);
            f.Block(Y * .58f, .3f, .06f, .06f, 0xb7c4c8, Metal, .015f);
            foreach (int s in Sides) f.Block(new Vector3(s * .13f, 1.24f, 0), .045f, 1.3f, .06f, 0xb7c4c8, Metal, .012f);
            for (int i = 0; i < Puzzles.Notes; i++) f.Block(new Vector3(.2f, CollarAt(i), 0), .1f, .018f, .03f, Dressed, Metal, .003f);
            return f;
        }

        public static Fittings BellowsBed()
        {
            var f = new Fittings();
            f.Masonry(Y * .08f, .92f, .34f, .72f, Footing, .06f);
            f.Block(Y * .28f, .8f, .06f, .56f, Oak, Wood);
            return f;
        }

        // ----------------------------------------------------------- stars

        public static Fittings StarStump(int nth)
        {
            var f = new Fittings();
            f.Lump(Y * .1f, new Vector3(.32f, .22f, .3f), Whin, Matte, 9, 6, .2f, (ulong)nth);
            f.Rod(Y * .2f, Y * .86f, .15f, .11f, 0x5a646a, Matte, 7);
            f.Rod(Y * .86f, Y * .93f, .17f, .17f, Footing, Matte, 7);
            f.Crystal(.12f, .2f, 0x55666f, Metal);
            var tip = new Fittings();
            tip.Crystal(.13f, .22f, 0x66808c, Metal);
            f.Add(tip, Y * .94f);
            return f;
        }

        // ----------------------------------------------------------- clock

        public const float DialAt = 2.3f, MoonAt = 1.28f;
        public static Fittings ClockTower()
        {
            var f = new Fittings();
            f.Masonry(Y * .14f, 1.44f, .5f, 1.2f, Footing, .08f);
            f.Masonry(Y * 1.6f, 1.2f, 2.6f, .96f, Dressed, .05f, .05f);
            f.Rod(new Vector3(0, DialAt, .44f), new Vector3(0, DialAt, .5f), .52f, .52f, 0xe6dcc0, Matte, 24);
            f.Rod(new Vector3(0, DialAt, .43f), new Vector3(0, DialAt, .52f), .56f, .55f, Bronze, Metal, 24, false, false);
            // As many strokes as the bell gives, longer at the quarters.
            for (int i = 0; i < 12; i++)
            {
                float a = i * PI / 6;
                var d = new Vector3(-Sin(a), Cos(a), 0);
                f.Rod(new Vector3(0, DialAt, .505f) + d * (i % 3 == 0 ? .37f : .42f), new Vector3(0, DialAt, .505f) + d * .49f, i == 0 ? .026f : .013f, i == 0 ? .026f : .013f, Char, Matte, 5);
            }
            f.Rod(new Vector3(0, MoonAt, .46f), new Vector3(0, MoonAt, .53f), .33f, .31f, Bronze, Metal, 20);
            return f;
        }

        public static Fittings WheelPost()
        {
            var f = new Fittings();
            f.Masonry(Y * .06f, .54f, .24f, .5f, Footing, .05f);
            f.Masonry(Y * .56f, .32f, .84f, .28f, Dressed, .04f, .06f);
            f.Masonry(new Vector3(0, .98f, -.12f), .36f, .42f, .1f, Footing, .03f);
            return f;
        }

        // ----------------------------------------------------------- heads

        // A covered rise over the pull takes the upturned links. The return
        // runs above headroom and drops down the turning stone's hollow axis.
        public static Fittings HeadStand(in PuzzleStage.HeadRig rig)
        {
            var f = new Fittings();
            Vector3 a = rig.Pull, b = rig.Stone;
            float foot = b.Y - rig.Sill;
            f.Masonry(b + Y * ((.33f - foot) / 2), .86f, .33f + foot, .82f, Footing, .105f);
            f.Rod(b + Y * .29f, b + Y * .5f, .46f, .4f, Dressed, Matte, 14);
            f.Rod(b + Y * .5f, b + Y * .57f, .43f, .43f, Bronze, Metal, 14);
            f.Masonry(a - Z * .028f, .292f, .32f, .344f, Footing, .06f);
            var post = a - Z * .154f;
            Vector3 front = new Vector3(a.X, rig.Axle, a.Z - .105f);
            Vector3 back = new Vector3(b.X, rig.Axle, b.Z + .105f);
            f.Rod(post, front - Z * .049f, .065f, .049f, Oak, Wood, 9);
            f.Rod(a + Y * 1.985f, a + Y * 2.304f, .096f, .103f, Bronze, Metal, 10);
            f.Rod(a + Y * 1.98f, a + Y * 2.008f, .106f, .106f, Bright, Metal, 10);
            f.Rod(a + Y * 2.08f, post + Y * 2.08f, .054f, .054f, Iron, Metal, 8);
            f.Rod(a + Y * 2.29f, front + Z * .105f, .021f, .021f, Iron, Metal, 7);
            f.Rod(b + Y * 1.51f, back - Z * .105f, .044f, .044f, Bronze, Metal, 10);
            f.Block((front + back) * .5f - Y * .063f, .142f, .139f, front.Z - back.Z + .05f, Oak, Wood);
            f.Rod(front + Y * .105f, back + Y * .105f, .014f, .014f, Iron, Metal, 6);
            foreach (var at in new[] { front, back })
            {
                f.Rod(at - X * .072f, at + X * .072f, .111f, .111f, Bronze, Metal, 12);
                f.Rod(at - X * .096f, at + X * .096f, .034f, .034f, Bright, Metal, 8);
            }
            return f;
        }

        // The same cast impression on both sides of a chain and on its head.
        void Seal(int who, Vector3 at)
        {
            uint enamel = who == 0 ? 0x812f20u : who == 1 ? 0x20514cu : 0x313a63u;
            Rod(at - Z * .038f, at + Z * .014f, .109f, .125f, Gold, Metal, 12);
            Rod(at + Z * .014f, at + Z * .021f, .105f, .105f, enamel, Metal, 12);
            Vector3 o = at + Z * .029f;
            void Line(float x, float y, float u, float v, float w = .013f) =>
                Rod(o + X * x + Y * y, o + X * u + Y * v, w, w, Bright, Metal, 5);
            if (who == 0)
            {
                Line(-.057f, -.039f, .057f, -.039f);
                Line(-.059f, -.01f, .059f, -.01f);
                for (int i = -1; i <= 1; i++) Line(i * .045f, -.034f, i * .068f, i == 0 ? .071f : .044f);
            }
            else if (who == 1)
            {
                foreach (int s in Sides)
                {
                    Line(0, .044f, s * .071f, .022f);
                    Line(s * .061f, .004f, s * .034f, -.051f);
                }
                Line(0, .021f, 0, -.078f);
            }
            else
            {
                foreach (int s in Sides)
                {
                    Line(0, .076f, s * .055f, .022f);
                    Line(s * .055f, .022f, s * .069f, -.056f);
                }
                Line(-.034f, -.011f, .034f, -.011f);
            }
        }

        void PullChain(int who)
        {
            float y = Puzzles.Grip;
            Hoop(Y * y, .105f, .018f, Bright);
            Block(Y * (y + .234f), .138f, .307f, .042f, Iron, Metal);
            Vector3 at = Y * (y + .237f);
            Seal(who, at + Z * .026f);
            var reverse = new Fittings();
            reverse.Seal(who, at + Z * .026f);
            Add(reverse, default(Vector3), PI);
            // A 47 mm radius ring of 8 mm iron has 78 mm of pitch under
            // tension. Neighbouring rings alternate planes. Keep the top
            // inside the guide even at the full 260 mm pull.
            var link = new Fittings();
            link.Hoop(default, .047f, .008f, Iron, Metal, 10, 5);
            for (int i = 0; i < 11; ++i)
                Add(link, Matrix4x4.CreateRotationX(PI / 2) * Matrix4x4.CreateRotationY((i & 1) * PI / 2) *
                    Matrix4x4.CreateTranslation(Y * (y + .397f + .078f * i)));
        }

        internal static Vector3 Hinge(int who) => new Vector3(0, Puzzles.Mouth,
            Puzzles.Lip(who));

        void Faceplate(int who)
        {
            var pivot = Hinge(who);
            Block(pivot - Z * .092f - Y * .066f, .246f, .168f, .156f, Soot, Carved, .041f);
            foreach (int s in Sides)
                Rod(pivot + X * (.119f * s) - Y * .021f, pivot + X * (.108f * s) - Y * .145f - Z * .021f,
                    .018f, .011f, Bronze, Metal, 7);
            Rod(pivot - X * .136f, pivot + X * .136f, .024f, .024f, Gold, Metal, 8);
            Seal(who, new Vector3(0, 1.625f, .469f));
        }

        // Shorter free lengths sound higher. Pin the top edge to the axle.
        void SoundingTongue(int who)
        {
            float length = .153f - .024f * who;
            Block(Z * .012f - Y * (length / 2), .173f, length, .025f, Gold, Metal);
            Vector3 lip = Z * .017f - Y * length;
            Rod(lip - X * .098f, lip + X * .098f, .015f, .015f, Bright, Metal, 7);
        }

        // The lids slide in the cheeks of the casting. Both travel with
        // the same tongue so a speaker is visible above a visitor's hand.
        const float EyeAngle = .475f;
        static Vector3 EyeSeat(int side) => new Vector3(side * Sin(EyeAngle) * .442f, 1.344f, Cos(EyeAngle) * .442f);

        void Lids()
        {
            var lid = new Fittings();
            lid.Block(new Vector3(0, .036f, .073f), .202f, .092f, .015f, Bronze, Metal);
            lid.Rod(new Vector3(-.114f, -.009f, .072f), new Vector3(.114f, -.009f, .072f),
                .013f, .013f, Bright, Metal, 7);
            foreach (int s in Sides) Add(lid, EyeSeat(s), s * EyeAngle);
        }

        void EyeHousing(int side, uint stone)
        {
            var lid = new Fittings();
            lid.Lump(default, new Vector3(.145f, .073f, .046f), Soot, Carved, 12, 6);
            lid.Rod(Z * .021f, Z * .053f, .056f, .044f, 0xbd8439, Carved, 12);
            lid.Rod(Z * .049f, Z * .058f, .026f, .023f, Soot, Carved, 10);
            foreach (int end in Sides)
            {
                var guide = new Vector3(end * .113f, 0, .072f);
                lid.Rod(guide - Y * .025f, guide + Y * .114f, .014f, .014f, Bronze, Metal, 7);
                lid.Rod(guide - Y * .021f, -Y * .071f + Z * .029f, .025f, .021f, stone, Carved, 7);
                lid.Rod(guide - Y * .014f, guide - Y * .014f - Z * .09f, .023f, .023f, Iron, Metal, 7);
            }
            // The brow is also the pocket into which the shutter rises.
            lid.Block(new Vector3(0, .117f, .028f), .278f, .10f, .139f, stone, Carved, .031f);
            lid.Rod(new Vector3(-.125f, .064f, .082f), new Vector3(.125f, .064f, .082f),
                .012f, .012f, Gold, Metal, 7);
            Add(lid, EyeSeat(side), side * EyeAngle);
        }

        public static Fittings GreatHead(int who)
        {
            var f = new Fittings();
            f.Rod(Y * .34f, Y * .66f, .29f, .29f, Bronze, Metal, 12);
            f.Rod(Y * .56f, Y * .8f, .36f, .3f, 0x8f8571, Carved, 14);
            uint stone = who == 0 ? 0xbb9b6du : who == 1 ? 0x8d8570u : 0x364341u;
            f.Turned(default, 16, stone, Carved,
                (.26f,.61f), (.34f,.72f), (.425f,.99f), (.471f,1.25f), (.432f,1.54f),
                (.384f,1.69f), (.246f,1.81f), (.11f,1.85f), (0,1.85f));
            f.Rod(new Vector3(0, 1.118f, .472f), new Vector3(0, 1.526f, .414f), .089f, .053f, stone, Carved, 6);
            foreach (int side in Sides)
            {
                f.EyeHousing(side, stone);
                Vector3 temple = new Vector3(side * .341f, 1.25f, .306f);
                Vector3 cheek = new Vector3(side * .26f, 1.095f, .35f);
                Vector3 chin = new Vector3(side * .17f, .857f, .339f);
                f.Rod(temple, cheek, .04f, .045f, stone, Carved, 8);
                f.Rod(cheek, chin, .045f, .035f, stone, Carved, 8);
                f.Rod(temple + Z * .041f, cheek + Z * .046f, .011f, .013f, Bronze, Metal, 7);
                f.Rod(cheek + Z * .046f, chin + Z * .033f, .013f, .01f, Bronze, Metal, 7);
            }
            f.Rod(Y * 1.53f, Y * 1.708f, .472f, .452f, who == 0 ? Gold : Bronze, Metal, 16);
            foreach (float h in new[] { 1.532f, 1.70f })
                f.Rod(Y * h, Y * (h + .022f), .479f, .479f, Bright, Metal, 16);
            f.Faceplate(who);
            if (who == 0)
            {
                for (int i = 0; i < 8; i++)
                {
                    float a = i * PI / 4;
                    Vector3 ray = X * Sin(a) + Z * Cos(a);
                    f.Rod(Y * 1.695f + ray * .422f, Y * (i % 2 == 0 ? 2.034f : 1.94f) + ray * .468f,
                        .075f, .014f, Gold, Metal, 6);
                    if (i != 0) f.Rod(Y * 1.615f + ray * .421f, Y * 1.615f + ray * .477f, .048f, .036f, Paint, Carved, 6);
                }
            }
            else if (who == 1)
            {
                foreach (int s in Sides)
                    f.Rod(new Vector3(0, 1.11f, .47f), new Vector3(s * .29f, 1.016f, .34f), .043f, .074f, 0x675740, Carved, 8);
                for (int i = -4; i <= 4; i++)
                {
                    float a = i * .241f;
                    Vector3 ray = X * Sin(a) + Z * Cos(a);
                    f.Rod(ray * .394f + Y * .97f, ray * .319f + Y * (.493f + .039f * Abs(i)),
                        .072f, .052f, i % 2 == 0 ? 0x62503du : 0x837056u, Carved, 7);
                }
            }
            else
            {
                // Keep the folds of the veil outside the eyes and tongue.
                const uint cloth = 0x414d70;
                f.Turned(-Z * .086f, 14, cloth, Carved, (.46f,.61f), (.49f,.77f), (.486f,1.41f),
                    (.476f,1.71f), (.345f,1.848f), (.118f,1.956f), (0,1.956f));
                foreach (int s in Sides)
                    for (int i = 0; i < 3; i++)
                    {
                        Vector3 a = new Vector3(s * (.29f + .067f * i), 1.62f, .312f - i * .09f);
                        Vector3 b = new Vector3(s * (.397f + i * .03f), 1.242f, .239f - i * .091f);
                        Vector3 c = new Vector3(s * (.211f + i * .09f), .631f, .343f - i * .042f);
                        uint shade = i == 0 ? 0x69658au : cloth;
                        f.Rod(a, b, .084f, .06f, shade, Carved, 8);
                        f.Rod(b, c, .06f, .095f, shade, Carved, 8);
                        if (i == 0) f.Rod(b + Z * .05f, c + Z * .083f, .015f, .023f, Gold, Metal, 7);
                    }
            }
            return f;
        }

        // ------------------------------------------------------------- ear

        // A shrine a little taller than its gate is wide. The ear is carved
        // over both leaves of its door, and nine cups wait round it for light.
        public const float LeafWide = .49f, LeafAt = .3f, BellAt = 1.86f;

        public static Vector3 EarLamp(int i)
        {
            // Up the left jamb, over the lintel and down the right one.
            if (i < 3) return new Vector3(-.67f, .95f + .56f * i, .55f);
            if (i > 5) return new Vector3(.67f, .95f + .56f * (8 - i), .55f);
            return new Vector3(-.38f + .38f * (i - 3), 2.45f, .6f);
        }

        public static Fittings EarShrine()
        {
            var f = new Fittings();
            f.Masonry(Y * .06f, 1.94f, .34f, 1.36f, Footing, .08f);
            f.Masonry(Y * .29f, 1.76f, .14f, 1.2f, Dressed, .05f);
            // Two jambs of five courses each. No two stones are quite alike.
            for (int side = 0; side < 2; side++)
            for (int i = 0; i < 5; i++)
            {
                float s = side == 0 ? -1 : 1, off = (Rules.Unit(61, (ulong)(side * 9 + i)) - .5f) * .035f, tall = i % 2 == 0 ? .42f : .34f, at = .36f + (i / 2) * .76f + (i % 2 == 0 ? .21f : .59f);
                f.Masonry(new Vector3(s * (.67f + off), at, off), .34f, tall - .012f, 1.02f + off, i % 2 == 0 ? 0xa39173u : 0x978769u, .03f);
            }
            f.Masonry(new Vector3(0, 1.33f, -.44f), 1.1f, 1.98f, .2f, 0x6f6452, .02f);
            f.Masonry(new Vector3(0, 2.45f, .01f), 1.86f, .28f, 1.16f, Dressed, .05f);
            f.Masonry(new Vector3(0, 2.66f, .01f), 2.02f, .14f, 1.3f, Footing, .05f);
            f.Masonry(new Vector3(0, 2.86f, 0), 1.6f, .27f, 1.04f, Dressed, .06f, .16f);
            f.Masonry(new Vector3(0, 3.08f, 0), 1.02f, .2f, .84f, 0x978769, .06f, .3f);
            f.Lump(Y * 3.24f, new Vector3(.15f, .13f, .15f), Bronze, Metal, 10, 7);
            // Rings of a sound that spreads, over the door.
            for (int k = 0; k < 3; k++)
            for (int i = 0; i < 8; i++)
            {
                float r = .07f + .075f * k, a = -1.25f + i * .3125f, b = a + .3125f;
                f.Rod(new Vector3(Sin(a) * r, 2.76f + Cos(a) * r * .8f, .505f), new Vector3(Sin(b) * r, 2.76f + Cos(b) * r * .8f, .505f), .014f, .014f, Gold, Metal, 5);
            }
            for (int i = 0; i < 9; i++) { var at = EarLamp(i); f.Rod(at - Z * .05f, at + Z * .005f, .045f, .075f, Bronze, Metal, 10); f.Rod(at + Z * .004f, at + Z * .008f, .055f, .055f, Char, Matte, 10); }
            // Behind the door: where the bell hangs, and a sill for two flames.
            f.Rod(new Vector3(-.52f, BellAt + .06f, -.2f), new Vector3(.52f, BellAt + .06f, -.2f), .035f, .035f, Iron, Metal, 8);
            foreach (int s in Sides) f.Rod(new Vector3(s * .3f, .36f, -.2f), new Vector3(s * .3f, .43f, -.2f), .06f, .1f, Bronze, Metal, 12);
            f.Lump(new Vector3(-.82f, .22f, .5f), new Vector3(.2f, .12f, .16f), Moss, Matte, 8, 5, .3f, 5);
            f.Lump(new Vector3(.6f, 2.74f, .5f), new Vector3(.2f, .05f, .1f), Moss, Matte, 8, 5, .3f, 6);
            return f;
        }

        // Half of the door with its half of the ear, from the hinge inwards.
        void EarLeaf(int side)
        {
            float mid = -side * LeafWide;              // where the two meet, seen from this hinge
            Masonry(new Vector3(mid * .5f, 1.33f, 0), LeafWide - .012f, 1.92f, .13f, 0x8a7c65, .02f);
            foreach (float y in new[] { .62f, 2.04f }) { Block(new Vector3(mid * .42f, y, .075f), LeafWide * .8f, .07f, .035f, 0x6b7478, Metal, .01f); foreach (float x in new[] { .12f, .42f, .72f }) Lump(new Vector3(mid * x, y, .095f), new Vector3(.02f, .02f, .014f), 0x8b9498, Metal, 7, 5); }
            // Helix, fold and the two hooks, each a line of places across the whole door.
            Ear(new[] { .08f, .74f, .2f, .84f, .26f, 1, .23f, 1.18f, .11f, 1.33f, -.05f, 1.38f, -.21f, 1.31f, -.31f, 1.14f, -.33f, .92f, -.28f, .7f, -.2f, .5f, -.13f, .34f, -.03f, .24f, .09f, .25f, .14f, .37f, .12f, .5f }, .078f, 0xb7a37f);
            Ear(new[] { .09f, 1.13f, -.03f, 1.12f, -.15f, 1.02f, -.19f, .84f, -.15f, .66f, -.05f, .53f, .06f, .49f }, .05f, 0xad9975);
            Ear(new[] { -.16f, 1.03f, -.12f, 1.16f, -.02f, 1.23f }, .036f, 0xad9975);
            Ear(new[] { .17f, .7f, .15f, .6f }, .07f, 0xb7a37f);
            if (side < 0) Lump(new Vector3(mid - .02f, 1.24f, .062f), new Vector3(.1f, .16f, .035f), 0x1d2123, Matte, 12, 8);
            else Lump(new Vector3(mid + .06f, 1.24f, .062f), new Vector3(.09f, .15f, .035f), 0x1d2123, Matte, 12, 8);
            Hoop(new Vector3(mid * .3f, .9f, .1f), .07f, .014f, 0x8b9498);

            void Ear(float[] line, float thick, uint color)
            {
                for (int i = 0; i + 3 < line.Length; i += 2)
                {
                    float middle = (line[i] + line[i + 2]) * .5f;
                    if (middle < 0 != side < 0) continue;
                    Vector3 On(int k) => new Vector3(line[k] + mid, .43f + line[k + 1], .07f);
                    float t = i / (float)line.Length, r = thick * (1 - .25f * t);
                    Rod(On(i), On(i + 2), r, r * .98f, color, Carved, 9);
                    Lump(On(i), new Vector3(r, r, r), color, Carved, 9, 6);
                }
            }
        }

        // -------------------------------------------------------- watchers

        // Cloth cut in stone: rings of places from the hem up.
        void Loft(int rings, int sides, uint color, Func<float, float, Vector3> on, byte kind = Carved)
        {
            for (int j = 0; j < rings; j++)
            for (int i = 0; i < sides; i++)
            {
                float a = 2 * PI * i / sides, b = 2 * PI * (i + 1) / sides, low = j / (float)rings, high = (j + 1) / (float)rings;
                Face(on(low, a), on(low, b), on(high, b), color, kind, on(high, a));
            }
        }

        static float Along(float[] line, float t)
        {
            float at = Rules.Clamp(t, 0, 1) * (line.Length - 1);
            int i = Math.Min((int)at, line.Length - 2);
            return line[i] + (line[i + 1] - line[i]) * (at - i);
        }

        // Where the cowl sits on the shoulders. Only the cowl turns.
        public const float NeckAt = 1.92f;

        // A guardian in a long robe, both hands on the hilt of a sword that
        // stands on its point. A head taller than anybody who creeps past.
        public static Fittings WatchPost()
        {
            var f = new Fittings();
            f.Masonry(Y * .06f, .98f, .34f, .98f, Footing, .1f);
            f.Masonry(Y * .29f, .84f, .14f, .84f, Dressed, .08f);
            float[] wide = { .43f, .395f, .36f, .335f, .32f, .33f, .36f, .37f, .33f, .2f };
            f.Loft(12, 48, 0x9d8c70, (t, a) =>
            {
                float fold = 1 + (.045f * (1 - t) + .012f) * Sin(12 * a + 2.2f * Sin(t * 3)) + .02f * Sin(5 * a + 1);
                float r = Along(wide, t) * fold;
                return new Vector3(Sin(a) * r, .35f + 1.62f * t, Cos(a) * r * .8f);
            });
            // A belt, and a stole down the front with a sign on it.
            f.Rod(Y * 1.12f, Y * 1.19f, .335f, .335f, 0x6f6452, Carved, 24);
            foreach (int s in Sides)
            {
                Vector3 shoulder = new Vector3(s * .31f, 1.74f, .02f), elbow = new Vector3(s * .39f, 1.36f, .16f), hand = new Vector3(s * .05f, 1.34f, .4f);
                f.Lump(shoulder, new Vector3(.15f, .15f, .15f), 0xa8977a, Carved, 12, 8);
                f.Rod(shoulder, elbow, .12f, .13f, 0xa8977a, Carved, 12);
                f.Rod(elbow, hand, .135f, .075f, 0xa8977a, Carved, 12);
                f.Lump(elbow, new Vector3(.13f, .13f, .13f), 0xa8977a, Carved, 12, 8);
                // What hangs from a wide sleeve.
                f.Face(elbow + Z * .02f, hand - Z * .06f, new Vector3(s * .2f, 1.02f, .3f), 0x93836a, Carved, new Vector3(s * .4f, .98f, .17f));
                f.Face(new Vector3(s * .4f, .98f, .17f), new Vector3(s * .2f, 1.02f, .3f), hand - Z * .06f, 0x93836a, Carved, elbow + Z * .02f);
                f.Lump(hand + new Vector3(-s * .02f, -.02f + .05f * s, .02f), new Vector3(.065f, .06f, .07f), 0xb3a285, Carved, 10, 7);
            }
            f.Rod(new Vector3(0, 1.22f, .42f), new Vector3(0, 1.5f, .42f), .028f, .028f, 0x4a3524, Wood, 8);
            f.Lump(new Vector3(0, 1.55f, .42f), new Vector3(.055f, .055f, .055f), Bronze, Metal, 10, 7);
            f.Block(new Vector3(0, 1.2f, .42f), .42f, .06f, .07f, Bronze, Metal, .015f);
            f.Block(new Vector3(0, .84f, .42f), .11f, .68f, .034f, 0x5d666a, Metal, .012f);
            f.Block(new Vector3(0, .84f, .42f), .03f, .66f, .042f, 0x474f53, Metal, .008f);
            f.Rod(new Vector3(0, .5f, .42f), new Vector3(0, .36f, .42f), .05f, .012f, 0x5d666a, Metal, 4);
            f.Lump(new Vector3(-.36f, .34f, .3f), new Vector3(.15f, .06f, .13f), Moss, Matte, 8, 5, .3f, 5);
            return f;
        }

        // Shoulders, hood and the dark inside it, from the neck up. 0 looks,
        // 1 has seen somebody and 2 has shut its eyes.
        void Cowl(int kind)
        {
            float[] cape = { .39f, .4f, .37f, .3f, .235f };
            Loft(6, 36, 0xa8977a, (t, a) => { float r = Along(cape, t) * (1 + .03f * (1 - t) * Sin(9 * a)); return new Vector3(Sin(a) * r, -.2f + .3f * t, Cos(a) * r * .86f); });
            // One sack of stone from the hem before the face to the nape.
            float[] wide = { .205f, .24f, .258f, .252f, .222f, .155f, .0f }, tall = { .268f, .3f, .312f, .298f, .255f, .17f, .0f }, mid = { .375f, .368f, .352f, .328f, .295f, .255f, .22f };
            Loft(12, 24, 0xb0a083, (t, a) => new Vector3(Sin(a) * Along(wide, t), Along(mid, t) + Cos(a) * Along(tall, t) + .05f * Sin(PI * t) * Max(0, Cos(a)), .3f - .6f * t));
            Lump(new Vector3(0, .37f, .17f), new Vector3(.18f, .245f, .135f), 0x15171a, Matte, 16, 10);
            Vector3 Hem(int i) { float a = -2.7f + 5.4f * i / 20; return new Vector3(Sin(a) * .205f, .375f + Cos(a) * .268f, .3f); }
            for (int i = 0; i < 20; i++) { Rod(Hem(i), Hem(i + 1), .038f, .038f, 0xb9a988, Carved, 8); Lump(Hem(i), new Vector3(.038f, .038f, .038f), 0xb9a988, Carved, 8, 5); }
            // A jaw of stone that the light of the eyes falls on.
            Lump(new Vector3(0, .235f, .262f), new Vector3(.075f, .06f, .05f), 0x5e5546, Carved, 10, 7);
            Lump(new Vector3(0, .345f, .297f), new Vector3(.024f, .07f, .03f), 0x5e5546, Carved, 8, 6);
            foreach (int s in Sides) Lump(new Vector3(s * .072f, .405f, .3f), new Vector3(.046f, .023f, .022f), kind == 0 ? Cold : kind == 1 ? 0xff4a22u : 0x2a2e30u, kind == 2 ? Matte : Glass, 10, 6);
        }

        public static Fittings Altar()
        {
            var f = new Fittings();
            f.Masonry(Y * .04f, 1.42f, .3f, 1.1f, Footing, .08f);
            f.Masonry(Y * .25f, 1.14f, .14f, .9f, Dressed, .06f);
            foreach (int s in Sides) foreach (int e in Sides)
            {
                f.Rod(new Vector3(s * .4f, .32f, e * .27f), new Vector3(s * .4f, .9f, e * .27f), .075f, .06f, 0xa8977a, Matte, 12);
                f.Rod(new Vector3(s * .4f, .84f, e * .27f), new Vector3(s * .4f, .91f, e * .27f), .06f, .1f, Bronze, Metal, 12);
            }
            foreach (int e in Sides) f.Masonry(new Vector3(0, .6f, e * .21f), .68f, .58f, .1f, 0x978769, .03f);
            foreach (int s in Sides) f.Masonry(new Vector3(s * .31f, .6f, 0), .09f, .58f, .4f, 0x978769, .02f);
            // An eye that is shut, in bronze.
            for (int i = 0; i < 8; i++) { float a = -1 + i * .25f, b = a + .25f; f.Rod(new Vector3(a * .2f, .6f - .09f * (1 - a * a), .268f), new Vector3(b * .2f, .6f - .09f * (1 - b * b), .268f), .016f, .016f, Gold, Metal, 6); }
            for (int i = -2; i <= 2; i++) f.Rod(new Vector3(i * .07f, .53f + .014f * i * i, .268f), new Vector3(i * .09f, .46f + .02f * i * i, .268f), .011f, .006f, Gold, Metal, 5);
            // What is at the bottom of it.
            f.Block(Y * .86f, .5f, .04f, .3f, Lit, Glass, .01f);
            f.Finish(DistrictPanels.Glow);
            return f;
        }

        // ------------------------------------------------------------ bars

        // One rigid grille. Fit the tips and both ties to the grade at
        // forging time. A level head would still spear a traveller at the
        // low end when the lock releases. Leave a tick for interpolation,
        // including the quicker emergency descent when the maze wakes.
        public const float BarDrop = 4.6f;
        const int Pickets = 26;
        const float TipHeight = 2.62f;
        public static Fittings Bars(in Fall wall, IIsland island)
        {
            var f = new Fittings();
            Vector3 last = default;
            for (int i = 0; i < Pickets; i++)
            {
                float x = (i / (Pickets - 1f) * 2 - 1) * Fall.Half;
                Point offset = wall.Normal.Right * x;
                float y = island.Sample(wall.At + offset).Y - wall.Y;
                var foot = new Vector3(offset.X, y, offset.Z);
                var shoulder = foot + Y * (TipHeight - .18f);
                f.Rod(foot - Y * .4f, shoulder, .032f, .032f, i % 5 == 0 ? 0x5b666bu : Iron, Metal, 6);
                f.Rod(shoulder, foot + Y * TipHeight, .045f, .006f, Bronze, Metal, 6);
                if (i > 0)
                {
                    f.Rod(last + Y * 2.3f, foot + Y * 2.3f, .055f, .055f, Iron, Metal, 6, false, false);
                    f.Rod(last + Y * 1.25f, foot + Y * 1.25f, .055f, .055f, Iron, Metal, 6, false, false);
                }
                last = foot;
            }
            return f;
        }

        // A cast boss retains the axle. Its relief is repeated on the
        // counterweight shoe, visible even with the stone fully seated.
        void BearingCap(PuzzleKind kind, Vector3 at, float radius)
        {
            Rod(at - Z * .02f, at + Z * .04f, radius, radius, Oxide, Metal, 16);
            Rod(at + Z * .04f, at + Z * .06f, radius, radius * .9f, Bronze, Metal, 16);
            Rod(at + Z * .06f, at + Z * .065f, radius * .82f, radius * .82f, Iron, Metal, 16);
            Emblem(kind, at + Z * .068f, radius * .68f);
        }

        public static Fittings BarFrame(in Fall wall, IIsland island, Puzzle p)
        {
            var f = new Fittings();
            foreach (int s in Sides)
            {
                Point at = wall.Normal.Right * (s * (Fall.Half + .1f));
                float y = island.Sample(wall.At + at).Y - wall.Y;
                var jamb = new Fittings();
                jamb.Masonry(Y * 1.4f, .78f, 3.4f, 1.9f, Dressed, .05f, .05f); // out past the piers of the wall
                jamb.Masonry(Y * 3.14f, .96f, .2f, 2.06f, Footing, .06f);
                foreach (int face in Sides)
                {
                    var stock = new Fittings();
                    stock.Block(Y * 1.4f, .43f, 2.8f, .085f, Iron, Metal, .018f);
                    foreach (int edge in Sides)
                    {
                        float x = edge * .175f;
                        stock.Block(new Vector3(x, 1.42f, .046f), .045f, 2.64f, .018f, Rub, Metal);
                        foreach (float h in new[] { .24f, 2.58f })
                            stock.Rod(new Vector3(x, h, .04f), new Vector3(x, h, .083f), .053f, .042f, Bronze, Metal, 6);
                    }
                    stock.BearingCap(p.Kind, new Vector3(0, 1.48f, .055f), .36f);
                    jamb.Add(stock, new Vector3(0, 0, face * .95f), face > 0 ? 0 : PI);
                }
                f.Add(jamb, Matrix4x4.CreateRotationY(wall.Normal.Yaw) * Matrix4x4.CreateTranslation(at.X, y, at.Z));
            }
            return f;
        }

        // Small signs, one a kind, in the same gold everywhere.
        void Emblem(PuzzleKind kind, Vector3 at, float size)
        {
            void Dot(float x, float y, float r) => Lump(at + new Vector3(x, y, 0) * size, new Vector3(r, r, .3f * r + .02f) * size, Gold, Metal, 8, 5);
            void Bar(float x0, float y0, float x1, float y1, float wide = .09f) => Rod(at + new Vector3(x0, y0, 0) * size, at + new Vector3(x1, y1, 0) * size, wide * size, wide * size, Gold, Metal, 5);
            switch (kind)
            {
                case PuzzleKind.Lamps: LampSeal(at - Z * .003f, size / .28f); break;
                case PuzzleKind.Scales: Bar(-.8f, .5f, .8f, .5f); Bar(0, .6f, 0, -.8f); Bar(-1, -.1f, -.6f, -.1f); Bar(1, -.1f, .6f, -.1f); Bar(-.8f, .5f, -.8f, -.1f, .04f); Bar(.8f, .5f, .8f, -.1f, .04f); break;
                case PuzzleKind.Basin: Bar(-.8f, .4f, -.6f, -.6f); Bar(.8f, .4f, .6f, -.6f); Bar(-.6f, -.6f, .6f, -.6f); Bar(-.6f, 0, .6f, 0, .05f); break;
                case PuzzleKind.Path: for (int i = 0; i < 16; i++) Dot(i % 4 * .5f - .75f, i / 4 * .5f - .75f, i == 1 || i == 5 || i == 6 || i == 10 || i == 14 ? .2f : .08f); break;
                case PuzzleKind.Shadow: Dot(-.7f, 0, .2f); Bar(-.4f, .1f, .3f, .4f, .04f); Bar(-.4f, -.1f, .3f, -.4f, .04f); Bar(.6f, -.7f, .6f, .7f, .14f); break;
                case PuzzleKind.Kings: for (int i = 0; i < 4; i++) { float x = i % 2 * 1.1f - .55f, y = i / 2 * 1.1f - .65f; Bar(x - .2f, y, x + .2f, y); for (int k = -1; k < 2; k++) Bar(x + k * .18f, y, x + k * .2f, y + .35f, .05f); } break;
                case PuzzleKind.Model: Bar(-.8f, -.8f, .8f, -.8f, .06f); Bar(.8f, -.8f, .8f, .8f, .06f); Bar(.8f, .8f, -.8f, .8f, .06f); Bar(-.8f, .8f, -.8f, -.4f, .06f); Bar(-.4f, .4f, .4f, .4f, .06f); Bar(.4f, .4f, .4f, -.4f, .06f); Bar(.4f, -.4f, -.4f, -.4f, .06f); Dot(0, 0, .16f); break;
                case PuzzleKind.Drum: Bar(-.6f, .4f, .6f, .4f); Bar(-.6f, -.5f, .6f, -.5f); Bar(-.6f, .4f, -.6f, -.5f); Bar(.6f, .4f, .6f, -.5f); Bar(-.6f, .4f, 0, -.5f, .04f); Bar(.6f, .4f, 0, -.5f, .04f); break;
                case PuzzleKind.Mirrors: Bar(-.9f, -.4f, 0, -.4f, .05f); Bar(0, -.4f, 0, .8f, .05f); Bar(-.3f, -.7f, .3f, -.1f, .1f); break;
                case PuzzleKind.Channels: for (int k = -1; k < 2; k++) { Bar(-.9f, k * .5f - .1f, -.3f, k * .5f + .1f, .07f); Bar(-.3f, k * .5f + .1f, .3f, k * .5f - .1f, .07f); Bar(.3f, k * .5f - .1f, .9f, k * .5f + .1f, .07f); } break;
                case PuzzleKind.Organ: for (int i = 0; i < 4; i++) Bar(i * .5f - .75f, -.7f, i * .5f - .75f, .8f - .28f * i, .12f); break;
                case PuzzleKind.Stars: for (int i = 0; i < 9; i++) Dot(i % 3 * .7f - .7f, i / 3 * .7f - .7f, i % 2 == 0 ? .17f : .09f); break;
                case PuzzleKind.Clock: for (int i = 0; i < 12; i++) Dot(Sin(i * PI / 6) * .8f, Cos(i * PI / 6) * .8f, .08f); Bar(0, 0, 0, .6f, .07f); Bar(0, 0, .35f, -.2f, .07f); break;
                case PuzzleKind.Heads: for (int i = -1; i < 2; i++) { Dot(i * .7f, .1f, .27f); Bar(i * .7f, -.3f, i * .7f, -.7f, .05f); } break;
                case PuzzleKind.Echo: for (int i = 0; i < 8; i++) { float a = i * .5f - .4f, b = a + .5f; Bar(-Sin(a) * .6f, Cos(a) * .7f, -Sin(b) * .6f, Cos(b) * .7f, .1f); } Dot(0, .1f, .16f); break;
                default: for (int i = -1; i < 2; i++) { Bar(i * .7f - .28f, 0, i * .7f, .25f, .05f); Bar(i * .7f, .25f, i * .7f + .28f, 0, .05f); Bar(i * .7f - .28f, 0, i * .7f, -.25f, .05f); Bar(i * .7f, -.25f, i * .7f + .28f, 0, .05f); Dot(i * .7f, 0, .11f); } break;
            }
        }
    }
}

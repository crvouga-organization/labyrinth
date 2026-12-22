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
        Watcher, Thread, Crystal, Knock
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
        public readonly Vector3 Origin;
        public readonly Fittings Still;
        public Puzzle Puzzle => p;

        public PuzzleStage(RunPlan plan, int index, IIsland island)
        {
            p = plan.Puzzles[index];
            yaw = p.Ahead.Yaw;
            floor = island.Sample(p.At).Y;
            Origin = new Vector3(p.At.X, floor, p.At.Z);
            for (int i = 0; i < ground.Length; i++) ground[i] = island.Sample(p.Place(i % Side * Step - Edge, i / Side * Step - Edge)).Y - floor;
            shown = new float[Math.Max(12, p.Parts + 2)];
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

        static float Turned(int part) => -part * PI / 2;

        // ------------------------------------------------------------ still

        Fittings Build(RunPlan plan, int index, IIsland island)
        {
            var f = new Fittings();
            void Put(Fittings part, Matrix4x4 at) => f.Add(part, at * Matrix4x4.CreateRotationY(yaw));
            for (int i = 0; i < plan.Spots.Count; i++)
            {
                var s = plan.Spots[i];
                if (s.Kind != SpotKind.Riddle || s.Link != index || s.Arg != 0) continue;
                Point q = p.Local(s.At);
                Put(Fittings.Slab(p, 0), Stand(q.X, q.Z, s.Facing.Yaw - yaw));
            }
            switch (p.Kind)
            {
                case PuzzleKind.Lamps:
                    for (int i = 0; i < 4; i++) { Point q = Part(plan, i); Put(Fittings.OilBowl(p.Fact(i)), Stand(q.X, q.Z)); }
                    Put(Fittings.Paving(1.1f, 9), Lie(0, 0));
                    break;
                case PuzzleKind.Scales: Put(Fittings.ScalePost(), Stand(0, -2.3f)); break;
                case PuzzleKind.Basin:
                    Put(Fittings.Cistern(Puzzles.Notch(p)), Stand(0, -1.8f));
                    for (int i = 0; i < Puzzles.Valves; i++)
                    {
                        Point q = Part(plan, i);
                        Put(Fittings.ValvePost(Puzzles.Pour(p, i)), Stand(q.X, q.Z));
                        Put(Fittings.Pipe(new Vector3(q.X * .85f, Level(q.X, q.Z) + .12f, q.Z - .25f), new Vector3(q.X * .36f, Level(0, -1.8f) + .16f, -.72f)), Matrix4x4.Identity);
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
                    for (int i = 0; i < 3; i++) { Point q = Part(plan, i); Put(Fittings.GreatHead(i), Stand(q.X, -3.6f)); Put(Fittings.Gibbet(), Stand(q.X, q.Z)); }
                    break;
                case PuzzleKind.Echo: Put(Fittings.StoneEar(), Stand(0, -2.4f)); break;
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

        public void Settle(PuzzleLive live) { for (int i = 0; i < shown.Length; i++) shown[i] = Wanted(live, i); }

        public void Follow(PuzzleLive live, float dt)
        {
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
            var list = new List<(PuzzleMesh, int)>();
            switch (p.Kind)
            {
                case PuzzleKind.Lamps: list.AddRange(Of(PuzzleMesh.Flame)); break;
                case PuzzleKind.Scales:
                    list.AddRange(Of(PuzzleMesh.Beam, PuzzleMesh.Pan, PuzzleMesh.King));
                    for (int i = 0; i < Puzzles.ScaleStones; i++) list.Add((PuzzleMesh.Stone, p.Fact(i)));
                    break;
                case PuzzleKind.Basin: list.AddRange(Of(PuzzleMesh.Water, PuzzleMesh.Valve)); break;
                case PuzzleKind.Path: list.AddRange(Of(PuzzleMesh.Tile, PuzzleMesh.Embers, PuzzleMesh.Lever)); break;
                case PuzzleKind.Shadow: list.AddRange(Of(PuzzleMesh.Lantern, PuzzleMesh.Figure, PuzzleMesh.Glow)); list.AddRange(Each(PuzzleMesh.Shadow, 0, Puzzles.Turns)); break;
                case PuzzleKind.Kings: list.AddRange(Of(PuzzleMesh.Standing, PuzzleMesh.Glow)); break;
                case PuzzleKind.Model: list.AddRange(Of(PuzzleMesh.Tile, PuzzleMesh.Embers)); break;
                case PuzzleKind.Drum: list.AddRange(Of(PuzzleMesh.Drumskin, PuzzleMesh.Pad, PuzzleMesh.Knock)); break;
                case PuzzleKind.Mirrors: list.AddRange(Of(PuzzleMesh.Mirror, PuzzleMesh.Ray)); list.AddRange(Each(PuzzleMesh.Eye, 0, 2)); break;
                case PuzzleKind.Channels: list.AddRange(Of(PuzzleMesh.Straight, PuzzleMesh.Bend, PuzzleMesh.WetStraight, PuzzleMesh.WetBend)); break;
                case PuzzleKind.Organ: list.AddRange(Of(PuzzleMesh.Collar, PuzzleMesh.Glow, PuzzleMesh.Bellows)); break;
                case PuzzleKind.Clock: list.AddRange(Of(PuzzleMesh.Hand, PuzzleMesh.Valve, PuzzleMesh.Lever, PuzzleMesh.Glow)); list.AddRange(Each(PuzzleMesh.Moon, 0, 4)); break;
                case PuzzleKind.Heads: list.AddRange(Of(PuzzleMesh.Chain, PuzzleMesh.Knock)); break;
                case PuzzleKind.Echo: list.AddRange(Of(PuzzleMesh.Knock)); break;
                case PuzzleKind.Watchers: list.AddRange(Of(PuzzleMesh.Crystal)); list.AddRange(Each(PuzzleMesh.Watcher, 0, 3)); list.AddRange(Each(PuzzleMesh.Thread, 0, 2)); break;
            }
            if (p.Kind == PuzzleKind.Stars || p.Lamps.Length > 0) list.Add((PuzzleMesh.Star, 0));
            return list;
        }

        // Tick is the authority's own, for whatever moves by its clock. Time
        // only makes a flame flicker.
        public void Pose(RunPlan plan, PuzzleLive live, float tick, float time, List<(PuzzleMesh Mesh, int Kind, Matrix4x4 At)> to)
        {
            void Put(PuzzleMesh mesh, Matrix4x4 at, int kind = 0) => to.Add((mesh, kind, World(at)));
            static Matrix4x4 Size(float x, float y, float z) => Matrix4x4.CreateScale(x, y, z);
            float beat = .5f + .5f * Sin(time * 4), rest = live.Settled;
            switch (p.Kind)
            {
                case PuzzleKind.Lamps:
                    for (int i = 0; i < 4; i++)
                    {
                        if (live.Cells[i] == 0 && !live.Solved) continue;
                        Point q = Part(plan, i);
                        float left = live.Solved ? 1 : live.Cells[i] / (float)Puzzles.Burn(p.Fact(i)), wide = .9f - .16f * p.Fact(i);
                        Put(PuzzleMesh.Flame, Size(wide, (.35f + .75f * left) * (1 + .1f * Sin(time * 11 + i)), wide) * Stand(q.X, q.Z, Floor(time * 9) * .7f, 1.02f));
                    }
                    break;
                case PuzzleKind.Scales:
                {
                    // The far arm drops as the stones outweigh him.
                    float lean = shown[0], reach = 1.25f, top = 2.02f, drop = Sin(lean) * reach;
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
                    if (shown[0] > .02f) Put(PuzzleMesh.Water, Stand(0, -1.8f, 0, Fittings.CisternFloor + shown[0] * Fittings.Hand + .008f * Sin(time * 3)));
                    for (int i = 0; i < Puzzles.Valves; i++) { Point q = Part(plan, i); Put(PuzzleMesh.Valve, Matrix4x4.CreateRotationZ(live.Timer * .2f + i) * Stand(q.X, q.Z, 0, .98f)); }
                    break;
                case PuzzleKind.Path:
                    for (int i = 0; i < 16; i++)
                    {
                        Point q = Puzzles.PathTile(i);
                        if (live.Mood == 3) Put(PuzzleMesh.Embers, Lie(q.X, q.Z, 0, .078f));
                        else if (Puzzles.Lit(p, live, i)) Put(PuzzleMesh.Tile, Lie(q.X, q.Z, 0, .078f));
                    }
                    Put(PuzzleMesh.Lever, Matrix4x4.CreateRotationX(live.Mood == 1 ? .7f : -.7f) * Stand(3.2f, 3.55f, 0, .78f));
                    break;
                case PuzzleKind.Shadow:
                    Put(PuzzleMesh.Lantern, Stand(0, 2.4f - .55f + .36f * (3 - shown[0]), 0, 0));
                    for (int i = 1; i < p.Facts; i++)
                    {
                        Point q = Part(plan, i);
                        Put(PuzzleMesh.Figure, Stand(q.X, q.Z, shown[i] * PI / 4, .34f));
                        float size = Fittings.Larger(shown[0]), x = Fittings.ScreenAt(p, i);
                        Put(PuzzleMesh.Shadow, Size(size, size, 1) * Stand(0, -4, 0, 0) * Matrix4x4.CreateTranslation(x, Fittings.ScreenFoot, .215f), live.Cells[i]);
                        if (live.Solved) Put(PuzzleMesh.Glow, Stand(0, -4) * M4(x, 2.92f));
                    }
                    break;
                case PuzzleKind.Kings:
                    for (int i = 0; i < 4; i++)
                    {
                        Point q = Part(plan, i);
                        Put(PuzzleMesh.Standing, Stand(q.X, q.Z, -Turned(1) * shown[i], .42f));
                        if (live.Solved) Put(PuzzleMesh.Glow, Size(.8f, .9f, .8f) * Stand(q.X, q.Z, 0, 1.7f));
                    }
                    break;
                case PuzzleKind.Model:
                    for (int i = 0; i < 25; i++)
                        if (Puzzles.ModelCourt(p, i) && Puzzles.Lit(p, live, i)) Put(PuzzleMesh.Tile, Size(.8f, 1, .8f) * North(Puzzles.ModelTile(i), .078f));
                        else if (live.Mood == 3 && Puzzles.ModelCourt(p, i)) Put(PuzzleMesh.Embers, Size(.8f, 1, .8f) * North(Puzzles.ModelTile(i), .078f));
                    break;
                case PuzzleKind.Drum:
                {
                    float knock = live.Mood == 1 ? live.Timer / (float)Puzzles.DrumPeriod(p) : 0;
                    Put(PuzzleMesh.Drumskin, Size(1, 1 - .25f * Max(0, knock - .8f), 1) * Stand(0, -.3f));
                    for (int i = 0; i < Puzzles.Pads; i++)
                        if (Puzzles.Lit(p, live, i)) { Point q = Puzzles.Pad(i); Put(PuzzleMesh.Pad, Size(1, 1 + beat, 1) * Lie(q.X, q.Z, 0, .05f)); }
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
                        Put(PuzzleMesh.Ray, Between(a, b, 1 + .12f * Sin(time * 9 + i)));
                    }
                    for (int i = 1; i < 3; i++)
                    {
                        Point q = Puzzles.Slot(p.Fact(i), Puzzles.MirrorPitch, Puzzles.SlotReach);
                        if (slot == p.Fact(i)) Put(PuzzleMesh.Eye, Stand(q.X, q.Z, Inward(p.Fact(i)), 1.3f), i - 1);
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
                    Put(PuzzleMesh.Bellows, Size(1, live.Mood == 2 ? .5f + .5f * Abs(Cos(live.Timer * .16f)) : 1, 1) * Stand(air.X, air.Z, -.5f, .3f));
                    break;
                }
                case PuzzleKind.Stars:
                    for (int i = 0; i < Puzzles.Sky; i++)
                        if (Puzzles.Lit(p, live, i)) { Point q = Puzzles.Star(p, i); Put(PuzzleMesh.Star, Stand(q.X, q.Z, time * .4f + i, .98f)); }
                    break;
                case PuzzleKind.Clock:
                    Put(PuzzleMesh.Hand, Matrix4x4.CreateRotationZ(shown[0] * PI / 6) * Stand(0, -3.6f) * Matrix4x4.CreateTranslation(0, Fittings.DialAt, .55f));
                    Put(PuzzleMesh.Moon, Stand(0, -3.6f) * Matrix4x4.CreateTranslation(0, Fittings.MoonAt, .56f), live.Cells[1]);
                    for (int i = 0; i < 2; i++) { Point q = Part(plan, i); Put(PuzzleMesh.Valve, Matrix4x4.CreateRotationZ(shown[i] * PI / 3) * Stand(q.X, q.Z, 0, .98f)); }
                    { Point q = Part(plan, 2); Put(PuzzleMesh.Lever, Matrix4x4.CreateRotationX(live.Timer > 30 || live.Solved ? .7f : -.7f) * Stand(q.X, q.Z, 0, .78f)); }
                    if (live.Solved) Put(PuzzleMesh.Glow, Stand(0, -3.6f, 0, 3.55f));
                    break;
                case PuzzleKind.Heads:
                    for (int i = 0; i < 3; i++)
                    {
                        Point q = Part(plan, i);
                        float pull = live.Solved && Puzzles.Opened(p, live) == i ? .3f : live.Timer > 60 ? .08f * Sin(live.Timer) : 0;
                        Put(PuzzleMesh.Chain, Stand(q.X, q.Z, 0, -pull));
                        if (Puzzles.Opened(p, live) == i) foreach (int s in new[] { -1, 1 }) Put(PuzzleMesh.Knock, Size(2, 2, 2) * Stand(q.X + s * .24f, -3.02f, 0, 1.44f));
                    }
                    break;
                case PuzzleKind.Echo:
                    for (int i = 0; i < live.Step; i++) { float a = (i - 4) * .3f; Put(PuzzleMesh.Knock, Size(1.6f, 1.6f, 1.6f) * Stand(Sin(a) * 1.02f, -2.12f, 0, 1.2f + Cos(a) * 1.02f)); }
                    if (live.Solved) for (int i = 0; i < 9; i++) { float a = (i - 4) * .3f; Put(PuzzleMesh.Knock, Size(1.6f, 1.6f, 1.6f) * Stand(Sin(a) * 1.02f, -2.12f, 0, 1.2f + Cos(a) * 1.02f)); }
                    break;
                case PuzzleKind.Watchers:
                {
                    for (int i = 0; i < 3; i++)
                    {
                        Point q = Puzzles.Watcher(i);
                        bool cross = live.Timer > 0;
                        float look = live.Solved ? (i == 1 ? -PI / 2 : PI / 2) : Puzzles.Gaze(p, i, tick);
                        Put(PuzzleMesh.Watcher, Stand(q.X, q.Z, look, 1.35f), live.Solved ? 2 : cross ? 1 : 0);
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
                    if (!live.Solved) Put(PuzzleMesh.Crystal, Stand(0, -3.6f, time * .5f, 1.12f));
                    break;
                }
            }
            if (p.Lamps.Length > 0 && live.Solved)
                for (int i = 0; i < Math.Min(p.Lamps.Length, (int)(rest * p.Lamps.Length + .5f)); i++)
                    to.Add((PuzzleMesh.Star, 0, Matrix4x4.CreateScale(.8f) * Matrix4x4.CreateTranslation(lamps[i])));
        }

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

        public static Fittings PuzzlePart(PuzzleMesh mesh, int kind)
        {
            var f = new Fittings();
            switch (mesh)
            {
                case PuzzleMesh.Flame: f.Fire(default, .74f, 9, .2f); break;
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
                case PuzzleMesh.Water: f.Rod(-Y * .02f, default, 1.02f, 1.02f, Pool, Glass, 24); f.Finish(DistrictPanels.Rill); break;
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
                case PuzzleMesh.Chain:
                    for (int i = 0; i < 9; i++) f.Add(Link(), Y * (2 - .1f * i), i % 2 * PI / 2);
                    f.Hoop(Y * 1.02f, .09f, .018f, Bright);
                    break;
                case PuzzleMesh.Watcher:
                {
                    f.Lump(Y * .36f, new Vector3(.34f, .42f, .36f), 0x9c8c72, Matte, 12, 9, .05f, 6);
                    f.Lump(new Vector3(0, .3f, .36f), new Vector3(.07f, .13f, .08f), 0x86775f, Matte, 7, 6);
                    f.Masonry(new Vector3(0, .52f, .3f), .5f, .08f, .16f, 0x86775f, .02f);
                    f.Masonry(new Vector3(0, .78f, 0), .5f, .1f, .5f, Footing, .06f, .2f);
                    foreach (int s in Sides) f.Lump(new Vector3(s * .14f, .42f, .33f), new Vector3(.07f, .05f, .04f), kind == 0 ? Cold : kind == 1 ? 0xff4a22u : 0x33383bu, kind == 2 ? Matte : Glass, 8, 6);
                    break;
                }
                case PuzzleMesh.Thread: f.Block(Z * .5f, .07f, .02f, 1.02f, kind == 0 ? Cold : 0xff5a30u, Glass, .004f); break;
                case PuzzleMesh.Crystal: f.Crystal(.13f, .34f, Cold, Glass); break;
                case PuzzleMesh.Knock: f.Lump(default, new Vector3(.034f, .034f, .034f), Lit, Glass, 7, 5); break;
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

        static Fittings Link()
        {
            var f = new Fittings();
            f.Hoop(default, .045f, .012f, Iron);
            return f;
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
            f.Rod(Y * .6f, Y * .66f, .16f, .3f, Iron, Metal, 12);
            for (int i = 0; i < 10; i++) { float a = i * PI / 5; f.Rod(new Vector3(Sin(a) * .29f, .64f, Cos(a) * .29f), new Vector3(Sin(a) * .38f, .98f, Cos(a) * .38f), .018f, .014f, Iron, Metal, 5); }
            f.Rod(Y * .92f, Y * .95f, .375f, .38f, Iron, Metal, 14, false, false);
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
                face.Masonry(Y * .62f, .72f, .92f, .14f, 0xa8a18b, .04f, .05f);
                for (int i = 0; i < 6; i++) face.Block(new Vector3(-.02f + .03f * (i % 3 - 1), .94f - i * .12f, .073f - i * .0008f), .5f - .07f * (i % 3), .026f, .01f, 0x5c5a4e, Matte, .002f);
                f.Rod(new Vector3(0, 1.1f, 0), new Vector3(0, 1.2f, 0), .05f, .02f, Bronze, Metal, 8);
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

        // ------------------------------------------------------ one of each

        public static Fittings OilBowl(int size)
        {
            var f = new Fittings();
            float r = .36f - .055f * size;
            f.Masonry(Y * .06f, .56f, .24f, .56f, Footing, .05f);
            f.Rod(Y * .15f, Y * .74f, .14f, .1f, Dressed, Matte, 10);
            f.Rod(Y * .74f, Y * .8f, .15f, .15f, Bronze, Metal, 12);
            f.Rod(Y * .8f, Y * 1, r * .45f, r, Bronze, Metal, 16);
            f.Rod(Y * 1, Y * 1.03f, r, r * 1.03f, Bright, Metal, 16, true, false);
            f.Rod(Y * .97f, Y * .985f, r * .86f, r * .86f, 0x2b2118, Metal, 16);
            // Rings on the stem say how much it holds, for whoever looks closely.
            for (int i = 0; i < 4 - size; i++) f.Rod(Y * (.3f + .09f * i), Y * (.33f + .09f * i), .15f, .15f, Bright, Metal, 12);
            return f;
        }

        void Crowned(float tall)
        {
            var f = new Fittings();
            f.Rod(default, Y * .52f, .3f, .2f, 0xa8977a, Matte, 12);
            f.Rod(Y * .52f, Y * .72f, .21f, .25f, 0xb0a083, Matte, 12);
            f.Rod(Y * .72f, Y * .8f, .25f, .1f, 0xb0a083, Matte, 12);
            f.Lump(Y * .93f, new Vector3(.12f, .15f, .13f), 0xc0b192, Matte, 10, 8);
            f.Lump(new Vector3(0, .92f, .13f), new Vector3(.025f, .045f, .035f), 0xc0b192, Matte, 6, 5);
            f.Lump(new Vector3(0, .83f, .09f), new Vector3(.085f, .11f, .06f), 0x8b7d66, Matte, 8, 6);
            f.Rod(Y * 1.01f, Y * 1.08f, .135f, .15f, Gold, Metal, 12);
            for (int i = 0; i < 6; i++) { float a = i * PI / 3; f.Rod(new Vector3(Sin(a) * .14f, 1.07f, Cos(a) * .14f), new Vector3(Sin(a) * .16f, 1.18f, Cos(a) * .16f), .028f, .006f, Gold, Metal, 5); }
            foreach (int s in Sides) f.Rod(new Vector3(s * .22f, .68f, 0), new Vector3(s * .06f, .56f, .22f), .06f, .045f, 0xa8977a, Matte, 7);
            f.Block(new Vector3(0, .3f, .235f), .09f, .5f, .03f, Paint, Matte, .008f); // a stripe down his front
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

        public const float CisternFloor = .16f, Hand = .058f;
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
            f.Rod(Y * .1f, Y * 1.75f, .05f, .045f, Dressed, Matte, 8);
            for (int i = 1; i <= Puzzles.BasinDepth; i++) f.Rod(Y * (CisternFloor + Hand * i - .006f), Y * (CisternFloor + Hand * i + .006f), .062f, .062f, 0x3a4144, Matte, 8);
            float mark = CisternFloor + Hand * notch;
            f.Rod(Y * (mark - .02f), Y * (mark + .02f), .15f, .15f, Bright, Metal, 14);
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
            // An arrow in or out over as many notches as it moves.
            f.Rod(new Vector3(0, pour > 0 ? 1.44f : 1.3f, -.13f), new Vector3(0, pour > 0 ? 1.3f : 1.44f, -.13f), .09f, .005f, color, Metal, 4);
            int count = Math.Abs(pour);
            for (int i = 0; i < count; i++) f.Rod(new Vector3((i - (count - 1) * .5f) * .048f, .56f, .15f), new Vector3((i - (count - 1) * .5f) * .048f, .7f, .148f), .013f, .013f, color, Metal, 5);
            return f;
        }

        public static Fittings Pipe(Vector3 a, Vector3 b)
        {
            var f = new Fittings();
            f.Rod(a, b, .07f, .07f, Bronze, Metal, 9);
            foreach (float t in new[] { .02f, .5f, .98f }) { var at = Vector3.Lerp(a, b, t); var d = Vector3.Normalize(b - a) * .04f; f.Rod(at - d, at + d, .1f, .1f, Brass, Metal, 9); }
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
            f.Masonry(Y * 2.98f, 1.4f, .18f, 1.14f, Footing, .06f);
            f.Masonry(Y * 3.2f, 1, .3f, .8f, Dressed, .06f, .3f);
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

        public static Fittings GreatHead(int who)
        {
            var f = new Fittings();
            f.Masonry(Y * .22f, 1.02f, .7f, .84f, Footing, .08f);
            uint stone = who == 0 ? 0xa29884u : who == 1 ? 0x918877u : 0xa39c88u;
            f.Lump(Y * 1.22f, new Vector3(.46f, .62f, .46f), stone, Matte, 14, 10, .04f, (ulong)who + 2);
            f.Lump(new Vector3(0, 1.18f, .46f), new Vector3(.09f, .19f, .11f), stone, Matte, 8, 6);
            foreach (int s in Sides)
            {
                f.Lump(new Vector3(s * .19f, 1.36f, .37f), new Vector3(.1f, .055f, .07f), 0x504941, Matte, 9, 6);
                f.Masonry(new Vector3(s * .19f, 1.48f, .38f), .24f, .05f, .12f, stone, .015f);
            }
            f.Lump(new Vector3(0, .92f, .4f), new Vector3(.16f, .045f, .07f), 0x4b4038, Matte, 10, 6);
            if (who == 0)
            {
                f.Rod(Y * 1.6f, Y * 1.76f, .43f, .46f, Gold, Metal, 16);
                for (int i = 0; i < 8; i++) { float a = i * PI / 4; f.Rod(new Vector3(Sin(a) * .43f, 1.74f, Cos(a) * .43f), new Vector3(Sin(a) * .5f, 2.04f, Cos(a) * .5f), .085f, .012f, Gold, Metal, 5); }
            }
            else if (who == 1)
            {
                for (int i = 0; i < 9; i++) { float a = (i - 4) * .27f; f.Rod(new Vector3(Sin(a) * .4f, .98f, Cos(a) * .4f), new Vector3(Sin(a) * .3f, .5f + .06f * (i % 2), Cos(a) * .52f), .085f, .03f, 0x746a5a, Matte, 6); }
                f.Lump(new Vector3(0, 1.02f, .46f), new Vector3(.23f, .06f, .09f), 0x746a5a, Matte, 9, 6);
            }
            else
            {
                f.Rod(Y * .57f, Y * 1.5f, .6f, .5f, 0x857a67, Matte, 16, false, false); // a hood, of the same stone
                f.Lump(Y * 1.52f, new Vector3(.51f, .4f, .51f), 0x857a67, Matte, 16, 8);
                f.Lump(new Vector3(0, 1.32f, .3f), new Vector3(.28f, .34f, .3f), 0x2d3337, Matte, 12, 8);
                foreach (int s in Sides) f.Lump(new Vector3(s * .12f, 1.38f, .57f), new Vector3(.045f, .028f, .03f), Dressed, Matte, 8, 5);
            }
            return f;
        }

        public static Fittings Gibbet()
        {
            var f = new Fittings();
            f.Masonry(new Vector3(-.0f, .02f, -.2f), .4f, .2f, .36f, Footing, .05f);
            f.Rod(new Vector3(0, .1f, -.22f), new Vector3(0, 2.12f, -.22f), .06f, .05f, Oak, Wood, 8);
            f.Rod(new Vector3(0, 2.08f, -.3f), new Vector3(0, 2.08f, .08f), .045f, .035f, Oak, Wood, 7);
            f.Rod(new Vector3(0, 1.7f, -.22f), new Vector3(0, 2.05f, -.02f), .03f, .03f, Oak, Wood, 6);
            return f;
        }

        // ------------------------------------------------------------- ear

        public static Fittings StoneEar()
        {
            var f = new Fittings();
            f.Masonry(Y * .12f, 1.5f, .46f, .9f, Footing, .08f);
            f.Masonry(new Vector3(0, 1.16f, -.12f), 1.3f, 1.8f, .4f, 0x988a72, .08f, .04f);
            // Rim, fold and lobe.
            for (int i = 0; i < 15; i++)
            {
                float a = -.5f + i * .27f, b = a + .27f, r = .5f - .012f * i;
                Vector3 On(float t, float s) => new Vector3(.06f - Sin(t) * s * .8f, 1.34f + Cos(t) * s, .14f);
                f.Rod(On(a, r), On(b, r - .012f), .1f - .003f * i, .1f - .003f * i, Dressed, Matte, 8);
                if (i < 9) f.Rod(On(a + .4f, r * .56f), On(b + .4f, r * .55f), .06f, .06f, Dressed, Matte, 7);
            }
            f.Lump(new Vector3(.02f, .82f, .15f), new Vector3(.17f, .2f, .12f), Dressed, Matte, 10, 7);
            f.Lump(new Vector3(.06f, 1.24f, .1f), new Vector3(.15f, .2f, .05f), 0x23282a, Matte, 10, 7);
            return f;
        }

        // -------------------------------------------------------- watchers

        public static Fittings WatchPost()
        {
            var f = new Fittings();
            f.Masonry(Y * .08f, .74f, .34f, .74f, Footing, .07f);
            f.Masonry(Y * .74f, .5f, 1.02f, .5f, Dressed, .05f, .08f);
            f.Rod(Y * 1.24f, Y * 1.36f, .3f, .26f, Bronze, Metal, 14);
            return f;
        }

        public static Fittings Altar()
        {
            var f = new Fittings();
            f.Masonry(Y * .1f, 1.3f, .36f, .96f, Footing, .08f);
            f.Masonry(Y * .56f, .72f, .7f, .56f, Dressed, .05f, .08f);
            f.Masonry(Y * .97f, .96f, .12f, .74f, Footing, .05f);
            f.Symbol(2, new Vector3(0, .58f, .285f), X, .2f, 0x2f7f8c);
            f.Rod(Y * 1.03f, Y * 1.12f, .08f, .16f, Bronze, Metal, 12);
            return f;
        }

        // ------------------------------------------------------------ bars

        // Rods from wall to wall. Each stands on its own ground, and all of
        // them sink together. The jambs and the carved sign stay.
        public const float BarHeight = 2.7f, BarDrop = 4.6f;
        public static Fittings Bars(in Fall wall, IIsland island)
        {
            var f = new Fittings();
            float yaw = wall.Normal.Yaw;
            const int count = 26;
            float top = 0;
            for (int i = 0; i < count; i++) top = Max(top, island.Sample(wall.At + wall.Normal.Right * ((i / (count - 1f) * 2 - 1) * Fall.Half)).Y - wall.Y);
            top += BarHeight;
            for (int i = 0; i < count; i++)
            {
                float x = (i / (count - 1f) * 2 - 1) * Fall.Half, y = island.Sample(wall.At + wall.Normal.Right * x).Y - wall.Y;
                var turned = Vector3.Transform(new Vector3(x, 0, 0), Matrix4x4.CreateRotationY(yaw));
                f.Rod(turned + Y * (y - .4f), turned + Y * (top - .12f), .032f, .032f, i % 5 == 0 ? 0x5b666bu : Iron, Metal, 6);
                f.Rod(turned + Y * (top - .12f), turned + Y * (top + .06f), .045f, .006f, Bronze, Metal, 6);
            }
            foreach (float y in new[] { top - .3f, top - 1.35f })
                f.Add(Rail(), Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateTranslation(0, y, 0));
            return f;
        }

        static Fittings Rail()
        {
            var f = new Fittings();
            f.Block(default, Fall.Half * 2, .09f, .1f, Iron, Metal, .02f);
            return f;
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
                    // The picture of what opens them, with an arrow towards it.
                    var sign = new Fittings();
                    sign.Masonry(default, .66f, .78f, .07f, 0x39424a, .02f);
                    sign.Emblem(p.Kind, new Vector3(0, .09f, .05f), .24f);
                    // Up is straight on past the bars, as on a map held out in front.
                    float way = (p.At - wall.At).Yaw - wall.Normal.Yaw - (face > 0 ? PI : 0);
                    var arrow = new Vector3(-Sin(way), Cos(way), 0) * .13f;
                    sign.Rod(new Vector3(0, -.26f, .045f) - arrow, new Vector3(0, -.26f, .045f) + arrow, .045f, .004f, Lit, Matte, 5);
                    jamb.Add(sign, new Vector3(0, 1.62f, face * .97f), face > 0 ? 0 : PI);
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
                case PuzzleKind.Lamps: for (int i = 0; i < 4; i++) { float x = i * .56f - .84f; Dot(x, -.4f, .2f - .03f * i); Bar(x, -.2f, x, .5f - .15f * i, .06f); } break;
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

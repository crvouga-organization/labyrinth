using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    internal enum GlowKind : byte { Candle, Lamp, Fire, Cold, Green, Count }

    // A place where a flame stands for as long as the maze lets it burn.
    internal readonly struct MazeGlow
    {
        public readonly Vector3 At;
        public readonly GlowKind Kind;
        public readonly AreaKind Area;
        public readonly bool Kept;  // burns on when the maze wakes
        public MazeGlow(Vector3 at, GlowKind kind, AreaKind area, bool kept = false) { At = at; Kind = kind; Area = area; Kept = kept; }

        public (float Range, float Power, float R, float G, float B) Light => Kind switch
        {
            GlowKind.Candle => (5, 1.1f, 1, .7f, .36f), GlowKind.Lamp => (8.5f, 2.3f, 1, .66f, .3f), GlowKind.Fire => (12, 3.6f, 1, .55f, .22f),
            GlowKind.Cold => (9, 2.2f, .5f, .72f, 1), _ => (9, 2.2f, .52f, 1, .62f)
        };

        // Only older editions extinguish lamps when the glass is lifted.
        public bool Burns(RunState run, int index) =>
            Kept || !run.LegacyAlarm || run.AwakeTicks < Rules.Hz * (6 + 150 * Rules.Unit(0x476c6f77, (ulong)index));
    }

    internal enum PieceKind : byte { Board, Raft, Riser, Door, Ladder, Rope, Blade, Pot, Shade, Bells, Spores, Bricks, Hand, Water, Book, Sweep, Lid, Flies, Rag, Dust, Shutter, Shards }

    // Everything in the maze that moves. A piece has a shape and a rule for
    // where it is now, worked out from the state of the run alone.
    internal sealed class MazePieces
    {
        internal readonly struct Piece
        {
            public readonly PieceKind Kind;
            public readonly short Shape, Index;
            public readonly Vector3 At;
            public readonly float Yaw, Range;
            public Piece(PieceKind kind, int shape, int index, Vector3 at, float yaw, float range)
            {
                Kind = kind; Shape = (short)shape; Index = (short)index; At = at; Yaw = yaw; Range = range;
            }
        }

        public readonly List<Fittings> Shapes = new List<Fittings>();
        // The flood is drawn like a brook, one stretch for each court.
        public readonly List<WaterBrook.Piece> Waters = new List<WaterBrook.Piece>();
        public readonly List<Piece> Pieces = new List<Piece>();
        readonly RunPlan plan;
        readonly int[] doors = new int[4];

        public MazePieces(RunPlan plan, IIsland island)
        {
            this.plan = plan;
            var shared = new Dictionary<int, int>();
            int Own(Fittings f) { Shapes.Add(f); return Shapes.Count - 1; }
            int Shared(PieceKind kind, Func<Fittings> make)
            {
                if (!shared.TryGetValue((int)kind, out int at)) shared.Add((int)kind, at = Own(make()));
                return at;
            }
            // Axes on arms of one length are one mesh.
            int Axe(float arm)
            {
                int key = 1000 + (int)Round(arm * 20);
                if (!shared.TryGetValue(key, out int at)) shared.Add(key, at = Own(Fittings.PendulumAxe(arm)));
                return at;
            }
            static Vector3 V(Point p, float y) => new Vector3(p.X, y, p.Z);

            for (int i = 0; i < plan.Built.All.Count; i++)
            {
                var b = plan.Built.All[i];
                bool turned = b.Half.X < b.Half.Z;
                switch (b.Kind)
                {
                    case BuiltKind.Trap:
                        Pieces.Add(new Piece(PieceKind.Board, Own(Fittings.RottenBoards(b)), i, V(b.At, b.Top), 0, 45));
                        Pieces.Add(new Piece(PieceKind.Dust, Shared(PieceKind.Dust, Fittings.Crumbs), i, V(b.At, b.Bottom - .02f), i, 24));
                        break;
                    case BuiltKind.Raft: Pieces.Add(new Piece(PieceKind.Raft, Own(Fittings.HungRaft(b)), i, V(b.At, b.Top), 0, 55)); break;
                    case BuiltKind.Riser: Pieces.Add(new Piece(PieceKind.Riser, Own(Fittings.RisingWall(b, plan.Risers[b.Key].Y)), i, V(b.At, plan.Risers[b.Key].Y), 0, 90)); break;
                    case BuiltKind.Door:
                        // One picture for each time round.
                        Point away = (b.At - plan.TurningAt).Unit;
                        for (int k = 0; k < 4; k++) doors[k] = Own(Fittings.PaintedDoor(b, k));
                        Pieces.Add(new Piece(PieceKind.Door, doors[0], i, V(b.At, plan.Spots[b.Key].Y), away.Yaw, 40));
                        break;
                }
            }
            for (int i = 0; i < plan.Spots.Count; i++)
            {
                var s = plan.Spots[i];
                if (plan.Ladder(i, out var ladder))
                    Pieces.Add(new Piece(PieceKind.Ladder, Own(Fittings.Rungs(ladder)), i, V(ladder.Foot, ladder.Bottom), s.Facing.Yaw, 60));
                if (s.Kind == SpotKind.Swing && s.Link > i)
                {
                    var other = plan.Spots[s.Link];
                    Pieces.Add(new Piece(PieceKind.Rope, Shared(PieceKind.Rope, Fittings.SwingRope), i, V((s.At + other.At) * .5f, Max(s.Y, other.Y) + Fittings.JibHeight), s.Facing.Yaw, 50));
                }
            }
            for (int i = 0; i < plan.Hazards.Count; i++)
            {
                var h = plan.Hazards[i];
                Vector3 at = V(h.At, h.Y);
                switch (h.Kind)
                {
                    case HazardKind.Axe: Pieces.Add(new Piece(PieceKind.Blade, Axe(Hazard.Arm(h.Hang)), i, at + Vector3.UnitY * h.Hang, h.Along.Yaw, 60)); break;
                    case HazardKind.Window:
                        if (plan.Edition >= 3)
                        {
                            float stone = Fittings.PavedAt(plan, island, h.Bay, h.At);
                            if (!float.IsNaN(stone)) at.Y = Max(at.Y, stone);
                            Pieces.Add(new Piece(PieceKind.Shutter, Shared(PieceKind.Shutter, Fittings.StormShutter),
                                i, V(h.Hinge, h.Sill), h.Along.Yaw, 48));
                            Pieces.Add(new Piece(PieceKind.Shards, Shared(PieceKind.Shards, Fittings.Crockery),
                                i, at, h.Along.Yaw, 30));
                        }
                        Pieces.Add(new Piece(PieceKind.Pot, Shared(PieceKind.Pot,
                            plan.Edition >= 3 ? Fittings.GlazedPot : Fittings.FlowerPot), i, at, h.Along.Yaw, 40));
                        if (plan.Edition < 3)
                            Pieces.Add(new Piece(PieceKind.Shade, Shared(PieceKind.Shade, Fittings.Shadow), i, at, 0, 30));
                        break;
                    case HazardKind.Bells:
                        Pieces.Add(new Piece(PieceKind.Bells, Shared(PieceKind.Bells, Fittings.TrumpetFlowers), i, at, h.Phase, 50));
                        Pieces.Add(new Piece(PieceKind.Spores, 0, i, at, h.Phase, 40)); // drawn as air, see Cloud
                        break;
                    case HazardKind.Chimney: Pieces.Add(new Piece(PieceKind.Bricks, Shared(PieceKind.Bricks, Fittings.FallingBricks), i, at, h.Along.Yaw, 40)); break;
                    case HazardKind.Hand: Pieces.Add(new Piece(PieceKind.Sweep, Shared(PieceKind.Sweep, Fittings.ClockHand), i, at + Vector3.UnitY * Hazard.HandHeight, 0, 60)); break;
                }
            }
            for (int i = 0; i < plan.Graves.Count; i++)
            {
                var grave = plan.Graves[i];
                var b = plan.Built.All[grave.Box];
                Point face = plan.Spots[grave.Spot].Facing;
                Vector3 at = V(b.At, b.Top - .09f), rim = V(b.At + face * Min(b.Half.X, b.Half.Z), b.Top - .19f);
                Pieces.Add(new Piece(PieceKind.Lid, Own(Fittings.GraveLid(b, grave)), i, at, face.Yaw, 45));
                if (grave.Restless) Pieces.Add(new Piece(PieceKind.Hand, Shared(PieceKind.Hand, Fittings.DeadHand), i, rim, face.Yaw, 30));
                if (grave.Sign == GraveSign.Flies) Pieces.Add(new Piece(PieceKind.Flies, Shared(PieceKind.Flies, Fittings.Flies), i, at, 0, 16));
                if (grave.Sign == GraveSign.Draught) Pieces.Add(new Piece(PieceKind.Rag, Shared(PieceKind.Rag, Fittings.TornShroud), i, rim, face.Yaw, 24));
            }
            for (int i = 0; i < plan.Maze.Bays.Count; i++)
            {
                var kind = plan.AreaOf(i);
                var bay = plan.Maze.Bays[i];
                if (kind == AreaKind.Flood && bay.Depth >= 0)
                {
                    Waters.Add(Fittings.Torrent(plan, i, island));
                    Pieces.Add(new Piece(PieceKind.Water, Waters.Count - 1, i, V(bay.At, bay.Y), 0, 60));
                }
                if (kind == AreaKind.Library && bay.Depth >= 0)
                    for (int k = 0; k < 9; k++) Pieces.Add(new Piece(PieceKind.Book, Shared(PieceKind.Book, Fittings.OpenBook), k, V(bay.At, bay.Y), i * 1.7f + k * 2.4f, 26));
            }
        }

        static float Pried(int grave, RunState before, RunState run, float alpha) =>
            Rules.Clamp((before.Lids[grave] + (run.Lids[grave] - before.Lids[grave]) * alpha) / RunRules.PryTicks, 0, 1);

        // For how many seconds the flowers have been breathing, and how thick
        // it hangs. It is gone when it does no more harm.
        public (float Age, float Strength) Cloud(in Piece p, RunState run, float alpha)
        {
            var h = plan.Hazards[p.Index];
            float breath = h.Beat(run.Ticks, run.LegacyAlarm) - 1 + alpha - (Hazard.Period(h.Kind, run.LegacyAlarm) - Hazard.Breath);
            return (Max(0, breath) * Rules.Seconds, 1 - Rules.Clamp((breath - Hazard.Breath + 16) / 16, 0, 1));
        }

        // False when there is nothing of it to see.
        public bool Pose(in Piece p, RunState before, RunState run, float alpha, float time, out int shape, out Matrix4x4 pose)
        {
            shape = p.Shape;
            pose = default;
            float ticks = run.Ticks - 1 + alpha;
            Vector3 at = p.At, scale = Vector3.One;
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, p.Yaw);
            switch (p.Kind)
            {
                case PieceKind.Board:
                {
                    byte state = run.Boards[plan.Built.All[p.Index].Key];
                    if (state >= RunState.BoardGone) return false;
                    if (state == 0) break;
                    if (plan.Built.All[p.Index].Firm && state == 1) { at.Y -= .035f + .004f * Sin(time * 7); break; }
                    float t = state - 1 + alpha;
                    if (state < RunState.BoardGives) { at += new Vector3(Sin(t * 2.3f), -t * .3f, Cos(t * 3.1f)) * .012f; break; }
                    t = (t - RunState.BoardGives + 1) * Rules.Seconds;
                    at.Y -= 4.9f * t * t + .02f;
                    turn = Quaternion.CreateFromYawPitchRoll(0, t * 1.8f, t * 2.4f);
                    break;
                }
                case PieceKind.Dust:
                {
                    // It trickles from bad boards now and then, and from any
                    // board that somebody is standing on.
                    var b = plan.Built.All[p.Index];
                    byte state = run.Boards[b.Key];
                    float t = state > 0 ? time * 1.3f % 1 : (time / 6.5f + p.Index * .37f) % 1 * 6.5f;
                    if (t > 1 || state == 0 && b.Firm || state >= RunState.BoardGone) return false;
                    at.Y -= 1.9f * t * t + .15f * t;
                    scale = new Vector3(1 + .3f * t, 1 + 1.6f * t, 1 + .3f * t);
                    break;
                }
                case PieceKind.Raft:
                {
                    Point shift = plan.Built.All[p.Index].Shift(ticks);
                    at += new Vector3(shift.X, 0, shift.Z);
                    break;
                }
                case PieceKind.Riser:
                {
                    int key = plan.Built.All[p.Index].Key;
                    float up = before.Rises[key] + (run.Rises[key] - before.Rises[key]) * alpha;
                    if (up <= 0) return false;
                    at.Y -= Riser.Height * (1 - up / Riser.Rise);
                    if (up < Riser.Rise) at.X += .015f * Sin(up * 4);
                    break;
                }
                case PieceKind.Door:
                    int lap = Math.Clamp(run.Round / 4, 0, 3);
                    shape = doors[run.Turned ? 3 : Math.Min(lap, Math.Abs(plan.Laps) - 1)];
                    if (run.Door >= RunState.DoorOpen) return false;
                    if (run.Turned) at.Y -= 2.45f * Rules.Ease((run.Door - 1 + alpha) / RunState.DoorOpen);
                    break;
                case PieceKind.Ladder:
                {
                    // Drawn up out of reach of whoever stands before it.
                    if (run.Has(p.Index, RunState.Opened)) break;
                    var s = plan.Spots[p.Index];
                    float rise = plan.Brow(s.Link) - at.Y;
                    if (s.Arg == 2)
                    {
                        // On its side along the edge of the floor, on two pegs.
                        Point end = Fittings.Stowed(plan, s, out Point along);
                        at = new Vector3(end.X, plan.Spots[s.Link].Y - .27f, end.Z);
                        var level = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -Atan(LadderFlight.ToEdge(s) / rise));
                        var side = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, along.Dot(s.Facing.Right) > 0 ? -PI / 2 : PI / 2);
                        turn = Quaternion.Concatenate(Quaternion.Concatenate(level, side), turn);
                        break;
                    }
                    // It hangs on the wall it leant on, also where the ground
                    // falls away towards that.
                    float drawn = Min(2.5f + Max(0, s.Y - at.Y), rise - .3f);
                    at += new Vector3(s.Facing.X, 0, s.Facing.Z) * (LadderFlight.ToEdge(s) * drawn / rise) + Vector3.UnitY * drawn;
                    break;
                }
                case PieceKind.Rope:
                {
                    // It goes with whoever holds it, and swings on without them.
                    float lean = .05f * Sin(time * .9f + p.Index);
                    for (int seat = 0; seat < run.Crew.Length; seat++)
                    {
                        var v = run.Crew[seat];
                        if (v.Climb == 0 || run.Haul[seat] == 0 || v.ClimbTo != p.Index && v.ClimbTo != plan.Spots[p.Index].Link) continue;
                        plan.Carry(v.ClimbTo, 1 - (v.Climb - alpha) / run.Haul[seat], out Point hands, out _);
                        lean = Asin(Rules.Clamp((hands - new Point(p.At.X, p.At.Z)).Dot(plan.Spots[p.Index].Facing) / 3.6f, -.95f, .95f));
                    }
                    turn = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -lean) * turn;
                    turn = Quaternion.Concatenate(Quaternion.CreateFromAxisAngle(Vector3.UnitX, -lean), Quaternion.CreateFromAxisAngle(Vector3.UnitY, p.Yaw));
                    break;
                }
                case PieceKind.Blade:
                {
                    float lean = Asin(Rules.Clamp((run.Still(HazardKind.Axe) ? plan.Hazards[p.Index].Throw : plan.Hazards[p.Index].Swing(ticks, run.LegacyAlarm)) / Hazard.Arm(plan.Hazards[p.Index].Hang), -.95f, .95f));
                    turn = Quaternion.Concatenate(Quaternion.CreateFromAxisAngle(Vector3.UnitX, -lean), Quaternion.CreateFromAxisAngle(Vector3.UnitY, p.Yaw));
                    break;
                }
                case PieceKind.Sweep:
                    if (run.Still(HazardKind.Hand)) ticks = 0;
                    turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, plan.Hazards[p.Index].Pointing(ticks, run.LegacyAlarm).Yaw);
                    break;
                case PieceKind.Pot:
                case PieceKind.Shutter:
                case PieceKind.Shards:
                case PieceKind.Shade:
                {
                    var h = plan.Hazards[p.Index];
                    if (plan.Edition >= 3)
                    {
                        var drop = new FallingPot(h, run.Ticks, run.LegacyAlarm, alpha);
                        if (p.Kind == PieceKind.Shutter)
                        {
                            turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, p.Yaw - 1.85f * drop.Open);
                            break;
                        }
                        if (p.Kind == PieceKind.Shards)
                        {
                            if (drop.Scatter < 0) return false;
                            float spread = .24f + .76f * drop.Scatter;
                            scale = new Vector3(spread, 1, spread);
                            at.Y += .05f + .17f * (1 - drop.Scatter) * drop.Scatter * 4;
                            break;
                        }
                        if (!drop.Falling) return false;
                        at = new Vector3(h.At.X + h.Along.X * drop.Out, drop.Height, h.At.Z + h.Along.Z * drop.Out);
                        turn = Quaternion.CreateFromYawPitchRoll(p.Yaw, drop.Tilt, 0);
                        break;
                    }
                    int period = Hazard.Period(h.Kind, run.LegacyAlarm);
                    float left = period - (h.Beat(run.Ticks, run.LegacyAlarm) - 1 + alpha);
                    if (left > Hazard.Lean + Hazard.Crash) return false;
                    float t = 1 - Rules.Clamp((left - Hazard.Crash) / Hazard.Lean, 0, 1), fall = 1 - Rules.Clamp(left / Hazard.Crash, 0, 1);
                    if (p.Kind == PieceKind.Shade) { scale = new Vector3(.25f + .85f * t, 1, .25f + .85f * t); at.Y += .09f; break; }
                    at += new Vector3(h.Along.X, 0, h.Along.Z) * (-1.15f + .55f * t + .6f * fall) + Vector3.UnitY * (4.3f * (1 - fall * fall));
                    turn = Quaternion.CreateFromYawPitchRoll(p.Yaw, .5f * t + 1.6f * fall + (left > Hazard.Crash ? .06f * Sin(time * 21) : 0), 0);
                    break;
                }
                case PieceKind.Bells:
                case PieceKind.Spores:
                {
                    var h = plan.Hazards[p.Index];
                    int period = Hazard.Period(h.Kind, run.LegacyAlarm);
                    float beat = h.Beat(run.Ticks, run.LegacyAlarm) - 1 + alpha, breath = beat - (period - Hazard.Breath), swell = Rules.Clamp(1 + breath / Hazard.Swell, 0, 1);
                    if (p.Kind == PieceKind.Bells)
                    {
                        if (breath > 0) swell = 1 - Rules.Clamp(breath / 14, 0, 1);
                        scale = new Vector3(1 + .3f * swell, 1 + .12f * swell + .015f * Sin(time * 1.7f + p.Index), 1 + .3f * swell);
                        break;
                    }
                    if (breath < 0) return false;
                    float open = Rules.Ease(Rules.Clamp(breath / 12, 0, 1));
                    scale = new Vector3(h.Reach * (.3f + .7f * open), 1, h.Reach * (.3f + .7f * open));
                    break;
                }
                case PieceKind.Bricks:
                {
                    float most = run.ChimneyDelay, near = 0;
                    for (int seat = 0; seat < run.Doze.Length; seat++) if (run.Nook[seat] == p.Index && run.Doze[seat] > 0) near = Max(near, (run.Doze[seat] - 1 + alpha) / most);
                    if (near < .4f) return false;
                    float drop = Rules.Clamp((near - .86f) / .14f, 0, 1);
                    at += Vector3.UnitY * (4.9f * (1 - drop * drop)) + Vector3.Transform(Vector3.UnitZ, turn) * (-1.5f * (1 - drop));
                    at.X += near < .86f ? .03f * Sin(time * 27) : 0;
                    break;
                }
                case PieceKind.Lid:
                {
                    // It grinds back over the far edge, and at last leans there.
                    float open = Pried(p.Index, before, run, alpha), slip = open * open * (3 - 2 * open), over = Rules.Clamp((open - .8f) / .2f, 0, 1);
                    var back = Vector3.Transform(-Vector3.UnitZ, turn);
                    at += back * (.5f * slip + .22f * over) - Vector3.UnitY * (.2f * over);
                    if (before.Lids[p.Index] != run.Lids[p.Index]) at += new Vector3(Sin(time * 61), 0, Cos(time * 53)) * .004f;
                    turn = Quaternion.CreateFromYawPitchRoll(p.Yaw + .07f * slip, -.62f * over, 0);
                    break;
                }
                case PieceKind.Hand:
                {
                    if (!run.Stirring(p.Index)) return false;
                    // Out from under the lid, slowly, then all at once.
                    float t = Rules.Clamp((Pried(p.Index, before, run, alpha) - RunRules.PryTell) / (1 - RunRules.PryTell), 0, 1);
                    at += Vector3.Transform(Vector3.UnitZ, turn) * (-.2f + .42f * t);
                    turn = Quaternion.CreateFromYawPitchRoll(p.Yaw + .2f * Sin(time * 3), .1f * Sin(time * 5) + .25f * t, 0);
                    break;
                }
                case PieceKind.Flies:
                    if (run.Lids[p.Index] == RunRules.PryTicks) at.Y += .3f;
                    at += new Vector3(.3f * Sin(time * 1.3f), .22f + .08f * Sin(time * 2.1f), .2f * Cos(time * 1.7f));
                    turn = Quaternion.CreateFromYawPitchRoll(time * 5.2f, .5f * Sin(time * 3.1f), .4f * Cos(time * 2.3f));
                    break;
                case PieceKind.Rag:
                    // Blown outward by whatever breathes in there.
                    if (run.Lids[p.Index] == RunRules.PryTicks) return false;
                    turn = Quaternion.CreateFromYawPitchRoll(p.Yaw + .12f * Sin(time * 1.9f), .75f - .6f * Pow(Max(0, Sin(time * 1.15f)), 2) + .05f * Sin(time * 9), 0);
                    break;
                case PieceKind.Water:
                {
                    float deep = before.Flood + (run.Flood - before.Flood) * alpha;
                    if (deep < .03f) return false;
                    at.Y += deep;
                    break;
                }
                case PieceKind.Book:
                {
                    bool up = run.Flying(out bool warn);
                    if (!up && !warn) return false;
                    float a = p.Yaw + time * (up ? 1.9f + .25f * p.Index : .3f), r = 1.1f + .38f * p.Index, y = up ? 1.1f + .27f * p.Index + .35f * Sin(time * 2.2f + p.Yaw) : 2.6f + .1f * Sin(time * 14 + p.Index);
                    at += new Vector3(Sin(a) * r, y, Cos(a) * r);
                    turn = Quaternion.CreateFromYawPitchRoll(a + PI / 2, .3f * Sin(time * 3 + p.Index), .5f);
                    scale = new Vector3(1, .35f + .9f * Abs(Sin(time * (up ? 9 : 4) + p.Index * 1.3f)), 1);
                    break;
                }
            }
            pose = Matrix4x4.CreateScale(scale) * Matrix4x4.CreateFromQuaternion(turn) * Matrix4x4.CreateTranslation(at);
            return true;
        }
    }

    internal sealed partial class Fittings
    {
        internal const float JibHeight = 4.1f;

        // On the middle of the top, like the box itself.
        internal static Fittings RottenBoards(in Built b)
        {
            var f = new Fittings();
            bool longX = b.Half.X >= b.Half.Z;
            float across = (longX ? b.Half.X : b.Half.Z) * 2;
            // Planks run from beam to beam, some short, some with a hole. The
            // sound ones are all there, and bow in the middle from long use.
            const int n = 5;
            for (int i = 0; i < n; i++)
            {
                float t = (i + .5f) / n - .5f, r = Rules.Unit((ulong)(b.Key * 9 + 5), (ulong)i), w = across / n - .03f - .02f * r;
                float length = (longX ? b.Half.Z : b.Half.X) * 2 * (r < .25f && !b.Firm ? .72f : 1);
                var plank = new Fittings();
                if (b.Firm) foreach (int s in Sides) plank.Add(Board(w, length * .5f, Dye(0x86735a, 0x63543f, r)), new Vector3(0, -.028f, s * length * .25f), 0, s * -.11f, 0);
                else plank.Block(default, w, .05f, length, Dye(0x6b5a45, 0x3f3a30, r), Wood, .006f);
                f.Add(plank, new Vector3(longX ? t * across : 0, -.03f - .012f * r, longX ? 0 : t * across), longX ? .03f * (r - .5f) : PI / 2 + .03f * (r - .5f), .015f * (r - .5f), .03f * (r - .5f));
            }
            return f;
        }

        // What comes out from between two planks.
        internal static Fittings Crumbs()
        {
            var f = new Fittings();
            for (int i = 0; i < 16; i++)
            {
                float a = i * 2.4f, r = .55f * Rules.Unit(71, (ulong)i), size = .006f + .008f * Rules.Unit(72, (ulong)i);
                f.Lump(new Vector3(Sin(a) * r, -.22f * Rules.Unit(73, (ulong)i), Cos(a) * r), new Vector3(size, size, size), 0x9c8a6e, Matte, 4, 2);
            }
            return f;
        }

        static Fittings Board(float wide, float length, uint color)
        {
            var f = new Fittings();
            f.Block(default, wide, .05f, length + .01f, color, Wood, .006f);
            return f;
        }

        internal static Fittings HungRaft(in Built b)
        {
            var f = new Fittings();
            float w = b.Half.X * 2, d = b.Half.Z * 2;
            f.Block(-Y * .05f, w, .1f, d, 0x6f6a60, Metal, .02f);
            for (int i = 0; i < 6; i++) f.Block(new Vector3(0, .003f, (i - 2.5f) * d / 6), w - .16f, .03f, d / 6 - .03f, i % 2 == 0 ? 0x70593eu : 0x634e37u, Wood, .006f);
            foreach (int x in Sides) foreach (int z in Sides)
            {
                var a = new Vector3(x * (b.Half.X - .07f), 0, z * (b.Half.Z - .07f));
                f.Rod(a, new Vector3(x * .1f, RaftHang, z * .1f), .022f, .022f, Iron, Metal, 5, false, false);
                f.Rod(a - Y * .1f, a + Y * .12f, .05f, .05f, Bronze, Metal, 6);
            }
            f.Block(Y * RaftHang, .5f, .16f, .5f, 0x4a4540, Metal, .02f);
            foreach (int x in Sides) f.Rod(new Vector3(x * .2f, RaftHang + .16f, -.09f), new Vector3(x * .2f, RaftHang + .16f, .09f), .13f, .13f, Bronze, Metal, 9);
            return f;
        }
        internal const float RaftHang = 3.7f;

        internal static Fittings RisingWall(in Built b, float ground)
        {
            var f = new Fittings();
            bool longX = b.Half.X > b.Half.Z;
            const float unit = 1.35f;
            int n = (int)Round(Riser.Half * 2 / unit);
            for (int row = -1; row < 5; row++)
            for (int i = 0; i < n + 1; i++)
            {
                float r = Rules.Unit((ulong)b.Key + 77, (ulong)(row * 40 + i + 50)), x0 = Max(-Riser.Half, -Riser.Half + (i - (row & 1) * .5f) * unit), x1 = Min(Riser.Half, -Riser.Half + (i + 1 - (row & 1) * .5f) * unit);
                if (x1 - x0 < .1f) continue;
                // Still wet from below, and a row of iron teeth along the top.
                float y0 = row * .68f, y1 = y0 + .68f;
                f.Masonry(new Vector3(longX ? (x0 + x1) / 2 : 0, (y0 + y1) / 2, longX ? 0 : (x0 + x1) / 2), longX ? x1 - x0 - .012f : Riser.Thick * 2 - .1f * r, y1 - y0 - .012f, longX ? Riser.Thick * 2 - .1f * r : x1 - x0 - .012f,
                    Dye(0x5f635c, 0x3a4238, r * .8f + (row < 1 ? .2f : 0)), .03f);
            }
            for (int i = 0; i < 24; i++)
            {
                float x = (i / 23f - .5f) * (Riser.Half * 2 - .3f);
                f.Rod(new Vector3(longX ? x : 0, Riser.Height, longX ? 0 : x), new Vector3(longX ? x : 0, Riser.Height + .34f, longX ? 0 : x), .035f, .004f, 0x5a5048, Metal, 4, false, false);
            }
            return f;
        }

        // Paint on stone. Every time round it seems to stand wider.
        internal static Fittings PaintedDoor(in Built b, int laps)
        {
            var f = new Fittings();
            float w = Max(b.Half.X, b.Half.Z) * 2, h = 2.3f;
            f.Block(Y * (h / 2), w, h, .18f, 0x8a857c, Matte, .01f);
            float z = .1f;
            void Flat(float x0, float y0, float x1, float y1, uint c, float o) =>
                f.Face(new Vector3(x0, y0, z + o), new Vector3(x1, y0, z + o), new Vector3(x1, y1, z + o), c, Matte, new Vector3(x0, y1, z + o));
            Flat(-.62f, 0, .62f, 2.12f, 0x3d5a63, .002f);
            Flat(-.54f, .02f, .54f, 2.04f, 0x5b3324, .004f);
            float gap = laps * .3f;
            if (laps > 0)
            {
                Flat(.54f - gap, .02f, .54f, 2.04f, 0x0c0d10, .006f);
                Flat(.54f - gap * .55f, .3f, .54f - gap * .4f, 1.5f, 0xd6a040, .008f);  // light, somewhere inside
            }
            for (int i = 0; i < 3; i++) Flat(-.5f, .5f + i * .6f, .5f - gap, .56f + i * .6f, 0x2f1a14, .007f);
            f.Lump(new Vector3(.4f - gap, 1.05f, z + .012f), new Vector3(.05f, .05f, .008f), 0xc99a3a, Matte, 8, 4);
            return f;
        }

        // Where the foot of a ladder to a floor is while that is drawn up. From
        // there it hangs in front of the floor's edge, away from the wall beside
        // it. The edge is .83 from the spot at its foot.
        internal static Point Stowed(RunPlan plan, in Spot foot, out Point along)
        {
            along = foot.Facing.Right;
            float x = (foot.At - plan.Maze.Bays[plan.Maze.Find(foot.At)].At).Dot(along);
            if (x > 0) { along = along * -1f; x = -x; }
            return foot.At + foot.Facing * .75f + along * (-5.1f - x);
        }

        // Leans towards what is behind it. Foot at the origin.
        internal static Fittings Rungs(in LadderFlight ladder)
        {
            var f = new Fittings();
            foreach (int s in Sides)
                f.Rod(new Vector3(s * ladder.Width, 0, 0), new Vector3(s * ladder.Crown, ladder.Height, ladder.Lean),
                    .035f, .03f, 0x76603f, Wood, 6);
            for (int i = 0; i < ladder.Count; i++)
            {
                float y = ladder.Level(i), z = ladder.Offset(y);
                f.Rod(new Vector3(-.23f, y, z), new Vector3(.23f, y, z), ladder.Radius, ladder.Radius,
                    i % 5 == 3 ? 0x8b7450u : 0x6b5636u, Wood, 5, false, false);
            }
            return f;
        }

        // Hangs from the origin.
        internal static Fittings SwingRope()
        {
            var f = new Fittings();
            for (int i = 0; i < 11; i++) f.Rod(-Y * (i * .33f), -Y * ((i + 1) * .33f), .026f, .026f, i % 2 == 0 ? 0x9a7c4cu : 0x86693eu, Weave, 6, false, false);
            for (int i = 0; i < 4; i++) f.Lump(-Y * (2.2f + i * .4f), new Vector3(.055f, .05f, .055f), 0xa5865a, Weave, 7, 5);
            f.Lump(-Y * 3.66f, new Vector3(.08f, .09f, .08f), 0x8d7046, Weave, 7, 5);
            return f;
        }

        // The iron turns about local X. Each cheek of the crescent meets
        // the same lowest point at -arm. Its full width is the strike width.
        internal static Fittings PendulumAxe(float arm)
        {
            var f = new Fittings();
            f.Rod(-X * PinEnd, X * PinEnd, .086f, .086f, Iron, Metal, 10);
            foreach (int e in Sides)
            {
                var pin = X * (PinEnd * e);
                f.Rod(pin - X * (e * .023f), pin + X * (e * .008f), .095f, .087f, Copper, Metal, 8);
                // A keyed end turns against the stationary brass bearing.
                f.Block(pin + X * (e * .016f), .028f, .137f, .038f, Bright, Metal, .006f);
            }
            const float bow = .34f;
            var socket = -Y * (arm - bow);
            f.Rod(default, socket, Shaft, Shaft, 0x474747, Metal, 8);
            f.Rod(socket + Y * .27f, socket + Y * .36f, .108f, .083f, Brass, Metal, 8);
            f.Rod(socket + Y * .39f, socket + Y * .427f, .08f, .08f, Copper, Metal, 8);
            f.Block(socket + Y * .04f, .18f, .49f, .237f, 0x434647, Metal, .027f);
            f.Rod(socket + Y * .17f, socket + Y * .29f, .151f, .126f, Iron, Metal, 8);
            f.Rod(socket - X * .125f, socket + X * .125f, .089f, .089f, Copper, Metal, 10);
            f.Rod(socket - X * .143f, socket + X * .143f, .053f, .053f, Brass, Metal, 6);
            const int count = 9;
            float Angle(int k) => k < 7 ? PI * .5f * k / 7 : PI * .5f + (k - 7) * .27f;
            foreach (int s in Sides)
            {
                Vector3 Side(float t, float r, float x) =>
                    socket + new Vector3(x, -bow * r * Cos(t), Hazard.AxeHalf * r * Sin(t) * s);
                var rivet = socket + Z * (s * .233f) - Y * .027f;
                f.Rod(rivet - X * .072f, rivet + X * .072f, .036f, .036f, Brass, Metal, 6);
                for (int i = 0; i < count; i++)
                {
                    // Include the widest point exactly, on both wings.
                    float a = Angle(i), b = Angle(i + 1);
                    foreach (int e in Sides)
                    {
                        var p = Side(a, .19f, e * .072f); var q = Side(b, .19f, e * .072f);
                        var u = Side(b, .80f, e * .038f); var v = Side(a, .80f, e * .038f);
                        var r = Side(b, .90f, e * .019f); var w = Side(a, .90f, e * .019f);
                        var x = Side(b, 1, 0); var y = Side(a, 1, 0);
                        if (Vector3.Cross(q - p, u - p).X * e >= 0)
                        {
                            f.Face(p, q, u, 0x656a69, Metal, v);
                            f.Face(v, u, r, 0x929899, Metal, w); f.Face(w, r, x, 0xdeddd3, Metal, y);
                        }
                        else
                        {
                            f.Face(q, p, v, 0x656a69, Metal, u);
                            f.Face(u, v, w, 0x929899, Metal, r); f.Face(r, w, y, 0xdeddd3, Metal, x);
                        }
                    }
                }
                float t = Angle(count);
                var a0 = Side(t, .19f, -s * .072f); var a1 = Side(t, .19f, s * .072f);
                var b0 = Side(t, .80f, -s * .038f); var b1 = Side(t, .80f, s * .038f);
                var c0 = Side(t, .90f, -s * .019f); var c1 = Side(t, .90f, s * .019f);
                f.Face(a1, a0, b0, Iron, Metal, b1);
                f.Face(b1, b0, c0, 0x858889, Metal, c1);
                f.Face(c1, c0, Side(t, 1, 0), 0xbfbebb, Metal);
            }
            return f;
        }

        // Local origin is the lower pin. Positive Z looks out into the alley.
        internal static Fittings StormShutter()
        {
            var f = new Fittings();
            const float w = Hazard.Shutter, wide = w / 4;
            for (int i = 0; i < 4; i++)
                f.Block(new Vector3((i + .5f) * wide, .4f, 0), wide - .008f, .78f, .065f, i == 1 ? 0x813c2cu : 0x994e33u, Wood);
            for (int j = 0; j < 2; j++)
            {
                float y = j == 0 ? .15f : .65f;
                f.Block(new Vector3(w * .43f, y, .039f), .84f * w, .073f, .028f, Iron, Metal);
                f.Rod(Y * (y - .10f), Y * (y + .10f), .046f, .046f, Copper, Metal, 6);
            }
            f.Block(new Vector3(w - .07f, .40f, .044f), .091f, .11f, .04f, Bright, Metal);
            return f;
        }

        internal static Fittings Crockery()
        {
            var f = new Fittings();
            for (int i = 0; i < 8; i++)
            {
                float angle = i * 2.4f;
                var q = new Vector3(Sin(angle), 0, Cos(angle)) * (.46f + .12f * (i % 4));
                f.Lump(q, new Vector3(.084f, .058f, .056f), i % 2 == 0 ? 0xbb734du : 0x894a2cu, Matte, 4, 3, .32f, (ulong)i);
            }
            return f;
        }

        internal static Fittings GlazedPot()
        {
            var f = FlowerPot();
            // The pale slip on the collar catches available light while
            // the cupboard behind it stays dark.
            f.Rod(Y * .222f, Y * .258f, .214f, .214f, 0xd7ba80, Matte, 10, false, false);
            return f;
        }

        internal static Fittings FlowerPot()
        {
            var f = new Fittings();
            f.Rod(default, Y * .26f, .13f, .19f, 0x9a5434, Matte, 10);
            f.Rod(Y * .22f, Y * .28f, .21f, .21f, 0xaa6040, Matte, 10);
            for (int i = 0; i < 7; i++) f.Rod(Y * .26f, new Vector3(.2f * Sin(i * 2.4f), .52f + .05f * (i % 3), .2f * Cos(i * 2.4f)), .012f, .004f, 0x5c6a34, Matte, 4, false, false);
            return f;
        }

        internal static Fittings Shadow()
        {
            var f = new Fittings();
            for (int i = 0; i < 14; i++)
            {
                float a = 2 * PI * i / 14, b = 2 * PI * (i + 1) / 14;
                f.Face(default, new Vector3(Sin(a), 0, Cos(a)), new Vector3(Sin(b), 0, Cos(b)), 0x34322e, Matte);
            }
            return f;
        }

        // A smooth skin through rings of points that share their corners.
        void Skinned(Vector3[,] at, uint[] tint, byte kind, bool inside)
        {
            int rings = at.GetLength(0), sides = at.GetLength(1), first = Vertices.Count;
            for (int j = 0; j < rings; j++)
            for (int i = 0; i < sides; i++)
            {
                var along = at[Math.Min(j + 1, rings - 1), i] - at[Math.Max(j - 1, 0), i];
                var round = at[j, (i + 1) % sides] - at[j, (i + sides - 1) % sides];
                var normal = Vector3.Normalize(Vector3.Cross(along, round));
                Vertices.Add(new Vertex(at[j, i], inside ? -normal : normal, tint[j], kind));
            }
            for (int j = 0; j + 1 < rings; j++)
            for (int i = 0; i < sides; i++)
            {
                int a = first + j * sides + i, b = first + j * sides + (i + 1) % sides, c = b + sides, d = a + sides;
                foreach (int n in inside ? new[] { a, b, c, a, c, d } : new[] { a, c, b, a, d, c }) Indices.Add(n);
            }
        }

        // Pale trumpets as tall as a child, with their mouths to the path.
        internal static Fittings TrumpetFlowers()
        {
            // Along the flower and out from the middle of it, for one a hand long.
            // The lining goes in as far as anybody can look, and there the throat closes.
            (float Along, float Wide)[] shape = { (0, .035f), (.14f, .050f), (.25f, .088f), (.325f, .160f), (.352f, .240f), (.330f, .305f) };
            const int sides = 20, blind = 2;
            var f = new Fittings();
            for (int i = 0; i < 6; i++)
            {
                float a = 2 * PI * i / 6 + .4f * Rules.Unit(5, (ulong)i), high = .7f + .6f * Rules.Unit(6, (ulong)i), size = .85f + .4f * Rules.Unit(7, (ulong)i);
                Vector3 outward = new Vector3(Sin(a), 0, Cos(a)), aside = new Vector3(outward.Z, 0, -outward.X);
                Vector3 foot = outward * .16f - Y * .05f, bend = outward * .2f + Y * high * 1.05f, neck = outward * .42f + Y * (high + .04f);
                var stem = new Vector3[6, 7];
                for (int j = 0; j < 6; j++)
                {
                    float t = j / 5f;
                    Vector3 on = foot * ((1 - t) * (1 - t)) + bend * (2 * t * (1 - t)) + neck * (t * t);
                    Vector3 way = Vector3.Normalize((bend - foot) * (1 - t) + (neck - bend) * t), up = Vector3.Cross(aside, way);
                    for (int k = 0; k < 7; k++) stem[j, k] = on + (aside * Cos(2 * PI * k / 7) + up * Sin(2 * PI * k / 7)) * (.026f - .008f * t);
                }
                f.Skinned(stem, new uint[] { 0x4c6636, 0x4f6a38, 0x55703a, 0x5b763e, 0x627c42, 0x6c8448 }, Weave, false);
                // It nods. Its rim is drawn out into five soft points, curls back and is as thin as a leaf.
                Vector3 line = Vector3.Normalize(outward - Y * (.18f + .3f * Rules.Unit(8, (ulong)i))), rise = Vector3.Cross(aside, line);
                var skin = new Vector3[shape.Length, sides];
                var lining = new Vector3[shape.Length - blind + 1, sides];
                for (int j = 0; j < shape.Length; j++)
                for (int k = 0; k < sides; k++)
                {
                    float turn = 2 * PI * k / sides, edge = Max(0, (j - 2) / 3f), point = Cos(5 * turn), thick = .005f * (1 - edge * edge);
                    float wide = shape[j].Wide * (1 + (.085f * point + .035f * Sin(2 * turn + i)) * edge * edge), along = shape[j].Along - (.022f * point + .016f * Sin(3 * turn + 2 * i)) * edge * edge;
                    var spoke = aside * Cos(turn) + rise * Sin(turn);
                    skin[j, k] = neck + (line * along + spoke * wide) * size;
                    if (j == 0) lining[0, k] = neck + (line * .11f + spoke * .004f) * size;
                    if (j >= blind) lining[j - blind + 1, k] = neck + (line * (along + .6f * thick) + spoke * (wide - thick)) * size;
                }
                uint petal = i % 2 == 0 ? 0xe2dac2u : 0xd8c4c0u, deep = i % 2 == 0 ? 0x8a6a3au : 0x7a4452u;
                uint On(float t, uint from) => Dye(from, petal, t);
                f.Skinned(skin, new[] { 0x7f9150u, On(.4f, 0x7f9150), On(.75f, 0x7f9150), On(.95f, 0x7f9150), petal, petal }, Weave, false);
                f.Skinned(lining, new[] { i % 2 == 0 ? 0x2e2414u : 0x2a1a1cu, On(.12f, deep), On(.5f, deep), On(.85f, deep), petal }, Weave, true);
                f.Rod(neck + line * .1f * size, neck + line * .33f * size + rise * .02f, .008f, .014f, 0xd8b858, Weave, 5);
            }
            return f;
        }

        internal static Fittings FallingBricks()
        {
            var f = new Fittings();
            for (int i = 0; i < 16; i++)
            {
                float a = i * 2.4f, r = .85f * Sqrt(i / 16f);
                var one = new Fittings();
                one.Block(default, .3f + .2f * (i % 2), .16f, .2f, i % 3 == 0 ? 0x744e40u : 0x8a6450u, Matte, .015f);
                f.Add(one, new Vector3(Sin(a) * r, .1f + .11f * (i % 4), Cos(a) * r), a, .5f * Sin(i), .4f * Cos(i * 2));
            }
            return f;
        }

        // Points along Z, palm down, with more finger than there should be.
        internal static Fittings DeadHand()
        {
            var f = new Fittings();
            f.Rod(-Z * .7f, -Z * .12f, .045f, .035f, 0x8f8a74, Matte, 7);
            f.Rod(new Vector3(.03f, .01f, -.7f), new Vector3(.02f, .01f, -.14f), .025f, .02f, 0x7a755f, Matte, 6);
            f.Lump(default, new Vector3(.075f, .035f, .13f), 0x8f8a74, Matte, 8, 5, .1f);
            for (int i = 0; i < 5; i++)
            {
                float x = (i - 2) * .034f, reach = i == 0 ? .1f : .17f - .02f * Abs(i - 2.5f);
                Vector3 a = new Vector3(x, 0, i == 0 ? -.03f : .09f), b = a + new Vector3(x * .6f - (i == 0 ? .05f : 0), .05f, reach), c = b + new Vector3(x * .2f, -.08f, reach * .7f);
                f.Rod(a, b, .014f, .012f, 0x9a957e, Matte, 5); f.Rod(b, c, .012f, .004f, 0x8a8570, Matte, 5);
            }
            return f;
        }

        // StepFlood measures a two metre fall at the sailor. The still fittings
        // take that bearing at court centre, before ice or moving loads.
        internal static Point SurgeWay(IIsland island, Point p, int index)
        {
            float Fall(Point axis) => BedLevel(island, p - axis) - BedLevel(island, p + axis);
            Point down = new Point(Fall(Maze.Ways[0]), Fall(Maze.Ways[1]));
            return down.Squared < .002f ? Maze.Ways[index & 3] : down.Unit;
        }

        // A continuous phase at the boundaries, measured along the fall at
        // the undercroft landmark. Bend the ripples round to the local push
        // inside each court. Never rotate large world coordinates per vertex.
        internal static WaterBrook.Piece Torrent(RunPlan plan, int index, IIsland island)
        {
            const int n = (int)Maze.Pitch;
            const float pace = 1.8f;
            var bay = plan.Maze.Bays[index];
            Point way = SurgeWay(island, bay.At, index);
            Point reach = way;
            foreach (var area in plan.Areas)
                if (area.Kind == AreaKind.Flood && area.Landmark >= 0)
                {
                    reach = SurgeWay(island, plan.Maze.Bays[area.Landmark].At, area.Landmark);
                    break;
                }
            float bend = Atan2(way.Dot(reach.Right), way.Dot(reach));
            // Foam reaches 1.2 m from a fitting in this court. The contact
            // tiles promise only one metre, so keep the whole court here.
            var fittings = new List<Built>();
            foreach (var b in plan.Built.All) if (b.Bay == index) fittings.Add(b);
            var corners = new BrookCorner[(n + 1) * (n + 1)];
            var faces = new ushort[n * n * 6];
            int next = 0;
            for (int z = 0; z <= n; z++)
            for (int x = 0; x <= n; x++)
            {
                Point off = new Point(x - n / 2, z - n / 2), p = bay.At + off;
                float near = 1.2f, y = BedLevel(island, p), wild = Rules.Unit(plan.Seed ^ 0x746f7272656e74, (ulong)((int)Round(p.X) * 4096 + (int)Round(p.Z) + (1 << 24)));
                foreach (var b in fittings) if (b.Top > y + RunRules.SurgeDeep) near = Min(near, b.Gap(p));
                float rim = Max(Abs(off.X), Abs(off.Z));
                float angle = bend * Rules.Ease((n / 2 - rim) / 4);
                Point flow = reach * Cos(angle) + reach.Right * Sin(angle);
                float travel = bay.At.Dot(reach) + off.Dot(flow);
                float across = bay.At.Dot(reach.Right) + off.Dot(flow.Right);
                int here = z * (n + 1) + x;
                corners[here] = new BrookCorner
                {
                    Position = new Vector3(off.X, y - bay.Y, off.Z), Travel = travel / pace, Across = across, Deep = RunRules.SurgeDeep, Speed = pace * (.7f + .6f * wild),
                    WayX = Tone(flow.X), WayZ = Tone(flow.Z), White = (byte)(255 * Rules.Clamp(.12f + .38f * wild * wild + .5f * (1.2f - Max(0, near)) / 1.2f + (rim > 5.4f ? .2f : 0), 0, 1)),
                    Share = 255, Pitch = 4, Bank = (byte)(40 * rim), Middle = (byte)(255 * pace / 4), Valley = 12
                };
                if (x == 0 || z == 0) continue;
                int over = here - n - 1;
                faces[next++] = (ushort)(over - 1);
                faces[next++] = (ushort)(here - 1);
                faces[next++] = (ushort)over;
                faces[next++] = (ushort)over;
                faces[next++] = (ushort)(here - 1);
                faces[next++] = (ushort)here;
            }
            return WaterBrook.Finish(corners, faces);

            static byte Tone(float v) => (byte)(v * 127 + 128.5f);
        }

        // Lies open, spine down. Beating is a matter of squeezing it flat.
        internal static Fittings OpenBook()
        {
            var f = new Fittings();
            foreach (int s in Sides)
            {
                Vector3 a = new Vector3(0, 0, -.16f), b = new Vector3(0, 0, .16f), c = new Vector3(s * .24f, .16f, .16f), d = new Vector3(s * .24f, .16f, -.16f);
                if (s > 0) { f.Face(a, b, c, 0xe2d6b8, Weave, d); f.Face(b - Y * .012f, a - Y * .012f, d - Y * .012f, 0x5f2b28, Weave, c - Y * .012f); }
                else { f.Face(b, a, d, 0xe2d6b8, Weave, c); f.Face(a - Y * .012f, b - Y * .012f, c - Y * .012f, 0x5f2b28, Weave, d - Y * .012f); }
                Vector3 e = new Vector3(s * .17f, .2f, 0);
                if (s > 0) f.Face(a, b, e + Z * .15f, 0xf0e6cc, Weave, e - Z * .15f); else f.Face(b, a, e - Z * .15f, 0xf0e6cc, Weave, e + Z * .15f);
            }
            return f;
        }

        internal static Fittings Glow(GlowKind kind)
        {
            var f = new Fittings();
            switch (kind)
            {
                case GlowKind.Candle: f.Fire(default, .075f, 3, .008f); break; // near by the flame is air instead, see PuzzleAir
                case GlowKind.Fire: f.Coals(-Y * .10f, .24f, 12, true, 4); break; // what burns over them is air
                default: f.Rod(-Y * .08f, Y * .1f, .06f, .055f, kind == GlowKind.Cold ? 0xa9d4ffu : kind == GlowKind.Green ? 0x9ff0b0u : 0xffbe62u, Glass, 8); break;
            }
            return f;
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using Labyrinth.Motion;
using Labyrinth.Simulation;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Nobody climbs bare stone. Every ladder and every rope of the rules is
        // drawn, in front of the wall and not inside it, reaches what it leads
        // to, and hangs out of reach until somebody lets it down.
        static void CheckLadders(IIsland island, RunPlan plan, MazePieces live)
        {
            // All of them at once, for one fault often has the cause of the next.
            var faults = new List<string>();
            void Want(bool good, string fault) { if (!good && !faults.Contains(fault)) faults.Add(fault); }
            for (int i = 0; i < live.Shapes.Count; i++)
                Want(live.Shapes[i].Indices.Count > 0, $"seed {island.Seed} has nothing to draw for piece {i} of the maze");
            var up = new RunState(plan);
            var down = new RunState(plan);
            for (int i = 0; i < plan.Spots.Count; i++) if (plan.Spots[i].Kind == SpotKind.Ladder) down.Spots[i] |= RunState.Opened;
            var stones = island.MasonryBlocks().Select(b => b.Wall).ToArray();
            var shelter = island.EntranceShelter();
            int walls = 0, floors = 0, ropes = 0, uneven = 0;
            for (int i = 0; i < plan.Spots.Count; i++)
            {
                var s = plan.Spots[i];
                if (shelter != null && s.Kind is SpotKind.Hold or SpotKind.Ladder or SpotKind.Swing)
                {
                    int ticks = plan.Haul(s.Link);
                    Point previous = s.At;
                    float feet = s.Y;
                    for (int k = 0; k <= ticks; ++k)
                    {
                        plan.Carry(s.Link, k / (float)ticks, out Point by, out float y);
                        if (shelter.Crosses(previous, feet, by, y, Mechanics.SailorRadius, Mechanics.SailorHeight))
                        {
                            Want(false, $"seed {island.Seed}, {s.Kind} at {s.At} passes through the outer guide head");
                            break;
                        }
                        previous = by;
                        feet = y;
                    }
                }
                // Loose holds and fitted ladders both have to carry feet
                // above the dressed stones, including a lintel at the end.
                if (s.Kind == SpotKind.Hold || s.Kind == SpotKind.Ladder && s.Arg < 2 && plan.Spots[s.Link].Arg < 2)
                {
                    Point wallAt = (s.At + plan.Spots[s.Link].At) * .5f;
                    float clearHeight = plan.Brow(s.Link);
                    // At a higher fitted brow, reopen partway up the same
                    // face. The remaining ascent absorbs the extra rise.
                    float rise = clearHeight - plan.Crest(wallAt, s.Facing.Right) - .1f;
                    if (rise > .1f && clearHeight - s.Y > 10)
                    {
                        int duration = plan.Haul(s.Link);
                        float nextTime = .25f + 1f / duration;
                        plan.Carry(s.Link, .25f, out var by, out float ordinary);
                        plan.Carry(s.Link, nextTime, out var expectedAt, out float expected);
                        float saved = ordinary - rise * .5f;
                        plan.Carry(s.Link, nextTime, out var next, out float height, by, saved, duration);
                        Want(next.Equals(expectedAt) && height > saved && height < expected - .2f * rise,
                             $"seed {island.Seed}, {s.Kind} at {wallAt} missed its next step from {saved:F2} to {height:F2}");

                        // A save taken on the crossing can already be inside
                        // a new course. It must clear the stone immediately,
                        // keeping both the crossing clock and foot clearance.
                        plan.Carry(s.Link, .5f, out var on, out float apex);
                        float lower = apex - Stonework.Thickness;
                        float after = .5f + 1f / duration;
                        plan.Carry(s.Link, after, out var across, out float above);
                        if (stones.Any(w => w.Contains(on) && w.Contains(across) &&
                            w.Top > lower && MathF.Abs(above - w.Top - .1f) < .001f))
                        {
                            plan.Carry(s.Link, after, out var resumed, out float feet, on, lower, duration);
                            Want(resumed.Equals(across) && MathF.Abs(feet - lower - Stonework.Thickness) < .001f,
                                 $"seed {island.Seed}, {s.Kind} at {wallAt} left the saved crossing at {lower:F2} for {feet:F2}");
                        }
                    }
                    foreach (var stone in stones)
                        for (int side = -1; side <= 1; side++)
                            if (stone.Contains(wallAt + s.Facing.Right * (.5f * side), .3f))
                                Want(clearHeight > stone.Top, $"seed {island.Seed}, {s.Kind} at {wallAt}: {clearHeight:F2} under stone at {stone.Top:F2}");
                }
                if (s.Kind is not (SpotKind.Ladder or SpotKind.Swing)) continue;
                var other = plan.Spots[s.Link];
                string name = $"seed {island.Seed}, {plan.AreaAt(s.At)}: the {(s.Kind == SpotKind.Swing ? "rope" : "ladder")} at {s.At}";
                if (s.Kind == SpotKind.Swing)
                {
                    if (s.Link < i) continue;
                    ropes++;
                    Want(live.Pieces.Count(p => p.Kind == PieceKind.Rope && p.Index == i) == 1 && Drawn(live, PieceKind.Rope, i, up, out _), $"{name} is not drawn");
                    continue;
                }
                if (s.Arg == 1 && other.Arg == 2) continue; // the head of one that stands on the ground
                if (i < s.Link)
                {
                    CheckRungPose(plan, i, s.Link, down);
                    CheckRungPose(plan, s.Link, i, down);
                }
                bool floor = s.Arg == 2;
                if (floor) floors++; else walls++;
                if (!floor && s.Arg == 0 && MathF.Abs(s.Y - other.Y) >= 1.6f) uneven++;
                Want(live.Pieces.Count(p => p.Kind == PieceKind.Ladder && p.Index == i) == 1, $"{name} is not drawn once");
                bool drawn = Drawn(live, PieceKind.Ladder, i, down, out var let) & Drawn(live, PieceKind.Ladder, i, up, out var hung);
                Want(drawn, $"{name} is not always drawn");
                if (!drawn) continue;
                float brow = plan.Brow(s.Link), foot = let.Min(v => v.Y), head = let.Max(v => v.Y);
                Want(!floor && brow > plan.Crest((s.At + other.At) * .5f, s.Facing.Right) || floor && brow > other.Y, $"{name} leads to {brow:F2} and through the wall");
                Want(head > brow + .1f && head < brow + 1, $"{name} ends at {head:F2} for an edge at {brow:F2}");
                // On a slope the lower rail stands on the ground and the upper
                // one is dug in, by a foot at most.
                float over = float.MinValue, under = float.MaxValue;
                foreach (var v in let.Where(v => v.Y < foot + .1f))
                {
                    float gap = v.Y - island.Sample(new Point(v.X, v.Z)).Y;
                    over = MathF.Max(over, gap); under = MathF.Min(under, gap);
                }
                Want(over < .02f && under > -.3f, $"{name} stands {over * 100:F0} cm over the ground with one rail and {-under * 100:F0} cm in it with the other");
                Want(hung.Min(v => v.Y) > s.Y + MathF.Min(2.1f, brow - s.Y - .7f), $"{name} can be reached while it is drawn up");
                foreach (var (form, how) in new[] { (let, "let down"), (hung, "drawn up") })
                {
                    foreach (var w in stones)
                        if (w.Contains(s.At, 4) && form.Any(v => v.Y < w.Top && w.Contains(new Point(v.X, v.Z)))) faults.Add($"{name}, {how}, is inside a wall that ends at {w.Top:F2}");
                    foreach (var b in plan.Built.All)
                        if (b.Kind is not (BuiltKind.Riser or BuiltKind.Raft) && b.At.Distance(s.At) < 9 &&
                            form.Any(v => v.Y < b.Top && v.Y > b.Bottom && MathF.Abs(v.X - b.At.X) < b.Half.X && MathF.Abs(v.Z - b.At.Z) < b.Half.Z))
                            faults.Add($"{name}, {how}, is inside a {b.Kind} at {b.At}, {b.Bottom:F2} to {b.Top:F2}");
                }
                // At the top it all but touches what it leans on, and whoever
                // climbs hangs in front of the rungs and not among them.
                float Along(Vector3 v) => (new Point(v.X, v.Z) - s.At).Dot(s.Facing);
                float edge = s.At.Distance(other.At) * .5f - Stonework.Thickness * .5f;
                if (floor)
                {
                    var deck = plan.Built.All.FirstOrDefault(b => b.Kind == BuiltKind.Deck && MathF.Abs(b.At.X - other.At.X) < b.Half.X && MathF.Abs(b.At.Z - other.At.Z) < b.Half.Z && MathF.Abs(b.Top - other.Y) < .1f);
                    edge = (deck.At - s.At).Dot(s.Facing) - (MathF.Abs(s.Facing.X) > .5f ? deck.Half.X : deck.Half.Z);
                }
                // Drawn up it hangs along the edge of its floor, above the ground.
                if (floor)
                    Want(MathF.Abs(hung.Max(v => v.Y) - other.Y) < .05f && hung.All(v => v.Y > island.Sample(new Point(v.X, v.Z)).Y + .6f),
                        $"{name} hangs {hung.Min(v => v.Y - island.Sample(new Point(v.X, v.Z)).Y):F2} over the ground, its upper rail at {hung.Max(v => v.Y):F2} beside a floor at {other.Y:F2}");
                foreach (var (form, how) in new[] { (let, "let down"), (hung, "drawn up") })
                {
                    float near = edge - form.Where(v => v.Y > brow - .6f && v.Y < brow).Select(Along).DefaultIfEmpty(-9).Max();
                    Want(near > 0 && near < .15f, $"{name}, {how}, leans {near * 100:F0} cm off its edge");
                }
                for (float u = .1f; u < .5f; u += .1f)
                {
                    plan.Carry(s.Link, u, out Point at, out float y);
                    if (y > brow - .5f) break;
                    float hand = (at - s.At).Dot(s.Facing), rung = let.Where(v => MathF.Abs(v.Y - y) < .6f).Select(Along).DefaultIfEmpty(9).Min();
                    Want(rung - hand > .1f && rung - hand < .55f, $"{name} is {(rung - hand) * 100:F0} cm in front of whoever climbs it at {y:F2}");
                }
            }
            Console.WriteLine($"seed {island.Seed}: {walls} ladders on walls ({uneven} between floors of different heights), {floors} to floors, {ropes} ropes to swing on, {faults.Count} faults");
            Require(faults.Count == 0, string.Join("\n", faults.Take(40)));
        }

        // Observe at sixty poses a second in both directions. A planted
        // boot cannot drift or take an extra step between rendered rungs.
        static void CheckRungPose(RunPlan plan, int from, int to, RunState state, bool returnTrip = false)
        {
            bool watch = plan.Lookout?.Index == to;
            int ticks = watch ? plan.Lookout.Ticks : plan.Haul(to);
            int contacts = 0;
            for (int seat = 0; seat < Rules.Crew; seat++)
            {
                var shape = BodyShape.For((ulong)seat);
                var motion = new BodyMotion(shape);
                var v = state.Crew[seat];
                v.ClimbTo = (short)to;
                for (int k = 1; k < ticks * 2; k++)
                {
                    v.Climb = (byte)(ticks - k / 2);
                    float u = k * .5f / ticks;
                    Point at;
                    float y;
                    if (watch)
                    {
                        u = TimberLookout.Progress(k * .5f, ticks, returnTrip);
                        plan.Lookout.Climb(u, out at, out y);
                    }
                    else plan.Carry(to, u, out at, out y);
                    float yaw = plan.Spots[from].Facing.Yaw + (watch && !returnTrip ? MathF.PI : 0);
                    var support = new FootSupport(at, y);
                    var input = new BodyInput(at, y, yaw, default, support, support) { Life = Condition.Awake };
                    BodyMotion.OnLadder(ref input, plan, state, seat);
                    BodyPose pose = motion.Step(input, 1f / 60);
                    var f = input.Ladder;
                    if (watch && y > plan.Lookout.Floor + .001f && !plan.Lookout.Over(at))
                    {
                        if (!HoldsRung(f, pose.LeftArm.Hand) && !HoldsRung(f, pose.RightArm.Hand))
                            throw new InvalidDataException($"seed {plan.Seed} ladder {from} to {to}: seat {seat} has no handhold at {k}/{ticks*2}, y={y:F3}, return={returnTrip}");
                    }
                    if (f.Count == 0 || pose.Grip < .999f) continue;
                    if (pose.LeftArm.GripError > .003f || pose.RightArm.GripError > .003f ||
                        MathF.Abs(Vector3.Distance(pose.LeftArm.Elbow, pose.LeftArm.Hand) - shape.Forearm) > .001f)
                        throw new InvalidDataException($"seed {plan.Seed} ladder {from} to {to}: seat {seat} cannot hold at {y:F2}");
                    var foot = pose.LeftFoot.Planted ? pose.LeftFoot : pose.RightFoot;
                    if (!foot.Planted) continue;
                    if (watch)
                    {
                        Point sole = new Point(foot.Sole.X, foot.Sole.Z);
                        if (MathF.Abs(foot.Sole.Y - f.Bottom) < .001f && sole.Distance(plan.Lookout.Toe) < .2f ||
                            MathF.Abs(foot.Sole.Y - plan.Lookout.Deck) < .001f && plan.Lookout.Over(sole)) continue;
                    }
                    float index = MathF.Round((foot.Sole.Y - f.Bottom - f.First - f.Radius) / f.Step);
                    float level = f.Bottom + f.First + index * f.Step;
                    Point ball = new Point(foot.Sole.X, foot.Sole.Z) + f.Forward * .096f;
                    if (index < 0 || index >= f.Count || MathF.Abs(level + f.Radius - foot.Sole.Y) > .001f ||
                        MathF.Abs((ball - f.Axis(level)).Dot(f.Forward)) > .001f)
                        throw new InvalidDataException($"seed {plan.Seed} ladder {from} to {to}: seat {seat} missed rung {index} at {k}/{ticks*2}, y={y:F3}, return={returnTrip}");
                    contacts++;
                }
                v.Climb = 0; v.ClimbTo = -1;
            }
            Require(contacts > 0, $"seed {plan.Seed} ladder {from} to {to} never takes a climber's weight");
        }

        static bool HoldsRung(in LadderFlight f, Vector3 hand)
        {
            if (f.Count == 0) return false;
            Point at = new Point(hand.X, hand.Z);
            float over = MathF.Max(0, hand.Y - f.Bottom - f.Height);
            Point axis = f.Axis(hand.Y - over) + f.Forward * (over * TimberLookout.HandLean / TimberLookout.HandHeight);
            float across = MathF.Abs((at - axis).Dot(f.Forward.Right));
            if (MathF.Abs((at - axis).Dot(f.Forward)) > .003f) return false;
            if (MathF.Abs(across - f.Width) < .003f && over <= TimberLookout.HandHeight) return true;
            int rung = (int)MathF.Round((hand.Y - f.Bottom - f.First) / f.Step);
            return rung >= 0 && rung < f.Count && across <= f.Width && MathF.Abs(hand.Y - f.Bottom - f.Level(rung)) < .003f;
        }

        static bool Drawn(MazePieces live, PieceKind kind, int index, RunState run, out List<Vector3> points)
        {
            points = new List<Vector3>();
            foreach (var piece in live.Pieces)
            {
                if (piece.Kind != kind || piece.Index != index || !live.Pose(piece, run, run, 1, 0, out int shape, out Matrix4x4 pose)) continue;
                foreach (var v in live.Shapes[shape].Vertices) points.Add(Vector3.Transform(v.Position, pose));
            }
            return points.Count > 0;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Rendering;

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
            int walls = 0, floors = 0, ropes = 0, uneven = 0;
            for (int i = 0; i < plan.Spots.Count; i++)
            {
                var s = plan.Spots[i];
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
                    foreach (var w in island.Walls)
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

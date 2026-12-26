using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    internal static partial class Settlement
    {
        // A level bearing can leave a steep edge on an otherwise gentle
        // bank. Fan the entrance into that edge only where grading has
        // taken support from a doorway or an established journey.
        internal static void FitApproaches(TownSurvey town)
        {
            var plan = town.Plan;
            foreach (var plot in plan.Plots)
            {
                Point n = Cardinal(plot.Door - plot.Walls.Center);
                Point door = plot.Door - n;
                if (Steepened(plan, door, n, out float left, out float right))
                    EaseBank(town, door, n, Level(plan, plot), left, right);
            }
        }

        // Existing foot traffic can arrive obliquely. Extend either
        // side of the ramp only where its worn shoulder lost footing.
        static bool Steepened(Plan plan, Point door, Point n, out float left, out float right)
        {
            const float d = Foundations.Cell;
            left = -1.55f;
            right = 1.55f;
            Point foot = Snap(door * (1 / d)) * d;
            bool changed = false;
            for (int i = 2; i <= 8; ++i)
            for (int j = -6; j <= 6; ++j)
            {
                Point p = foot + n * (i * d) + n.Right * (j * d);
                var bare = plan.Natural(p);
                var bed = plan.Ground.Apply(bare, p);
                if (bare.Depth > 0 || bed.Depth > 0 || Abs(j) > 3 && bed.Wear < .35f) continue;
                if (!Lost(d) && !Lost(-d)) continue;
                left = Min(left, j * d);
                right = Max(right, j * d);
                changed = true;

                // Both right-angle corners are in the world grid,
                // irrespective of which direction the door faces.
                bool Lost(float step)
                {
                    Point x = p + new Point(step, 0), z = p + new Point(0, step);
                    var a = plan.Natural(x);
                    var b = plan.Natural(z);
                    return Foundations.Bears(a.Y - bare.Y, b.Y - bare.Y) &&
                           !Foundations.Bears(plan.Ground.Apply(a, x).Y - bed.Y, plan.Ground.Apply(b, z).Y - bed.Y);
                }
            }
            return changed;
        }

        static void EaseBank(TownSurvey town, Point door, Point n, float level, float left, float right)
        {
            var plan = town.Plan;
            const float grade = .42f; // Same two-axis allowance as a rigid bearing.
            float sign = Sign(level - plan.Natural(door).Y);
            if (sign == 0) return;
            // Work in signed height to handle both fills and cuts. Dry
            // untouched edges bound what can be gained at the next node.
            var shoulders = new List<(Point at, float height)>();
            var moves = new List<(Point at, float height, float limit)>();
            Point origin = Snap(door);
            const int length = 9, half = 6;
            for (int i = 1; i <= length; i++)
            for (int j = -half; j <= half; j++)
            {
                Point p = origin + n * i + n.Right * j;
                float along = (p - door).Dot(n) - Apron;
                float side = (p - door).Dot(n.Right);
                float across = Max(0, Max(left - side, side - right));
                float limit = sign * level - grade * Sqrt(along * along + across * across);
                var bed = plan.Sample(p);
                float y = sign * bed.Y;
                if (i == 1 || i == length || Abs(j) == half || y >= limit ||
                    !FreeBank(town, p, sign < 0 ? limit - y : 0))
                    shoulders.Add((p, y));
                else
                    moves.Add((p, y, limit));
            }
            var cuts = new Dictionary<Point, short>();
            foreach (var item in moves)
            {
                float cap = item.limit;
                foreach (var stop in shoulders)
                {
                    if (stop.height >= cap) continue;
                    cap = Min(cap, stop.height + grade * item.at.Distance(stop.at));
                }
                short cm = Cm(cap - item.height);
                if (cm > 0) cuts.Add(item.at, (short)(sign * cm));
            }
            if (cuts.Count == 0 || !KeepSupport(plan, cuts)) return;
            foreach (var change in cuts)
            {
                if (change.Value == 0) continue;
                var at = change.Key;
                ref var ground = ref plan.Ground.Edit((int)at.X, (int)at.Z);
                ground.Rise = checked((short)(ground.Rise + change.Value));
                ground.Clear = Math.Max(ground.Clear, Fraction(Abs(change.Value) * .02f));
            }
        }

        // Crossfall can still leave a steep lip. Protect every
        // previously supporting face. A correction spends one
        // centimetre of the deepest proposal touching the face.
        // Leave the ground alone if no face would regain support.
        static bool KeepSupport(Plan plan, Dictionary<Point, short> cuts)
        {
            var examined = new HashSet<Point>();
            var faces = new List<(Point p, Point x, Point z, float u, float v, bool firm)>();
            foreach (var node in cuts.Keys)
            for (int i = -2; i <= 2; i++)
            for (int j = -2; j <= 2; j++)
            {
                Point p = node + new Point(i, j) * Foundations.Cell;
                if (!examined.Add(p)) continue;
                float y = plan.Sample(p).Y;
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    float d = sign * Foundations.Cell;
                    Point x = p + new Point(d, 0), z = p + new Point(0, d);
                    float u = plan.Sample(x).Y - y, v = plan.Sample(z).Y - y;
                    faces.Add((p, x, z, u, v, Foundations.Bears(u, v)));
                }
            }

            bool changed, gain;
            do
            {
                changed = gain = false;
                foreach (var face in faces)
                {
                    float rise = ChangeAt(face.p);
                    bool firm = Foundations.Bears(face.u + (ChangeAt(face.x) - rise), face.v + (ChangeAt(face.z) - rise));
                    if (!face.firm) { gain |= firm; continue; }
                    if (firm) continue;
                    Point at = default;
                    short most = 0;
                    Endpoints(face.p);
                    Endpoints(face.x);
                    Endpoints(face.z);
                    if (most == 0) continue;
                    cuts[at] = (short)(most - Sign(most));
                    changed = true;

                    void Endpoints(Point q) { Check(Low(q)); Check(High(q)); }
                    void Check(Point node)
                    {
                        if (cuts.TryGetValue(node, out short cm) && Abs(cm) > Abs(most))
                        {
                            most = cm;
                            at = node;
                        }
                    }
                }
            } while (changed);
            return gain;

            // Half-metre samples are either a metre node or halfway
            // along a horizontal, vertical or SW-NE occupation edge.
            static Point Low(Point q) => new Point(Floor(q.X), Floor(q.Z));
            static Point High(Point q) => new Point(Ceiling(q.X), Ceiling(q.Z));

            float ChangeAt(Point q)
            {
                cuts.TryGetValue(Low(q), out short sw);
                cuts.TryGetValue(High(q), out short ne);
                return .005f * (sw + ne);
            }
        }

        // A metre node contributes to all adjoining squares, including
        // their diagonal corners. Reserve them around every wet edge.
        static bool FreeBank(TownSurvey town, Point p, float cut)
        {
            var plan = town.Plan;
            var port = plan.Port;
            if (!town.Free(p, 1.5f) || Holding.Contains(plan.Farm, p, 1.5f) ||
                port.Bridge.Contains(p, 3) || p.Distance(port.Landing) < 6 ||
                p.Distance(port.Well) < Wellhead.Apron + 1.5f || p.Distance(port.Beacon) < QuayFitting.FoundationRadius + 3 ||
                p.Distance(port.Wheel) < 4 || p.Distance(town.Garden) < 3.5f ||
                p.Distance(port.Market) < 3 || p.Distance(port.Exit) < 2) return false;
            foreach (var other in plan.Plots)
                if (other.Walls.Contains(p, 1.55f)) return false;
            // A proposed cut bounds every interpolated lowering
            // contributed by this node. Check the whole metre on all
            // sides, including the rotated survey's edge crossings.
            return Footprint(plan.Site.Frame, p, new Point(1, 1), q =>
            {
                var natural = plan.Natural(q);
                if (natural.Depth > 0 || natural.Y < Harbor.Sea + .17f) return false;
                var bed = plan.Ground.Apply(natural, q);
                return bed.Y >= bed.Water + cut + .02f;
            });
        }
    }
}

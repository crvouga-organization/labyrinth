using System;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    internal sealed partial class Fittings
    {
        // The shaft sweeps in a slot between two timber cheeks. Its pivot
        // height belongs to the mechanism, irrespective of the bank below.
        const float Slot = .094f, Cheek = .14f, PinEnd = .325f;
        const float Shaft = .060f, Stop = .047f, StopArm = .305f;

        // A column can carry the end of a cheek. At an open crossing,
        // return the timber to a surviving jamb instead of dropping
        // another post in the road. Top is the real bearing, in metres.
        internal static (Point At, float Top) AxeSeat(IIsland island, RunPlan plan, in Hazard h, int end)
        {
            var side = h.Along * end;
            float near = Maze.Pitch * .5f;
            Point at = default;
            float cap = float.NegativeInfinity;
            foreach (var column in plan.Built.All)
            {
                if (column.Bay != h.Bay || column.Kind != BuiltKind.Column) continue;
                var offset = column.At - h.At;
                float d = offset.Dot(side);
                if (d <= h.Throw + Hazard.AxeHalf || d >= near || column.Top < h.Y + 2) continue;
                if (Abs(offset.Dot(side.Right)) > Max(column.Half.X, column.Half.Z) + .5f) continue;
                at = column.At;
                cap = column.Top;
                near = d;
            }
            if (Rules.Finite(cap)) return (at, cap);

            float Head(Point p)
            {
                float top = float.NegativeInfinity;
                var walls = island.FittedWalls();
                for (int i = 0; i < walls.Count; i++)
                    if (walls[i].Contains(p)) top = Max(top, walls.Profile(i).Head(p));
                return top;
            }
            at = h.At + side * near;
            cap = Head(at);
            if (cap >= h.Y + 2) return (at, cap);
            var middle = plan.Maze.Bays[h.Bay].At;
            at = middle + (side + (h.At - middle).Unit) * near;
            cap = Head(at);
            if (!Rules.Finite(cap))
                throw new InvalidOperationException($"Court {h.Bay} has no masonry under the axe bearing at {at}");
            return (at, cap);
        }

        // Centre of a cross pin in the plane of swing. At full throw
        // its inside edge just touches the shaft.
        static Point AxeStop(in Hazard h)
        {
            float sin = h.Throw / Hazard.Arm(h.Hang), cos = Sqrt(1 - sin * sin);
            return new Point(sin, -cos) * StopArm + new Point(cos, sin) * (Shaft + Stop);
        }

        static void AxeFrame(Mason m, in Hazard h)
        {
            var f = m.F;
            var along = new Vector3(h.Along.X, 0, h.Along.Z);
            var axis = Vector3.Cross(Y, along);
            var pivot = m.Put(h.At, h.Y + h.Hang);
            bool east = Abs(h.Along.X) > .5f;
            uint wood = h.Area == AreaKind.Clock ? Dark : 0x63442cu;
            void Beam(Vector3 mid, float span, float high, float deep, uint color, byte kind)
                => f.Block(mid, east ? span : deep, high, east ? deep : span, color, kind, .013f);

            var left = AxeSeat(m.Island, m.Plan, h, -1);
            var right = AxeSeat(m.Island, m.Plan, h, 1);
            float first = (left.At - h.At).Dot(h.Along), last = (right.At - h.At).Dot(h.Along);
            var stop = AxeStop(h);
            var floor = Levelled(m);
            foreach (int e in Sides)
            {
                // The end tie spreads the load across the masonry. Only
                // a low pier needs a timber planted on top of it.
                var seat = e < 0 ? left : right;
                float offset = (seat.At - h.At).Dot(h.Along.Right);
                var end = pivot + along * (e < 0 ? first : last);
                var foot = end + axis * offset;
                float height = h.Y + h.Hang - seat.Top;
                if (height > .04f)
                {
                    Beam(foot - Y * height * .5f, .32f, height + .13f, .34f, wood, Wood);
                    Beam(foot - Y * (height - .06f), .39f, .14f, .4f, Iron, Metal);
                }
                const float width = Slot + Cheek;
                Beam(end + axis * (offset * .5f), .34f, .33f, Abs(offset) + 2 * width + .04f, wood, Wood);
                if (Abs(offset) > width + .2f)
                {
                    var back = foot - axis * (Sign(offset) * .16f);
                    var outboard = end - along * (e * Min(1.22f, Abs(offset))) + axis * (Sign(offset) * .15f);
                    f.Rod(back, outboard, .115f, .115f, Cedar, Wood, 4);
                }

                var beam = pivot + axis * (e * (Slot + Cheek * .5f));
                Beam(beam + along * ((first + last) * .5f), last - first, .3f, Cheek, wood, Wood);
                // The cast iron saddle holds the journal and the stop pins.
                // Its lower tongue must reach the stop even on a long arm.
                float bottom = Min(-.144f, stop.Z - .074f);
                Beam(beam + Y * ((bottom + .16f) * .5f), .79f, .16f - bottom, Cheek + .024f, Iron, Metal);
                var outside = pivot + axis * (e * (width + .013f));
                f.Rod(outside - axis * (e * .02f), outside + axis * (e * .041f), .144f, .131f, Brass, Metal, 12);
                var limit = pivot + along * (e * stop.X) + Y * stop.Z;
                f.Rod(limit - axis * .27f, limit + axis * .27f, Stop, Stop, Copper, Metal, 8);
                foreach (int hand in Sides)
                {
                    var bolt = end - along * (e * .255f) + axis * (hand * width);
                    f.Rod(bolt - axis * (hand * .02f), bolt + axis * (hand * .034f), .041f, .035f, Iron, Metal, 6);
                }
                // The edge clears the ground. Only drips from the greased
                // journals can stain the pavers underneath the moving head.
                floor?.Drip(f, m.Origin, h.At + h.Along.Right * (e * (width + .04f)), stop.X);
            }
        }
    }
}

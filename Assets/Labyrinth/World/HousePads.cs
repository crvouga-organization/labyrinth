using System;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;
using static Labyrinth.World.SiteRejected;

namespace Labyrinth.World
{
    internal static partial class Settlement
    {
        const float MillHeight = 7.65f;

        static float Level(Plan plan, Plot plot) => plot.Use == Trade.Mill
            ? plot.Walls.Top - MillHeight : plan.Natural(plot.Walls.Center).Y;

        // A dry bank can flood when cut flat. Sound the whole proposal
        // before accepting a bid, including the upstream edge of a bend.
        // The last 6 cm of stage can be met by the 8 cm trim below
        // only if the finished ground stays dry and under the boards.
        static bool DryFloor(Plan plan, Point p, Point half)
        {
            float level = plan.Natural(p).Y;
            for (int i = -4; i <= 4; i++)
            for (int j = -4; j <= 4; j++)
            {
                var bed = plan.Sample(p + new Point(i * half.X / 4, j * half.Z / 4));
                if (bed.Depth > 0 || bed.Water > level + .06f) return false;
            }
            return true;
        }

        // The wheel's immersion sets the shaft height. Leave .493 m for
        // the inboard bearing above the floor, .093 m for sill and boards,
        // and a margin for uneven ground. Keep the cut on the dry bank.
        static bool MillFloor(Plan plan, Point p, Point half, MillDrive drive, out float level)
        {
            float bed = plan.Natural(p).Y;
            level = MathF.Min(bed, drive.Axle - .64f);
            for (int i = -8; i <= 8; i++)
            for (int j = -8; j <= 8; j++)
            {
                Surface s = plan.Sample(p + new Point(i * half.X / 8, j * half.Z / 8));
                if (s.Depth > 0) return false;
                level = MathF.Max(level, s.Water + .09f);
            }
            return level <= drive.Axle - .64f && level >= bed - 1.18f && level <= bed + .45f;
        }

        static float Sill(Plan plan, Plot plot)
        {
            Point axis = Cardinal(plot.Door - plot.Walls.Center);
            Point door = plot.Door - axis, jamb = axis.Right * .5f;
            return .065f + MathF.Max(plan.Sample(door).Y, MathF.Max(
                plan.Sample(door - jamb).Y, plan.Sample(door + jamb).Y));
        }

        // A market or neighbour can regrade an earlier pad through its
        // feathered margin. Restore only a disturbed footprint. The rotated
        // four-metre terrain and metre cuts have different triangle edges,
        // so a crease can still break the surface between level vertices.
        internal static void SeatBuildings(Plan plan)
        {
            foreach (var plot in plan.Plots)
            {
                if (Covered(plan, plot)) continue;
                Block b = plot.Walls;
                float level = Level(plan, plot);
                int x0 = (int)MathF.Floor(b.Center.X - b.Half.X);
                int z0 = (int)MathF.Floor(b.Center.Z - b.Half.Z);
                int width = (int)MathF.Ceiling(b.Center.X + b.Half.X) - x0 + 1;
                int depth = (int)MathF.Ceiling(b.Center.Z + b.Half.Z) - z0 + 1;
                var trim = new short[width, depth];
                void Bed()
                {
                    for (int x = 0; x < width; x++)
                    for (int z = 0; z < depth; z++)
                    {
                        var s = plan.Natural(new Point(x0 + x, z0 + z));
                        if (s.Depth > 0 || s.Y < Harbor.Sea + .17f) continue;
                        plan.Ground.Edit(x0 + x, z0 + z).Rise = (short)(Cm(level - s.Y) + trim[x, z]);
                    }
                }
                Bed();
                if (Covered(plan, plot, trim)) continue;
                Bed();
                Unless(Covered(plan, plot), "Wet or exposed house foundation");
            }
        }

        // The footing is .188 m deep. Keep its upper face below the
        // floorboards and its lower face buried. Charge the worst local
        // correction once to each support, never once per sounding.
        static bool Covered(Plan plan, Plot plot, short[,] trim = null)
        {
            Block b = plot.Walls;
            float sill = Sill(plan, plot);
            Point half = b.Half - new Point(.06f, .06f);
            bool firm = true;
            return Footprint(plan.Site.Frame, b.Center, half, Seat) &&
                   Footprint(plan.Site.Frame, b.Center, b.Half, DryEdge) && firm;

            // The stone footing is inset six centimetres. Water against
            // the outside face can stand above the cut even while every
            // point under the stones passes. Keep this narrow skirt dry
            // without imposing the sill height on the rest of the bank.
            bool DryEdge(Point q)
            {
                if (MathF.Abs(q.X - b.Center.X) <= half.X && MathF.Abs(q.Z - b.Center.Z) <= half.Z) return true;
                var s = plan.Sample(q);
                return s.Y >= s.Water + .015f || AdjustBed(q, s.Water + .015f - s.Y);
            }

            bool Seat(Point q)
            {
                Surface s = plan.Sample(q);
                float low = MathF.Max(sill - .176f, s.Water + .015f);
                float high = sill + .017f;
                if (s.Y >= low && s.Y <= high) return true;
                return AdjustBed(q, s.Y < low ? low - s.Y : high - s.Y);
            }

            bool AdjustBed(Point q, float delta)
            {
                if (trim == null) return false;
                firm = false;
                float correction = Rules.Clamp(delta + MathF.Sign(delta) * .014f, -.08f, .08f);
                // Only the three supports of this triangle can help.
                // A small weight must not lift an adjacent crest.
                int x = (int)MathF.Floor(q.X) - (int)MathF.Floor(b.Center.X - b.Half.X);
                int z = (int)MathF.Floor(q.Z) - (int)MathF.Floor(b.Center.Z - b.Half.Z);
                Triangle(q.X - MathF.Floor(q.X), q.Z - MathF.Floor(q.Z), 2,
                         out int side, out float sw, out float middle, out float ne);
                float peak = MathF.Max(sw, MathF.Max(middle, ne));
                Adjust(x, z, sw);
                Adjust(x + (side == 1 ? 1 : 0), z + (side == 2 ? 1 : 0), middle);
                Adjust(x + 1, z + 1, ne);
                return true;

                void Adjust(int u, int v, float weight)
                {
                    // An exact metre on the outer wall has no share in
                    // the next cell, which is outside the earthwork.
                    if (weight <= 0) return;
                    short cm = Cm(correction * weight / peak);
                    if (Math.Abs(cm) > Math.Abs(trim[u, v])) trim[u, v] = cm;
                }
            }
        }

        // Same longitudinal section as Waterfront.Bearings. Check the
        // bounding box of the rotating spar and its wider wall sleeve.
        internal static void CheckShaft(Plan plan)
        {
            var d = plan.Drive;
            Plot mill = plan.Plots[0];
            Block b = mill.Walls;
            var shaft = MillShaft.Find(d, plan.Plots, sill: Sill(plan, mill));
            Unless(mill.Use == Trade.Mill && shaft.Connected && MathF.Abs(d.Center.Z - b.Center.Z) <= b.Half.Z - 1,
                   "Mill axle misses the long wall");
            Unless(shaft.Bearing, "Mill axle misses its bearing");
            Unless(shaft.Grist.Fitted, "No clearance at the milling stones");
            var join = shaft.Wall - shaft.Axis * MillShaft.Outside;
            Check(shaft.Start, join, shaft.Timber);
            Check(join, shaft.Wall, shaft.Sleeve);

            void Check(Point a, Point b, MillPart part)
            {
                int count = (int)MathF.Ceiling(a.Distance(b) * 20);
                for (int i = 0; i <= count; i++)
                for (int j = -6; j <= 6; j++)
                {
                    var s = plan.Sample(a + (b - a) * (i / (float)count) + new Point(0, part.Box.Half.Z * j / 6));
                    Unless(MathF.Max(s.Y, s.Water) + .04f < part.Bottom, "Mill shaft fouls the bank");
                }
            }
        }
    }
}

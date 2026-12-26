using System;
using System.Collections.Generic;
using static System.MathF;

namespace Labyrinth.Contracts
{
    // Metres in the port frame. A waterwheel has one horizontal axle
    // parallel to X. Its rotation changes the timber faces, never the
    // swept volume. Fit from the mill plot even after the last family leaves.
    public readonly struct MillShaft
    {
        public const float Projection = .265f, Radius = .143f, SleeveRadius = .241f;
        public const float Outside = .102f, Inside = .199f, Socket = .050f, Headroom = .493f;
        public const float Pin = .622f, End = .811f, BearingRadius = .212f;
        public const float Back = .155f, Front = .815f, HalfWidth = .36f;
        public const float Journal = .158f, JournalRadius = .236f, FrameReach = .54f;
        const float Joint = .001f;

        public readonly Point Start, Axis, Wall;
        public readonly float Axle, Floor;
        public readonly bool Connected, Bearing;
        public readonly GristMill Grist;
        public float Inset => Bearing ? Inside : Socket;
        public Point Tip => Connected ? Wall + Axis * (Bearing ? End : Socket) : Start;

        public static MillShaft For(ISettlement town) => Find(town.Drive, town.Plots, town);

        // The building and wheel exist before occupancy and the work
        // routes. The exterior is already known when costing these trips.
        public static MillShaft Find(MillDrive drive, IReadOnlyList<Plot> plots,
                                     ISettlement town = null, float? sill = null)
        {
            if (!(drive.Radius > 0)) return default;
            for (int i = 0; i < plots.Count; ++i)
            {
                var plot = plots[i];
                if (plot.Use != Trade.Mill) continue;
                Block room = plot.Walls;
                Point axis = new Point(Sign(room.Center.X - drive.Center.X), 0);
                Point start = drive.Center + axis * (drive.HalfSpan + Projection);
                if (town != null)
                    for (int j = 0; j < town.Homes.Count; ++j)
                    {
                        Residence home = town.Homes[j];
                        if (home.Plot == i) return new MillShaft(start, drive.Axle, axis, room,
                            home.Door, home.Outward, home.Bed, home.Floor);
                    }

                // Reconstruct the vacant house sill at the door and both jambs.
                Point offset = plot.Door - room.Center;
                bool side = Abs(offset.X) - room.Half.X > Abs(offset.Z) - room.Half.Z;
                Point normal = side ? new Point(Sign(offset.X), 0) : new Point(0, Sign(offset.Z));
                float half = side ? room.Half.Z : room.Half.X;
                Point door = room.Center + normal * (side ? room.Half.X : room.Half.Z) +
                    normal.Right * Rules.Clamp(offset.Dot(normal.Right), .566f - half, half - .566f);
                Point jamb = normal.Right * .5f;
                if (town != null)
                    sill = .065f + Max(town.Sample(door).Y,
                        Max(town.Sample(door - jamb).Y, town.Sample(door + jamb).Y));
                float floor = sill.HasValue ? sill.Value + .028f : drive.Axle;
                return new MillShaft(start, drive.Axle, axis, room, door, normal, door - normal * 2, floor);
            }
            return default;
        }

        public MillShaft(Point start, float axle, Point axis, Block room,
                         Point door, Point normal, Point bed, float floor)
        {
            Start = start;
            Axis = axis;
            Axle = axle;
            Floor = floor;
            Wall = new Point(room.Center.X - axis.X * room.Half.X, start.Z);
            // A misaligned old survey can leave only a journal at the
            // wheel. In particular, never drive through an open doorway.
            Point offset = Wall + axis * Pin - door;
            Connected = (Wall - start).Dot(axis) > .256f && Abs(Wall.Z - room.Center.Z) + SleeveRadius < room.Half.Z &&
                !(axis.Dot(normal) < -.5f && Abs(offset.Z) < .99f);
            // A low axle can terminate in a wall socket. A pedestal needs
            // height, a whole footing and a clear walk from the sill to bed.
            Bearing = Connected && axle - floor >= Headroom && axle + .232f <= room.Top &&
                room.Contains(Wall + axis * Pin, -.56f) &&
                (Abs(offset.Dot(normal.Right)) >= .41f + .566f || -offset.Dot(normal) >= door.Distance(bed) + 1.36f);
            Grist = Bearing && normal.X == 0 ? new GristMill(Wall, axis, floor, axle, room) : default;
        }

        MillPart Section(float a, float b, float half, float lower, float upper)
        {
            Point middle = Wall + Axis * ((a + b) * .5f);
            return new MillPart(new Block(middle, new Point((b - a) * .5f, half), upper), lower);
        }

        public bool Obstructs(Point a, Point b, float clearance) => Connected &&
            (Timber.Crosses(a, Axle, b, Axle, clearance, 0) || Sleeve.Crosses(a, Axle, b, Axle, clearance, 0));

        // Seat one millimetre inside each larger fitting. Faces that only
        // meet after float rounding can leave a sight line at the joint.
        public MillPart Timber => Section((Start - Wall).Dot(Axis) - Joint, Joint - Outside,
                                          Radius, Axle - Radius, Axle + Radius);
        public MillPart Sleeve => Section(-Outside, Inset, SleeveRadius, Axle - SleeveRadius, Axle + SleeveRadius);
        public MillPart Pedestal => Section(Back, Front, HalfWidth, Floor, Axle + BearingRadius);

        public static MillPart Wheel(MillDrive d) => new MillPart(new Block(d.Center,
            new Point(d.HalfSpan + Projection, d.Radius), d.Axle + d.Radius), d.Axle - d.Radius);

        // Installation only. The wheel and its flanking frames have a
        // shared swept footprint. Each fitting can be deferred separately.
        public static IEnumerable<MillPart> Contacts(IIsland island)
        {
            if (!(island is ISettlement town) || !(town.Drive.Radius > 0)) yield break;
            var d = town.Drive;
            MillPart wheel = Wheel(d);
            float bottom = wheel.Bottom;
            // The outer bearing posts reach below the paddle tips in a
            // scoured race. Give the frame the lowest of its six beds.
            for (int i = -1; i <= 1; i += 2)
            for (int j = -1; j <= 1; ++j)
            {
                Point post = d.Center + new Point(i * (d.HalfSpan + Journal), j * (d.Radius * FrameReach));
                bottom = Min(bottom, town.Sample(post).Y);
            }
            yield return new MillPart(wheel.Box, bottom);
            var shaft = For(town);
            if (!shaft.Connected) yield break;
            yield return shaft.Timber;
            yield return shaft.Sleeve;
            if (shaft.Bearing) yield return shaft.Pedestal;
            if (shaft.Grist.Fitted)
            {
                yield return shaft.Grist.Pit;
                yield return shaft.Grist.Frame;
                yield return shaft.Grist.Feed;
            }
        }
    }

    // A finite box in world metres. A sight line, a carried load and the
    // feet of a walker can all meet different parts of an elevated axle.
    public readonly struct MillPart
    {
        public readonly Block Box;
        public readonly float Bottom;

        public MillPart(Block box, float bottom) { Box = box; Bottom = bottom; }

        public bool Crosses(Point a, float y, Point b, float endY, float pad, float height)
        {
            float near = 0, far = 1;
            return Clip(a.X - Box.Center.X, b.X - a.X, -Box.Half.X - pad, Box.Half.X + pad, ref near, ref far) &&
                   Clip(a.Z - Box.Center.Z, b.Z - a.Z, -Box.Half.Z - pad, Box.Half.Z + pad, ref near, ref far) &&
                   Clip(y, endY - y, Bottom - height, Box.Top, ref near, ref far);
        }

        static bool Clip(float start, float step, float lo, float hi, ref float near, ref float far)
        {
            if (step == 0) return start > lo && start < hi;
            float a = (lo - start) / step, b = (hi - start) / step;
            near = Max(near, Min(a, b));
            far = Min(far, Max(a, b));
            return near < far;
        }
    }
}

using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    internal sealed partial class Masonry
    {
        WaterCourt waterCourt;

        // The keeper needs two things in the dry end of the works. Firm
        // footings carry the shade, and the loaded bench has turning room on
        // three sides. Either rear bay can serve, entered from the forecourt
        // or across the other rear landing. The fourth link becomes masonry.
        sealed class WaterCourt
        {
            readonly Masonry builder;
            readonly Portal sill;
            readonly Point forward, side, hall, through;
            readonly bool cross;
            readonly BeforeTime.Tank water;
            bool LeftHall => hall.Equals(At(0, 18));
            const float Course = .14f;
            internal readonly Point Chest;
            internal readonly float High;

            Point At(float x, float z) => sill.Along(z) + side * x;

            internal WaterCourt(Masonry builder, Edge entrance, Portal sluice)
            {
                this.builder = builder;
                sill = sluice;
                forward = sill.Outward;
                int hand = builder.WaterSide(entrance);
                side = forward.Right * hand;
                int turn = (entrance.Dir + (hand > 0 ? 3 : 1)) % 4;
                int rear = entrance.To + Step[entrance.Dir];

                // The centre of pressure of a loaded rack matters more than
                // a single high point. Include the shoulders of each seat.
                var survey = builder.survey;
                float Bearing(Point p)
                {
                    var soil = survey.Ground(p);
                    return BeforeTime.Bearing(soil) - .45f * survey.Roots(p) - soil.Flood / 255f;
                }
                int best = int.MaxValue;
                Edge partition = default;
                for (int bay = 0; bay < 2; bay++)
                {
                    int store = rear + bay * Step[turn];
                    Point center = Masonry.At(store);
                    for (int across = 0; across < 2; across++)
                    {
                        Point aisle = across == 0 ? forward : side;
                        float support = 0;
                        for (int wall = -1; wall <= 1; wall += 2)
                        for (int j = -4; j <= 4; j += 4)
                            support += Bearing(center + aisle.Right * (6 * wall) + aisle * j);
                        for (int dx = -2; dx <= 2; dx += 2)
                        for (int back = 0; back <= 2; back += 2)
                        {
                            Point p = center + side * dx + forward * back;
                            float y = builder.plan.Natural(p).Y;
                            float cost = 6 - support + 2 * (1 - Bearing(p));
                            foreach (var axis in Axes)
                            {
                                Point q = p + axis * 2;
                                cost += Scalar.Abs(y - builder.plan.Natural(q).Y) + .5f * (1 - Bearing(q));
                            }
                            // A higher seat above the drainage court needs
                            // less packing to keep stores out of the damp.
                            cost -= Rules.Clamp(y - sill.Base, -4, 4) * .55f;
                            int work = Round(100 * cost);
                            if (work >= best) continue;
                            best = work;
                            Chest = p;
                            hall = center;
                            through = aisle;
                            cross = across != 0;
                            partition = cross ? new Edge(store, (entrance.Dir + 2) % 4) : new Edge(rear, turn);
                        }
                    }
                }
                builder.links[partition.From] &= ~(1 << partition.Dir);
                builder.links[partition.To] &= ~(1 << ((partition.Dir + 2) % 4));
                water = Grade();
                High = builder.HallFloor(hall);
            }

            internal bool BearsRoof(Point center)
            {
                Point d = center - hall;
                return d.Dot(through) == 0 && Scalar.Abs(d.Dot(through.Right)) == Pitch / 2;
            }

            BeforeTime.Tank Grade()
            {
                // The threshold takes the pawl and the turn at the top of
                // each ramp. Keep the last eight metres level under the roof
                // for the coffer and the people handling it.
                var plan = builder.plan;
                float Landing(int x)
                {
                    float y = 0;
                    for (int j = -3; j <= 3; j += 3) y += plan.Natural(At(x + j, 18)).Y;
                    return Quantize(Rules.Clamp(y / 3, sill.Base - 4.6f, sill.Base + 4.6f), 5);
                }
                float left = Landing(0), right = Landing(12);
                void Join()
                {
                    // Keep a four metre link between the two rear benches.
                    float gap = Scalar.Max(0, Scalar.Abs(left - right) - 1.28f) * .5f;
                    float adjust = left < right ? gap : -gap;
                    left += adjust;
                    right -= adjust;
                }
                float Bed(Point p)
                {
                    Point d = p - sill.Center;
                    float rear = left + (right - left) * Saturate((d.Dot(side) - 4) / 4);
                    return sill.Base + (rear - sill.Base) * Saturate((d.Dot(forward) - 3) / 13);
                }
                Join();
                var tank = builder.survey.Collect(sill, side, !cross || !LeftHall, Bed);

                // Record where this grading can leave fill against a wall.
                // The edits below span -5 to 17 across and 1 to 23 deep.
                Point lo = At(-6, 0), hi = At(18, 24);
                plan.Court = new Block((lo + hi) * .5f,
                    new Point(Scalar.Abs(hi.X - lo.X), Scalar.Abs(hi.Z - lo.Z)) * .5f, 0);

                // Bound every exposed bank by the same grade as a loaded
                // foundation. A steep uphill cut can lower the whole landing.
                // Price the full dry perimeter, including the two shoulders
                // beside the channel. The floor of the tank is submerged.
                const float grade = .42f;
                var anchors = new List<(Point At, float Y)>();
                float low = float.MinValue, high = float.MaxValue;
                for (int z = -5; z <= 5; z++)
                for (int x = -3; x <= 3; x++)
                {
                    Point p = tank.Feed + tank.Along * z + tank.Along.Right * x;
                    if (!tank.Lining(p, out float y, out _, out bool wet) || wet) continue;
                    anchors.Add((p, y));
                    float rise = grade * (16 - (p - sill.Center).Dot(forward));
                    low = Scalar.Max(low, y - rise);
                    high = Scalar.Min(high, y + rise);
                }
                left = Rules.Clamp(left, low, high);
                right = Rules.Clamp(right, low, high);

                // Fit the draw stair from the vestibule to the near coping.
                // A forward collector reaches the sill and has no such stair.
                Point near = tank.Center - forward * 2;
                float end = (near - sill.Center).Dot(forward);
                tank.Lining(near, out float coping, out _, out _);
                for (int x = -5; x <= 17; x++)
                for (int z = 1; z <= 23; z++)
                {
                    Point p = At(x, z);
                    var soil = plan.Natural(p);
                    ref var change = ref plan.Ground.Edit((int)p.X, (int)p.Z);
                    if (tank.Lining(p, out float y, out float level, out _))
                        change.WaterRise = Cm(level - soil.Water);
                    else
                    {
                        y = Bed(p);
                        if (!tank.Along.Equals(forward) && z > 2 && z < end)
                        {
                            float run = Saturate(3 - Scalar.Abs((p - near).Dot(side)));
                            float step = sill.Base + (coping - sill.Base) * (z - 2) / (end - 2);
                            y += (step - y) * run;
                        }
                        foreach (var a in anchors)
                        {
                            float limit = grade * p.Distance(a.At);
                            y = Rules.Clamp(y, a.Y - limit, a.Y + limit);
                        }
                        // A dressed plinth keeps the keeper's store clear of
                        // wet feet. Leave a level bench to turn the load.
                        Point offset = p - Chest;
                        if (Scalar.Max(Scalar.Abs(offset.X), Scalar.Abs(offset.Z)) <= 2) y += Course;
                        y = Scalar.Max(soil.Water + .08f, y);
                    }
                    change.Rise = Cm(y - soil.Y);
                    change.Clear = 255;
                }
                return tank;
            }

            internal void Pave()
            {
                // A stair follows each side of the open catchment. A hall
                // open across the hill needs the turn round its front wall.
                builder.survey.MarkWater(water);
                builder.survey.Record(Feature.Terrace, Cause.Storage, Chest, through, 3, Course);
                builder.Cover(hall, through);
                void Link(Point a, Point b)
                {
                    float rise = Scalar.Abs(builder.plan.Sample(b).Y - builder.plan.Sample(a).Y);
                    bool steps = rise > a.Distance(b) * .16f;
                    builder.survey.Pave(a, b, 2.25f, 143, steps ? Feature.Stair : Feature.Causeway,
                        steps ? Cause.Foundation : Cause.Traffic);
                }
                Point tank = water.Center - sill.Center;
                float x = tank.Dot(side), z = tank.Dot(forward);
                if (water.Along.Equals(forward))
                {
                    // The collector itself is the dry crossway at the sill.
                    Link(At(-3, 2), At(x - 3, 2));
                    Link(At(x + 3, 2), At(15, 2));
                }
                else
                {
                    Link(At(-3, 2), At(15, 2));
                    Link(At(x, 2), At(x, z - 2));
                }
                Link(At(-3, 2), At(-3, cross && LeftHall ? 9 : 16));
                Link(At(15, 2), At(15, cross && !LeftHall ? 9 : 16));
                if (cross) Link(At(-3, 16), At(15, 16));
                else Link(At(LeftHall ? -3 : 15, 16), At(LeftHall ? 3 : 9, 16));
                builder.plan.Tread(Chest - through * 2, Chest + through * 2, 2.25f, .8f);
            }
        }
    }
}

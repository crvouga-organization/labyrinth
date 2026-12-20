using System.Collections.Generic;
using Labyrinth.Art;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        sealed class WingPost : TrailIsland, IIsland
        {
            readonly Block[] post;
            IReadOnlyList<Block> IIsland.Walls => post;

            public WingPost(AnimalSpecies s, float room) : base(s, population: 1)
            {
                post = new[] { new Block(new Point(4, room + .03f), new Point(.03f, .03f), 16) };
            }
        }

        static void CheckExtendedWings()
        {
            int wide = 0;
            for (int id = 1; id <= FieldGuide.AnimalCount; id++)
            {
                var s = FieldGuide.Animal(id);
                if (!WildRange.HasWingBones(s.Form)) continue;
                float reach = WildTrail.FlightRadius(s) * s.Length;
                float centre = (s.Form == Creature.Bat ? .20f : .27f) * s.Length;
                float horizontal = 0, furthest = 0;
                foreach (bool near in new[] { false, true })
                {
                    var body = new WildBody(s, near);
                    var frame = new AnimalSkin.Frame[body.Coat.Length];
                    for (int i = 0; i < 36; i++)
                    {
                        var pose = new WildPose(default, 0, new Point(0, 1), (i % 3 - 1) * .39f,
                            5, 0, WildAction.Outward, WildSupport.Air, 0);
                        body.Pose(pose, i / 53f, 0, frame);
                        foreach (var v in frame)
                        {
                            var p = v.At;
                            p.Y -= centre;
                            furthest = Max(furthest, p.LengthSquared());
                            horizontal = Max(horizontal, p.X * p.X + p.Z * p.Z);
                        }
                    }
                }
                Require(furthest <= reach * reach, "extended stroke escaped its measured radius");
                // A post just beyond the old 1.42-length sweep can still
                // meet the fingers of a bat or a fish hawk's primaries
                // when the body turns across the direction of travel.
                float prior = 1.42f * s.Length;
                if (horizontal <= prior * prior) continue;
                ++wide;
                WildRange Fit(float distance) => new WildlifeRoutes(new WingPost(s, distance)).Ranges[0];
                var close = Fit((prior + Sqrt(horizontal)) * .5f);
                var clear = Fit(reach + .02f);
                Require(close.Food.End == TrailEnd.Obstacle && clear.Food.End == TrailEnd.Resource &&
                        close.Water.Length == clear.Water.Length, "wing crossed a post or lost the drinking path for " + s.Name);
            }
            Require(wide == 3, "the wider sweep missed a bat or the fish hawk");
        }

        // The first trail addresses can name the root and the same
        // survey cell. A bird leaves the fork. A deer walks the trace.
        static void CheckFlightOpening()
        {
            CheckExtendedWings();
            foreach (var kind in new[] { Creature.Bat, Creature.Owl, Creature.Songbird, Creature.Deer })
            {
                var visitor = GuideForm(kind);
                var meal = new Point(8, 0);
                WildRange Fit(bool address, bool local = false, bool wall = false)
                {
                    var survey = new TrailIsland(visitor, meal: local ? default(Point) : meal, local: local, wall: wall,
                        offCentre: true, cellAddress: address);
                    return new WildlifeRoutes(survey).Ranges[0];
                }
                var line = Fit(true);
                var direct = Fit(false);
                var path = line.Food;
                var home = path[0];
                Require(path.End == TrailEnd.Resource && path[path.Count - 1].At.Distance(meal) < .0001f &&
                        home.At.Equals(direct.Food[0].At) && line.Water.Length == direct.Water.Length,
                        "a cell address moved the supply, start or unrelated trip");
                if (kind == Creature.Deer)
                {
                    Require(home.Support == WildSupport.Ground && path.Length > direct.Food.Length &&
                            !WildRange.HasWingBones(kind), "a walking animal skipped a real waypoint");
                    continue;
                }
                Require(home.Support == WildSupport.Perch && path.Length == direct.Food.Length &&
                        path.Inbound.Length == direct.Food.Inbound.Length, "a flight turned through its own root");
                var nearby = Fit(true, local: true).Food;
                var stop = Fit(true, wall: true);
                Require(nearby.Count > 1 && nearby[nearby.Count - 1].At.Distance(new Point(0, 1)) < .0001f &&
                        Fit(false, local: true).Food.Count == 1, "lost the resource in the tree's own cell");
                Require(stop.Food.End == TrailEnd.Obstacle && stop.Water.Length == line.Water.Length,
                        "a change of heading bypassed the wall or changed a separate journey");
                float length = visitor.Length;
                for (int i = 1; i < path.Count && path[i - 1].Along < length * WildTrail.Release; i++)
                {
                    var p = path[i];
                    var q = path.Inbound[i];
                    Require(p.At.Equals(q.At) && p.Y == q.Y && p.Along == q.Along &&
                            p.Along > path[i - 1].Along, "returning wings missed the opening");
                }

                // Follow the first actual visitor, including the approach.
                var model = new WildBody(visitor, true);
                var frame = new AnimalSkin.Frame[model.Coat.Length];
                bool gone = false, returning = false, landed = false;
                WildPose last = default;
                bool lifting = false, approaching = false;
                float side = kind == Creature.Bat ? -1 : 1;
                for (int i = 0; i < 2 * Rules.Day; i++)
                {
                    int t = i % Rules.Day;
                    bool visible = line.ObserveSlot(t, 0, out int member, out var pose);
                    if (!gone && visible && pose.Action == WildAction.Outward && pose.Travel < .2f * length)
                        gone = true;
                    if (!gone) continue;
                    if (returning && (!visible || pose.Action != WildAction.Return))
                    {
                        landed = pose.At.Equals(home.At) && pose.Y == home.Y;
                        break;
                    }
                    if (!visible || pose.Support != WildSupport.Air) continue;
                    returning |= pose.Action == WildAction.Return;
                    float along = returning ? path.Length + path.Inbound.Length - pose.Travel : pose.Travel;
                    if (along > length * WildTrail.Release) continue;
                    Require(Abs(pose.WingRoom - WildTrail.WingRoom(along / length)) < .003f,
                            "wings opened before the feet cleared the fork");
                    if (last.Action == pose.Action)
                        Require(last.Forward.Dot(pose.Forward) > .66f, "body turned in a single tick");
                    last = pose;
                    if (along > length) continue;
                    if (along > .2f * length)
                    {
                        lifting |= !returning;
                        approaching |= returning;
                    }
                    model.Pose(pose, t * Rules.Seconds, member, frame);
                    foreach (var vertex in frame)
                        Require(side * (vertex.At.Y - home.Y) > -.0001f, "wing crossed its bearing");
                }
                Require(lifting && approaching && landed, "lost the visitor on the return");
            }
        }
    }
}

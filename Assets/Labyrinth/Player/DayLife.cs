using System;
using System.Numerics;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Motion;
using Labyrinth.Rendering;

namespace Labyrinth.Player
{
    // How a resident's confirmed pose becomes sitting, sweeping or a line in
    // the water, and what they have about them while they do it.
    internal static class DayLife
    {
        // Resident poses in ActorPose, checked against Life.Job.
        internal const byte Sleeping = 0, Resting = 1, Tending = WickerBasket.Tending, Greeting = 4, Startled = 5, Mending = 6, Sweeping = 7, Sitting = 8, Drinking = 9, Angling = 10;
        internal const int Most = 7;

        internal readonly struct Held
        {
            public readonly Chattel What;
            public readonly Matrix4x4 At; // row vectors
            public Held(Chattel what, Matrix4x4 at) { What = what; At = at; }
        }

        internal static void AtSlab(Harbor harbor, MarketRole role, in ActorPose actor, ref BodyInput input,
                                    in ActorPose previous = default, float alpha = 1)
        {
            if (role != MarketRole.Fisher || !WickerBasket.Splitting(harbor, actor, out var bench)) return;
            input.FishBoard = WickerBasket.Rest(actor.Body.At, bench);
            input.Sorting = previous.Id == actor.Id && WickerBasket.Splitting(harbor, previous, out _)
                ? previous.Phase + alpha * (actor.Phase - previous.Phase) : actor.Phase;
        }

        public static void Observe(IIsland island, in ActorPose actor, ref BodyInput input,
                                   in ActorPose previous = default, float alpha = 1, float seconds = 0, float rain = 0)
        {
            if (actor.Kind != ActorKind.Resident) return;
            input.Cheer = actor.Pose switch { Greeting => 1, Drinking => .6f, Sitting => .3f, _ => 0 };
            input.Alarm = actor.Pose == Startled ? 1 : 0;
            if (island != null && actor.Pose == Tending && MathF.Abs(actor.Body.Bottom - Harbor.Deck) < .014f &&
                LiftNet.Station(island.Port.Harbor, actor.Body.At, out var edge) &&
                Market.For(island).Role(actor.Id) == MarketRole.Fisher &&
                actor.Attention.Distance(LiftNet.Look(actor.Body.At, Math.Sign(edge.X - island.Port.Landing.X))) < .012f)
            {
                if (actor.LoadKg > 0) input.FromNet = true;
                else
                {
                    bool continued = previous.Id == actor.Id && previous.Pose == Tending && previous.LoadKg == 0;
                    float progress = continued ? previous.Phase + alpha * (actor.Phase - previous.Phase) : actor.Phase;
                    input.Net = new LiftNet(island, edge, progress, seconds, rain);
                    if (input.Net.Active)
                    {
                        var to = input.Net.Contact - actor.Body.At;
                        input.Gaze = to;
                        input.Pitch = -.35f - input.Net.Lowered * .46f;
                        if (input.Net.Angling) input.Pitch = -MathF.Atan2(1.91f, MathF.Sqrt(to.Squared)) * .73f;
                    }
                }
                return;
            }
            if (actor.Velocity.Squared > 0 || input.SittingUp) return;
            if (actor.Pose == Greeting && actor.LoadKg == 0 && island is ISettlement locals &&
                actor.Id >= locals.Homes.Count)
            {
                // Only a returning listener can be preparing an answer.
                // Never run a gesture backwards on interruption or reset.
                float heard = actor.Phase;
                if (previous.Id == actor.Id && previous.Pose == Greeting && previous.Velocity.Squared == 0 &&
                    previous.Phase < heard) heard = previous.Phase + alpha * (heard - previous.Phase);
                input.Acknowledging = Rules.Ease((heard - .18f) / .25f) * (1 - Rules.Ease((heard - .43f) / .32f));
                input.Cheer = .36f + .48f * input.Speaking + .16f * input.Acknowledging;
            }
            if (actor.LoadKg > 0)
            {
                if (island != null && actor.Pose == Tending)
                    AtSlab(island.Port.Harbor, Market.For(island).Role(actor.Id), actor, ref input, previous, alpha);
                return;
            }
            if ((actor.Pose == Tending || actor.Pose == Resting || actor.Pose == Greeting) && island is ISettlement homes &&
                (uint)actor.Id < homes.Homes.Count && homes.Plots[homes.Homes[actor.Id].Plot].Walls.Contains(actor.Body.At) &&
                Interior.TryGet(island, actor.Id, out var room) && room.Furnished &&
                System.MathF.Abs(actor.Body.Bottom - room.Floor) < .01f)
            {
                var bench = new HouseBench(room, Market.For(island).Role(actor.Id));
                bool working = actor.Pose == Tending;
                Point focus = working ? bench.Surface(.5f, out _) : bench.Window;
                if (actor.Body.Visible && actor.Body.At.Distance(bench.At) < .03f &&
                    (actor.Pose == Greeting || actor.Attention.Distance(focus) < .01f))
                {
                    bool continuing = previous.Id == actor.Id && previous.Kind == actor.Kind &&
                                      previous.Pose == actor.Pose && previous.LoadKg == 0 && previous.Velocity.Squared == 0;
                    float phase = continuing ? Walking.Blend(previous.Phase, actor.Phase, alpha) : actor.Phase;
                    if (actor.Pose == Greeting) input.Gaze = actor.Attention - bench.Seat;
                    BodyMotion.AtWorkbench(ref input, bench, working, phase);
                    return;
                }
            }
            input.Stint = actor.Pose switch
            {
                Mending => Stint.Mend, Sweeping => Stint.Sweep, Sitting => Stint.Sit,
                Drinking => Stint.Drink, Angling => Stint.Angle, _ => Stint.None
            };
            if (input.Stint is Stint.Drink or Stint.Sit && DiningPlace.AtTable(island, actor.Body.At, actor.Body.Bottom, out var place))
            {
                // Turn the shoulders to the table before sitting down.
                if (Point.Forward(actor.Body.Yaw).Dot(place.Facing) < .995f) input.Stint = Stint.None;
                else
                {
                    float sip = 0;
                    if (actor.Pose == Drinking)
                    {
                        sip = actor.Phase;
                        if (previous.Id == actor.Id && previous.Pose == Drinking && previous.Velocity.Squared == 0)
                            sip = Walking.Blend(previous.Phase, sip, alpha);
                    }
                    BodyMotion.AtTable(ref input, place, actor.Attention, sip);
                }
            }
            // The chart measured one bed a house. The others unroll theirs on the
            // floor, square to the walls, with their head the way they face.
            bool upright = actor.Pose == Sitting && input.Dining.Height == 0;
            if (actor.Pose != Sleeping && !upright || !(island is ISettlement town) || actor.Id < town.Homes.Count) return;
            foreach (var home in town.Homes)
            {
                if (!town.Plots[home.Plot].Walls.Contains(actor.Body.At) ||
                    upright && MathF.Abs(actor.Body.Bottom - home.Floor) > .002f) continue;
                input.SittingUp = upright;
                input.Stint = Stint.None;
                Point faces = Point.Forward(actor.Body.Yaw), headward = home.Outward;
                foreach (var way in new[] { -home.Outward, home.Outward.Right, -home.Outward.Right })
                    if (way.Dot(faces) > headward.Dot(faces)) headward = way;
                Point at = actor.Body.At;
                input.Bed = new BedSupport(at, headward, home.Floor + .07f, at + headward * .78f, home.Floor + .155f);
                input.Bottom = home.Floor + .07f;
                input.Left = input.Right = new FootSupport(at, input.Bottom);
                return;
            }
        }

        static Matrix4x4 Between(Vector3 from, Vector3 to)
        {
            var span = to - from;
            if (span.LengthSquared() < 1e-8f) span = Vector3.UnitY * .0001f;
            Vector3 y = Vector3.Normalize(span);
            Vector3 x = Vector3.Normalize(Vector3.Cross(y, MathF.Abs(y.Y) > .96f ? Vector3.UnitZ : Vector3.UnitY));
            Vector3 z = Vector3.Cross(x, y);
            return new Matrix4x4(x.X, x.Y, x.Z, 0, span.X, span.Y, span.Z, 0, z.X, z.Y, z.Z, 0, from.X, from.Y, from.Z, 1);
        }

        public static int Have(in BodyPose pose, in BodyInput input, float height, Span<Held> into)
        {
            int n = 0;
            float size = height / WickerBasket.Bearer;
            var up = Vector3.UnitY;
            Vector3 Ahead(float yaw) { var p = Point.Forward(yaw); return new Vector3(p.X, 0, p.Z); }
            Matrix4x4 Frame(Vector3 at, Vector3 y, Vector3 z, float scale)
            {
                var x = Vector3.Normalize(Vector3.Cross(y, z));
                z = Vector3.Cross(x, y);
                x *= scale; y *= scale; z *= scale;
                return new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, at.X, at.Y, at.Z, 1);
            }
            if (pose.Line.Active)
            {
                Vector3 rim = pose.Line.Rim(pose);
                Vector3 eye = pose.Line.Eye(pose);
                var creel = Frame(rim, up, Ahead(pose.ChestYaw), size);
                into[n++] = new Held(Chattel.Hoop, creel);
                into[n++] = new Held(Chattel.Staff, Between(pose.RightArm.Hand, eye));
                if (pose.Line.Spread > 0)
                {
                    // The attachment points remain on the lip. Only the
                    // knot drops as the hand takes the advancing bight.
                    var sling = creel;
                    sling.M22 *= MathF.Max(.015f, pose.Line.Spread);
                    into[n++] = new Held(Chattel.Bridle, sling);
                    Vector3 line = rim + up * (LiftNet.Branch * sling.M22);
                    if (pose.Line.Net.Angling)
                    {
                        into[n++] = new Held(Chattel.Twine, Between(pose.LeftArm.Hand, line));
                        var cork = pose.Line.Cork(pose);
                        into[n++] = new Held(Chattel.Float, Frame(cork, up, Ahead(pose.ChestYaw), 1));
                        line = cork;
                    }
                    into[n++] = new Held(Chattel.Twine, Between(eye, line));
                    into[n++] = new Held(Chattel.Twine, Between(pose.LeftArm.Hand, eye));
                }
                return n;
            }
            if (pose.Tool.Cloth > 0)
            {
                into[n++] = new Held(Chattel.Linen, Frame(pose.Tool.At, up, pose.Tool.Axis, pose.Tool.Cloth));
                return n;
            }
            if (input.Work.Seller is Person seller)
            {
                int side = input.Work.Leading;
                var hand = side < 0 ? pose.RightArm.Hand : pose.LeftArm.Hand;
                var item = seller switch
                {
                    Person.Smith => Chattel.Knife, Person.Healer => Chattel.Herbs,
                    Person.Builder => Chattel.Reel, _ => Chattel.Mug
                };
                into[n++] = new Held(item, Frame(hand, up, Ahead(pose.ChestYaw + side * (MathF.PI / 2)), size));
                return n;
            }
            if (input.Bed.Active)
            {
                // Only for a bed the house itself does not have.
                if (input.Stint == Stint.None && input.Bed.Bed.Equals(input.Position))
                    into[n++] = new Held(Chattel.Mat, Frame(new Vector3(input.Bed.Bed.X, input.Bed.MatY - .07f, input.Bed.Bed.Z), up,
                        new Vector3(input.Bed.Headward.X, 0, input.Bed.Headward.Z), 1));
                return n;
            }
            if (input.LoadKg > 0 && !input.Handles.Active)
            {
                var rim = pose.BasketRim ?? (pose.LeftArm.Hand + pose.RightArm.Hand) * .5f;
                into[n++] = new Held(pose.Catch ? Chattel.Catch : Chattel.Basket, Frame(rim, up, Ahead(pose.ChestYaw), size));
                return n;
            }
            var forward = Ahead(pose.HipYaw);
            if (pose.Seated > 0 && !pose.OnBench)
                into[n++] = new Held(Chattel.Stool, Frame(new Vector3(pose.Pelvis.X, input.Bottom, pose.Pelvis.Z), up, forward, size));
            if (input.Dining.Height > 0) return n;
            if (pose.Doing == Stint.Mend && pose.Seated > .5f)
                into[n++] = new Held(Chattel.Net, Frame(new Vector3(input.Position.X, input.Bottom, input.Position.Z), up, forward, size));
            else if (pose.Tool.Hold > .3f)
            {
                var what = pose.Doing switch { Stint.Drink => Chattel.Mug, Stint.Sweep => Chattel.Broom, _ => Chattel.Rod };
                // A bent rod droops towards the ground.
                var z = what == Chattel.Rod ? -up : forward;
                into[n++] = new Held(what, Frame(pose.Tool.At, pose.Tool.Axis, z, what == Chattel.Mug ? 1 : size));
            }
            return n;
        }
    }
}

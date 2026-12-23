using System;
using System.Numerics;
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
        internal const byte Sleeping = 0, Greeting = 4, Startled = 5, Mending = 6, Sweeping = 7, Sitting = 8, Drinking = 9, Angling = 10;
        internal const int Most = 2;

        internal readonly struct Held
        {
            public readonly Chattel What;
            public readonly Matrix4x4 At; // row vectors
            public Held(Chattel what, Matrix4x4 at) { What = what; At = at; }
        }

        public static void Observe(IIsland island, in ActorPose actor, ref BodyInput input)
        {
            if (actor.Kind != ActorKind.Resident) return;
            input.Cheer = actor.Pose switch { Greeting => 1, Drinking => .6f, Sitting => .3f, _ => 0 };
            input.Alarm = actor.Pose == Startled ? 1 : 0;
            if (actor.Velocity.Squared > 0 || actor.LoadKg > 0) return;
            input.Stint = actor.Pose switch
            {
                Mending => Stint.Mend, Sweeping => Stint.Sweep, Sitting => Stint.Sit,
                Drinking => Stint.Drink, Angling => Stint.Angle, _ => Stint.None
            };
            // The beach falls away before whoever faces the sea, and seldom evenly.
            if (input.Stint == Stint.Mend && island != null)
            {
                const float hem = .75f, half = .22f;
                Point ahead = Point.Forward(actor.Body.Yaw), foot = actor.Body.At + ahead * hem;
                float Rise(float low, float high, float run) => Math.Clamp((high - low) / run, -.7f, .7f);
                input.Lie = new Point(Rise(island.Sample(foot - ahead.Right * half).Y, island.Sample(foot + ahead.Right * half).Y, 2 * half),
                                      Rise(input.Bottom, island.Sample(foot).Y, hem));
            }
            // The chart measured one bed a house. The others unroll theirs on the
            // floor, square to the walls, with their head the way they face.
            if (actor.Pose != Sleeping || !(island is ISettlement town) || actor.Id < town.Homes.Count) return;
            foreach (var home in town.Homes)
            {
                if (!town.Plots[home.Plot].Walls.Contains(actor.Body.At)) continue;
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

        public static int Have(in BodyPose pose, in BodyInput input, float height, Span<Held> into, bool gown = false)
        {
            int n = 0;
            float size = height / 1.72f;
            var up = Vector3.UnitY;
            Vector3 Ahead(float yaw) { var p = Point.Forward(yaw); return new Vector3(p.X, 0, p.Z); }
            Matrix4x4 Frame(Vector3 at, Vector3 y, Vector3 z, float scale)
            {
                var x = Vector3.Normalize(Vector3.Cross(y, z));
                z = Vector3.Cross(x, y);
                x *= scale; y *= scale; z *= scale;
                return new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, at.X, at.Y, at.Z, 1);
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
                into[n++] = new Held(Chattel.Basket, Frame((pose.LeftArm.Hand + pose.RightArm.Hand) * .5f, up, Ahead(pose.ChestYaw), size));
                return n;
            }
            var forward = Ahead(pose.HipYaw);
            if (pose.Seated > 0)
                into[n++] = new Held(Chattel.Stool, Frame(new Vector3(pose.Pelvis.X, input.Bottom, pose.Pelvis.Z), up, forward, size));
            if (pose.Doing == Stint.Mend && pose.Seated > .5f)
            {
                // Upright over the lap and level with the ground at its hem.
                var net = Frame(new Vector3(input.Position.X, input.Bottom, input.Position.Z), up, forward, size);
                net.M12 = input.Lie.X * size;
                net.M32 = input.Lie.Z * size;
                into[n++] = new Held(gown ? Chattel.NetOnGown : Chattel.Net, net);
            }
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

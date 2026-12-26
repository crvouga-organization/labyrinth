using System;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Motion;
using Labyrinth.Player;
using Labyrinth.Rendering;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // An empty cup must be hollow, and filling it can only add the
        // surface of the water. The last sip exposes the same ceramic.
        static void CheckBeakers()
        {
            var empty = Fittings.Daily(Chattel.Beaker);
            var full = Fittings.Daily(Chattel.Water);
            int dry = 0, water = 0, lining = 0;
            foreach (var v in full.Vertices)
            {
                if (v.Material == Finishes.StillWater)
                {
                    Require(v.Normal.Y > .999f && v.Position.Y > .04f && v.Position.Y < TableSetting.HalfCup,
                            "Water escaped the lip of the drinking cup");
                    ++water;
                    continue;
                }
                var other = empty.Vertices[dry++];
                Require(v.Material == Finishes.FiredClad && v.Position == other.Position &&
                        v.Normal == other.Normal && v.Material == other.Material && v.Color == other.Color,
                        "The cup changed shape or finish between sips");
                if (v.Position.Y < -.03f && Vector3.Dot(v.Normal,new Vector3(v.Position.X,0,v.Position.Z)) < -.02f)
                    ++lining;
            }
            Require(water > 0 && dry == empty.Vertices.Count && lining >= 6,
                    "Missing water or exposed back of a cup");
        }

        // Walk up facing along the board, turn, sit, share a drink and
        // turn out. Only the yard drinkers bring their own furniture.
        internal static void CheckDining(IIsland island, DiningPlace place, float floor)
        {
            var held = new DayLife.Held[DayLife.Most];
            var table = new CommonTable(island);
            var setting = new TableSetting(place, floor);
            var cup = new Vector3(setting.Cup.X, setting.Level + TableSetting.HalfCup, setting.Cup.Z);
            var across = new Vector3(setting.Inward.X, 0, setting.Inward.Z);
            int atCup = -1;
            for (int i = 0; i < table.Cups.Length; ++i)
                if (Vector3.Distance(table.Cups[i].At.Translation, cup) < .001f) atCup = i;
            Require(atCup >= 0, "Missing place setting");
            foreach (float h in new[] { 1.45f, 1.72f, 1.92f })
            {
                ulong face = island.Seed + (ulong)(100 * h);
                var outfit = Outfit.Resident(People, BodyShape.Resident(face, h), Wardrobe.For(face, 321, 46, .3f, Trade.Inn));
                var rig = new FigureRig(People, outfit.Body);
                Vector3 Lip(Joint j) => rig.Carry((int)j, rig.Resting((int)j));
                var motion = new BodyMotion(outfit);
                const int start = 2 * Rules.Hz, sip = 4 * Rules.Hz, rise = 8 * Rules.Hz;
                int lifted = 0;
                Vector3 palm = default, elbow = default;
                for (int t = 0; t <= rise + 30; t++)
                {
                    var at = place.At + place.Facing.Right * .018f;
                    float yaw = t == 0 ? place.Facing.Right.Yaw : place.Facing.Yaw;
                    float phase = t > start && t < start + sip ? (t - start) / (float)sip : 0;
                    Job job = t <= start ? Job.Sit : t < rise ? Job.Drink : Job.Rest;
                    var gaze = t > start + sip && t < rise ? place.Seat + setting.Inward : at + place.Facing;
                    var actor = new ActorPose(1, ActorKind.Resident, new PropPose(at, floor, yaw),
                        default, gaze, phase: phase, pose: (byte)job);
                    var foot = new FootSupport(at, floor);
                    var input = new BodyInput(at, floor, yaw, default, foot, foot);
                    DayLife.Observe(island, actor, ref input);
                    var pose = motion.Step(input, Rules.Seconds);
                    int n = DayLife.Have(pose, input, h, held);
                    Require(n == 0, "Brought a second stool or cup to a fitted place");
                    table.Set();
                    table.Observe(pose, input);
                    var vessel = table.Cups[atCup];
                    if (phase == 0)
                        Require(vessel.What == Chattel.Beaker && Vector3.Distance(cup, vessel.At.Translation) < .001f,
                                "Empty cup did not return to the board");
                    if (t == 0 || t == rise + 30) Require(pose.Seated == 0, "Sat facing along the bench");
                    if (t < 40 || t >= rise) continue;
                    var arm = setting.Hand < 0 ? pose.LeftArm : pose.RightArm;
                    if (t > 40)
                        Require(Vector3.Distance(palm, arm.Hand) < .072f && Vector3.Distance(elbow, arm.Elbow) < .133f,
                                $"Jerk at {t} lifting cup for {h:F2} m adult, palm {Vector3.Distance(palm, arm.Hand):F3}, elbow {Vector3.Distance(elbow, arm.Elbow):F3}, pitch {pose.HeadPitch:F2}, pose {pose.ChestYaw:F2}");
                    palm = arm.Hand;
                    elbow = arm.Elbow;
                    if (phase > .16f && phase < .84f)
                    {
                        var handle = Vector3.Transform(Vector3.UnitX * TableSetting.Handle, vessel.At);
                        Require(Vector3.Distance(arm.Hand, handle) < .002f, "Lost the handle");
                        if (phase < .46f) Require(vessel.What == Chattel.Water, "Raised an empty cup");
                    }
                    if (pose.Tool.Axis.Y < .85f)
                    {
                        var delta = arm.Elbow - pose.Chest;
                        Point bend = new Point(delta.X, delta.Z);
                        Point facing = Point.Forward(pose.ChestYaw);
                        Require(bend.Dot(facing.Right) * setting.Hand > .085f * h && bend.Dot(facing) > .078f * h,
                                $"Elbow through chest at {h:F2} m, offset {bend}");
                        rig.Solve(pose);
                        Vector3 lip = (Lip(Joint.LipL) + Lip(Joint.LipR)) * .5f;
                        Vector3 rim = vessel.At.Translation + pose.Tool.Axis * TableSetting.HalfCup -
                                      Vector3.Cross(across, pose.Tool.Axis) * (setting.Hand * .044f);
                        Require(Vector3.Distance(rim, lip) < .013f, "Rim missed the mouth");
                        lifted++;
                    }
                    if (t == rise - 1)
                        Require(Point.Forward(pose.HeadYaw).Dot(setting.Inward) > .90f, "Looked past the listener");
                    float lift = pose.Pelvis.Y - floor - place.Height;
                    float gap = new Point(pose.Pelvis.X, pose.Pelvis.Z).Distance(place.Seat);
                    Require(pose.OnBench && pose.Seated == 1 && gap < .025f && lift > .02f * h && lift < .09f * h &&
                            MathF.Abs(pose.LeftFoot.Sole.Y - floor) < .025f &&
                            MathF.Abs(pose.RightFoot.Sole.Y - floor) < .025f,
                            $"Missed the bench by {gap:F3} m with hips {lift:F3} m high for {h:F2} m adult");
                }
                Require(lifted > 0, $"No sip observed for {h:F2} m adult");
            }
        }
    }
}

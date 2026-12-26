using System;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Motion;
using Labyrinth.Player;
using Labyrinth.Rendering;
using static System.MathF;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // A real call after a drink. Verify both ends of the sight line
        // and keep a raised cup or a voice from the loft from stealing it.
        static void TaproomEyes(IIsland town, in Resident host, in Resident guest, DiningPlace place)
        {
            var foot = new FootSupport(host.Position, host.Y);
            var giver = new BodyInput(host.Position, host.Y, host.Yaw, default, foot, foot) { Gaze = host.Gaze - host.Position };
            var actor = new ActorPose(host.Id, ActorKind.Resident, new PropPose(host.Position, host.Y, host.Yaw),
                                      default, host.Gaze, pose: (byte)host.Job);
            giver.Work = WorkObservation.Observe(town, actor, default, 1);
            var diner = new BodyInput(guest.Position, guest.Y, guest.Yaw, default, foot, foot);
            float a = host.Identity.Height, b = guest.Identity.Height;
            BodyMotion.AtTable(ref diner, place, host.Position, .3f);
            float drink = diner.Pitch;
            CommonTable.Listen(ref diner, b, host.Position, host.Y, a, (byte)host.Job, town);
            Require(!CommonTable.Listening(diner) && diner.Pitch == drink, "turned away from a sip");
            BodyMotion.AtTable(ref diner, place, host.Position, 0);
            Require(CommonTable.Listening(diner) && CommonTable.Listening(giver), "one side missed the call across the bar");
            CommonTable.Listen(ref diner, b, host.Position, host.Y + 2, a, (byte)host.Job, town);
            CommonTable.Listen(ref giver, a, guest.Position, guest.Y + 2, b, (byte)guest.Job, town);
            Require(giver.Pitch == 0 && diner.Pitch == 0, "looked through the floor");
            CommonTable.Listen(ref diner, b, host.Position, host.Y, a, (byte)host.Job, town);
            CommonTable.Listen(ref giver, a, guest.Position, guest.Y, b, (byte)guest.Job, town);
            float slope = Atan2(host.Y + a * .86f - guest.Y - TableSetting.Voice(place, b) - .06f,
                                host.Position.Distance(place.Seat));
            Require(Abs(giver.Pitch + slope) < .0001f && Abs(diner.Pitch - slope) < .0001f, "bar call aimed at the aisle");
        }

        // Witness the skinned hand, not the arm's abstract grip point.
        static void CounterPads(Outfit outfit, FigureRig rig, in BodyPose pose, Point normal, Point edge, float top, bool both)
        {
            rig.Solve(pose);
            for (int side = -1; side <= 1; side += 2)
            {
                bool wiping = side == pose.Tool.Hand;
                if (!wiping && !both) continue;
                int hand = (int)(side > 0 ? Joint.HandR : Joint.HandL);
                int fingers = (int)(side > 0 ? Joint.FingersR : Joint.FingersL);
                float gap = float.PositiveInfinity;
                foreach (var v in outfit.Body.Corners)
                {
                    int bone = (int)(v.Bones & 255);
                    if (bone != hand && (bone < fingers || bone >= fingers + 15)) continue;
                    Dressed.Skin(rig, v, out var relative, out _);
                    var skin = relative + rig.Origin;
                    if ((new Point(skin.X, skin.Z) - edge).Dot(normal) < 0) continue;
                    Require(skin.Y > top - .005f, "a finger passed through the bar");
                    var delta = skin - pose.Tool.At;
                    if (wiping && (Abs(delta.X * normal.X + delta.Z * normal.Z) > .052f ||
                                   Abs(delta.X * normal.Z - delta.Z * normal.X) > .076f)) continue;
                    gap = Min(gap, skin.Y - top - (wiping ? TableSetting.Fold : 0));
                }
                Require(Abs(gap) < .005f, $"gap of {gap * 1000:F1} mm at the cook's fingertips, wiping {wiping}");
            }
        }

        // Look straight through the posed cloth from the front of the
        // hips. Count crossings of the skirt in front of apron vertices.
        static void CheckApron(Dressed body, FigureRig rig, float turn, int apron, int skirt)
        {
            var cut = People["longskirt"];
            var at = new Vector3[cut.Count];
            var inverse = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -turn);
            Vector3 Place(int i)
            {
                Dressed.Skin(rig, body.Corners[i], out var p, out _);
                return Vector3.Transform(p, inverse);
            }
            for (int i = 0; i < at.Length; i++) at[i] = Place(skirt + i);
            var faces = cut.Faces[0];
            int across = 0, through = 0;
            for (int k = apron; k < apron + People["apron"].Count; k++)
            {
                var p = Place(k);
                float front = float.NegativeInfinity;
                for (int j = 0; j < faces.Length; j += 3)
                {
                    var a = at[faces[j]];
                    var b = at[faces[j + 1]];
                    var c = at[faces[j + 2]];
                    float u = Vector3.Cross(a - p, b - p).Z;
                    float v = Vector3.Cross(b - p, c - p).Z;
                    float w = Vector3.Cross(c - p, a - p).Z;
                    if (u * v < 0 || v * w < 0 || w * u < 0 || Abs(u + v + w) < .000001f) continue;
                    front = Max(front, (a.Z * v + b.Z * w + c.Z * u) / (u + v + w));
                }
                if (float.IsNegativeInfinity(front)) continue;
                across++;
                if (front > p.Z + .002f) through++;
            }
            Require(across > 50 && through * 100 < across, $"skirt breaking through the apron {through}/{across}");
        }

        // Repeat a full stroke on the measured side of this bar. The
        // linen has to stay over the timber during the call and turn.
        static void AtTheBar(ISettlement town, Resident host, Interior room)
        {
            var normal = room.Counter.Face;
            Point edge = room.Counter.Center - normal * (.5f * room.Counter.Depth);
            float top = room.Floor + room.Counter.Height;
            var guest = new DiningPlace(room, 0);
            var held = new DayLife.Held[DayLife.Most];
            var linen = Fittings.Daily(Chattel.Linen);
            float rise = 0, speed = 0, elbow = 0, skew = 0;
            float outside = 9, miss = 9, gesture = 9, sweep = 9;
            int samples = 0;
            foreach (int hz in new[] { 30, 60, 120 })
                for (int who = 0; who < 5; ++who)
                {
                    float h = who == 0 ? host.Identity.Height : 1.45f + (who - 1) * .155f;
                    var shape = BodyShape.Resident(host.Identity.Face + (ulong)who, h);
                    var body = new BodyMotion(shape);
                    var garb = who == 0 ? Wardrobe.For(shape.Identity, host.Identity.People, host.Identity.Age,
                                                       host.Identity.Complexion, host.Occupation)
                                        : Wardrobe.For(shape.Identity, 321, 46, .3f, Trade.Inn);
                    var outfit = Outfit.Resident(People, shape, garb);
                    int apron = -1, skirt = -1, first = 0;
                    foreach (string piece in Labyrinth.Motion.Look.Of(People, shape, garb).Wears)
                    {
                        if (piece == "apron") apron = first;
                        if (piece == "longskirt") skirt = first;
                        first += People[piece].Count;
                    }
                    var rig = new FigureRig(People, outfit.Body);
                    Point at = who == 0 ? host.Position : room.Host + normal * (who % 2 == 0 ? -.035f : .035f);
                    var support = new FootSupport(at, room.Floor);
                    var last = default(BodyPose);
                    var previous = default(ActorPose);
                    float lo = 9, hi = -9, lifted = 0, dt = 1f / hz;
                    for (int i = 0; i < 9 * hz; ++i)
                    {
                        float t = i * dt;
                        bool call = t >= 4 && t < 6;
                        bool on = t >= .5f && t < 8;
                        Point to = call ? guest.Seat : room.Caller;
                        float turn = Rules.Ease((t - 4) / .34f) - Rules.Ease((t - 6) / .34f);
                        float angle = IEEERemainder((guest.Seat - at).Yaw - normal.Yaw, 2 * PI);
                        float yaw = normal.Yaw + angle * turn;
                        float phase = (t - (call ? 4 : t >= 6 ? 6 : 0)) * .58f;
                        var job = on ? call ? Job.Greet : Job.Tend : Job.Rest;
                        var actor = new ActorPose(host.Id, ActorKind.Resident, new PropPose(at, room.Floor, yaw),
                            default, to, 0, phase % 1, pose: (byte)job);
                        var input = new BodyInput(at, room.Floor, yaw, default, support, support) { Gaze = to - at };
                        if (call) input.Speaking = .74f * Audio.CallShape.At(t - 4);
                        DayLife.Observe(town, actor, ref input, previous);
                        input.Work = WorkObservation.Observe(town, actor, previous, 1);
                        if (call) CommonTable.Listen(ref input, h, guest.At, room.Floor, 1.65f, DayLife.Sitting, town);
                        if (i == hz * 5)
                        {
                            var busy = input;
                            busy.LoadKg = 4;
                            Require(body.Copy().Step(busy, dt).Tool.Cloth == 0, "kept wiping with a full basket");
                        }
                        var pose = body.Step(input, dt);
                        previous = actor;
                        int n = DayLife.Have(pose, input, h, held);
                        for (int side = -1; side <= 1; side += 2)
                        {
                            var arm = side < 0 ? pose.LeftArm : pose.RightArm;
                            var prior = side < 0 ? last.LeftArm : last.RightArm;
                            Require(Abs(Vector3.Distance(arm.Hand, arm.Elbow) - shape.Forearm) < .00015f &&
                                    Abs(Vector3.Distance(arm.Elbow, arm.Shoulder) - shape.Arm) < .00015f, "stretched a serving arm");
                            if (i != 0)
                            {
                                speed = Max(speed, Vector3.Distance(arm.Hand, prior.Hand) * hz);
                                elbow = Max(elbow, Vector3.Distance(arm.Elbow, prior.Elbow) * hz);
                            }
                            var p = new Point(arm.Hand.X, arm.Hand.Z);
                            if (normal.Dot(p - edge) >= -.035f) miss = Min(miss, arm.Hand.Y - top);
                            var q = new Point(arm.Elbow.X, arm.Elbow.Z);
                            if (arm.Elbow.Y <= top + .069f) outside = Min(outside, -normal.Dot(q - edge));
                        }
                        last = pose;
                        if (t > 8.65f) Require(n == 0, "held onto a bar after leaving work");
                        if (t < 1.05f || t > 7.98f) continue;
                        Require(n == 1 && held[0].What == Chattel.Linen, "dropped the cloth when turning");
                        if (hz == 30 && i % 5 == 0)
                        {
                            CounterPads(outfit, rig, pose, normal, edge, top, t < 4 || t > 7);
                            if (apron >= 0 && skirt >= 0) CheckApron(outfit.Body, rig, pose.HipYaw, apron, skirt);
                        }
                        var cloth = held[0].At;
                        var hand = pose.Tool.Hand > 0 ? pose.RightArm.Hand : pose.LeftArm.Hand;
                        var free = pose.Tool.Hand > 0 ? pose.LeftArm.Hand : pose.RightArm.Hand;
                        if (call) lifted = Max(lifted, free.Y - top);
                        if (t < 4)
                        {
                            float x = normal.Right.Dot(new Point(hand.X, hand.Z) - edge);
                            lo = Min(lo, x); hi = Max(hi, x);
                        }
                        float low = float.PositiveInfinity;
                        foreach (var v in linen.Vertices)
                        {
                            var point = Vector3.Transform(v.Position, cloth);
                            low = Min(low, point.Y);
                            var here = new Point(point.X, point.Z);
                            Require((here - edge).Dot(normal) >= 0, "wiped beyond the edge of the wood");
                        }
                        skew = Max(skew, Abs(low - top));
                        if (t > 4.7f && t < 5.95f)
                            rise = Max(rise, Abs(IEEERemainder(pose.HeadYaw - (to - at).Yaw, 2 * PI)));
                        samples++;
                    }
                    sweep = Min(sweep, hi - lo);
                    gesture = Min(gesture, lifted);
                }
            Require(skew < .001f && miss > .035f && outside > .045f, "sleeve or linen slipped through the counter");
            Require(speed < 3.8f && elbow < 3.8f && gesture > .12f && sweep > .16f && rise < .065f,
                    $"keeper missed the diner, snapped or went still {speed:F2}/{elbow:F2} m/s, {gesture:F3}/{sweep:F3} m, {rise:F3} rad");
            Console.WriteLine($"Counter {town.Seed} {samples} poses, {sweep:F3} m across, {gesture:F3} m up, " +
                              $"{1000 * skew:F3} mm cloth gap, peak wrist {speed:F2} m/s");
        }
    }
}

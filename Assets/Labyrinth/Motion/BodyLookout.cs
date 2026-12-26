using System;
using System.Numerics;
using Labyrinth.Contracts;
using static Labyrinth.Contracts.Rules;
using static System.MathF;

namespace Labyrinth.Motion
{
    public sealed partial class BodyMotion
    {
        // Observe the actual ladder beside the climber. A crossed wall
        // has two. The stride on the crown, a rope and a swing have none.
        public static void OnLadder(ref BodyInput input, RunPlan plan, RunState run, int seat)
        {
            Vital v = run.Crew[seat];
            if (v.Climb == 0 || v.ClimbTo < 0 || input.Life != Condition.Awake) return;
            int i = v.ClimbTo;
            bool watch = plan.Lookout?.Index == i;
            LadderFlight f;
            if (watch) f = plan.Lookout.Ladder;
            else
            {
                Spot end = plan.Spots[i];
                if (end.Kind != SpotKind.Ladder || !run.Has(i, RunState.Opened)) return;
                if (!plan.Ladder(i, out f) || !Beside(f, input))
                    if (!plan.Ladder(end.Link, out f)) return;
            }
            if (!Beside(f, input)) return;
            input.Ladder = f;
            input.Lookout = watch;
            input.Spear = default;
            input.Lantern = false;
            input.Dodge = input.Kneel = 0;
        }

        static bool Beside(in LadderFlight ladder, in BodyInput input)
        {
            Point d = ladder.Axis(input.Bottom) - input.Position;
            float ahead = d.Dot(ladder.Forward);
            return ahead > .12f && ahead < .78f && Abs(d.Dot(ladder.Forward.Right)) < .39f &&
                   input.Bottom > ladder.Bottom && input.Bottom < ladder.Bottom + ladder.Height;
        }

        // Work in rung numbers, not elapsed time. In either direction the
        // foot carrying the weight stays on the same piece of wood while
        // its partner leaves the one below and passes it. The opposite arm
        // braces first. The same four contacts are recoverable on rejoin.
        void Climb(ref BodyPose pose, in BodyInput input)
        {
            LadderFlight f = input.Ladder;
            float rise = input.Bottom - f.Bottom;
            float weight = Ease((rise - f.Ground - .06f) / .36f) * Ease((f.Edge - rise - .08f) / .51f);
            if (weight <= 0) return;
            bool tower = input.Lookout;
            float h = shape.Height, yaw = f.Forward.Yaw;
            Vector3 ahead = XYZ(f.Forward), right = XYZ(f.Forward.Right), up = Vector3.UnitY;
            float phase = (rise - f.First - f.Radius) / f.Step;
            float handPhase = phase + LadderFlight.HandRise(h) / f.Step - .23f;
            float balance = Cos(PI * phase) * .026f;
            var center = XYZ(f.Axis(input.Bottom), input.Bottom);
            // Short wall ladders end just above the coping. Gather the
            // knees and press the shoulders over the top handhold.
            float highest = f.Height + (tower ? TimberLookout.HandHeight : 0) - .07f;
            float gather = Clamp(h * .705f - (highest - rise) - (shape.Arm + shape.Forearm - .09f), 0, .36f);
            float lean = .093f + gather * .78f;
            var hips = center + up * (h * .433f - gather * .84f) - ahead * .398f + right * balance;
            var chest = hips + up * Sqrt(Max(.01f, h * h * .076f - lean * lean)) + ahead * lean - right * (balance * .6f);
            float facing = pose.ChestYaw + weight * Delta(yaw - pose.ChestYaw);
            float gaze = yaw + Clamp(Delta(input.Yaw - yaw), -.55f, .55f);
            pose.HipYaw += weight * Delta(yaw - pose.HipYaw);
            pose.ChestYaw = facing;
            pose.HeadYaw += weight * Delta(gaze - pose.HeadYaw);
            pose.EyeYaw += weight * Delta(gaze - pose.EyeYaw);
            pose.HeadPitch += weight * (Clamp(input.Pitch, -.45f, .5f) - pose.HeadPitch);
            pose.Pelvis = Vector3.Lerp(pose.Pelvis, hips, weight);
            pose.Chest = Vector3.Lerp(pose.Chest, chest, weight);
            pose.Neck = Vector3.Lerp(pose.Neck, chest + up * (.065f * h) + ahead * .024f, weight);
            pose.Head = Vector3.Lerp(pose.Head, chest + up * (.134f * h) + ahead * .047f, weight);
            pose.Effort = Max(pose.Effort, weight * .7f);
            pose.Grip = weight;
            pose.RailForward = default;
            pose.SpearAxis = default;
            pose.Lantern = default;

            static float Advance(float at, int side, out bool planted, out float lift)
            {
                int lo = (int)Floor(at);
                planted = (lo & 1) == (side < 0 ? 1 : 0);
                float swing = planted ? 0 : Ease((at - lo - .04f) / .92f);
                lift = 4 * swing * (1 - swing);
                return planted ? lo + 1 : lo + 2 * swing;
            }

            FootPose Boot(int side, in FootPose free)
            {
                float rung = Advance(phase, side, out bool planted, out float lift);
                float y = f.Bottom + f.First + Clamp(rung, 0, f.Count - 1) * f.Step;
                // Rest the ball of the boot, not the heel, on the rung.
                Vector3 sole = XYZ(f.Axis(y), y + f.Radius) + right * (side * .104f) - ahead * (.096f + .096f * lift);
                Vector3 hip = Vector3.Lerp(free.Hip, hips + right * (side * shape.Hips / 2), weight);
                Vector3 ankle = Vector3.Lerp(free.Ankle, sole + up * shape.Ankle, weight);
                Vector3 knee = Solve(hip, ref ankle, ahead + right * (side * .36f), shape.Thigh, shape.Shin);
                return new FootPose(hip, knee, ankle, ankle - up * shape.Ankle, up, XYZ(Point.Forward(facing)),
                    planted ? weight : 0, planted && weight == 1, false);
            }

            ArmPose Hand(int side, in ArmPose free, out Vector3 gripAxis)
            {
                float rung = Advance(handPhase, -side, out _, out float lift);
                float last = f.First + (f.Count - 1) * f.Step;
                float level = f.First + Max(0, rung) * f.Step;
                float y = f.Bottom + Min(level, highest);
                // At the top, transfer the hand from the last rung to
                // the upright. There is no imaginary rung over the lip.
                float rail = Ease((level - last) / f.Step);
                Point railAt = f.Axis(Min(y, f.Bottom + f.Height));
                if (level > f.Height && tower)
                    railAt += f.Forward * ((y - f.Bottom - f.Height) * TimberLookout.HandLean / TimberLookout.HandHeight);
                float span = .159f + (f.Span(y) - .159f) * rail;
                var target = XYZ(railAt, y) + right * (side * span) - ahead * (.102f * lift);
                var shoulder = Vector3.Lerp(free.Shoulder, chest + right * (side * shape.Shoulders / 2), weight);
                var hand = Vector3.Lerp(free.Hand, target, weight);
                var wanted = hand;
                var elbow = Solve(shoulder, ref hand, right * (side * .51f) - up - ahead * .33f, shape.Arm, shape.Forearm);
                gripAxis = Vector3.Normalize(Vector3.Lerp(right * -side, up, rail));
                return new ArmPose(shoulder, elbow, hand, Vector3.Distance(wanted, hand));
            }

            pose.LeftFoot = Boot(-1, pose.LeftFoot);
            pose.RightFoot = Boot(1, pose.RightFoot);
            pose.LeftArm = Hand(-1, pose.LeftArm, out pose.LeftRung);
            pose.RightArm = Hand(1, pose.RightArm, out pose.RightRung);
        }
    }
}

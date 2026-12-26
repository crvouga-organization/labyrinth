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
            if (watch)
            {
                // Both landings are part of the climb. Keep hold while
                // crossing the lip, even when the soles are level with it.
                int ticks = run.Haul[seat] > 0 ? run.Haul[seat] : plan.Lookout.Ticks;
                input.Mount = Clamp(Min(ticks - v.Climb + 1, v.Climb) / (float)TimberLookout.Alignment, 0, 1);
            }
            else if (!Beside(f, input)) return;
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
            bool tower = input.Lookout;
            float mount = input.Mount;
            float across = tower ? TimberLookout.Across(f, input.Position, input.Bottom) : 0;
            float weight = tower ? Ease(mount * TimberLookout.Alignment / TimberLookout.Plant) *
                Ease(1 - (across - TimberLookout.Brace) / TimberLookout.StandOff) :
                Ease((rise - f.Ground - .06f) / .36f) * Ease((f.Edge - rise - .08f) / .51f);
            if (weight <= 0) return;
            float h = shape.Height, yaw = f.Forward.Yaw;
            Vector3 ahead = XYZ(f.Forward), right = XYZ(f.Forward.Right), up = Vector3.UnitY;
            float phase = (rise - f.First - f.Radius) / f.Step;
            float handPhase = phase + LadderFlight.HandRise(h) / f.Step - .23f;
            float feetPhase = phase;
            if (tower)
            {
                // Brace both hands while both feet are still on land.
                handPhase = TimberLookout.HandPhase(f, h, rise);
                // On the last rung the lead foot takes the deck first.
                // Keep the other against the ladder until the hips cross.
                float last = f.Count - 1;
                if (phase > last) feetPhase = last + Min(1, (phase - last) * .18f + across * 1.9f);
            }
            float balance = Cos(PI * phase) * .026f;
            var center = XYZ(f.Axis(input.Bottom), input.Bottom);
            if (tower) center += ahead * (across + .166f * Ease((rise - f.Height + .5f) / .5f));
            // Short wall ladders end just above the coping. Gather the
            // knees and press the shoulders over the top handhold.
            float highest = f.Height + (tower ? TimberLookout.GripTop : -.07f);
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
                float rung = Advance(feetPhase, side, out bool planted, out float lift);
                float y = f.Bottom + f.First + Clamp(rung, 0, f.Count - 1) * f.Step;
                // Rest the ball of the boot, not the heel, on the rung.
                Vector3 sole = XYZ(f.Axis(y), y + f.Radius) + right * (side * .104f) - ahead * (.096f + .096f * lift);
                if (tower && phase < 0)
                {
                    // The leading shoe leaves after the hands close. The
                    // other stays behind until the first rung takes weight.
                    bool leading = side < 0;
                    float u = leading ? Ease(3 * mount - 2) : Ease(rise / (f.First + f.Radius));
                    float step = f.Bottom + f.Level(leading ? 0 : 1);
                    var low = XYZ(f.Foot, f.Bottom) - ahead * (TimberLookout.Foot - TimberLookout.RungBottom);
                    var target = XYZ(f.Axis(step), step + f.Radius) - ahead * .096f;
                    sole = Vector3.Lerp(low, target, u) + right * (side * .104f) + up * (.071f * 4 * u * (1 - u));
                    planted = u == 0 || u == 1;
                }
                else if (tower && rung > f.Count - 1)
                {
                    bool leading = ((f.Count - 1) & 1) == (side < 0 ? 1 : 0);
                    float deck = f.Bottom + f.Height;
                    var target = XYZ(f.Axis(deck), deck) + right * (side * .104f) + ahead * (leading ? .135f : .39f);
                    sole = Vector3.Lerp(sole, target, Min(1, rung - (f.Count - 1))) + up * (.11f * lift);
                }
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
                // Open the hands towards the two rails across the last
                // two rungs. Keep the nearer palm on wood throughout.
                float rail = tower ? Ease((level - last + f.Step) / (2 * f.Step)) : Ease((level - last) / f.Step);
                Point railAt = f.Axis(Min(y, f.Bottom + f.Height));
                if (level > f.Height && tower)
                    railAt += f.Forward * ((y - f.Bottom - f.Height) * TimberLookout.HandLean / TimberLookout.HandHeight);
                if (tower) lift *= Ease((f.Height - rise) / f.Step);
                float span = TimberLookout.Palm + (f.Span(y) - TimberLookout.Palm) * rail;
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

using System;
using System.Numerics;
using Labyrinth.Contracts;
using static Labyrinth.Contracts.Rules;

namespace Labyrinth.Motion
{
    // What a walk does between the contacts: feet that roll, weight that
    // arrives late, cloth that follows, and what a hurt, struck, kneeling or
    // tumbling body makes of the same bones.
    public sealed partial class BodyMotion
    {
        // From below the ankle to where a boot rolls, as shares of height.
        const float Ball = .085f, Heel = -.034f;
        // Hips of somebody down on one knee.
        const float Knelt = .285f;

        Vector3 trail, trailRate;
        Point pace, shift;
        float compression, stanceHeight;
        float hurt, kneeling, kneelAt;
        float down;             // 1 lying, and on the way there and back
        bool stood;
        BodyPose standing;      // the last one before a fall

        // A planted foot can be half a pace behind the hips. On a
        // crest the ground tangent between the hips can miss both boots.
        // Reuse the two support points through a stride, falling back to
        // the neutral stance for a new figure or a discontinuous step.
        public void Ground(IIsland island, Point at, Point forward, out FootSupport nearLeft, out FootSupport nearRight)
        {
            Point across = forward.Right * .105f;
            nearLeft = FootSupport.Ground(island, ready && (left.At - at).Squared < 1 ? left.At : at - across);
            nearRight = FootSupport.Ground(island, ready && (right.At - at).Squared < 1 ? right.At : at + across);
        }

        void Settled(in BodyInput input)
        {
            pace = input.Velocity;
            compression = stanceHeight = 0;
            hurt = Clamp(input.Hurt, 0, 1);
            // Whoever gets up comes by way of one knee.
            kneeling = input.Kneel > 0 || down > 0 ? 1 : 0;
            kneelAt = input.Kneel;
            trail = trailRate = default;
        }

        // Which leg somebody favours when it hurts. Always the same one.
        int Bad => Unit(shape.Identity, 0x87) < .5f ? -1 : 1;

        // A foot lands on the heel, lies flat while the body passes over it
        // and leaves over the ball. How far it trails the hips says where in
        // that it is, forwards, backwards and through a change of pace.
        void Tread(Point at, float lead, float speed)
        {
            float peak = .30f + .17f * MathF.Min(2, speed);
            float Rolled(in Stepper foot, int side)
            {
                float lag = (at - foot.At).Dot(Point.Forward(foot.Yaw)) / lead;
                float off = Ease(foot.Swing ? (lag + .1f) / 1.1f : (lag - .35f) / .65f), on = Ease((-lag - .5f) * 2);
                float roll = walking * (peak * off - .27f * on) * (side == Bad ? 1 - .65f * hurt : 1);
                // The knee on the ground has its toes tucked under.
                return side > 0 && kneeling > 0 ? roll + (1.12f - roll) * Ease(kneeling) : roll;
            }
            left.Roll = Rolled(left, -1);
            right.Roll = Rolled(right, 1);
            float a = (at - left.At).Dot(Point.Forward(left.Yaw)) / lead, b = (at - right.At).Dot(Point.Forward(right.Yaw)) / lead;
            over = 1 - MathF.Min(1, MathF.Min(a * a, b * b));
        }

        float over; // 1 as the hips pass over the foot they stand on

        Vector3 Stance(in Stepper foot, in FootSupport support, out Vector3 sole, out Vector3 toes, out Vector3 normal)
        {
            var up = support.Normal;
            var forward = XYZ(Point.Forward(foot.Yaw));
            var along = Vector3.Normalize(forward - up * Vector3.Dot(forward, up));
            sole = XYZ(foot.At, support.Height(foot.At) + foot.Rise);
            if (foot.Roll == 0)
            {
                toes = along; normal = up;
                return sole + up * shape.Ankle;
            }
            float c = MathF.Cos(foot.Roll), s = MathF.Sin(foot.Roll);
            toes = along * c - up * s;
            normal = up * c + along * s;
            float pivot = shape.Height * (foot.Roll > 0 ? Ball : Heel);
            return sole + (along - toes) * pivot + normal * shape.Ankle;
        }

        float Bearing(in BodyInput input, Point center, Point split, float hips,
                      float lead, float slope, float stoop, float dt)
        {
            // Lower the pelvis over a bank instead of lengthening a shin or
            // sweeping a planted boot through the surface.
            float h = shape.Height, unweighted = hips;
            // A halt clears the stride clock before the raised boot
            // settles. Until it lands its reach cannot bear any load.
            bool pacing = cycle.HasValue || compression > 0 || left.Swing || right.Swing;
            if (!left.Swing)
                hips = MathF.Min(hips, ReachY(center - split, Stance(left, input.Left, out _, out _, out _)));
            if (!right.Swing)
                hips = MathF.Min(hips, ReachY(center + split, Stance(right, input.Right, out _, out _, out _)));
            float low = input.Bottom + h * (.32f - .07f * stoop);
            if (cycle is float phaseAt)
            {
                // Lower into the next plant from the trailing half of a
                // stride. The swinging boot's changing goal cannot pull
                // the pelvis off the stance leg during a reversal.
                float transfer = (phaseAt * 2) % 1;
                float reach = lead + .018f * h;
                float leg = shape.Thigh + shape.Shin - .003f;
                float plant = input.Bottom + shape.Ankle + MathF.Min(0, slope * lead)
                            + MathF.Sqrt(MathF.Max(0, leg * leg - reach * reach));
                hips -= MathF.Max(0, hips - plant) * Ease((transfer - .45f) * 2);
                if (!left.Landed && !right.Landed) low = MathF.Max(low, unweighted - h * Ball);
            }
            if (hips < low && cycle.HasValue)
            {
                // A reversal can put the old support behind a fully extended
                // leg even in a crouch. The toe comes free and stays free
                // until the next stride. Only the room phase makes a strike.
                ref var boot = ref (cycle.Value < .5f ? ref left : ref right);
                var plane = cycle.Value < .5f ? input.Left : input.Right;
                var hip = XYZ(cycle.Value < .5f ? center - split : center + split, low);
                float length = shape.Thigh + shape.Shin - .001f;
                float reach = Vector3.Distance(hip, Stance(boot, plane, out _, out _, out _));
                if (!boot.Landed && reach > length)
                {
                    boot.Lift(.16f);
                    boot.Rise = MathF.Min(.04f * h, .4f * (reach - length));
                }
            }
            hips = MathF.Max(hips, low);
            if (pacing)
            {
                // A turn can leave one knee bent below the other. A
                // restart can lift that boot, but the new leg must still
                // bear the weight through the rise from that stance.
                if (stanceHeight > 0)
                    compression = MathF.Max(compression, unweighted - input.Bottom - stanceHeight);
                // Weight leaves a trailing boot before the supporting
                // knee has time to straighten. Recover at one height/s.
                compression = MathF.Max(compression - dt * h, cycle.HasValue ? unweighted - hips : 0);
                hips = MathF.Min(hips, unweighted - compression);
            }
            stanceHeight = cycle.HasValue ? 0 : hips - input.Bottom;
            return hips;
        }

        // Lean over the stance on a start, a stop or a side step.
        // Resolve speed, grade and change of pace in shares of height
        // before damping the resulting lean in world space.
        // https://theorangeduck.com/page/spring-roll-call
        void Balance(Point velocity, Point ahead, float slope, float dt, bool cut,
                     ref Point bend, ref float extension, float rise)
        {
            pace += (velocity - pace) * Follow(5.5f, dt);
            float travel = .018f * MathF.Min(velocity.Length, 3) + .05f * Clamp(slope, -1, 1) * walking;
            // A bearer keeps the wicker close and shares less of the
            // acceleration with the hands as its load grows.
            Point aim = (velocity.Unit * travel + (velocity - pace) * (.034f * (1 - grip))) *
                        (1 / (1 + basket * exertion));
            // Forefoot, heel and half hip spacing bound the local lean.
            float fore = aim.Dot(ahead), across = aim.Dot(ahead.Right);
            float x = across / (.5f * shape.Hips / shape.Height), z = fore / (fore > 0 ? Ball : Heel);
            float d = x * x + z * z;
            if (d > 1) aim *= 1 / MathF.Sqrt(d);
            shift = cut ? aim : shift + (aim - shift) * Follow(12, dt);
            if (shift.Squared < 1e-10f) return;

            // Rotate the line from hip to chest. Breathing, a stoop or a
            // load can change its length. A change of pace cannot.
            var tilted = bend + shift;
            float keep = MathF.Sqrt((rise * rise + bend.Squared) / (rise * rise + tilted.Squared));
            bend = tilted * keep;
            extension += rise * (1 - keep);
        }

        // Long cloth and hair hang from the shoulders like a slack pendulum
        // in the air that passes: the walker's own speed less the wind.
        Vector3 Billow(in BodyInput input, float stride, float dt)
        {
            Point ahead = Point.Forward(hipYaw), air = input.Velocity * .15f - input.Wind * .028f;
            var hang = new Vector3(Clamp(air.Dot(ahead.Right), -.5f, .5f), 0,
                                   Clamp(air.Dot(ahead) + .16f * walking * MathF.Abs(stride) + .02f, -.06f, .8f));
            int steps = Math.Max(1, (int)MathF.Ceiling(dt / .02f));
            float slice = dt / steps;
            for (int i = 0; i < steps; i++)
            {
                trailRate += ((hang - trail) * 42 - trailRate * 6.4f) * slice;
                trail += trailRate * slice;
            }
            return trail;
        }

        // Hands keep the beat of what is being said, a phrase at a time.
        Vector2 Beat(int side)
        {
            float t = (float)(elapsed * (2.1 + .5 * stance)) + side * 1.3f;
            float phrase = .55f + .45f * MathF.Sin(t * .37f + 5 * Unit(shape.Identity, 0x89));
            return new Vector2(MathF.Sin(t * 1.9f), MathF.Sin(t * 2.7f + .8f)) * (phrase * speaking);
        }

        // Over one shoulder and up again. The body folds round itself and the
        // rig turns all of it. The ground covered is the authority's.
        void Tumble(ref BodyPose pose, in BodyInput input)
        {
            float t = Clamp(input.Dodge, 0, 1), h = shape.Height;
            float fold = Ease(t / .22f) * (1 - Ease((t - .74f) / .26f));
            if (fold <= 0) return;
            Point way = input.Dash.Squared > 0 ? input.Dash.Unit : Point.Forward(pose.HipYaw);
            Point ahead = Point.Forward(pose.HipYaw);
            var forward = XYZ(ahead);
            var ball = XYZ(input.Position, input.Bottom + .235f * h);
            pose.Pelvis = Vector3.Lerp(pose.Pelvis, ball - forward * (.05f * h) - Vector3.UnitY * (.04f * h), fold);
            var folded = Vector3.Normalize(forward * .8f + Vector3.UnitY * .6f);
            var nod = pose.Head - pose.Neck;
            pose.Chest = pose.Pelvis + Vector3.Normalize(Vector3.Lerp(Vector3.Normalize(pose.Chest - pose.Pelvis), folded, fold)) * .278f * h;
            var nape = Vector3.Lerp(Vector3.Normalize(pose.Neck - pose.Chest), Vector3.Normalize(forward - Vector3.UnitY * .2f), fold);
            pose.Neck = pose.Chest + nape * (.065f * h);
            pose.Head = pose.Neck + nod * (1 - fold) + (forward * .055f - Vector3.UnitY * .045f) * (h * fold);
            pose.HeadPitch -= 1.1f * fold;
            pose.ChestYaw = pose.HipYaw + Delta(pose.ChestYaw - pose.HipYaw) * (1 - fold);
            pose.SpearAxis = fold > .5f && pose.SpearAxis.LengthSquared() > 0 ? Vector3.Normalize(forward * .5f + Vector3.UnitY * .3f + XYZ(ahead.Right)) : pose.SpearAxis;
            Vector3 hipsAt = pose.Pelvis, chestAt = pose.Chest;
            FootPose Tucked(in FootPose foot, int side)
            {
                var hip = hipsAt + XYZ(ahead.Right) * (shape.Hips * .5f * side);
                var ankle = Vector3.Lerp(foot.Ankle, hip + forward * (.10f * h) - Vector3.UnitY * (.125f * h), fold);
                var knee = Solve(hip, ref ankle, forward + Vector3.UnitY * fold, shape.Thigh, shape.Shin);
                return new FootPose(hip, knee, ankle, ankle - foot.Normal * shape.Ankle, foot.Normal, foot.Forward, 0, false, false, foot.Roll);
            }
            ArmPose Wrapped(in ArmPose arm, int side)
            {
                var across = XYZ(ahead.Right) * side;
                var shoulder = chestAt + across * (shape.Shoulders * .5f);
                var hand = Vector3.Lerp(arm.Hand, hipsAt + forward * (.24f * h) + across * (.05f * h) - Vector3.UnitY * (.02f * h), fold);
                var elbow = Solve(shoulder, ref hand, across - forward * .2f, shape.Arm, shape.Forearm);
                return new ArmPose(shoulder, elbow, hand, 0);
            }
            pose.LeftFoot = Tucked(pose.LeftFoot, -1);
            pose.RightFoot = Tucked(pose.RightFoot, 1);
            pose.LeftArm = Wrapped(pose.LeftArm, -1);
            pose.RightArm = Wrapped(pose.RightArm, 1);
            // Once round, about the line across the way it goes.
            var axle = XYZ(way.Right);
            pose.Tumble = axle * (2 * MathF.PI * Ease((t - .08f) / .84f));
            pose.TumbleAbout = ball;
            // A curled body is no ball. Whichever part is lowest bears it, so
            // back, crown and hips each ride at their own thickness.
            var turn = pose.Tumble.LengthSquared() > 0
                ? Quaternion.CreateFromAxisAngle(axle, pose.Tumble.Length()) : Quaternion.Identity;
            float gap = float.MaxValue, ground = input.Bottom;
            void Bears(Vector3 part, float thick) =>
                gap = MathF.Min(gap, ball.Y + Vector3.Transform(part - ball, turn).Y - thick * h - ground);
            Bears(pose.Head, .072f); Bears(pose.Neck, .055f); Bears(pose.Chest, .085f); Bears(pose.Pelvis, .080f);
            Bears(pose.LeftFoot.Knee, .035f); Bears(pose.RightFoot.Knee, .035f);
            Bears(pose.LeftFoot.Ankle, .042f); Bears(pose.RightFoot.Ankle, .042f);
            Raise(ref pose, -gap * (gap < 0 ? 1 : fold));
        }

        static void Raise(ref BodyPose pose, float metres)
        {
            var up = Vector3.UnitY * metres;
            FootPose Leg(in FootPose f) => new FootPose(f.Hip + up, f.Knee + up, f.Ankle + up, f.Sole + up, f.Normal, f.Forward,
                                                        f.Pressure, f.Planted, f.Landed, f.Roll);
            ArmPose Arm(in ArmPose a) => new ArmPose(a.Shoulder + up, a.Elbow + up, a.Hand + up, a.GripError);
            pose.Pelvis += up; pose.Chest += up; pose.Neck += up; pose.Head += up; pose.TumbleAbout += up;
            pose.LeftFoot = Leg(pose.LeftFoot); pose.RightFoot = Leg(pose.RightFoot);
            pose.LeftArm = Arm(pose.LeftArm); pose.RightArm = Arm(pose.RightArm);
        }

        // Down on the knees first, then over backwards, and the same way up.
        // `down` is 0 for the standing pose and 1 for the lying one.
        BodyPose Fold(BodyPose up, BodyPose lying, float down)
        {
            float drop = Ease(down * 1.7f), over = Ease((down - .3f) / .7f), h = shape.Height;
            var pose = lying;
            Vector3 Toward(Vector3 a, Vector3 b, float t) => Vector3.Normalize(Vector3.Lerp(Vector3.Normalize(a), Vector3.Normalize(b), t));
            var ahead = XYZ(Point.Forward(hipYaw));
            pose.Pelvis = Vector3.Lerp(up.Pelvis, lying.Pelvis, drop);
            var spine = Toward(up.Chest - up.Pelvis, lying.Chest - lying.Pelvis + ahead * (.12f * h), over);
            if (over >= 1) spine = Vector3.Normalize(lying.Chest - lying.Pelvis);
            pose.Chest = pose.Pelvis + spine * (.278f * h);
            pose.Neck = pose.Chest + Toward(up.Neck - up.Chest, lying.Neck - lying.Chest, over) * (.065f * h);
            pose.Head = pose.Neck + Toward(up.Head - up.Neck, lying.Head - lying.Neck, over) * (.07f * h);
            pose.HipYaw = up.HipYaw + Delta(lying.HipYaw - up.HipYaw) * over;
            pose.ChestYaw = up.ChestYaw + Delta(lying.ChestYaw - up.ChestYaw) * over;
            pose.HeadYaw = up.HeadYaw + Delta(lying.HeadYaw - up.HeadYaw) * over;
            pose.EyeYaw = pose.HeadYaw;
            pose.HeadPitch = up.HeadPitch + (lying.HeadPitch - up.HeadPitch) * over;
            pose.EyePitch = up.EyePitch + (lying.EyePitch - up.EyePitch) * over;
            pose.Blink = up.Blink + (lying.Blink - up.Blink) * down;
            pose.Face = up.Face;
            pose.Recline = over;
            pose.Trail = up.Trail * (1 - over);
            FootPose Leg(in FootPose a, in FootPose b)
            {
                var hip = pose.Pelvis + Vector3.Lerp(a.Hip - up.Pelvis, b.Hip - lying.Pelvis, over);
                var ankle = Vector3.Lerp(a.Ankle, b.Ankle, over);
                var knee = Solve(hip, ref ankle, Vector3.Lerp(ahead, Vector3.UnitY, over), shape.Thigh, shape.Shin);
                Vector3 normal = Toward(a.Normal, b.Normal, over), toes = Vector3.Lerp(a.Forward, b.Forward, over);
                toes = Vector3.Normalize(toes - normal * Vector3.Dot(toes, normal));
                return new FootPose(hip, knee, ankle, ankle - normal * shape.Ankle, normal, toes, a.Pressure * (1 - over), false, false, a.Roll * (1 - over));
            }
            ArmPose Arm(in ArmPose a, in ArmPose b)
            {
                var shoulder = pose.Chest + Vector3.Lerp(a.Shoulder - up.Chest, b.Shoulder - lying.Chest, over);
                var hand = shoulder + Vector3.Lerp(a.Hand - a.Shoulder, b.Hand - b.Shoulder, over) + ahead * (.35f * h * over * (1 - over));
                var elbow = Solve(shoulder, ref hand, Vector3.Lerp(a.Elbow - a.Shoulder, b.Elbow - b.Shoulder, over) - Vector3.UnitY * .02f, shape.Arm, shape.Forearm);
                return new ArmPose(shoulder, elbow, hand, 0);
            }
            pose.LeftFoot = Leg(up.LeftFoot, lying.LeftFoot); pose.RightFoot = Leg(up.RightFoot, lying.RightFoot);
            pose.LeftArm = Arm(up.LeftArm, lying.LeftArm); pose.RightArm = Arm(up.RightArm, lying.RightArm);
            return pose;
        }
    }
}

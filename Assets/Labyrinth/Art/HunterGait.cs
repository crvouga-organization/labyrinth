using System;
using Labyrinth.Contracts;
using M = System.Numerics.Matrix4x4;
using V = System.Numerics.Vector3;
using static System.MathF;

namespace Labyrinth.Art
{
    public sealed partial class AnimalSkin
    {
        float grade, turnRate;

        // The hunter supplies a body instead of a stride clock. Integrate the
        // resolved displacement, including a short step when turning in place.
        public void PoseHunter(Point position, float y, float yaw, Point velocity, float climb,
                               Point gaze, float seconds, float crouch = 0)
        {
            if (species != Species.Hunter) throw new InvalidOperationException("Expected a hunter skin.");
            float dt = seconds - lastPose;
            bool continuous = dt >= 0 && dt < .25f;
            float response = continuous ? 1 - Exp(-15 * dt) : 1;
            float speed = velocity.Length;
            float trot = Rules.Ease((speed - .8f) / 1.4f);
            float length = .947f + .407f * trot;
            if (!continuous)
            {
                travelPhase = 0;
                turnRate = 0;
                grade = speed > .1f ? Rules.Clamp(climb / speed, -.42f, .42f) : 0;
            }
            else if (dt > 0)
            {
                float angle = yaw - previousYaw;
                float turn = Atan2(Sin(angle), Cos(angle));
                turnRate += (Rules.Clamp(turn / dt, -6, 6) - turnRate) * response;
                float d = position.Distance(previousPosition);
                float rise = y - previousHeight;
                float run = Sqrt(d * d + rise * rise);
                float step = Max(run, .322f * Abs(turn));
                travelPhase = Cycle(travelPhase + step / length);
                float slope = d > .003f ? Rules.Clamp(rise / d, -.42f, .42f) : 0;
                grade += (slope - grade) * response;
            }
            previousPosition = position;
            previousYaw = yaw;
            previousHeight = y;
            lastPose = seconds;
            stride += (Rules.Ease(Max(speed, .322f * Abs(turnRate)) / .46f) - stride) * response;
            float beat = Tau * travelPhase;
            float breathing = Sin(seconds * 2.27f + offset);
            float sway = stride * Sin(beat);
            float bob = stride * Cos(2 * beat);
            float height = .718f + .006f * breathing - (.009f + .018f * trot) * bob - .041f * trot;
            // Gathered for a leap. The quarters stay up and the chest drops.
            height -= .17f * crouch;
            float lean = -.014f * turnRate * Min(2, speed);
            M body = Place(new V(.011f * sway, height, 0), -.016f + .028f * bob + .054f * trot + .17f * crouch,
                           .044f * sway, lean - .032f * sway);
            joints[Body] = body;
            joints[Pelvis] = Place(HipJoint, -.054f * bob, -.103f * sway, .081f * sway) * body;
            Point facing = Point.Forward(yaw);
            Point gait = speed > .08f ? velocity.Unit : facing;
            Point strideDirection = new Point(gait.Dot(facing.Right), gait.Dot(facing));
            for (int i = 0; i < 4; i++) HunterStep(i, strideDirection, trot, length);

            // The sight line is 1.08 m above the support in a quiet stance.
            // The eyes are 27 mm above the skull pivot and the ear tips stay
            // inside the 1.36 m standing height.
            Point target = gaze - position;
            float delta = target.Squared > .001f ? target.Yaw - yaw : 0;
            float turnHead = Rules.Clamp(Atan2(Sin(delta), Cos(delta)) + .071f * turnRate, -.654f, .654f);
            V shoulder = V.Transform(new V(0, .064f, .297f), body);
            float pitch = -.72f + .334f * trot + .04f * bob - .009f * breathing;
            joints[Neck] = Place(shoulder, pitch, .49f * turnHead);
            V head = V.Transform(Z * .404f, joints[Neck]);
            joints[Head] = Place(head, .016f * breathing + .041f * bob + .067f * trot, turnHead, lean * .49f);
            joints[Jaw] = Place(JawHinge, .015f + (.068f + .079f * Pulse(17 * seconds + offset)) * trot + .3f * crouch) * joints[Head];
            foreach (int s in Sides)
            {
                float twitch = Pow(Pulse(seconds * (s == 1 ? 1.82f : 2.09f) + offset), 24);
                V baseEar = new V(.1f * s, .096f, -.045f);
                joints[Ear + (s + 1) / 2] = Place(baseEar, -.182f - .479f * trot - .307f * twitch,
                    -.217f * s + turnHead * .31f, -.092f * s) * joints[Head];
            }
            float wind = Sin(seconds * 1.97f + offset);
            float sweep = .319f * wind + .229f * sway - .077f * turnRate;
            joints[Tail] = Place(new V(0, .067f, -.196f), -.578f + .304f * trot, sweep) * joints[Pelvis];
            joints[TailMiddle] = Place(FirstBend, -.199f + .131f * breathing,
                                       .257f * Sin(seconds * 1.97f + offset - .61f)) * joints[Tail];
            joints[TailEnd] = Place(SecondBend, .492f + .211f * wind,
                                    .345f * Sin(seconds * 1.97f + offset - 1.22f)) * joints[TailMiddle];
            M onSlope = M.CreateRotationX(-Atan(grade));
            for (int i = 0; i < joints.Length; i++) joints[i] *= onSlope;
            Skin(position, y, yaw);
        }

        void HunterStep(int leg, Point direction, float trot, float length)
        {
            int side = leg % 2 == 0 ? -1 : 1;
            bool rear = leg < 2;
            int upper = Leg + 4 * leg;
            float duty = .619f - .164f * trot;
            float t = Cycle(travelPhase - (side > 0 ? .5f : 0) - (rear ? .247f + .253f * trot : 0));
            float swing = Rules.Clamp((t - duty) / (1 - duty), 0, 1);
            float lift = Pulse(swing * Tau) * stride;
            float reach = (t < duty ? .5f * duty - t : duty * (Rules.Ease(swing) - .5f)) * length * stride;
            V hip = rear ? V.Transform(new V(.142f * side, -.032f, -.041f), joints[Pelvis]) :
                           V.Transform(new V(.148f * side, -.018f, .329f), joints[Body]);
            V paw = new V(side * .146f + .41f * direction.X * reach, .064f + (.075f + .063f * trot) * lift,
                          (rear ? -.337f : .356f) + direction.Z * reach);
            // A high hock trails the hind paw. The front wrist stays nearly
            // vertical in stance, then flexes under the body during recovery.
            float pastern = (rear ? .644f : .091f) + (rear ? .122f : -.39f) * lift;
            V wrist = paw + new V(0, Cos(pastern), -Sin(pastern)) * Pastern;
            float maximum = ShoulderLink + ShinLink - .004f;
            V plane = wrist - hip;
            float along = Sqrt(Max(.001f, maximum * maximum - plane.Z * plane.Z - plane.X * plane.X));
            hip.Y = Min(hip.Y, wrist.Y + along);
            V chord = wrist - hip;
            float span = chord.Length();
            float d = (span * span + ShoulderLink * ShoulderLink - ShinLink * ShinLink) / (2 * span);
            float bend = Sqrt(Max(0, ShoulderLink * ShoulderLink - d * d));
            V perpendicular = V.Normalize(new V(0, chord.Z, -chord.Y));
            V knee = hip + chord * (d / span) + perpendicular * (rear ? bend : -bend);
            M Link(V from, V to)
            {
                V ray = V.Normalize(to - from);
                return Place(from, Atan2(-ray.Z, -ray.Y), 0, Asin(Rules.Clamp(ray.X, -1, 1)));
            }
            joints[upper] = Link(hip, knee);
            joints[upper + 1] = Link(knee, wrist);
            joints[upper + 2] = Link(wrist, paw);
            joints[upper + 3] = Place(paw, lift * (.28f - .62f * swing), -.037f * side);
        }
    }
}

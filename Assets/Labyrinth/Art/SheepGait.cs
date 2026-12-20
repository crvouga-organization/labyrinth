using System;
using Labyrinth.Contracts;
using V = System.Numerics.Vector3;
using M = System.Numerics.Matrix4x4;
using static System.MathF;

namespace Labyrinth.Art
{
    public sealed partial class AnimalSkin
    {
        float lastPose = float.NaN;
        float feeding, resting, listening, calling, stride;
        bool hasObservedStride;

        // Pose follows the sheep's observation in order: stand, walk, graze,
        // drink, rest, alert, bleat. Phase is a full stride. Gaze is a world point.
        public void PoseSheep(Point position, float y, float yaw, float phase, float speed,
                              float slope, Point gaze, byte pose, float seconds)
        {
            if (species != Species.Sheep) throw new InvalidOperationException("Expected a sheep skin.");
            float dt = seconds - lastPose;
            lastPose = seconds;
            float blend = dt >= 0 && dt < .25f ? 1 - Exp(-10 * dt) : 1;
            feeding += ((pose == 2 || pose == 3 ? 1 : 0) - feeding) * blend;
            resting += ((pose == 4 ? 1 : 0) - resting) * blend;
            listening += ((pose == 5 ? 1 : 0) - listening) * blend;
            calling += ((pose == 6 ? 1 : 0) - calling) * blend;
            stride += (Rules.Clamp(speed / (.38f * size), 0, 1) - stride) * blend;

            // The free-ranging grazer has a resolved body but no stride clock.
            // Preserve measured phase whenever the observer supplies one.
            hasObservedStride |= phase != 0;
            if (hasObservedStride || !(dt >= 0 && dt < .25f)) travelPhase = phase;
            else if (dt > 0 && speed > .01f)
                travelPhase = Cycle(travelPhase + position.Distance(previousPosition) / (.92f * size));
            previousPosition = position;
            phase = travelPhase;
            float beat = phase * Tau;
            float breath = Sin(seconds * 2.69f + offset);
            float chew = Pulse(seconds * (pose == 3 ? 9 : 12) + offset);
            float trot = Rules.Ease((speed / size - 1) * .91f);
            float bob = stride * (.009f + .015f * trot) * Cos(2 * beat);
            float height = .643f + .004f * breath - .343f * resting - .088f * feeding - .028f * stride - bob;
            float sway = stride * Sin(beat) * .01f;
            float tilt = -Atan(Rules.Clamp(slope, -.63f, .63f));
            M grade = M.CreateRotationX(tilt);
            M body = Place(new V(sway, height, 0), .053f * feeding + .024f * Sin(beat * 2) * stride,
                           .017f * Sin(beat) * stride, -.026f * Cos(beat) * stride);
            joints[Body] = body;
            for (int i = 0; i < 4; i++) Step(i, body, phase, trot);

            Point look = gaze - position;
            float angle = look.Squared > .001f ? look.Yaw - yaw : 0;
            float turn = Rules.Clamp(Atan2(Sin(angle), Cos(angle)), -.79f, .79f);
            turn *= 1 - .79f * feeding;
            turn += .082f * Sin(seconds * 1.38f + offset) * (1 - stride);
            V shoulder = V.Transform(new V(0, .032f, .246f), body);
            float pitch = .083f + .031f * breath + stride * .061f * Sin(2 * beat - .41f)
                        - .201f * calling - .118f * listening + .167f * resting;
            float bite = .874f + .106f * chew;
            float mouth = Sin(bite) * .281f + Cos(bite) * .166f + .016f;
            float reach = Asin(Rules.Clamp((shoulder.Y - mouth) / NeckLength, -.93f, .97f));
            float neck = -.911f - .173f * listening - .11f * calling + .135f * resting + .024f * breath;
            neck += (reach - neck) * feeding;
            pitch += (bite - pitch) * feeding;
            joints[Neck] = Place(shoulder, neck, turn * .46f);
            V poll = V.Transform(Z * NeckLength, joints[Neck]);
            joints[Head] = Place(poll, pitch, turn, .042f * Sin(offset + seconds) + .068f * listening);
            float open = .017f + .061f * chew * feeding + (.162f + .115f * Pulse(24 * seconds)) * calling;
            joints[Jaw] = Place(JawHinge, open, .059f * Sin(12 * seconds + offset) * feeding) * joints[Head];
            foreach (int s in Sides)
            {
                // Ocular counter-roll holds the slit near the pasture horizon
                // as the head lowers. Banks et al. doi:10.1126/sciadv.1500391.
                float counter = -s * (pitch + tilt) * Sin(Lateral);
                joints[Pupil + (s + 1) / 2] = Place(SheepEye(s), 0, Lateral * s, counter) * joints[Head];
                float flick = Pow(Pulse(seconds * (s < 0 ? 2.4f : 1.83f) + offset), 19);
                V root = new V(.107f * s, .087f, -.015f);
                float roll = -.404f + .672f * listening + .36f * calling - .264f * resting + .447f * flick;
                joints[Ear + (s + 1) / 2] = Place(root, -.12f, .12f * s - turn * .32f, roll * s) * joints[Head];
            }
            V ring = V.Transform(new V(0, -.154f, .213f), joints[Neck]);
            joints[Bell] = Place(ring, -tilt + .232f * stride * Sin(2 * beat - .41f),
                                 turn * .34f, .175f * stride * Sin(beat - .731f));
            float wag = Sin(seconds * 14.1f + offset) * (.087f + .317f * Pow(Pulse(seconds * 2.3f), 3));
            joints[Tail] = Place(new V(0, .069f, -.379f), -.39f + .173f * stride, wag) * body;
            for (int i = 0; i < joints.Length; i++) joints[i] *= grade;
            Skin(position, y, yaw);
        }

        void Step(int leg, M body, float phase, float trot)
        {
            int side = leg % 2 == 0 ? -1 : 1;
            int fore = leg < 2 ? -1 : 1;
            int upper = Leg + leg * 3;
            // The planted toe travels backwards in the animal frame by the same
            // distance the body covers. Only the unweighted swing uses easing.
            float duty = .61f - .174f * trot;
            float t = Cycle(phase - (side > 0 ? .5f : 0) - (fore < 0 ? .25f + .25f * trot : 0));
            float swing = Rules.Clamp((t - duty) / (1 - duty), 0, 1);
            float lift = Pulse(Tau * swing) * stride;
            float z = t < duty ? .5f * duty - t : duty * (Rules.Ease(swing) - .5f);
            float reach = .281f * fore + side * .011f + .92f * z * stride;
            reach -= resting * (.052f * fore + .009f * side);
            float height = .056f + lift * (.088f + .037f * trot);
            V hip = V.Transform(new V(.133f * side, -.029f, fore * .263f), body);
            V hoof = new V(hip.X, height, reach);
            // The shoulder blade slides within the fleece as the foreleg reaches.
            // Limit the shoulder height to the available length above the hoof.
            float extension = 2 * LegLength - .003f;
            float span = hoof.Z - hip.Z;
            hip.Y = Min(hip.Y, hoof.Y + Sqrt(Max(0, extension * extension - span * span)));
            V chord = hoof - hip;
            V perpendicular = V.Normalize(new V(0, chord.Z, -chord.Y));
            float flex = Sqrt(Max(0, LegLength * LegLength - chord.LengthSquared() * .25f));
            V knee = (hip + hoof) * .5f + perpendicular * (flex * fore);
            M Link(V from, V to)
            {
                V v = to - from;
                return Place(from, Atan2(-v.Z, -v.Y));
            }
            joints[upper] = Link(hip, knee);
            joints[upper + 1] = Link(knee, hoof);
            joints[upper + 2] = Place(hoof, (.28f - swing * .47f) * lift, -.057f * side);
        }
    }
}

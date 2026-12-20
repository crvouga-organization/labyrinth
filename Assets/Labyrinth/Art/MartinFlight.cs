using System;
using Labyrinth.Contracts;
using V = System.Numerics.Vector3;
using M = System.Numerics.Matrix4x4;
using static System.MathF;

namespace Labyrinth.Art
{
    public sealed partial class AnimalSkin
    {
        float flight;

        // Y already includes lift or hop height. The flight phase is a complete
        // wing beat and the ground phase is one hop, both in cycles.
        public void PoseMartin(Point position, float y, float yaw, float phase, float speed, float climb,
                               bool airborne, bool feeding, bool singing, float seconds)
        {
            if (species != Species.Martin) throw new InvalidOperationException("Expected a martin skin.");
            float dt = seconds - lastPose;
            lastPose = seconds;
            float response = dt >= 0 && dt < .25f ? 1 - Exp(-21 * dt) : 1;
            flight += ((airborne ? 1 : 0) - flight) * response;
            this.feeding += ((feeding ? 1 : 0) - this.feeding) * response;
            calling += ((singing ? 1 : 0) - calling) * response;

            float beat = Tau * phase;
            float hop = airborne ? 0 : Rules.Clamp(speed, 0, 1) * Pulse(beat);
            float perch = 1 - flight;
            float song = calling * Pulse(48 * seconds + offset) * perch;
            float peck = this.feeding * Pow(Pulse(19 * seconds + offset), 2) * perch;
            float work = flight * Rules.Clamp(.58f + .089f * climb + .046f * speed, .29f, 1);
            const float restPitch = -.273f;
            float pitch = (restPitch + .756f * peck - .083f * song) * perch;
            pitch -= flight * .62f * Atan2(climb, Max(speed, .86f)) + .052f * work * Sin(beat);
            // The toes take the load on the landing observation while the wings
            // are still closing. A hop already carries its measured elevation.
            float supported = .0334f + .031f * Cos(pitch);
            float carry = airborne ? flight : 0;
            float height = supported + (.092f - supported - .006f * Sin(beat)) * carry;
            M body = Place(Y * height, pitch);
            joints[Breast] = body;
            V hip = V.Transform(-Y * .031f, body);
            // Keep the claws on the same spot while the breast tips to sing
            // or peck. Tuck the toes only as the bird takes its weight off.
            if (!airborne) hip.Z = -.031f * Sin(restPitch);
            joints[Feet] = Place(hip, 1.2f * carry + .71f * hop);
            V poll = V.Transform(new V(0, .018f + .004f * song, .061f), body);
            // The perched head settles between quick changes of direction.
            // Food and song still own the reach and gape.
            float scan = seconds * 1.91f + offset;
            float fix = Floor(scan) + Rules.Ease(Cycle(scan) * 5.7f);
            float look = (.39f * Sin(2.1f * fix) + .14f * Cos(3.7f * fix)) * perch * (1 - peck) * (1 - calling);
            joints[Crown] = Place(poll, .798f * peck - .361f * song + pitch * .144f, look,
                                  .097f * Sin(2 * seconds + offset) * perch);
            joints[Bill] = Place(new V(0, -.007f, .024f), .026f + song * .591f + .056f * peck) * joints[Crown];
            foreach (int s in Sides)
            {
                int side = (s + 1) / 2;
                float fan = .032f + .214f * flight + .127f * work;
                joints[Fork + side] = Place(new V(.004f * s, .01f, -.079f),
                    .092f * Sin(beat - .41f) * work + .137f * perch, -s * fan) * body;
                int arm = Wing + side * 2;
                V shoulder = new V(.03f * s, .012f, .025f);
                float stroke = .131f + .154f * perch + work * (.82f * Sin(beat) + .17f * Sin(2 * beat - .37f));
                // The last downstroke ends before the folding primaries reach the perch.
                if (!airborne) stroke = Max(stroke, .184f);
                float sweep = 1.546f * perch + .193f * flight + .204f * work * Max(0, Cos(beat));
                float twist = -.831f * perch - .192f * work * Cos(beat);
                joints[arm] = M.CreateRotationX(twist) * M.CreateRotationZ(s * stroke) *
                              M.CreateRotationY(s * sweep) * M.CreateTranslation(shoulder) * body;
                float lag = .472f * Sin(beat - .86f) * work;
                float curl = .24f * work * Max(0, -Sin(beat)) - .126f * perch;
                joints[arm + 1] = Place(X * (s * Wrist), .159f * perch, s * curl,
                                        s * (lag - .034f)) * joints[arm];
            }
            Skin(position, y, yaw);
        }
    }
}

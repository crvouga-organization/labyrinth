using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // One landing, on the sole rather than the centre of the animal.
    // The listener resolves the material with the same probe as a boot.
    public readonly struct HoundStep
    {
        public readonly Point At;
        public readonly float Y, Pressure;
        public readonly int Paw;

        internal HoundStep(Point at, float y, float pressure, int paw)
        {
            At = at; Y = y; Pressure = pressure; Paw = paw;
        }
    }

    // Stance carries these sole positions in the body's new frame.
    // Once the pad is lifted the leg is free to swing again.
    internal sealed class PawMarks
    {
        public const float Planted = .012f; // metres above the bearing plane
        public Vector3? FrontL, FrontR, HindL, HindR;

        public static Vector3 Fit(Vector3 destination, Quaternion turn, float rise, Vector3 previous)
        {
            // Limit the correction to one pad length in the plane.
            // The leg still has to reach it in the ordinary solve.
            var d = previous - Vector3.Transform(FoesForms.PadSole, turn) - destination;
            d.Y = 0;
            float length = d.Length();
            if (length < .0001f) return destination;
            float weight = 1 - Rules.Ease((rise - Planted) / (FoesForms.PadRadii.Y - Planted));
            return destination + d * (weight * Min(1, 2 * FoesForms.PadRadii.Z / length));
        }
    }

    internal sealed partial class FoeActor
    {
        PawMarks marks;
        bool contact;
        float curve, lastYaw;

        // Count the climb and the sweep of the hind feet about the bite
        // centre. A hound must also take steps when it turns on the spot.
        float Stride(Vector3 shift, float turn, float yaw, float seconds, bool fresh, out float advance)
        {
            float run = Sqrt(shift.X * shift.X + shift.Z * shift.Z);
            float rise = Rules.Clamp(shift.Y, -run, run);
            float lever = Behind(kind) - Flesh.Joints[Cat.HindL + 2].Z - FoesForms.PadSole.Z;
            float stride = Sqrt(run * run + rise * rise + turn * turn * lever * lever);
            // Smooth a bend over the same time as a change in heading.
            // A pivot has no forward component to smooth.
            float weight = fresh ? 1 : 1 - Exp(-14 * seconds);
            float bend = stride > .002f ? turn / stride : 0;
            curve += (bend - curve) * (run < .002f && stride > .002f ? 1 : weight);
            advance = Sqrt(Max(0, 1 - curve * curve * lever * lever));
            if (run > .002f)
            {
                shift.Y = 0;
                var ahead = Vector3.Transform(shift / run, Quaternion.CreateFromYawPitchRoll(.5f * turn - yaw, 0, 0));
                way = Vector3.Lerp(way, ahead, weight);
            }
            if (fresh) pace = stride / seconds;
            return stride;
        }

        PawMarks Plant(Vector3 lastAt, Quaternion lastTurn)
        {
            marks ??= new PawMarks();
            Quaternion undo = Quaternion.Conjugate(Turn);
            var change = undo * lastTurn;
            var shift = Vector3.Transform(lastAt - At, undo);
            Vector3? Before(int leg)
            {
                ref readonly var foot = ref Bones[leg + 2];
                if (foot.At.Y - Flesh.Joints[leg + 2].Y > PawMarks.Planted) return null;
                return shift + Vector3.Transform(foot.Out(FoesForms.PadSole), change);
            }
            marks.FrontL = Before(Cat.FrontL); marks.FrontR = Before(Cat.FrontR);
            marks.HindL = Before(Cat.HindL); marks.HindR = Before(Cat.HindR);
            return marks;
        }

        byte lifted;
        public bool MidStride => lifted != 0;

        // A paw must first leave the floor by half a pad's height.
        // Measure after pose blending so lowering the chest or turning
        // to listen with the feet planted cannot make another step.
        void Paws(List<HoundStep> into, int index, IIsland land, float? deck)
        {
            void Land(int leg, int n)
            {
                ref readonly var foot = ref Bones[leg + 2];
                float flight = foot.At.Y - Flesh.Joints[leg + 2].Y;
                byte bit = (byte)(1 << n);
                if (flight > FoesForms.PadRadii.Y)
                {
                    lifted |= bit;
                    return;
                }
                if ((lifted & bit) == 0 || flight > .008f) return;
                lifted &= (byte)~bit;
                if (pace < .12f) return;

                Vector3 sole = At + Vector3.Transform(foot.Out(FoesForms.PadSole), Turn);
                Point p = new Point(sole.X, sole.Z);
                var bridge = land.Port.Bridge;
                float y = deck ?? (bridge.Contains(p) ? bridge.Top : land.Sample(p).Y);
                // Don't report a strike over empty space at a drop.
                if (Abs(sole.Y - y) > 2 * FoesForms.PadRadii.Y) return;
                float drive = Min(1, pace / Foes.Card(FoeKind.Hound).Pace);
                float weight = n < 2 ? .62f : .48f;
                into.Add(new HoundStep(p, y, weight * drive, index * 4 + n));
            }
            Land(Cat.FrontL, 0); Land(Cat.FrontR, 1);
            Land(Cat.HindL, 2); Land(Cat.HindR, 3);
        }
    }
}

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

    internal sealed partial class FoeActor
    {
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

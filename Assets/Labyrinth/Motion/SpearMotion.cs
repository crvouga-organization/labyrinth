using System.Numerics;
using Labyrinth.Contracts;

namespace Labyrinth.Motion
{
    // The player supplies only the visible phase and resolved impact in metres.
    public readonly struct SpearMotion
    {
        internal readonly bool Drawn;
        internal readonly float Drive;
        readonly Vector3? impact;

        public SpearMotion(bool drawn, float drive = 0, Vector3? impact = null)
        {
            Drawn = drawn;
            Drive = drive;
            this.impact = impact;
        }

        internal Vector3 Aim(Vector3 shoulder, Vector3 forward, float reach, out float distance)
        {
            Vector3 through = impact.HasValue ? impact.Value - shoulder : forward * (reach + Outfitter.SpearLength);
            if (Vector3.Dot(through, forward) <= 0.001f) through = forward * (reach + Outfitter.SpearLength);
            // At very close range the shaft passes the impact. Avoid folding
            // the elbow against the shoulder to make the tip stop at the skin.
            distance = Rules.Clamp(through.Length() - Outfitter.SpearLength, 0.48f * reach, reach);
            return Vector3.Normalize(through);
        }
    }
}

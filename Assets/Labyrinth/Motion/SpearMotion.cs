using System.Numerics;
using Labyrinth.Contracts;

namespace Labyrinth.Motion
{
    // Borrowed for one pose. The hand is in world metres. The axis is unit
    // length toward the point. Reserve a little extra room on approach.
    public interface ISpearSpace
    {
        bool Blocked(Vector3 hand, Vector3 axis, float reserve);
        bool AtElbow(Vector3 elbow, float radius);
    }

    // The player supplies the visible phase and resolved impact in metres.
    public readonly struct SpearMotion
    {
        public readonly bool Drawn;
        internal readonly bool AtSide;
        internal readonly float Drive;
        internal readonly ISpearSpace Space;
        internal readonly bool Swinging;   // cuts across instead of thrusting
        internal readonly float Wound;     // drawn back from guard, 0 to 1
        readonly Vector3? impact;

        public SpearMotion(bool drawn, float drive = 0, Vector3? impact = null, ISpearSpace space = null,
                           float wound = 0, bool atSide = false)
        {
            Space = space;
            Drawn = drawn;
            AtSide = atSide;
            Drive = drive;
            Swinging = false;
            Wound = Rules.Clamp(wound, 0, 1);
            this.impact = impact;
        }

        // A knife, axe, maul or cudgel. Wound draws it back. Drive carries it
        // through, from over the right shoulder down across the body.
        SpearMotion(float wound, float drive, ISpearSpace space, bool atSide)
        {
            Space = space;
            Drawn = Swinging = true;
            AtSide = atSide;
            Wound = Rules.Clamp(wound, 0, 1);
            Drive = Rules.Clamp(drive, 0, 1);
            impact = null;
        }

        public static SpearMotion Swing(float wound, float drive, ISpearSpace space = null, bool atSide = false) =>
            new SpearMotion(wound, drive, space, atSide);

        public SpearMotion WithClearance(ISpearSpace space) =>
            Swinging ? new SpearMotion(Wound, Drive, space, AtSide) : new SpearMotion(Drawn, Drive, impact, space, Wound, AtSide);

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

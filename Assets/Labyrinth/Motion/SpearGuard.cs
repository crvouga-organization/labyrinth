using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Motion
{
    public sealed partial class BodyMotion
    {
        float spearLift, elbowTurn;

        // Fold the wrist in toward the ribs as the point rises. The end
        // hold fits beside the body even on a very close approach. Keep the
        // pose in the sailor's frame so turning never drags the weapon.
        readonly struct GuardArc
        {
            readonly Vector3 start, heading, close;
            readonly float angle, blend;
            readonly ISpearSpace space;

            public GuardArc(ISpearSpace space, Vector3 hand, Vector3 axis, Vector3 close, float blend)
            {
                this.space = space;
                this.blend = blend;
                this.close = close;
                start = hand;
                heading = Vector3.Normalize(new Vector3(axis.X, 0, axis.Z));
                angle = Asin(axis.Y);
            }

            public void At(float lift, out Vector3 hand, out Vector3 axis)
            {
                float pitch = angle + (PI / 2 - angle) * lift;
                axis = heading * Cos(pitch) + Vector3.UnitY * Sin(pitch);
                hand = Vector3.Lerp(start, close, lift * (2 - lift)) + Vector3.UnitY * (.42f * blend * lift * (1 - lift));
            }

            public bool Blocked(float lift, bool anticipate)
            {
                At(lift, out var hand, out var axis);
                return space.Blocked(hand, axis, anticipate ? Reserve(lift) : 0);
            }

            public static float Reserve(float lift) => .42f * (1 - lift * lift * lift);

            // A rising shaft can leave one solid and enter another. Find
            // a clear interval first, then refine only its near edge.
            public float Clear(float low, float high, bool anticipate)
            {
                for (int i = 0; i < 5; ++i)
                {
                    float middle = (low + high) * .5f;
                    if (Blocked(middle, anticipate)) low = middle;
                    else high = middle;
                }
                return high;
            }

            public float Required()
            {
                const float step = 1f / 8;
                for (float t = step; t <= 1; t += step)
                    if (!Blocked(t, true)) return Clear(t - step, t, true);
                return 1;
            }
        }

        void Guard(in BodyInput input, Vector3 shoulder, Vector3 forward, bool armed, bool cut, float dt,
                   float blend, float drive, ref Vector3 hand, ref Vector3 guard)
        {
            var space = input.Spear.Space;
            bool blocked = armed && space != null && space.Blocked(hand, guard, GuardArc.Reserve(0));
            if (cut || armed && space == null) spearLift = 0;
            if (!blocked && spearLift == 0) return;
            var close = XYZ(input.Position, shoulder.Y - .43f * shape.Crew.ArmReach) +
                        (forward + Vector3.Cross(Vector3.UnitY, forward)) * .145f;
            // Follow the existing draw without jumping from a hanging
            // hand to the final height. Keep the fist inside a tight turn.
            if (blend < 1)
            {
                close = Vector3.Lerp(hand, close, blend);
                var side = close - XYZ(input.Position, close.Y);
                if (side.LengthSquared() > .21f * .21f) close -= side - Vector3.Normalize(side) * .21f;
            }
            var arc = new GuardArc(space, hand, guard, close, blend);
            if (armed)
            {
                float target = blocked ? arc.Required() : 0;
                float previous = spearLift;
                float step = (target - previous) * Follow(target > previous ? 20 : 10, dt);
                spearLift = cut ? target : previous + Rules.Clamp(step, -3.8f * dt, 4.6f * dt);
                if (target == 0 && spearLift < .001f) spearLift = 0;
                // Withdrawal can be damped. Never damp into contact when
                // a weight moves or another player approaches from the side.
                if (spearLift != target && arc.Blocked(spearLift, false))
                {
                    // The arc may have separate clear regions above and
                    // below a lintel. Stay on this side while it passes.
                    if (!arc.Blocked(previous, false)) spearLift = arc.Clear(spearLift, previous, false);
                    else if (target > previous && !arc.Blocked(0, false))
                    {
                        float low = arc.Clear(previous, 0, false);
                        float high = arc.Clear(previous, target, false);
                        spearLift = previous - low < high - previous ? low : high;
                    }
                    else if (target < previous && !arc.Blocked(1, false)) spearLift = arc.Clear(previous, 1, false);
                    else spearLift = arc.Clear(spearLift, target, false);
                }
            }
            else spearLift = Min(spearLift, blend);
            if (spearLift <= 0 || drive == 1) return;
            arc.At(spearLift, out var raised, out guard);
            hand = raised;
        }

        // A guard turned along a wall can clear the point and still brush
        // the sleeve. Turn the bend plane about the shoulder-to-wrist axis
        // to bring the elbow in, preserving both link lengths and the grip.
        Vector3 Bend(ISpearSpace space, Vector3 shoulder, Vector3 elbow, Vector3 hand, Vector3 across,
                     float blend, float drive, bool cut, float dt)
        {
            if (cut) elbowTurn = 0;
            const float clearance = .13f;
            bool close = space != null && space.AtElbow(elbow, clearance);
            if (!close && elbowTurn == 0) return elbow;
            var axis = Vector3.Normalize(hand - shoulder);
            var center = shoulder + axis * Vector3.Dot(elbow - shoulder, axis);
            var offset = elbow - center;
            var side = Vector3.Cross(axis, offset);
            Vector3 Turned(float t) => center + Cos(t) * offset + Sin(t) * side;
            var torso = shoulder - across * shape.Crew.HalfShoulders;
            bool Fits(float turn, float radius)
            {
                var e = Turned(turn);
                var d = e - torso;
                return d.X * d.X + d.Z * d.Z > .165f * .165f &&
                       Vector3.Dot(d, across) > 0 && !space.AtElbow(e, radius);
            }
            float target = 0;
            if (close)
            {
                for (int ring = 0; ring < 2; ++ring)
                {
                    float radius = ring == 0 ? clearance : .078f;
                    for (int i = 1; i <= 12; ++i)
                    {
                        float angle = i * (PI / 36);
                        if (Fits(-angle, radius)) { target = -angle; break; }
                        if (Fits(angle, radius)) { target = angle; break; }
                    }
                    if (target != 0) break;
                }
                if (target == 0) target = elbowTurn;
            }
            float limit = dt * 11;
            elbowTurn = cut ? target : elbowTurn + Rules.Clamp((target - elbowTurn) * Follow(27, dt), -limit, limit);
            if (target == 0 && Abs(elbowTurn) < .001f) elbowTurn = 0;
            return elbowTurn == 0 ? elbow : Turned(elbowTurn * (1 - drive) * (space == null ? blend : 1));
        }
    }
}

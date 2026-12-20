using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Simulation
{
    // A round-ended horizontal sweep around a grounded walker. The
    // turning head, late foot and tail extend beyond the trunk. Measure
    // extents in adult lengths, including the projection on a bank.
    internal readonly struct WildSpace
    {
        internal readonly Point At, Axis;
        internal readonly float Bottom, Top, Radius, Front, Rear;

        internal WildSpace(AnimalSpecies species, in WildPose pose)
        {
            At = pose.At;
            Axis = pose.Forward;
            float length = species.Length;
            var form = species.Form;
            float pitch = Sin(pose.Pitch);
            float reach = form switch
            {
                Creature.Wolf or Creature.Fox => WildTrail.Hip + WildTrail.CanineBrush(form),
                Creature.Cat => 1.17f,
                Creature.Weasel => .86f,
                Creature.Otter => 1.03f,
                Creature.Boar => .63f,
                Creature.Lizard => 1.14f,
                Creature.Turtle => .75f,
                _ => .55f
            };
            float width = form switch
            {
                Creature.Turtle => .94f,
                Creature.Snake => .14f,
                Creature.Wolf => .39f,
                Creature.Deer or Creature.Goat => .31f,
                _ => .36f
            };
            // The brush sweeps out to one side while settling.
            if (pose.Action == WildAction.Rest && reach > .83f)
                width = Max(width, reach * .56f * pose.Effort);
            float high = form switch
            {
                Creature.Deer => 1.18f,
                Creature.Goat => 1.05f,
                Creature.Boar or Creature.Weasel or Creature.Otter => .79f,
                Creature.Turtle => .54f,
                Creature.Lizard => .71f,
                Creature.Snake => .36f,
                _ => .97f
            };
            float nose = form == Creature.Snake || form == Creature.Turtle ? .54f :
                         form == Creature.Deer ? .76f : .70f;
            Radius = width * length + .02f;
            Front = Max(0, nose + Max(0, pitch) * high - width) * length;
            Rear = Max(0, reach + .06f - Min(0, pitch) * .56f - width) * length;
            Bottom = pose.Y - .04f - Abs(pitch) * reach * length;
            Top = pose.Y + high * length + .04f;
        }

        internal bool Overlaps(float bottom, float height) => bottom < Top && bottom + height > Bottom;

        internal Point Offset(Point p)
        {
            Point d = p - At;
            return d - Axis * Rules.Clamp(d.Dot(Axis), -Rear, Front);
        }

        // Sweep an upright body over the whole requested displacement.
        // Check both caps and the intervening strip. The closest normal
        // on an inherited overlap admits motion back out.
        internal bool Hit(Point p, Point step, float radius, out float first, out Point normal)
        {
            normal = default;
            first = 1;
            Point d = p - At;
            float along = d.Dot(Axis);
            Point off = d - Axis * Rules.Clamp(along, -Rear, Front);
            float span = Radius + radius;
            if (off.Dot(step) >= 0) return false;
            if (off.Squared <= span * span)
            {
                first = 0;
                normal = off.Unit;
                return true;
            }
            float side = d.Dot(Axis.Right);
            float cross = step.Dot(Axis.Right);
            if (Abs(side) >= span && side * cross < 0)
            {
                float t = (Abs(side) - span) / Abs(cross);
                float z = along + t * step.Dot(Axis);
                if (t < 1 && z >= -Rear && z <= Front)
                {
                    first = t;
                    normal = side >= 0 ? Axis.Right : -Axis.Right;
                    return true;
                }
            }
            for (int i = 0; i < 2; ++i)
            {
                Point end = d - Axis * (i == 0 ? Front : -Rear);
                if (!GuardianContacts.Hit(end, step, span, out float t) || t >= first) continue;
                first = t;
                normal = (end + step * t).Unit;
            }
            return first < 1;
        }
    }
}

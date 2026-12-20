using Labyrinth.Contracts;
using V = System.Numerics.Vector3;
using M = System.Numerics.Matrix4x4;
using Q = System.Numerics.Quaternion;
using static System.MathF;
using static Labyrinth.Art.Workshop;

namespace Labyrinth.Art
{
    public sealed partial class WildBody
    {
        readonly struct Limb
        {
            internal readonly V Top, Knee, Hock, Ankle;
            internal readonly float Upper, Lower;
            internal Limb(V a, V b, V c, V d)
            {
                Top = a; Knee = b; Hock = c; Ankle = d;
                Upper = V.Distance(a, b); Lower = V.Distance(b, c);
            }
        }
        Limb[] legs;

        void MakeLegs()
        {
            legs = new Limb[4];
            bool hoof = form == Creature.Deer || form == Creature.Goat || form == Creature.Boar;
            bool shortFoot = form == Creature.Rodent || form == Creature.Weasel;
            float g = cut.Flank, high = cut.High;
            for (int i = 0; i < 4; i++)
            {
                int side = Sides[i & 1], bone = Leg + 4 * i;
                bool front = i < 2;
                float x = cut.Wide * side;
                var top = new V(x * .529f, high, front ? .159f : -.27f);
                var ankle = new V(x * .724f, g * .81f, top.Z + (front ? .023f : -.037f));
                var hock = V.Lerp(ankle, top, .318f) - Z * (front ? .012f : high * .14f);
                var knee = V.Lerp(top, hock, .527f) + Z * (front ? -.157f * high : .226f * high);
                legs[i] = new Limb(top, knee, hock, ankle);
                int pelt = cut.Pelt, dark = cut.Limb;
                float r = Min(high * .43f, g * (front ? 1.66f : 2.5f));
                Section Ring(int b, V at, float wide, float deep, int dye, int other = 0, float share = 0) =>
                    new Section(b, at, X * wide, Z * deep, dye, dye, other, default, share);
                CoatLoft(fine ? 8 : 4, top + Y * (r * 1.35f), ankle - Y * g * .62f,
                    Ring(bone, top, r * .794f, r * 1.21f, pelt, Body, .728f),
                    Ring(bone, V.Lerp(top, knee, .413f), r * .932f, r * 1.32f, pelt, Body, .273f),
                    Ring(bone, V.Lerp(top, knee, .82f), r * .836f, r * 1.02f, pelt, bone + 1, .12f),
                    Ring(bone, knee, g * 1.15f, g * 1.41f, pelt, bone + 1, .501f),
                    Ring(bone + 1, V.Lerp(knee, hock, .42f), g * .842f, g * .935f, dark),
                    Ring(bone + 1, hock, g * .854f, g * 1.116f, dark, bone + 2, .518f),
                    Ring(bone + 2, V.Lerp(hock, ankle, .32f), g * .644f, g * .809f, dark),
                    Ring(bone + 2, ankle, g * .628f, g * .78f, dark));
                float toe = form == Creature.Hare && !front ? .165f : shortFoot ? .07f : 1.98f * g;
                var foot = ankle + Z * (toe * .28f);
                if (!fine)
                    Stem(bone + 3, ankle + Y * g * .5f, foot + Z * toe * .69f - Y * g * .45f, g * .78f, g * .36f, dark);
                else if (hoof)
                {
                    foreach (int s in Sides)
                        Orb(bone + 3, foot + X * (g * .381f * s), g * .43f, g * .81f, .97f * g, 0x38291e, Hide, 8);
                }
                else
                {
                    Orb(bone + 3, foot, g * 1.03f, g * .81f, toe * .694f, dark, Fur, 8);
                    if (!shortFoot)
                        for (int j = -1; j <= 1; j++)
                            Orb(bone + 3, foot + Z * (toe * .587f) - Y * (g * .38f) + X * (g * .52f * j),
                                g * .369f, g * .429f, g * .659f, Tint(dark, 1.13f), Fur, 5);
                }
            }
        }

        // Carry the direction with a shortest-arc rotation. The two bones
        // meet at the solved knee, and rotation preserves the fur normals.
        static M Swing(V a, V b, V from, V to)
        {
            V p = b - a, q = to - from;
            float product = Sqrt(p.LengthSquared() * q.LengthSquared());
            Q turn = Q.Normalize(new Q(V.Cross(p, q), product + V.Dot(p, q)));
            return M.CreateTranslation(-a) * M.CreateFromQuaternion(turn) * M.CreateTranslation(from);
        }

        // Two segments for an arthropod or a sprawled reptile. Keep
        // both ends attached and use the resting bend to choose a side.
        void Reach(int b, in Limb leg, V top, V foot)
        {
            V line = foot - top;
            float distance = Max(.0001f, line.Length());
            V axis = line / distance;
            float upper = leg.Upper, lower = leg.Lower;
            float d = Rules.Clamp(distance, Abs(upper - lower) + .0001f, upper + lower - .0001f);
            float along = (upper * upper - lower * lower + d * d) / (2 * d);
            V guide = leg.Knee - leg.Top;
            V outward = guide - axis * V.Dot(guide, axis);
            V knee = top + axis * along;
            if (outward.LengthSquared() > .000001f)
                knee += V.Normalize(outward) * Sqrt(Max(0, upper * upper - along * along));
            bones[b] = Swing(leg.Top, leg.Knee, top, knee);
            bones[b + 1] = Swing(leg.Ankle, leg.Knee, foot, knee);
        }

        void Plant(int id, V at)
        {
            var leg = legs[id];
            V hipAt = V.Transform(leg.Top, bones[Body]);
            // The pastern follows the ankle with a small lag in the
            // direction of travel, keeping a distinct rear hock.
            V hock = at + leg.Hock - leg.Ankle;
            hock.Z += .24f * (leg.Ankle.Z - at.Z);
            V line = hock - hipAt;
            float reach = line.Length();
            V axis = line * (1 / reach);
            float d = Rules.Clamp(reach, Abs(leg.Upper - leg.Lower) + .0001f, leg.Upper + leg.Lower - .0001f);
            float run = (leg.Upper * leg.Upper - leg.Lower * leg.Lower + d * d) / (2 * d);
            float bend = Sqrt(Max(0, leg.Upper * leg.Upper - run * run));
            V across = V.Normalize(V.Cross(axis, X)) * (id < 2 ? -1 : 1);
            V knee = hipAt + axis * run + across * bend;
            int b = Leg + 4 * id;
            bones[b] = Swing(leg.Top, leg.Knee, hipAt, knee);
            bones[b + 1] = Swing(leg.Hock, leg.Knee, hock, knee);
            bones[b + 2] = Swing(leg.Ankle, leg.Hock, at, hock);
            bones[b + 3] = M.CreateTranslation(at - leg.Ankle);
        }

        static float Foot(float t, float stance, out float lift)
        {
            t = Cycle(t);
            if (t < stance)
            {
                lift = 0;
                return .5f * stance - t;
            }
            float u = (t - stance) / (1 - stance);
            lift = .5f - .5f * Cos(Tau * u);
            return stance * (Rules.Ease(u) - .5f);
        }

        float Stride(in WildPose pose, float stride, float time)
        {
            float h = cut.High;
            bool hare = form == Creature.Hare, low = form == Creature.Weasel;
            bool swimming = pose.Support == WildSupport.Water;
            float period = hare ? .69f : low ? .43f : h * 1.05f;
            float gait = stride / period;
            float move = Rules.Ease(pose.Speed / (.45f + .55f * Species.Length));
            float eat = (pose.Action == WildAction.Feed || pose.Action == WildAction.Drink) ? pose.Effort : 0;
            bool scan = pose.Action == WildAction.Search || pose.Action == WildAction.Rest;
            float sway = Sin(gait * Tau) * move;
            float pulse = (1 - Cos(gait * 2 * Tau)) * .5f * move;
            float jump = (hare || low) ? Max(0, Sin(gait * Tau)) * move : 0;
            float down = h * (.027f * pulse + .062f * eat - .006f * Sin(time * 2.48f) - .40f * jump);
            bones[Body] = Hinge(hip, .044f * jump + .035f * eat, sway * .017f, -.031f * sway) *
                          M.CreateTranslation(.014f * sway, -down, 0);
            float reach = form switch
            {
                Creature.Deer => 1.637f,
                Creature.Goat => 1.49f,
                Creature.Boar => .598f,
                Creature.Rodent => .29f,
                Creature.Otter or Creature.Weasel => .402f,
                Creature.Hare => .831f,
                Creature.Wolf or Creature.Fox => 1.173f,
                _ => 1.12f
            };
            float pitch = eat * (reach + .034f * Sin(6 * time)) + .045f * pulse;
            float look = (scan ? .30f : .055f) * Sin(time * 1.27f) + .043f * sway;
            bones[Neck] = Hinge(collar, pitch, look * .42f) * bones[Body];
            bones[Head] = Hinge(jaw, -pitch * .31f + .053f * Sin(3.16f * time), look * .58f, -.037f * sway) * bones[Neck];
            bones[Tail] = Hinge(hip, -.08f * pulse, .18f * Sin(time * 2.34f) + sway * .18f) * bones[Body];
            bones[Tip] = Hinge(sweep, .097f * Sin(time * 2.47f), .19f * Sin(time * 2.34f - .8f) - sway * .25f) * bones[Tail];
            for (int i = 0; i < 2; ++i)
            {
                float flick = Max(0, Sin(time * 2.71f + 8 * i) - .89f);
                bones[Ear + i] = Hinge(ears[i], -jump * .49f - flick * 1.8f, look * .32f, Sides[i] * flick) * bones[Head];
            }
            for (int i = 0; i < 4; i++)
            {
                float offset = (i & 1) * .5f + (i < 2 ? .21f : 0);
                if (hare || low) offset = (i < 2 ? .48f : .02f) + (i & 1) * .059f;
                float z = Foot(gait + offset, hare ? .43f : .62f, out float lift);
                var step = (Z * (period * z) + Y * (.23f * h * lift)) * move + Y * (jump * .48f * h);
                if (pose.Buoyancy > 0)
                {
                    var stroke = Y * (h * .33f) + Z * (.07f * Sin((gait + offset) * Tau));
                    step = V.Lerp(step, stroke, pose.Buoyancy);
                }
                Plant(i, legs[i].Ankle + step);
            }
            return swimming ? -h : 0;
        }
    }
}

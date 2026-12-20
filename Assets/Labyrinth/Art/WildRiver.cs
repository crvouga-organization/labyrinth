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
        bool Frog => form == Creature.Frog;
        bool Turtle => form == Creature.Turtle;
        bool Fish => form == Creature.Fish;
        bool Marine => (Species.Habitat & Rooting.Sea) != 0;

        void BuildRiver()
        {
            if (Fish) { FishSkin(); return; }
            if (form == Creature.Snake) { Adder(); return; }
            float w = Frog ? .214f : Turtle ? .329f : .068f;
            float y = Frog ? .167f : Turtle ? (Marine && !fine ? .201f : .214f) : .083f;
            int back = Frog ? 0x558141 : Turtle ? (Marine ? 0x636043 : 0x544832) : 0x7c6338;
            int bib = Frog ? 0xe3d495 : Turtle ? 0xcbad73 : 0xd8bb82;
            float h = Frog ? .137f : Turtle ? .203f : .062f;
            float r = Frog ? .186f : Turtle ? .095f : .08f;
            jaw = new V(0, y + .132f * r, Frog ? .289f : Turtle ? .372f : .365f);
            hip = new V(0, y, -.306f);
            mesh.Loft(fine ? 12 : 6, Hide, new V(0, y, -.45f), jaw,
                Belt(Body, new V(0, y, -.337f), w * .673f, h * .774f, back, bib),
                Belt(Body, new V(0, y, -.179f), w * .956f, h * .931f, back, bib),
                Belt(Body, new V(0, y, -.026f), w, h, back, bib),
                Belt(Body, new V(0, y, .111f), w * .86f, h * .884f, back, bib),
                Belt(Neck, new V(0, y, .211f), r * .818f, r * .779f, back, bib, Body, .56f),
                Belt(Head, new V(0, y, .278f), r * .778f, r * .621f, back, bib));
            mesh.Loft(fine ? 9 : 4, Hide, jaw - Z * r * 1.243f, jaw + Z * r * 1.388f,
                Belt(Head, jaw - Z * r * .426f, r * .892f, r * .703f, back, bib),
                Belt(Head, jaw, r, r * .656f, back, bib),
                Belt(Head, jaw + Z * r * .853f, r * .625f, r * .388f, back, bib));
            Eyes(Head, .740f * r, jaw.Y + (Frog ? .58f : .258f) * r, jaw.Z + .347f * r,
                (Frog ? .292f : .178f) * r, Frog ? 0xd6ac35 : 0x77451a);
            if (Turtle)
            {
                // Hard shell with a pale raised seam over the flexible
                // neck and belly. The turtle's four flippers move separately.
                mesh.Loft(fine ? 14 : 6, Hide, hip - Z * .147f, new V(0, y, .251f),
                    Belt(Body, hip - Z * .077f, w * .679f, h * .566f, back, bib),
                    Belt(Body, hip + Z * .097f, w, h, back, bib),
                    Belt(Body, new V(0, y, -.053f), w * 1.06f, h * 1.09f, back, bib),
                    Belt(Body, new V(0, y, .119f), w * .908f, h * .919f, back, bib),
                    Belt(Body, new V(0, y, .213f), w * .51f, h * .478f, back, bib));
                if (fine)
                    for (int i = -2; i <= 2; i++)
                        for (int j = -1; j <= 1; j++)
                        {
                            float x = j * .158f, z = i * .106f;
                            float depth = Sqrt(Max(.09f, 1 - x * x / (w * w) - z * z / .124f));
                            Orb(Body, new V(x, y + depth * h - .003f, z - .083f), .098f, .027f, .073f,
                                Tint(back, 1.094f - .094f * j + .08f * i), Hide, 6);
                        }
            }
            else if (!Frog)
                mesh.Loft(fine ? 8 : 4, Hide, new V(0, y * .37f, -1.14f), hip + Z * .094f,
                    Belt(Tip, new V(0, y * .41f, -1.019f), .012f, .012f, back),
                    Belt(Tip, new V(0, y * .436f, -.713f), .024f, .025f, back),
                    Belt(Tail, new V(0, y * .637f, -.528f), .036f, .039f, back, bib, Tip, .36f),
                    Belt(Tail, hip, .049f, .047f, back, bib));
            legs = new Limb[4];
            for (int i = 0; i < 4; ++i)
            {
                bool front = i < 2;
                int s = Sides[i & 1], b = Leg + i * 2;
                V at = new V(w * .556f * s, y - .019f, front ? .151f : -.257f);
                V elbow = new V(w * 1.367f * s, y * (Frog && !front ? 1.17f : .751f), front ? .049f : -.083f);
                V foot = new V(s * (w * 1.528f + .065f), .009f, front ? .319f : -.417f);
                legs[i] = new Limb(at, elbow, foot, foot);
                float thick = Frog && !front ? .099f : Turtle ? .067f : .021f;
                if (Turtle && Marine)
                {
                    Blade(b, at, new V(.704f * s, .076f, front ? .042f : -.569f), Z * .116f, .036f, back, 0x383527);
                    continue;
                }
                Stem(b, at, elbow + (elbow - at) * .12f, thick, thick * .63f, back);
                Stem(b + 1, elbow, foot, thick * .58f, thick * .261f, Tint(back, .847f));
                if (!fine) continue;
                for (int j = -1; j <= 1; ++j)
                {
                    V finger = foot + new V(s * (.064f + .013f * j), -.008f, j * .041f + .029f);
                    Stem(b + 1, foot, finger, .01f, .003f, bib);
                }
            }
        }

        void FishSkin()
        {
            bool trout = Species.Activity == Behaviour.Hunt && !Marine;
            bool parrot = Marine && Species.Activity == Behaviour.Graze;
            bool bass = Marine && Species.Activity == Behaviour.Hunt;
            int back = parrot ? 0x268e79 : trout ? 0x686C43 : bass ? 0x364954 : 0x677578;
            int side = parrot ? 0x4aacac : trout ? 0xc09167 : 0xaab9bc;
            int belly = parrot ? 0x9ecac1 : 0xdbe1c6;
            float w = bass ? .139f : parrot ? .127f : .092f, h = parrot ? .216f : bass ? .182f : .124f;
            hip = new V(0, 0, -.204f); sweep = -Z * .324f;
            jaw = new V(0, .012f, .347f);
            mesh.Loft(fine ? 13 : 6, Hide, new V(0, 0, -.394f), new V(0, -.016f, .517f),
                Belt(Tail, new V(0, 0, -.347f), w * .209f, h * .279f, back, belly),
                Belt(Tail, new V(0, 0, -.231f), w * .497f, h * .487f, back, side, Body, .23f),
                Belt(Body, new V(0, 0, -.118f), w * .714f, h * .751f, back, belly, Tail, .265f),
                Belt(Body, new V(0, .008f, .082f), w, h, back, side),
                Belt(Body, new V(0, .009f, .213f), w * .909f, h * .969f, back, belly),
                Belt(Head, new V(0, .016f, .324f), w * .736f, h * .827f, back, side, Body, .386f),
                Belt(Head, new V(0, .005f, .423f), w * .487f, h * .44f, side, belly),
                Belt(Head, new V(0, -.005f, .485f), .026f, .033f, 0x71624b, belly));
            int fin = trout ? 0xb15c3d : parrot ? 0x287c88 : 0x56646c;
            foreach (int s in Sides)
            {
                Blade(Tip, sweep, new V(0, s * h * .827f, -.521f), Y * h * .377f, .012f, fin, Tint(fin, .70f));
                Blade(Neck, new V(s * w * .703f, -.034f, .26f), new V(s * w * 1.47f, -.092f, .042f),
                      Y * .037f, .012f, fin, Tint(fin, .76f));
                if (!fine) continue;
                Blade(Body, new V(s * w * .691f, -h * .58f, .01f), new V(s * w * 1.14f, -h * 1.22f, -.108f),
                      Z * .047f, .009f, back, fin);
                V gill = new V(s * w * .877f, 0, .213f);
                Stem(Body, gill + Y * h * .418f, gill - Y * h * .529f - Z * .011f, .011f, .005f, 0x495148);
                if (trout)
                    for (int k = 0; k < 7; k++)
                    {
                        float z = .192f - .047f * k;
                        Orb(Body, new V(s * w * (.974f - .013f * k), .025f + .027f * (k % 2), z),
                            .007f, .009f, .011f, k % 2 == 0 ? 0x572e25 : 0x4b4b36);
                    }
            }
            Blade(Body, new V(0, h * .827f, .143f), new V(0, h * 1.6f, -.094f), Z * .089f, .009f, fin, Tint(fin, .829f));
            Eyes(Head, w * .607f, h * .237f, .371f, .032f, 0xbf934e);
        }

        void Adder()
        {
            int count = fine ? 23 : 12;
            var spine = new Section[count];
            for (int j = 0; j < count; ++j)
            {
                float t = j / (float)(count - 1);
                float radius = .039f * Min(1, .16f + t * 3.38f) * Min(1, .663f + (1 - t) * 3);
                spine[j] = Belt(j, new V(0, radius, -.49f + t * .89f), radius, radius,
                    (j % 3) == 0 ? 0x4a3c24 : 0x827046, 0xb9a277);
            }
            jaw = new V(0, .044f, .433f);
            mesh.Loft(fine ? 8 : 4, Hide, new V(0, .011f, -.517f), jaw, spine);
            Orb(count - 1, jaw, .054f, .044f, .077f, 0x77633a);
            Eyes(count - 1, .039f, .067f, .459f, .011f, 0x936420);
        }

        static M Release(V pivot, V joint, M stance, M stroke, float weight)
        {
            Q rotation = Q.Slerp(Q.CreateFromRotationMatrix(stance), Q.CreateFromRotationMatrix(stroke), weight);
            return M.CreateTranslation(-pivot) * M.CreateFromQuaternion(rotation) * M.CreateTranslation(joint);
        }

        float Swim(in WildPose pose, float distance, float t)
        {
            bool wet = pose.Support == WildSupport.Water;
            float moving = Rules.Ease(pose.Speed / (.72f * Species.Length));
            if (Fish)
            {
                float stroke = Tau * (.85f * distance + .53f * t);
                float arc = moving * .37f + .055f;
                bones[Tail] = Hinge(hip, 0, arc * Sin(stroke));
                bones[Tip] = Hinge(sweep, 0, arc * Sin(stroke - .937f)) * bones[Tail];
                bones[Head] = Hinge(jaw, .156f * pose.Effort, -.42f * arc * Sin(stroke + .49f));
                bones[Neck] = Hinge(jaw, .139f * Cos(stroke + .38f));
                return 0;
            }
            if (form == Creature.Snake)
            {
                for (int j = 0; j < bones.Length; ++j)
                {
                    float along = j / (float)(bones.Length - 1);
                    float a = .53f * Sin(3.03f * PI * along + distance * 8.49f + .13f * Sin(t));
                    float z = -.49f + .89f * along;
                    bones[j] = Hinge(new V(0, 0, z), 0, a) * M.CreateTranslation(
                        -.051f * Cos(3.03f * PI * along + distance * 8.49f + .13f * Sin(t)), 0, 0);
                }
                return 0;
            }
            float beat = distance * Tau / (Frog ? 1.72f : Turtle ? .697f : .416f);
            float wave = moving * Sin(beat);
            float paddle = pose.Buoyancy;
            float jump = Frog ? .396f * Max(0, wave) * (1 - paddle) : 0;
            bones[Body] = Hinge(hip, Frog ? -.043f * wave : 0, Turtle ? 0 : .128f * wave);
            bones[Head] = Hinge(jaw, .228f * pose.Effort, -.181f * wave + .047f * Sin(3.11f * t)) * bones[Body];
            bones[Neck] = bones[Body];
            bones[Tail] = Hinge(hip, 0, -.33f * wave);
            bones[Tip] = Hinge(-.61f * Z, 0, .31f * moving * Sin(beat - .856f)) * bones[Tail];
            for (int i = 0; i < 4; ++i)
            {
                var leg = legs[i];
                int s = Sides[i & 1], b = Leg + i * 2;
                float sign = Frog ? (i < 2 ? -1 : 1) : (i == 0 || i == 3 ? 1 : -1);
                float swing = wave * sign;
                if (!Marine && paddle < 1)
                {
                    float u = Foot(beat / Tau + (sign > 0 ? .5f : 0), .62f, out float lift);
                    float travel = Frog ? .388f : Turtle ? .366f : .256f;
                    V goal = leg.Ankle + moving * (Z * (travel * u) + Y * (lift * .073f));
                    Reach(b, leg, V.Transform(leg.Top, bones[Body]), goal);
                    if (paddle <= 0) continue;
                }
                M upper = Hinge(leg.Top, 0, s * .376f * swing, s * paddle * .532f * swing) * bones[Body];
                if (Marine) { bones[b] = upper; continue; }
                M lower = Hinge(leg.Knee, -.19f * swing, -.158f * swing * s) * upper;
                if (paddle < 1)
                {
                    // Carry both joint rotations through the shallows.
                    // A change in the foot target alone would snap the
                    // knee when leaving a planted stance.
                    upper = Release(leg.Top, V.Transform(leg.Top, upper), bones[b], upper, paddle);
                    lower = Release(leg.Knee, V.Transform(leg.Knee, upper), bones[b + 1], lower, paddle);
                }
                bones[b] = upper;
                bones[b + 1] = lower;
            }
            return jump - (wet ? WildTrail.Immersion(form) : 0);
        }
    }
}

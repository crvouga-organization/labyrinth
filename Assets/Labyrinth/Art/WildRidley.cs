using Labyrinth.Contracts;
using static Labyrinth.Art.Workshop;
using static System.MathF;
using M = System.Numerics.Matrix4x4;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    public sealed partial class WildBody
    {
        // Adult lengths. On a .84 m olive turtle the hard shell measures
        // .63 m. Its broadest part is ahead of centre. The rim goes under
        // before the crown, with the breast at the grounded support.
        internal const float ForeReach = .688f;
        const float Rim = .091f, Crown = .246f;
        const int Olive = 0x616b43, Sand = 0xd0c18b;

        void Ridley()
        {
            hip = new V(0, Rim, -.286f);
            jaw = new V(0, .156f, .411f);
            mesh.Coat(Body, Hide, fine ? 29 : 8, fine ? 32 : 12,
                new V(0, Rim, -.462f), new V(0, Rim, .288f), 0x7b7b4a, Olive, Carapace);

            // Continuous throat from inside the carapace to the hooked
            // beak. The head can reach for a breath without a neck seam.
            mesh.Loft(fine ? 10 : 6, Hide, new V(0, .094f, .104f), new V(0, .146f, .501f),
                Belt(Body, new V(0, .098f, .181f), .112f, .066f, Olive, Sand),
                Belt(Neck, new V(0, .111f, .249f), .081f, .055f, 0x696b47, Sand, Body, .45f),
                Belt(Neck, new V(0, .134f, .321f), .066f, .049f, 0x797c55, 0xd8d0a0),
                Belt(Head, new V(0, .149f, .362f), .086f, .061f, 0x5c694b, Sand, Neck, .39f),
                Belt(Head, jaw, .087f, .063f, 0x515e41, 0xdcd0a2),
                Belt(Head, new V(0, .155f, .456f), .063f, .043f, 0x708052, 0xebd5a6),
                Belt(Head, new V(0, .152f, .481f), .045f, .029f, 0x807c50, 0xdac692));
            Eyes(Head, .068f, .178f, .442f, .019f, 0xa67c38);
            if (fine)
                foreach (int s in Sides)
                {
                    V snout = new V(s * .021f, .181f, .477f);
                    Orb(Head, snout, .005f, .004f, .007f, 0x1e2219, Hide, 4);
                    Stem(Head, new V(s * .07f, .142f, .444f), new V(s * .033f, .142f, .491f), .0034f, .002f, 0x453f22);
                }

            // Long, swept pectoral foils and much shorter hind rudders.
            // The two bones of each foil meet inside a blended section.
            legs = new Limb[4];
            for (int i = 0; i < legs.Length; i++)
            {
                int s = Sides[i & 1], b = Leg + i * 2;
                if (i < 2)
                {
                    V at = new V(.162f * s, .081f, .15f), elbow = new V(.357f * s, .075f, .202f);
                    V blade = new V(.582f * s, .049f, .126f);
                    V tip = new V(ForeReach * s, .035f, .017f);
                    legs[i] = new Limb(at, elbow, blade, tip);
                    mesh.Loft(fine ? 7 : 4, Hide, at, tip,
                        new Section(b, new V(.226f * s, .082f, .18f), Z * .072f, Y * .046f, 0x585f3c, Sand),
                        new Section(b, elbow, Z * .077f, Y * .034f, 0x69764d, 0xb3ae76, b + 1, default, .45f),
                        new Section(b + 1, new V(.468f * s, .066f, .184f), Z * .094f, Y * .024f, 0x56643f, Sand),
                        new Section(b + 1, blade, Z * .071f, Y * .018f, 0x465436, 0xa59b67),
                        new Section(b + 1, new V(.658f * s, .037f, .062f), Z * .031f, Y * .011f, 0x686d45, 0xb1a472));
                }
                else
                {
                    V at = new V(.135f * s, .062f, -.249f), heel = new V(.221f * s, .046f, -.36f);
                    V tip = new V(.271f * s, .03f, -.493f);
                    legs[i] = new Limb(at, heel, tip, tip);
                    mesh.Loft(fine ? 6 : 4, Hide, at, tip,
                        Belt(b, new V(.185f * s, .052f, -.311f), .058f, .032f, Olive, Sand),
                        Belt(b, heel, .076f, .023f, 0x505d36, Sand, b + 1, .45f),
                        Belt(b + 1, new V(.258f * s, .031f, -.441f), .059f, .015f, 0x656b41, 0xb9a779));
                }
            }
        }

        // Each cross-section runs from one edge over the back to the
        // opposite edge and returns across the flatter, paler plastron.
        // Plate borders are narrow folds in the same skin, with five
        // vertebrals, six pairs of costals and a band round the rim.
        (V, int) Carapace(float along, float angle)
        {
            int j = (int)Round(angle * (fine ? 32 : 12) / Tau);
            int side = fine ? 20 : 6;
            bool above = j <= side;
            float x, y;
            int colour;
            if (fine && above)
            {
                int a = System.Math.Abs(j - 10), row = (int)Round(30 * along);
                int span = a <= 3 ? 6 : a <= 8 ? 5 : 3, edge = row % span;
                // Ridges run obliquely out from the spine. Move the
                // neighbours of each groove close to its shaded bottom.
                float tuck = edge == 1 ? -.68f : edge == span - 1 ? .68f : 0;
                float sweep = a < 3 ? .85f - .32f * a : -.11f + .24f * (a - 3);
                along += (tuck + sweep * Sin(PI * along)) / 30;
                (x, y) = a switch
                {
                    0 => (0f, 1f),
                    1 => (.205f, .979f),
                    2 => (.301f, .952f),
                    3 => (.334f, .913f),
                    4 => (.365f, .934f),
                    5 => (.542f, .84f),
                    6 => (.685f, .704f),
                    7 => (.853f, .475f),
                    8 => (.889f, .373f),
                    9 => (.925f, .318f),
                    _ => (1f, 0f)
                };
                // Vertebrals narrow where the next scute keys into
                // the pair on either side. Follow the shell curvature.
                if (a > 0 && a < 7)
                {
                    float spread = -.079f * Cos(10 * PI * along) * Sin(PI * along) *
                        (a == 1 || a == 6 ? .33f : a == 5 ? .72f : 1);
                    y -= spread * x;
                    x += spread;
                }
                if (j > 10) x = -x;
                float streak = Sin(63 * along + .83f * a) + .54f * Cos(21 * along - 5.1f * j);
                colour = Tint(a > 8 ? 0x989259 : a < 3 ? 0x555e3e : Olive, 1 + .18f * streak);
                if (edge == 0 || a == 3 || a == 8) { colour = 0x36412a; y -= .019f; }
                else if (edge == 1 || a == 4) colour = Mix(colour, 0xbbae6d, .26f);
            }
            else
            {
                float arc = above ? angle : PI * (j - side) / (fine ? 12 : 6);
                x = above ? Cos(arc) : -Cos(arc);
                y = above ? Sin(arc) : -Sin(arc);
                colour = above ? Olive : Sand;
            }
            float u = 2 * along - 1;
            float arcWidth = Sqrt(Max(0, 1 - u * u));
            float half = .32f * arcWidth * (1 + .225f * u - .13f * u * u);
            float height = y > 0 ? Crown - Rim : Rim;
            return (new V(half * x, Rim + height * arcWidth * y, -.462f + .750f * along), colour);
        }

        // The centre of the shell can be over deep enough water while
        // one extended foreflipper is already over the bank. Raise that
        // shoulder about the same hinge as its stroke. Fit the broad
        // blade as well as its tip, leaving the other side free to push.
        void ClearBank(IIsland bank, V origin)
        {
            float scale = Species.Length;
            for (int side = 0; side < 2; side++)
            {
                int upper = Leg + 2 * side;
                var limb = legs[side];
                V pivot = V.Transform(limb.Top, bones[upper]);
                float Rise(V here, float thickness)
                {
                    V p = origin + here * scale;
                    float bed = bank.Sample(new Point(p.X, p.Z)).Y;
                    return (bed - p.Y) / scale + thickness;
                }
                // As a low shoulder lifts, the tip reaches further up
                // the slope. Recheck its new bearing once.
                for (int pass = 0; pass < 2; pass++)
                {
                    V end = V.Transform(limb.Ankle, bones[upper + 1]);
                    V blade = V.Transform(limb.Hock, bones[upper + 1]);
                    float lift = Max(Rise(end, .015f), 1.3f * Rise(blade, .033f));
                    if (lift <= 0) break;
                    V arm = end - pivot;
                    V axis = V.Normalize(V.Cross(arm, Y));
                    float span = arm.Length();
                    float angle = Asin(Rules.Clamp((arm.Y + lift) / span, -1, 1)) - Asin(arm.Y / span);
                    var brace = M.CreateTranslation(-pivot) * M.CreateFromAxisAngle(axis, angle) * M.CreateTranslation(pivot);
                    bones[upper] *= brace;
                    bones[upper + 1] *= brace;
                }
            }
        }

        float Paddle(in WildPose pose, float distance, float t, in Buoyancy floating)
        {
            bool wet = pose.Support == WildSupport.Water;
            float draft = WildTrail.Immersion(form);
            float room = wet ? Rules.Ease((floating.Depth / Species.Length - draft) * 3.8f) : 0;
            float moving = Rules.Ease(pose.Speed / (.28f * Species.Length));
            float beat = Tau * (distance * .98f + .184f * t);
            float drive = (.33f + .67f * moving) * room;
            float sweep = Sin(beat - .31f), reach = Cos(beat);
            float inhale = .5f + .5f * Sin(1.54f * t);
            float breathe = room * (.35f + .65f * inhale);
            // Follow a falling wave with the snout tucked down. Over
            // flatter water the head rises independently for a breath.
            var wave = floating.Attitude;
            float tuck = room * Max(0, -.80f * wave.Pitch + .45f * Abs(wave.Roll) - .08f);
            bones[Neck] = Hinge(new V(0, .103f, .223f), .34f * pose.Effort + .77f * tuck - .16f * breathe, .058f * Sin(1.63f * t));
            bones[Head] = Hinge(jaw, .17f * pose.Effort - .16f * breathe, .11f * Sin(1.63f * t + .49f) + pose.Glance) * bones[Neck];
            for (int i = 0; i < legs.Length; i++)
            {
                int s = Sides[i & 1], b = Leg + i * 2;
                var flipper = legs[i];
                if (i < 2)
                {
                    // Both shoulders pull down and back together. The elbow
                    // lags, sweeping the flattened tip inboard on recovery.
                    float pull = .43f * drive * sweep;
                    float press = -.09f * room + drive * (.143f * reach - .086f);
                    // Brace both blades in steep water. The downhill
                    // stroke reaches deeper to keep its purchase.
                    float low = Max(s * wave.Roll, .52f * Abs(wave.Roll)) - .31f * Min(0, wave.Pitch);
                    press -= room * Rules.Clamp((low - .03f) * 3.2f, 0, .78f);
                    bones[b] = Hinge(flipper.Top, .27f * drive * Sin(beat + .4f), s * pull, s * press);
                    bones[b + 1] = Hinge(flipper.Knee, .32f * drive * Cos(beat - .4f),
                        s * (.33f * drive * Sin(beat - .96f) + .19f * room), s * .145f * drive * Cos(beat - .8f)) * bones[b];
                }
                else
                {
                    float steer = Sin(beat * .5f + s * .43f);
                    bones[b] = Hinge(flipper.Top, -.082f * room, s * .143f * drive * steer, s * .044f * drive * reach);
                    bones[b + 1] = Hinge(flipper.Knee, .073f * drive * sweep, .13f * drive * steer) * bones[b];
                }
            }
            return wet ? -draft : 0;
        }
    }
}

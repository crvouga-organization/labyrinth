using Labyrinth.Contracts;
using V = System.Numerics.Vector3;
using static System.MathF;
using static Labyrinth.Art.Workshop;

namespace Labyrinth.Art
{
    public sealed partial class WildBody
    {
        // Girth and leg clearance are independent of the guide's absolute
        // length. The weasel carries a very different load from a deer.
        readonly struct Build
        {
            internal readonly float High, Wide, Deep, SkullY, SkullZ, Cheek, Nose, EarHeight, Brush, Flank;
            internal readonly int Pelt, Bib, Limb;
            internal Build(WildMuzzle size, float wide, float cheek,
                           float nose, float ear, float brush, float flank, int pelt, int bib, int limb)
            {
                High = size.High; Wide = wide; Deep = size.Deep; SkullY = size.SkullY;
                SkullZ = size.SkullZ; Cheek = cheek;
                Nose = nose; EarHeight = ear; Brush = brush; Flank = flank; Pelt = pelt; Bib = bib; Limb = limb;
            }
        }

        const int Girth = 18;
        Build cut;
        int torso;
        V collar, jaw, hip, sweep;
        readonly V[] ears = new V[2];

        void BuildMammal(bool outline)
        {
            bool dormouse = (Species.Habitat & Rooting.Tree) != 0;
            var size = WildMuzzle.For(form);
            cut = form switch
            {
                Creature.Deer => new Build(size, .139f, .092f, .548f, .15f, .13f, .033f, 0xa76d41, 0xe0c099, 0x553622),
                Creature.Goat => new Build(size, .163f, .105f, .545f, .123f, .135f, .043f, 0x92877b, 0xe3d6b4, 0x443731),
                Creature.Boar => new Build(size, .202f, .143f, .57f, .135f, .22f, .052f, 0x635044, 0x9b7b59, 0x392921),
                Creature.Hare => new Build(size, .163f, .136f, .496f, .321f, .108f, .043f, 0xa68360, 0xf4e2bf, 0x745338),
                Creature.Rodent => new Build(size, .168f, .142f, .522f, .169f, .78f, .038f,
                                              dormouse ? 0x9e662e : 0x856b50, 0xe1cab2, 0xab765b),
                Creature.Fox => new Build(size, .128f, .105f, .528f, .163f,
                                          WildTrail.CanineBrush(form), .033f, 0xaf582c, 0xe8d7c1, 0x37241e),
                Creature.Cat => new Build(size, .132f, .132f, .507f, .115f, .759f, .039f, 0x9e7b56, 0xead1ad, 0x634e39),
                Creature.Wolf => new Build(size, .164f, .137f, .55f, .142f,
                                           WildTrail.CanineBrush(form), .043f, 0x81705f, 0xd6c7af, 0x534433),
                Creature.Otter => new Build(size, .133f, .118f,
                                            .543f, .052f, .619f, .038f, 0x59402f, 0xb99972, 0x422e21),
                _ => new Build(size, .102f, .094f, .521f, .052f, .452f, .032f, 0x8c512c, 0xf1d7ab, 0x603720)
            };
            float y = cut.High, w = cut.Wide, d = cut.Deep;
            bool flanks = form == Creature.Hare || form == Creature.Rodent;
            bool hump = form == Creature.Boar || form == Creature.Wolf;
            int c = cut.Pelt, warm = Tint(c, 1.12f), ridge = Tint(c, .79f), under = cut.Bib;
            int sides = fine ? Girth : 5;
            float rear = size.Back;
            hip = new V(0, size.HipY, -WildTrail.Hip);
            collar = new V(0, size.CollarY, WildMuzzle.CollarZ);
            jaw = new V(0, cut.SkullY, cut.SkullZ);
            float r = cut.Cheek;
            bool swine = form == Creature.Boar;
            bool feline = form == Creature.Cat;
            bool round = flanks || feline || form == Creature.Otter || form == Creature.Weasel;
            float drop = swine ? -.84f : feline ? -.4f : round ? -.32f : -.46f;
            var front = jaw + new V(0, drop * r, cut.Nose - jaw.Z);
            V up = V.Normalize(V.Cross(jaw - collar, X));
            float breadth = hump ? 1.143f : 1;
            float snout = swine ? BoarSnout : form == Creature.Fox ? .326f :
                          form == Creature.Rodent ? .298f : round ? .427f : .435f;
            // The nape and throat share rings with the shoulder. Turn the
            // ellipse toward the skull gradually so the throat never kinks.
            V chin = jaw + Z * .05f * r;
            int muzzle = swine ? ridge : Mix(c, under, round ? .44f : .24f);
            int throat = swine ? c : under;
            V rise = V.Normalize(V.Lerp(Y, up, .68f));
            CoatLoft(sides, new V(0, rear, -.488f), front + (.366f * Z - .281f * Y) * (snout * r),
                Belt(Body, new V(0, rear, -.465f), .43f * w, .49f * d, ridge, c),
                Belt(Body, new V(0, rear - .008f, -.416f), .84f * w, .86f * d, c, c),
                Belt(Body, new V(0, rear, -.312f), 1.055f * w, 1.024f * d, c, under),
                Belt(Body, new V(0, rear, -.16f), .911f * w, .886f * d, warm, under),
                Belt(Body, new V(0, y - .006f, -.019f), 1.031f * w, d, c, under),
                Belt(Body, new V(0, y + .004f, .076f), w, d * (hump ? 1.105f : 1.01f), hump ? ridge : c, throat),
                new Section(Body, V.Lerp(collar, jaw, .138f), X * w * .96f,
                            V.Lerp(Y, rise, .51f) * d * (hump ? 1.036f : .963f), c, throat, Neck, default, .27f),
                new Section(Neck, V.Lerp(collar, jaw, .386f), X * (w * .45f + r * .615f),
                            rise * (d * .49f + .633f * r * breadth), c, throat, Body, default, .22f),
                new Section(Neck, V.Lerp(collar, jaw, .64f), X * r * .984f, up * r * 1.119f * breadth,
                            ridge, throat, Head, default, .18f),
                new Section(Neck, V.Lerp(collar, jaw, .812f), X * r * .945f,
                            V.Lerp(up, Y, .481f) * r * 1.058f, c, throat, Head, default, .539f),
                new Section(Head, chin - Z * r * .159f, X * r * .996f,
                            V.Lerp(up, Y, .827f) * r * 1.067f, c, under, Neck, default, .152f),
                Belt(Head, chin + Z * r * .297f, r * .965f, r, warm, under),
                Belt(Head, jaw + Z * r * .604f + Y * r * (.227f * drop), r * .834f, r * .823f, c, under),
                Belt(Head, jaw + Z * Min(.968f * r, (front.Z - jaw.Z) * .685f) + Y * r * (.721f * drop),
                     r * (round ? .677f : .644f), r * (swine ? .697f : .605f), c, under),
                Belt(Head, V.Lerp(jaw, front, .856f) - Y * r * .105f, r * snout * 1.219f,
                     r * snout * (round ? 1.27f : 1.189f), muzzle, under),
                Belt(Head, front - Y * r * snout * .114f, r * snout, r * snout, muzzle, under),
                Belt(Head, front + (.194f * Z - .167f * Y) * (snout * r),
                     r * snout * .841f, r * snout * .782f, muzzle, under));
            torso = mesh.Count;
            if (fine) Face(front, snout * r);
            else foreach (int side in Sides) Socket(side);
            Ears(outline);
            TailCoat(dormouse, outline);
            MakeLegs(outline);
        }

        // A short cubic fit keeps the primary ridges of the silhouette
        // while adding roundness to the rump, shoulders and muzzle.
        void CoatLoft(int count, V rear, V tip, params Section[] shape)
        {
            if (form == Creature.Boar) BoarBack(ref rear, shape);
            if (!fine)
            {
                var sparse = new Section[shape.Length / 2 + 1];
                for (int i = 0; i < sparse.Length; i++) sparse[i] = shape[System.Math.Min(i * 2, shape.Length - 1)];
                mesh.Loft(count, Fur, rear, tip, sparse);
                return;
            }
            var fitted = new Section[shape.Length * 2 - 1];
            for (int i = 0; i < shape.Length; i++)
            {
                Section b = fitted[2 * i] = shape[i];
                if (i + 1 == shape.Length) break;
                Section a = shape[System.Math.Max(0, i - 1)], c = shape[i + 1],
                        d = shape[System.Math.Min(i + 2, shape.Length - 1)];
                static V Mid(V a, V b, V c, V d) => (9 * (b + c) - a - d) * .0625f;
                int other = b.Joint == c.Joint ? b.Other : c.Joint;
                if (b.Joint == c.Joint && b.Weight == 0) other = c.Other;
                float mix = b.Joint == c.Joint ? (b.Weight + c.Weight) * .5f :
                    (b.Weight + (c.Other == b.Joint ? 1 - c.Weight : 1)) * .5f;
                fitted[i * 2 + 1] = new Section(b.Joint, Mid(a.Center, b.Center, c.Center, d.Center),
                    Mid(a.Side, b.Side, c.Side, d.Side), Mid(a.Up, b.Up, c.Up, d.Up), b.Back, c.Belly, other, default, mix);
            }
            mesh.Loft(count, Fur, rear, tip, fitted);
            if (form == Creature.Boar) GuardHair(fitted);
        }

        void TailCoat(bool dormouse, bool outline)
        {
            bool brush = form == Creature.Fox || form == Creature.Wolf || form == Creature.Hare;
            bool bare = form == Creature.Boar || (form == Creature.Rodent && !dormouse);
            float w = brush ? .092f : bare ? .011f : form == Creature.Otter ? .076f :
                      dormouse || form == Creature.Cat ? .064f : .039f;
            int c = bare ? cut.Limb : cut.Pelt;
            int end = form == Creature.Fox || form == Creature.Deer ? cut.Bib : cut.Limb;
            V toward = -Z * cut.Brush;
            V lift = Y * (form == Creature.Goat || form == Creature.Cat ? .076f : -Min(.49f * cut.High, .49f * cut.Brush));
            if (form == Creature.Hare || form == Creature.Deer) lift = Y * .03f;
            V point = hip + toward + lift;
            if (form == Creature.Boar) point -= Y * .068f;
            sweep = V.Lerp(hip, point, .57f) - Y * (.097f * cut.Brush);
            float root = form == Creature.Otter ? 1.24f : .61f;
            if (outline && form != Creature.Otter)
            {
                // An otter needs the thick base of its swimming tail.
                // Hold the last ring closer to the blunt tip of a cat's
                // striped brush. The same joints swing the long tail.
                float distal = Cat ? .872f : .58f;
                mesh.Loft(4, bare ? Hide : Fur, hip + Z * .03f, point,
                    Belt(Tail, V.Lerp(hip, sweep, .839f), w, w, c, cut.Limb, Tip, .382f),
                    Belt(Tip, V.Lerp(sweep, point, distal), (Cat ? .798f : .669f) * w,
                         (Cat ? .798f : .762f) * w, Cat ? 0x251b15 : end));
                return;
            }
            if (Cat)
            {
                var bands = new Section[fine ? 13 : 7];
                for (int i = 0; i < bands.Length; i++)
                {
                    float t = i * (.945f / (bands.Length - 1));
                    V at = t < .57f ? V.Lerp(hip, sweep, t / .57f) : V.Lerp(sweep, point, (t - .57f) / .43f);
                    float radius = w * (.93f - .15f * t);
                    int stripe = t > .82f || (i > 1 && i % (fine ? 3 : 2) == 0) ? 0x251b15 : c;
                    bands[i] = Belt(Tail, at, radius, radius, stripe, stripe, Tip, Rules.Ease((t - .36f) * 2.3f));
                }
                mesh.Loft(fine ? 6 : 4, Fur, hip + Z * .02f, point, bands);
                return;
            }
            if (form == Creature.Boar)
            {
                mesh.Loft(fine ? 6 : 4, Fur, hip + Z * .03f, point,
                    Belt(Tail, hip, w, w, c),
                    Belt(Tail, sweep, w * .83f, w * .86f, c, c, Tip, .5f),
                    Belt(Tip, V.Lerp(sweep, point, .45f), 1.68f * w, 2.08f * w, cut.Pelt),
                    Belt(Tip, V.Lerp(sweep, point, .72f), 1.42f * w, 1.84f * w, cut.Limb));
                return;
            }
            mesh.Loft(fine ? 8 : 4, bare ? Hide : Fur, hip + Z * .03f, point,
                Belt(Tail, hip, w * root, w * root, c),
                Belt(Tail, V.Lerp(hip, sweep, .63f), w * .91f, w, c, c, Tip, .17f),
                Belt(Tail, sweep, w, w, c, cut.Limb, Tip, .5f),
                Belt(Tip, V.Lerp(sweep, point, .58f), .669f * w, .762f * w, end));
        }
    }
}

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
            internal Build(float high, float wide, float deep, float skullY, float skullZ, float cheek,
                           float nose, float ear, float brush, float flank, int pelt, int bib, int limb)
            {
                High = high; Wide = wide; Deep = deep; SkullY = skullY; SkullZ = skullZ; Cheek = cheek;
                Nose = nose; EarHeight = ear; Brush = brush; Flank = flank; Pelt = pelt; Bib = bib; Limb = limb;
            }
        }

        Build cut;
        V collar, jaw, hip, sweep;
        readonly V[] ears = new V[2];

        void BuildMammal()
        {
            bool dormouse = (Species.Habitat & Rooting.Tree) != 0;
            cut = form switch
            {
                Creature.Deer => new Build(.54f, .139f, .195f, .921f, .346f, .081f, .55f, .15f, .13f, .033f, 0xa76d41, 0xe0c099, 0x553622),
                Creature.Goat => new Build(.48f, .163f, .204f, .73f, .334f, .099f, .545f, .123f, .135f, .043f, 0x92877b, 0xe3d6b4, 0x443731),
                Creature.Boar => new Build(.402f, .202f, .25f, .432f, .305f, .13f, .57f, .135f, .22f, .052f, 0x635044, 0x9b7b59, 0x392921),
                Creature.Hare => new Build(.286f, .163f, .186f, .426f, .332f, .115f, .50f, .338f, .108f, .043f, 0xa68360, 0xf4e2bf, 0x745338),
                Creature.Rodent => new Build(.20f, .174f, .156f, .28f, .306f, .143f, .52f, .15f, .78f, .038f,
                                              dormouse ? 0x9e662e : 0x856b50, 0xe1cab2, 0xab765b),
                Creature.Fox => new Build(.417f, .128f, .165f, .581f, .327f, .099f, .559f, .178f, .683f, .033f, 0xc26029, 0xe8d7c1, 0x37241e),
                Creature.Cat => new Build(.389f, .132f, .171f, .56f, .36f, .125f, .519f, .115f, .759f, .039f, 0x9e7b56, 0xead1ad, 0x634e39),
                Creature.Wolf => new Build(.477f, .164f, .202f, .65f, .294f, .114f, .54f, .135f, .507f, .043f, 0x81705f, 0xd6c7af, 0x534433),
                Creature.Otter => new Build(WildTrail.Immersion(form), .133f, .142f, .293f, .383f, .118f,
                                            .543f, .052f, .619f, .038f, 0x59402f, 0xb99972, 0x422e21),
                _ => new Build(.17f, .102f, .114f, .263f, .389f, .084f, .521f, .052f, .452f, .032f, 0x8c512c, 0xf1d7ab, 0x603720)
            };
            float y = cut.High, w = cut.Wide, d = cut.Deep;
            bool flanks = form == Creature.Hare || form == Creature.Rodent;
            bool hump = form == Creature.Boar || form == Creature.Wolf;
            int c = cut.Pelt, warm = Tint(c, 1.12f), ridge = Tint(c, .79f), under = cut.Bib;
            int sides = fine ? 14 : 4;
            float rear = y + (flanks ? d * .22f : .014f);
            hip = new V(0, rear + .37f * d, -.397f);
            collar = new V(0, y + .04f * d, .121f);
            jaw = new V(0, cut.SkullY, cut.SkullZ);
            float r = cut.Cheek;
            bool swine = form == Creature.Boar;
            bool feline = form == Creature.Cat;
            bool round = flanks || feline || form == Creature.Otter || form == Creature.Weasel;
            var front = jaw + new V(0, swine ? -.108f : (round ? -.30f : -.43f) * r, cut.Nose - jaw.Z);
            V up = V.Normalize(V.Cross(jaw - collar, X));
            float breadth = hump ? 1.143f : 1;
            float snout = swine ? .48f : form == Creature.Fox ? .26f : round ? .52f : .41f;
            // The nape and throat share rings with the shoulder. Turn the
            // ellipse toward the skull gradually so the throat never kinks.
            V chin = jaw + Z * .05f * r;
            int muzzle = form == Creature.Fox || form == Creature.Wolf ? cut.Limb : c;
            int throat = swine ? c : under;
            V rise = V.Normalize(V.Lerp(Y, up, .68f));
            CoatLoft(sides, new V(0, rear, -.488f), front + .018f * Z,
                Belt(Body, new V(0, rear, -.465f), .43f * w, .49f * d, ridge, c),
                Belt(Body, new V(0, rear - .008f, -.416f), .84f * w, .86f * d, c, c),
                Belt(Body, new V(0, rear, -.323f), 1.01f * w, 1.01f * d, c, under),
                Belt(Body, new V(0, rear, -.179f), .96f * w, .932f * d, warm, under),
                Belt(Body, new V(0, y - .006f, -.019f), w, d, c, under),
                Belt(Body, new V(0, y + .004f, .076f), w, d * (hump ? 1.105f : 1.01f), hump ? ridge : c, throat),
                new Section(Body, V.Lerp(collar, jaw, .138f), X * w * .96f,
                            V.Lerp(Y, rise, .51f) * d * (hump ? 1.036f : .963f), c, throat, Neck, default, .27f),
                new Section(Neck, V.Lerp(collar, jaw, .386f), X * (w * .45f + r * .615f),
                            rise * (d * .49f + .633f * r * breadth), c, throat, Body, default, .22f),
                new Section(Neck, V.Lerp(collar, jaw, .64f), X * r * .984f, up * r * 1.119f * breadth,
                            ridge, throat, Head, default, .18f),
                new Section(Neck, V.Lerp(collar, jaw, .819f), X * r * .889f,
                            V.Lerp(up, Y, .133f) * r * 1.049f, c, throat, Head, default, .52f),
                Belt(Head, chin - Z * r * .159f, r * .994f, r * 1.038f, c, under, Neck, .134f),
                Belt(Head, chin + Z * r * .323f, r * .951f, r, warm, under),
                Belt(Head, jaw + Z * r * .674f, r * .763f, r * .772f, c, under),
                Belt(Head, V.Lerp(jaw, front, .794f), r * snout * 1.175f, r * snout * .969f, muzzle, under),
                Belt(Head, front, r * snout, r * snout * .83f, muzzle, c));
            Eyes(Head, r * .757f, jaw.Y + .179f * r, jaw.Z + .603f * r, r * .138f,
                 feline ? 0x92a15a : 0x78502d, !feline);
            if (fine)
            {
                var nose = front + Z * .012f + Y * r * .10f;
                int skin = form == Creature.Rodent ? 0xb4776d : swine ? 0x935c50 : 0x281b16;
                Orb(Head, nose, r * snout * .91f, r * snout * (swine ? .94f : .58f), r * .173f, skin);
                foreach (int sign in Sides)
                {
                    V nostril = nose + r * new V(.49f * snout * sign, .018f, .142f);
                    Orb(Head, nostril, r * snout * .185f, r * snout * .204f, .032f * r, 0x190f0d);
                    V lip = front + new V(sign * snout * r * .88f, -.29f * snout * r, 0);
                    V back = V.Lerp(jaw, front, .717f) + new V(sign * snout * r * 1.16f, -.49f * snout * r, 0);
                    Stem(Head, lip, back, r * .041f, r * .022f, 0x38241d);
                }
                foreach (int s in Sides)
                {
                    V cheek = jaw + X * (s * r * .855f);
                    Orb(Head, cheek - X * r * s * .07f + Z * r * .27f + Y * r * .299f,
                        r * .124f, r * .111f, r * .379f, Tint(c, .903f), Fur);
                    if (form == Creature.Fox || form == Creature.Cat || form == Creature.Wolf)
                        for (int j = 0; j < 3; ++j)
                        {
                            var tuft = cheek + Y * r * (.182f - j * .212f);
                            Blade(Head, tuft + Z * .013f, tuft + new V(s * (.026f - .003f * j), -.033f, -.066f - .01f * j),
                                Y * r * .261f, .012f, j == 2 ? under : c, j == 2 ? warm : c, Fur);
                        }
                    if (form == Creature.Boar)
                        Blade(Head, front + X * (s * .04f) - Z * .038f - Y * .02f, front + X * (s * .075f) + Y * .059f,
                              Z * .015f, .012f, 0x8c7450, 0xf1cf96);
                }
                if (form == Creature.Goat)
                    Blade(Head, jaw + Z * r * .87f - Y * r * .19f, jaw + Z * r * .59f - Y * .225f, X * .036f, .025f, c, ridge, Fur);
            }
            Ears();
            TailCoat(dormouse);
            MakeLegs();
        }

        // A short cubic fit keeps the primary ridges of the silhouette
        // while adding roundness to the rump, shoulders and muzzle.
        void CoatLoft(int count, V rear, V tip, params Section[] shape)
        {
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
        }

        void Ears()
        {
            float r = cut.Cheek;
            for (int i = 0; i < 2; ++i)
            {
                int s = Sides[i], b = Ear + i;
                float height = cut.EarHeight;
                bool round = form == Creature.Otter || form == Creature.Weasel || form == Creature.Rodent;
                var p = ears[i] = jaw + r * new V(s * .574f, .617f, -.228f);
                var tip = p + height * new V(s * (form == Creature.Deer ? .69f : .30f), .87f, -.27f);
                if (round)
                    Orb(b, p + Y * height * .29f, height * .57f, height * .67f, height * .22f, cut.Pelt, Fur, 7);
                else
                    Blade(b, p - Y * r * .16f, tip, X * (.43f * r), r * .256f, cut.Pelt, cut.Limb, Fur);
                if (fine)
                {
                    V offset = Z * (round ? .16f * height : r * .196f);
                    Blade(b, p + offset, V.Lerp(p, tip, .78f) + offset, X * r * .25f, r * .069f,
                          0x7c4540, 0xc88678, Hide);
                }
                if (form != Creature.Goat) continue;
                var baseHorn = jaw + new V(s * r * .58f, .72f * r, .18f * r);
                V bend = baseHorn + new V(.047f * s, .144f, -.047f);
                V back = bend + new V(.036f * s, .058f, -.13f);
                Stem(Head, baseHorn, bend, .036f, .027f, 0x6a5942);
                Stem(Head, bend - Y * .015f, back, .027f, .017f, 0x46372c);
                Stem(Head, back + Z * .01f, back - Z * .087f - Y * .047f, .017f, .004f, 0x2f2720);
            }
        }

        void TailCoat(bool dormouse)
        {
            bool brush = form == Creature.Fox || form == Creature.Wolf || form == Creature.Hare;
            bool bare = form == Creature.Boar || (form == Creature.Rodent && !dormouse);
            float w = brush ? .081f : bare ? .012f : form == Creature.Otter ? .076f : .039f;
            int c = bare ? cut.Limb : cut.Pelt;
            int end = form == Creature.Fox || form == Creature.Deer ? cut.Bib : cut.Limb;
            V toward = -Z * cut.Brush;
            V lift = Y * (form == Creature.Goat || form == Creature.Cat ? .076f : -Min(.49f * cut.High, .49f * cut.Brush));
            V point = hip + toward + lift;
            sweep = V.Lerp(hip, point, .57f) - Y * (.097f * cut.Brush);
            float root = form == Creature.Otter ? 1.24f : .61f;
            mesh.Loft(fine ? 7 : 4, bare ? Hide : Fur, hip + Z * .03f, point,
                Belt(Tail, hip, w * root, w * root, c),
                Belt(Tail, V.Lerp(hip, sweep, .63f), w * .91f, w, c, c, Tip, .17f),
                Belt(Tail, sweep, w, w, c, cut.Limb, Tip, .5f),
                Belt(Tip, V.Lerp(sweep, point, .58f), .67f * w, .72f * w, end));
        }
    }
}

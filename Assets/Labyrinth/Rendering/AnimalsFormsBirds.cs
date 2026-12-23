using System;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;
using static Labyrinth.Rendering.Rig;

namespace Labyrinth.Rendering
{
    internal static partial class AnimalForms
    {
        // ------------------------------------------------------------ on two wings

        // Measurements of a bird, metres. Y is up from the ground, Z forward.
        struct Plume
        {
            public float Height, Length, Girth, Deep;       // middle of the breast, breast to rump, half widths
            public Vector3 Neck, Head;                      // joints, from the middle of the breast
            public float Throat, Skull;                     // radii
            public float Bend;                              // how far a long neck swings out of the straight
            public float Fluff;                             // loose feather at breast, stern and hackle, of a girth
            public float Bill, BillDeep, Hook;
            public float Arm, Hand, Chord, Sweep, Point;    // a wing: shoulder to wrist to tip, width, how far the tip lies back, how sharp it is
            public float Tail, Fan, Fork;                   // length, half width at the end, depth of the notch
            public float Leg, Foot;                         // hip to the ground is Height; this is the bare shank
            public int Vane;                                // a feather of the breast, millimetres
            public uint Back, Breast, Crown, Quill, Tip, Under, BillDye, FootDye, Eye;
            public float Hem;                               // pale edge behind the quills
            public bool Web;
        }

        static readonly Plume Gull = new Plume
        {
            Height = .185f, Length = .15f, Girth = .072f, Deep = .068f, Neck = new Vector3(0, .035f, .10f), Head = new Vector3(0, .10f, .148f), Throat = .034f, Skull = .034f,
            Bill = .05f, BillDeep = .0095f, Hook = .008f, Arm = .25f, Hand = .37f, Chord = .152f, Sweep = .12f, Point = .8f, Tail = .13f, Fan = .062f, Fork = -.01f,
            Leg = .085f, Foot = .05f, Vane = 16, Back = 0x96958f, Breast = 0xeee4d4, Crown = 0xf2e9da, Quill = 0x9aa2a9, Tip = 0x1b1c20, Under = 0xdcdedf, BillDye = 0xd8a637, FootDye = 0xc99a7c, Eye = 0xcfc27a, Hem = .13f, Web = true
        };
        static readonly Plume Crow = new Plume
        {
            Height = .175f, Length = .135f, Girth = .062f, Deep = .062f, Neck = new Vector3(0, .032f, .092f), Head = new Vector3(0, .078f, .14f), Throat = .034f, Skull = .033f,
            Bill = .056f, BillDeep = .0125f, Hook = .006f, Arm = .165f, Hand = .29f, Chord = .172f, Sweep = .045f, Point = .35f, Tail = .165f, Fan = .062f, Fork = -.02f,
            Leg = .07f, Foot = .055f, Vane = 24, Back = 0x1d1e24, Breast = 0x1a1a1f, Crown = 0x1c1c23, Quill = 0x1b1c22, Tip = 0x141418, Under = 0x2a2a30, BillDye = 0x17171a, FootDye = 0x1a1a1c, Eye = 0x20150f
        };
        static readonly Plume Martin = new Plume
        {
            Height = .035f, Length = .046f, Girth = .0165f, Deep = .0165f, Neck = new Vector3(0, .004f, .03f), Head = new Vector3(0, .0095f, .042f), Throat = .0125f, Skull = .0118f,
            Bill = .008f, BillDeep = .003f, Hook = 0, Arm = .046f, Hand = .096f, Chord = .036f, Sweep = .05f, Point = .95f, Tail = .052f, Fan = .02f, Fork = .024f,
            Leg = .012f, Foot = .011f, Vane = 8, Back = 0x1b2744, Breast = 0xe6e2d8, Crown = 0x18233e, Quill = 0x26262b, Tip = 0x1c1c20, Under = 0x76706a, BillDye = 0x191717, FootDye = 0xcfc4b4, Eye = 0x120d0a
        };
        static readonly Plume Heron = new Plume
        {
            Height = .53f, Length = .2f, Girth = .078f, Deep = .085f, Neck = new Vector3(0, .055f, .125f), Head = new Vector3(0, .39f, .185f), Throat = .026f, Skull = .031f,
            Bend = .034f, Bill = .125f, BillDeep = .0125f, Hook = 0, Arm = .42f, Hand = .43f, Chord = .3f, Sweep = .04f, Point = .3f, Tail = .15f, Fan = .06f, Fork = -.01f,
            Leg = .3f, Foot = .09f, Vane = 40, Back = 0x85868a, Breast = 0xd6ccbd, Crown = 0xdfd6c8, Quill = 0x848d97, Tip = 0x25262c, Under = 0x9ba1a8, BillDye = 0xc2963e, FootDye = 0x6f624a, Eye = 0xd8b840
        };

        static readonly Plume Layer = new Plume
        {
            Height = .195f, Length = .145f, Girth = .086f, Deep = .092f, Neck = new Vector3(0, .062f, .085f), Head = new Vector3(0, .182f, .13f), Throat = .0215f, Skull = .0265f,
            Bill = .022f, BillDeep = .0075f, Hook = .004f, Arm = .12f, Hand = .13f, Chord = .12f, Sweep = .0f, Point = .2f, Tail = .115f, Fan = .03f, Fork = 0,
            Leg = .08f, Foot = .052f, Fluff = .94f, Vane = 40, Back = 0x633a20, Breast = 0x7d4f2c, Crown = 0x8a5a2b, Quill = 0x553018, Tip = 0x241a17, Under = 0x735439, BillDye = 0xb29562, FootDye = 0xb58f3e, Eye = 0xb4591c
        };

        static int Arm(int side) => side < 0 ? Fowl.ArmL : Fowl.ArmR;
        static int Leg(int side) => side < 0 ? Fowl.LegL : Fowl.LegR;

        static void Bird(Sculptor s, in Plume given, int level)
        {
            var p = given;
            Vector3 mid = V(0, p.Height, 0), shoulder = V(p.Girth * .62f, p.Height + p.Deep * .45f, p.Length * .42f);
            float hip = p.Height - p.Deep * .45f, ankle = Min(p.Leg, hip * .92f);
            s.Joint(0, mid); s.Joint(Fowl.Body, mid + p.Neck); s.Joint(Fowl.Neck, mid + p.Head); s.Joint(Fowl.Head, mid + p.Head + V(0, 0, p.Skull * .7f));
            s.Joint(Fowl.Body, mid + V(0, p.Deep * .3f, -p.Length * .82f));
            foreach (int side in Sides) { s.Joint(Fowl.Body, V(shoulder.X * side, shoulder.Y, shoulder.Z)); s.Joint(Arm(side), V((shoulder.X + p.Arm) * side, shoulder.Y, shoulder.Z)); }
            foreach (int side in Sides) { s.Joint(Fowl.Body, V(p.Girth * .42f * side, hip, -p.Length * .1f)); s.Joint(s.Joints - 1, V(p.Girth * .42f * side, ankle, -p.Length * .22f)); }
            s.Joint(Fowl.Body, V(0, shoulder.Y, shoulder.Z));
            foreach (int side in Sides) s.Joint(Leg(side) + 1, V(p.Girth * .42f * side, 0, -p.Length * .22f + p.Leg * .12f));

            float cell = p.Girth * (level == 0 ? .30f : level == 1 ? .55f : .95f);
            s.Wear(Coat.Feather, p.Vane); s.Dye = p.Breast; s.Mottle = p.Fluff > 0 ? .2f : .1f; s.Grain = .6f / p.Girth; s.Loose = p.Girth * .6f; s.Flow = V(0, -.25f, -1);
            s.Lump(Fowl.Body, mid + V(0, -p.Deep * .04f, p.Length * .16f), V(p.Girth, p.Deep, p.Length * .62f));
            s.Limb(Fowl.Body, mid + V(0, p.Deep * .08f, 0), mid + V(0, p.Deep * .3f, -p.Length * .95f), p.Girth * .78f, p.Girth * .2f);
            if (p.Fluff > 0)
            {
                float f = p.Fluff;
                s.Lump(Fowl.Body, mid + V(0, -p.Deep * .10f, p.Length * .38f), V(p.Girth * f, p.Deep * f, p.Length * .46f));
                s.Lump(Fowl.Body, mid + V(0, -p.Deep * .20f, -p.Length * .42f), V(p.Girth * f * .96f, p.Deep * f * .82f, p.Length * .44f));
                s.Limb(Fowl.Body, mid + V(0, p.Deep * .35f, p.Length * .30f), mid + Vector3.Lerp(p.Neck, p.Head, .55f), p.Throat * 2.3f, p.Throat * 1.1f, p.Crown);
            }
            // A thin coat of the darker colour over the back.
            s.Lump(Fowl.Body, mid + V(0, p.Deep * .3f, -p.Length * .1f), V(p.Girth * .8f, p.Deep * .78f, p.Length * .62f), null, p.Back);
            if (p.Bend > 0)
                for (int k = 0; k < 4; k++) s.Limb(Fowl.Neck, mid + Nape(p, k / 4f), mid + Nape(p, (k + 1) / 4f), p.Throat * (1.45f - .15f * k), p.Throat * (1.3f - .15f * k), p.Crown);
            else
            {
                s.Limb(Fowl.Neck, mid + p.Neck * .8f, mid + Vector3.Lerp(p.Neck, p.Head, .6f), p.Throat * 1.25f, p.Throat, p.Crown);
                s.Limb(Fowl.Neck, mid + Vector3.Lerp(p.Neck, p.Head, .5f), mid + p.Head, p.Throat, p.Throat * .95f, p.Crown);
            }
            s.Lump(Fowl.Head, mid + p.Head + V(0, p.Skull * .12f, 0), V(p.Skull * .9f, p.Skull * .92f, p.Skull * 1.18f), null, p.Crown);
            foreach (int side in Sides) s.Limb(Leg(side), s[Leg(side)] + V(0, 0, 0), Vector3.Lerp(s[Leg(side)], s[Leg(side) + 1], .55f), p.Girth * .38f, p.Girth * .15f);
            s.Grow(cell, p.Girth * .16f, level == 0 ? .5f : .55f);

            BillOf(s, p, mid + p.Head, level);
            Eyes(s, Fowl.Head, mid + p.Head + V(p.Skull * .76f, p.Skull * .26f, p.Skull * .5f), p.Skull * .19f, p.Eye, level);
            foreach (int side in Sides) { Wing(s, p, shoulder, side, level); Folded(s, p, mid, shoulder, side, level); Claw(s, p, side, level); }
            Rudder(s, p, level);
        }

        // A long neck goes forward out of the breast and back again under the head.
        static Vector3 Nape(in Plume p, float u) => Vector3.Lerp(p.Neck * .8f, p.Head, u) + V(0, 0, p.Bend * Sin(2 * PI * u) * (1 - .3f * u));

        // The grey heron's black: over the eye and out behind in two long
        // quills, and a broken line down the front of the neck.
        static void Wader(Sculptor s, int level)
        {
            var p = Heron;
            Bird(s, p, level);
            Vector3 mid = V(0, p.Height, 0), h = mid + p.Head;
            const uint black = 0x22242b;
            float k = p.Skull;
            s.Wear(Coat.Feather, 24);
            foreach (int side in Sides)
            {
                Vector3 brow = h + V(side * k * .62f, k * .66f, k * .55f), back = h + V(side * k * .5f, k * .55f, -k * .95f), far = h + V(side * k * .3f, -k * (.5f + .3f * side), -k * (3.9f + .5f * side));
                if (level == 2) { if (side > 0) s.Horn(Fowl.Head, brow, back, k * .5f, k * .3f, black, black, 3); continue; }
                s.Horn(Fowl.Head, new[] { brow, h + V(side * k * .78f, k * .62f, -k * .2f), back, Vector3.Lerp(back, far, .5f) + V(0, k * .12f, 0), far }, k * .3f, k * .05f, black, black, level == 0 ? 5 : 3, 1);
                if (level > 0) continue;
                for (int i = 0; i < 5; i++)
                {
                    float u = .86f - i * .13f - (side > 0 ? .05f : 0), long_ = .075f;
                    float R(float at) => p.Throat * (1.45f - .6f * at) * .93f;
                    s.Horn(Fowl.Neck, mid + Nape(p, u) + V(side * p.Throat * .26f, 0, R(u)), mid + Nape(p, u - long_) + V(side * p.Throat * .3f, 0, R(u - long_)), p.Throat * .17f, p.Throat * .08f, black, black, 3);
                }
            }
        }

        static void BillOf(Sculptor s, in Plume p, Vector3 head, int level)
        {
            s.Wear(Coat.Horn);
            int sides = level == 0 ? 7 : 4;
            Vector3 root = head + V(0, -p.Skull * .06f, p.Skull * .72f), tip = root + V(0, -p.Skull * .12f - p.Hook, p.Bill);
            s.Horn(Fowl.Head, level == 2 ? new[] { root, tip } : new[] { root, Vector3.Lerp(root, tip, .55f) + V(0, p.BillDeep * .3f, 0), Vector3.Lerp(root, tip, .88f) + V(0, p.BillDeep * .22f, 0), tip }, p.BillDeep, p.BillDeep * .16f, p.BillDye, Shade(p.BillDye, .82f), sides, .8f);
            if (level < 2) s.Horn(Fowl.Bill, new[] { root + V(0, -p.BillDeep * .55f, -.1f * p.Bill), Vector3.Lerp(root, tip, .5f) + V(0, -p.BillDeep * .5f, 0), Vector3.Lerp(root, tip, .92f) + V(0, -p.BillDeep * .12f, 0) }, p.BillDeep * .62f, p.BillDeep * .12f, Shade(p.BillDye, .9f), Shade(p.BillDye, .75f), sides, .6f);
        }

        // Front edge and depth of a spread wing, across it from the shoulder.
        static void Aerofoil(in Plume p, float u, out float lead, out float deep)
        {
            float wrist = p.Arm / (p.Arm + p.Hand), out_ = Rules.Clamp((u - wrist) / (1 - wrist), 0, 1), inner = Rules.Clamp(u / wrist, 0, 1);
            lead = p.Chord * (.12f + .2f * Sin(inner * PI * .5f)) - p.Sweep * out_ * out_ * (1.4f - .4f * out_) - p.Chord * .1f * out_;
            float point = 1 - Pow(out_, 1.6f + 1.4f * (1 - p.Point)) * (.55f + .4f * p.Point);
            deep = p.Chord * (.92f + .08f * Cos(inner * PI)) * point;
        }

        static void Wing(Sculptor s, in Plume given, Vector3 shoulder, int side, int level)
        {
            var p = given;
            int arm = Arm(side), hand = arm + 1, across = level == 0 ? 14 : level == 1 ? 7 : 4, down = level == 0 ? 3 : level == 1 ? 2 : 1;
            float span = p.Arm + p.Hand, wrist = p.Arm / span;
            s.Wear(Coat.Feather, (int)(p.Chord * 420));
            s.Blade((u, v) =>
            {
                Aerofoil(p, u, out float lead, out float deep);
                // Quills end one by one behind a broad hand.
                float notch = u > .62f && level == 0 ? (1 - p.Point) * .16f * (.5f + .5f * Cos(u * across * PI)) : 0;
                float camber = p.Chord * .13f * Sin(PI * Min(1, v * 1.25f + .08f)) * (1 - .7f * u);
                return shoulder * V(side, 1, 1) + V(side * span * u * (1 - .02f * v), camber - .012f * p.Chord * v, lead - deep * v * (1 - notch));
            }, (u, v) =>
            {
                float t = Rules.Clamp((u - wrist) * 6 + .5f, 0, 1);
                if (u < .06f) return (arm, Fowl.Body, .4f * (1 - u / .06f));
                return t <= .5f ? (arm, hand, t) : (hand, arm, 1 - t);
            }, across, down, (u, v) =>
            {
                float black = Step(.64f, .8f, u + .1f * v);
                uint c = Blend(Shade(p.Back, 1.03f), p.Quill, Step(.25f, .5f, v));
                if (p.Hem > 0) c = Blend(c, 0xf0f0ec, Step(1 - p.Hem * 1.5f, 1 - p.Hem * .5f, v) * (1 - black));
                c = Blend(c, p.Tip, black);
                return p.Hem > 0 && u > .97f ? 0xe8e8e4 : c;
            }, (u, v) => Blend(p.Under, Blend(p.Under, p.Tip, .85f), Step(.68f, .86f, u + .08f * v)),
            // V runs back along the quills, which fan out towards the tip.
            (u, v) => new Vector2(span * u * (1 + .2f * v), p.Chord * v + .12f * p.Chord * u), p.Chord * .02f);
        }

        // Closed: coverts over the side of the breast and quills crossed above the tail.
        static void Folded(Sculptor s, in Plume given, Vector3 mid, Vector3 shoulder, int side, int level)
        {
            var p = given;
            float far = p.Length * 1.05f + p.Hand * (p.Web ? .50f : .34f);
            s.Wear(Coat.Feather, Math.Max(8, (int)(p.Chord * 210)));
            s.Blade((u, v) =>
            {
                float z = shoulder.Z + p.Length * .12f - far * u, q = Rules.Clamp((z - mid.Z - p.Length * .1f) / (p.Length * 1.02f), -1, 1);
                float round = Sqrt(Max(.0f, 1 - q * q)), close = 1 - Step(.35f, 1, u);
                float a = .22f + 1.45f * v * (1 - .55f * u) * (.8f + .2f * Step(0, .25f, u) - .8f * Step(.4f, .8f, u));
                // Behind the flank the long quills lie on edge, one upon the other, and run to a point.
                float quills = p.Deep * .42f * Step(.45f, .72f, u) * (1 - .85f * Step(.74f, 1, u));
                // The front of it is under the feathers of the breast, and the lower edge under those of the flank.
                float tuck = (1 - .16f * (1 - Step(0, .14f, u))) * (1 - .05f * Step(.72f, 1, v)) * (1 + .10f * p.Fluff);
                float w = p.Girth * (.26f + .86f * round * close + .05f) * tuck, y = p.Deep * (.36f + .76f * round * close) * tuck;
                return V(side * (Sin(a) * w + p.Girth * .03f), mid.Y + Cos(a) * y + p.Deep * (.10f + .26f * u * (1 - v)) - quills * v, z);
            }, (u, v) => (Fowl.Closed, Fowl.Closed, 0), level == 0 ? 9 : level == 1 ? 5 : 2, level == 0 ? 4 : 2, (u, v) =>
            {
                uint c = Blend(p.Back, p.Quill, Step(.3f, .55f, u));
                if (p.Hem > 0) c = Blend(c, 0xeceae6, Step(.62f, .70f, u) * (1 - Step(.70f, .76f, u)));
                return Shade(Blend(c, p.Tip, Step(.68f, .8f, u)), 1 - .12f * v);
            }, (u, v) => p.Under, (u, v) => new Vector2(p.Girth * 2.2f * v, far * u), p.Girth * .05f);
        }

        static void Claw(Sculptor s, in Plume given, int side, int level)
        {
            var p = given;
            int leg = Leg(side), foot = leg + 1, toes = side < 0 ? Fowl.ToeL : Fowl.ToeR;
            Vector3 knee = s[foot], sole = s[toes];
            float r = p.Foot * .07f + .0006f;
            s.Wear(Coat.Horn);
            s.Horn(leg, Vector3.Lerp(s[leg], knee, .45f), knee, r * 1.6f, r * 1.15f, p.FootDye, p.FootDye, level == 0 ? 5 : 3);
            s.Horn(foot, knee, sole + V(0, r, 0), r * 1.15f, r, p.FootDye, p.FootDye, level == 0 ? 5 : 3);
            if (level == 2) return;
            for (int k = -1; k < 3; k++)
            {
                float a = k == 2 ? PI : k * .5f + side * .08f, far = k == 2 ? p.Foot * .4f : p.Foot;
                s.Horn(toes, sole + V(0, r, 0), sole + V(Sin(a) * far, r * .5f, Cos(a) * far), r * .95f, r * .3f, p.FootDye, Shade(p.FootDye, .6f), 4);
            }
            if (!p.Web) return;
            s.Wear(Coat.Membrane);
            s.Blade((u, v) => sole + V(Sin((u - .5f) * 1.05f + side * .08f), 0, Cos((u - .5f) * 1.05f)) * (p.Foot * .9f * v * (1 - .16f * Sin(PI * 2 * u) * Sin(PI * 2 * u))) + V(0, r * .7f, 0),
                (u, v) => (toes, toes, 0), 4, 1, (u, v) => p.FootDye, (u, v) => p.FootDye, null, .001f);
        }

        // A hen carries her tail like a tent, and a comb.
        static void Hen(Sculptor s, int level)
        {
            var p = Layer;
            Bird(s, p, level);
            Vector3 h = s[Fowl.Head], root = s[Fowl.Tail];
            const uint comb = 0xa82a20;
            s.Wear(Coat.Membrane);
            s.Blade((u, v) => h + V(0, p.Skull * (.75f + 1.05f * (1 - v) * Sin(PI * Min(1, .12f + u * .88f)) * (.72f + .28f * Cos(u * 6 * PI))), p.Skull * (1.35f - 2.4f * u)),
                (u, v) => (Fowl.Head, Fowl.Head, 0), level == 0 ? 6 : 2, 1, (u, v) => comb, (u, v) => comb, null, .005f);
            if (level == 0) foreach (int side in Sides) s.Ball(Fowl.Head, h + V(side * p.Skull * .3f, -p.Skull * 1.15f, p.Skull * .85f), p.Skull * .42f, comb, 5, 4, V(.45f, 1.25f, .8f));
            s.Wear(Coat.Feather, 48);
            foreach (int side in Sides)
                s.Blade((u, v) =>
                {
                    float a = -.35f + 1.35f * u;
                    return root + V(side * (.004f + .03f * u * (1 - .3f * v)), Cos(a) * p.Tail * (.25f + v) - .02f, -Sin(a) * p.Tail * (.2f + v) - .02f * v);
                }, (u, v) => (Fowl.Tail, Fowl.Tail, 0), level == 0 ? 5 : 2, level == 0 ? 2 : 1, (u, v) => Blend(p.Back, p.Tip, .2f + v), (u, v) => Blend(p.Back, p.Tip, .5f + .5f * v), (u, v) => new Vector2(p.Tail * 1.3f * u, p.Tail * v), .003f);
        }

        static void Rudder(Sculptor s, in Plume given, int level)
        {
            var p = given;
            Vector3 root = s[Fowl.Tail];
            s.Wear(Coat.Feather, (int)(p.Tail * 260));
            s.Blade((u, v) =>
            {
                float a = (u - .5f) * 2, w = p.Fan * (.3f + .7f * v);
                float far = p.Tail * v - (p.Fork > 0 ? p.Fork * (1 - Abs(a)) * v * v : p.Fork * -1 * a * a * v);
                return root + V(a * w, -p.Tail * .04f * a * a * v + p.Deep * .1f * (1 - v), p.Tail * .15f - far);
            }, (u, v) => (Fowl.Tail, Fowl.Tail, 0), level == 0 ? 6 : level == 1 ? 4 : 2, level == 0 ? 2 : 1, (u, v) => p.Hem > 0 ? 0xeeeeea : Blend(p.Back, p.Tip, v), (u, v) => p.Hem > 0 ? 0xe2e2de : p.Under,
            (u, v) => new Vector2(p.Fan * 2 * u, p.Tail * v), p.Fan * .03f);
        }
    }
}

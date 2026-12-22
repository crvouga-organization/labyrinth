using System;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // The things that live in the maze, as rigid pieces about their joints.
    // Metres, facing +Z, standing on the origin.
    internal sealed partial class Fittings
    {
        public static Fittings[] Beast(FoeKind kind)
        {
            Fittings New(Action<Fittings> build) { var f = new Fittings(); build(f); return f; }
            switch (kind)
            {
                case FoeKind.Briar:
                    return new[] { New(f => f.Thorns(0)), New(f => f.Thorns(1)), New(f => f.Thorns(2)) };
                case FoeKind.Moth:
                    return new[]
                    {
                        New(f =>
                        {
                            f.Lump(default, new Vector3(.1f, .1f, .24f), 0x8d8472, Weave, 8, 6, .2f, 2, -.3f);
                            f.Lump(new Vector3(0, .05f, .21f), new Vector3(.08f, .07f, .08f), 0xb5a88a, Weave, 8, 5);
                            foreach (int s in Sides)
                            {
                                f.Lump(new Vector3(s * .06f, .07f, .25f), Vector3.One * .032f, 0xffd98a, Glass, 6, 4);
                                f.Rod(new Vector3(s * .03f, .1f, .25f), new Vector3(s * .16f, .26f, .38f), .008f, .003f, 0x5c5346, Weave, 4);
                            }
                        }),
                        New(f => f.Wing(1)), New(f => f.Wing(-1))
                    };
                case FoeKind.Rat:
                    return new[]
                    {
                        New(f =>
                        {
                            f.Lump(new Vector3(0, .17f, -.04f), new Vector3(.13f, .13f, .25f), 0x4a4038, Weave, 9, 7, .14f, 2, -.2f);
                            foreach (int s in Sides) foreach (int t in Sides)
                                f.Rod(new Vector3(s * .09f, .11f, t * .14f), new Vector3(s * .12f, 0, t * .16f + .03f), .03f, .018f, 0x5a4a42, Weave, 5);
                        }),
                        New(f =>
                        {
                            f.Lump(new Vector3(0, .02f, .1f), new Vector3(.075f, .075f, .14f), 0x53463c, Weave, 8, 6, .05f, 2, -.35f);
                            f.Lump(new Vector3(0, .005f, .235f), Vector3.One * .02f, 0xb07a70, Matte, 6, 4);
                            foreach (int s in Sides)
                            {
                                f.Lump(new Vector3(s * .06f, .09f, .04f), new Vector3(.035f, .045f, .012f), 0x9a746a, Weave, 7, 4);
                                f.Lump(new Vector3(s * .042f, .05f, .16f), Vector3.One * .014f, 0xff8a4a, Glass, 5, 4);
                                f.Rod(new Vector3(s * .012f, -.03f, .21f), new Vector3(s * .012f, -.07f, .22f), .007f, .003f, Bone, Matte, 4);
                            }
                        }),
                        New(f =>
                        {
                            for (int i = 0; i < 5; i++)
                                f.Rod(new Vector3(.02f * Sin(i), -.012f * i, -.1f * i), new Vector3(.02f * Sin(i + 1), -.012f * (i + 1), -.1f * (i + 1)), .02f - .003f * i, .017f - .003f * i, 0x9a746a, Matte, 5);
                        })
                    };
                case FoeKind.Sentinel: return Statue();
                case FoeKind.Hound: return Dog();
                case FoeKind.Warden: return Drowned();
                // Stand-ins until each has a body of its own.
                case FoeKind.Pilferer: case FoeKind.Lurker: case FoeKind.Crawler: case FoeKind.FeverSac: case FoeKind.FalseCoffer: return Beast(FoeKind.Rat);
                case FoeKind.Tethered: case FoeKind.Listener: case FoeKind.Crier: case FoeKind.Doorward: return Beast(FoeKind.Sentinel);
                default: return Foes.Boss(kind) ? Beast(FoeKind.Warden) : Array.Empty<Fittings>();
            }
        }

        void Thorns(int ring)
        {
            if (ring == 0)
            {
                Lump(Y * .42f, new Vector3(.24f, .22f, .24f), 0x2c2a1e, Weave, 9, 6, .4f, 9);
                foreach (int s in Sides) Lump(new Vector3(s * .085f, .5f, .2f), new Vector3(.035f, .02f, .03f), 0xff9a3c, Glass, 6, 4);
            }
            for (int i = 0; i < 5; i++)
            {
                // Runners looped round the middle at their own tilt.
                ulong key = (ulong)(ring * 9 + i + 3);
                float r = .34f + .16f * Rules.Unit(key, 1), tilt = PI * Rules.Unit(key, 2), turn = 2 * PI * Rules.Unit(key, 3);
                var spin = Matrix4x4.CreateFromYawPitchRoll(turn, tilt, 0);
                Vector3 On(int k) => Y * .46f + Vector3.Transform(new Vector3(Sin(k * PI / 6) * r, .06f * Sin(k * 1.9f), Cos(k * PI / 6) * r), spin);
                uint bark = i % 3 == 0 ? 0x6b5a35u : i % 3 == 1 ? 0x4c5a30u : 0x59412cu;
                for (int k = 0; k < 11; k++)
                {
                    Vector3 a = On(k), b = On(k + 1);
                    if (a.Y < .02f || b.Y < .02f) continue;
                    Rod(a, b, .027f - .001f * k, .026f - .001f * k, bark, Wood, 5, false, false);
                    var way = Vector3.Normalize((a + b) * .5f - Y * .46f + Vector3.One * .001f);
                    Rod((a + b) * .5f, (a + b) * .5f + way * .1f, .012f, .001f, Bone, Matte, 4);
                    if (k % 3 != 0) continue;
                    var side = Vector3.Normalize(b - a) * .07f; var leaf = (a + b) * .5f + way * .05f; var flat = Vector3.Normalize(Vector3.Cross(way, side)) * .04f;
                    Face(leaf - side, leaf + flat, leaf + side, Leaves, Matte, leaf - flat);
                    Face(leaf + side, leaf + flat, leaf - side, 0x3e5a2e, Matte, leaf - flat);
                }
            }
        }

        void Wing(int s)
        {
            Vector3 P(float x, float z, float y = 0) => new Vector3(s * x, y, z);
            void Both(Vector3 a, Vector3 b, Vector3 c, uint color) { Face(a, b, c, color, Weave); Face(a, c, b, color, Weave); }
            Both(P(0, .12f), P(.72f, .36f, .06f), P(.62f, .02f, .03f), 0xb7a884);
            Both(P(0, .12f), P(.62f, .02f, .03f), P(0, -.05f), 0x9b8c6c);
            Both(P(0, -.02f), P(.5f, -.05f, .02f), P(.36f, -.42f), 0x857a62);
            Both(P(0, -.02f), P(.36f, -.42f), P(.05f, -.26f), 0xa6987a);
            Both(P(.32f, .2f, .035f), P(.44f, .16f, .04f), P(.36f, .08f, .032f), 0x3b2f3a);
            Both(P(.7f, .35f, .06f), P(.74f, .3f, .06f), P(.62f, .02f, .035f), 0x5c5346);
        }

        static Fittings[] Statue()
        {
            var body = new Fittings(); var head = new Fittings(); var mace = new Fittings(); var shield = new Fittings();
            body.Masonry(Y * .09f, .86f, .18f, .7f, Shade, .06f);
            body.Masonry(Y * .55f, .62f, .76f, .46f, Pale, .08f, .16f);
            for (int i = 0; i < 5; i++) body.Block(new Vector3(-.2f + .1f * i, .52f, .225f - .012f * Abs(i - 2)), .045f, .62f, .03f, Shade, Matte);
            body.Masonry(Y * 1.02f, .56f, .16f, .4f, Shade, .05f);
            body.Masonry(Y * 1.32f, .72f, .48f, .42f, Pale, .1f, -.08f);
            body.Block(new Vector3(0, 1.32f, .215f), .3f, .3f, .03f, 0x7d8474, Matte, .06f);
            body.Symbol(2, new Vector3(0, 1.33f, .225f), X, .11f, Char);
            foreach (int s in Sides) body.Lump(new Vector3(s * .4f, 1.5f, 0), new Vector3(.17f, .14f, .17f), Shade, Matte, 9, 6);
            foreach (int s in Sides) body.Lump(new Vector3(s * .28f, .3f, .2f), new Vector3(.09f, .05f, .07f), Moss, Matte, 7, 4, .4f);
            head.Rod(-Y * .04f, Y * .05f, .12f, .12f, Pale, Matte, 8);
            head.Masonry(Y * .22f, .3f, .36f, .32f, Pale, .07f, .12f);
            head.Block(new Vector3(0, .24f, .165f), .22f, .05f, .02f, Char, Matte, .004f);
            head.Block(new Vector3(0, .15f, .165f), .035f, .2f, .035f, Shade, Matte, .006f);
            foreach (int s in Sides) head.Lump(new Vector3(s * .055f, .24f, .178f), new Vector3(.022f, .012f, .008f), 0x9fe0d8, Glass, 6, 4);
            head.Masonry(Y * .43f, .1f, .12f, .36f, Shade, .03f);
            mace.Rod(default, new Vector3(.02f, -.36f, .04f), .1f, .085f, Pale, Matte, 8);
            mace.Rod(new Vector3(.02f, -.36f, .04f), new Vector3(0, -.62f, .2f), .085f, .075f, Pale, Matte, 8);
            mace.Rod(new Vector3(0, -.66f, .02f), new Vector3(0, -.58f, .92f), .035f, .035f, Shade, Matte, 7);
            mace.Rod(new Vector3(0, -.59f, .82f), new Vector3(0, -.56f, 1.12f), .12f, .14f, Pale, Matte, 8);
            shield.Rod(default, new Vector3(-.04f, -.36f, .08f), .1f, .085f, Pale, Matte, 8);
            shield.Rod(new Vector3(-.04f, -.36f, .08f), new Vector3(.06f, -.42f, .32f), .085f, .07f, Pale, Matte, 8);
            shield.Masonry(new Vector3(.04f, -.46f, .4f), .52f, .8f, .08f, Shade, .06f, .1f);
            shield.Rod(new Vector3(.04f, -.42f, .44f), new Vector3(.04f, -.42f, .49f), .1f, .05f, Pale, Matte, 9);
            return new[] { body, head, mace, shield };
        }

        static Fittings[] Dog()
        {
            const uint coat = 0x3f3a38, dark = 0x2b2726;
            var body = new Fittings(); var head = new Fittings(); var tail = new Fittings();
            body.Lump(new Vector3(0, 0, .18f), new Vector3(.17f, .22f, .3f), coat, Weave, 10, 7, .12f, 3);
            body.Lump(new Vector3(0, .02f, -.22f), new Vector3(.13f, .16f, .32f), dark, Weave, 9, 7, .1f, 5);
            for (int i = 0; i < 6; i++) body.Rod(new Vector3(0, .17f - .012f * i, .36f - .14f * i), new Vector3(0, .27f - .018f * i, .28f - .14f * i), .035f, .004f, dark, Weave, 4);
            head.Lump(new Vector3(0, .04f, .08f), new Vector3(.11f, .11f, .15f), coat, Weave, 9, 6);
            head.Lump(new Vector3(0, .0f, .24f), new Vector3(.06f, .06f, .14f), dark, Weave, 8, 6);
            head.Lump(new Vector3(0, .025f, .37f), Vector3.One * .026f, 0x151212, Matte, 6, 4);
            foreach (int s in Sides)
            {
                head.Rod(new Vector3(s * .07f, .11f, .02f), new Vector3(s * .11f, .25f, -.04f), .045f, .006f, dark, Weave, 4);
                head.Lump(new Vector3(s * .06f, .075f, .185f), new Vector3(.018f, .013f, .013f), 0xffb85a, Glass, 6, 4);
                head.Rod(new Vector3(s * .035f, -.035f, .31f), new Vector3(s * .035f, -.085f, .32f), .01f, .002f, Bone, Matte, 4);
            }
            tail.Rod(default, new Vector3(0, .06f, -.22f), .035f, .028f, dark, Weave, 6);
            tail.Rod(new Vector3(0, .06f, -.22f), new Vector3(0, .02f, -.42f), .028f, .006f, dark, Weave, 6);
            Fittings Leg(bool front)
            {
                var f = new Fittings();
                float bend = front ? .05f : -.1f;
                f.Rod(default, new Vector3(0, -.27f, bend), front ? .06f : .075f, .035f, coat, Weave, 7);
                f.Rod(new Vector3(0, -.27f, bend), new Vector3(0, -.53f, 0), .035f, .024f, dark, Weave, 6);
                f.Lump(new Vector3(0, -.54f, .03f), new Vector3(.035f, .025f, .055f), dark, Weave, 6, 4);
                return f;
            }
            return new[] { body, head, tail, Leg(true), Leg(true), Leg(false), Leg(false) };
        }

        // A tall man in rings of rust and weed, with a ship's anchor. The
        // light behind the ribs shows when he stands still.
        static Fittings[] Drowned()
        {
            const uint mail = 0x3d5a5c, rust = 0x7a4a30, weed = 0x47603a, skin = 0x86a097, cloth = 0x2e4448;
            var body = new Fittings(); var head = new Fittings(); var right = new Fittings(); var left = new Fittings(); var heart = new Fittings();
            // Skirts, from the hips down. Origin at the hips, 1.45 m up.
            for (int i = 0; i < 16; i++)
            {
                float a = 2 * PI * i / 16, b = 2 * PI * (i + 1) / 16;
                Vector3 T(float t, float r, float y) => new Vector3(Sin(t) * r, y, Cos(t) * r * .84f);
                float hem = -1.44f + .16f * Rules.Unit(3, (ulong)i);
                Vector3 p = T(a, .44f, 0), q = T(b, .44f, 0), u = T(b, .72f + .05f * (i % 2), hem), v = T(a, .72f + .05f * (i % 2), hem);
                body.Face(v, u, q, i % 2 == 0 ? cloth : 0x35504fu, Weave, p);
                body.Face(u, v, p, 0x1c2a2c, Weave, q);
                if (i % 3 == 0) body.Rod(T(a, .46f, -.1f), T(a, .76f, hem + .1f), .035f, .05f, weed, Weave, 5);
            }
            foreach (int s in Sides) { body.Rod(new Vector3(s * .22f, -.2f, 0), new Vector3(s * .24f, -1.4f, .04f), .17f, .13f, mail, Metal, 9); body.Lump(new Vector3(s * .24f, -1.38f, .14f), new Vector3(.15f, .09f, .25f), rust, Metal, 9, 5); }
            body.Lump(Y * .1f, new Vector3(.46f, .26f, .38f), mail, Metal, 12, 6, .06f);
            body.Lump(Y * .66f, new Vector3(.62f, .56f, .44f), mail, Metal, 14, 8, .06f, 4);
            body.Block(new Vector3(0, .14f, .33f), .3f, .2f, .06f, Brass, Metal, .05f);
            body.Rod(new Vector3(-.44f, 1.0f, .22f), new Vector3(.36f, .2f, .37f), .05f, .05f, 0x5d4632, Weave, 6);
            foreach (int s in Sides)
            {
                body.Lump(new Vector3(s * .62f, .98f, 0), new Vector3(.27f, .22f, .27f), rust, Metal, 10, 6, .08f);
                for (int i = 0; i < 5; i++) body.Lump(new Vector3(s * (.5f + .07f * i), 1.13f - .03f * i, .1f * Sin(i * 2)), new Vector3(.055f, .05f, .055f), Bone, Matte, 6, 4, .3f, (ulong)i);
            }
            for (int i = 0; i < 7; i++) body.Rod(new Vector3(-.5f + .16f * i, 1.02f, -.3f), new Vector3(-.56f + .18f * i, -.6f - .1f * (i % 3), -.52f), .05f, .02f, i % 2 == 0 ? weed : 0x38513a, Weave, 5);
            head.Rod(-Y * .16f, Y * .06f, .17f, .15f, skin, Matte, 9);
            head.Lump(Y * .24f, new Vector3(.2f, .25f, .22f), skin, Matte, 11, 8, .04f);
            head.Lump(new Vector3(0, .08f, .14f), new Vector3(.17f, .22f, .1f), 0x6d8074, Weave, 9, 6, .25f, 7);
            foreach (int s in Sides) { head.Lump(new Vector3(s * .075f, .27f, .195f), new Vector3(.03f, .02f, .02f), 0xbff2e6, Glass, 7, 5); head.Block(new Vector3(s * .08f, .32f, .19f), .1f, .03f, .06f, 0x6b8379, Matte); }
            for (int i = 0; i < 9; i++)
            {
                float a = 2 * PI * i / 9;
                var at = new Vector3(Sin(a) * .21f, .4f, Cos(a) * .22f);
                head.Rod(at, at * 1.06f + Y * (i % 3 == 0 ? .26f : .15f), .035f, .008f, i % 3 == 0 ? Bright : Brass, Metal, 5);
            }
            head.Rod(Y * .37f, Y * .44f, .225f, .235f, Brass, Metal, 14, false, false);
            for (int i = 0; i < 8; i++) head.Rod(new Vector3(-.15f + .043f * i, .3f, -.14f), new Vector3(-.21f + .06f * i, -.4f, -.24f), .035f, .012f, weed, Weave, 5);
            void Arm(Fittings f, int s)
            {
                f.Rod(default, new Vector3(s * .1f, -.55f, .05f), .15f, .12f, mail, Metal, 9);
                f.Rod(new Vector3(s * .1f, -.55f, .05f), new Vector3(s * .05f, -1.02f, .32f), .125f, .095f, rust, Metal, 9);
                f.Lump(new Vector3(s * .05f, -1.08f, .36f), new Vector3(.1f, .1f, .12f), skin, Matte, 8, 6);
            }
            Arm(right, 1); Arm(left, -1);
            // The anchor, from the fist forward. It turns in his grip.
            var anchor = new Fittings();
            anchor.Rod(-Z * .5f, Z * 1.5f, .055f, .06f, Iron, Metal, 9);
            anchor.Rod(-Z * .36f - X * .34f, -Z * .36f + X * .34f, .04f, .04f, Heart, Wood, 7);
            foreach (int s in Sides)
            {
                Vector3 root = Z * 1.48f, elbow = root + new Vector3(0, s * .36f, -.1f), tip = root + new Vector3(0, s * .58f, -.42f);
                anchor.Rod(root, elbow, .075f, .06f, Iron, Metal, 8);
                anchor.Rod(elbow, tip, .06f, .03f, rust, Metal, 8);
                anchor.Face(tip + Z * .02f, tip + new Vector3(.12f, -s * .16f, .12f), tip + new Vector3(-.12f, -s * .16f, .12f), Iron, Metal);
                anchor.Face(tip + Z * .02f, tip + new Vector3(-.12f, -s * .16f, .12f), tip + new Vector3(.12f, -s * .16f, .12f), Iron, Metal);
            }
            heart.Lump(new Vector3(0, .7f, .36f), new Vector3(.17f, .21f, .12f), 0xffc05a, Glass, 9, 7, .12f);
            for (int i = 0; i < 3; i++) heart.Rod(new Vector3(-.2f, .56f + .14f * i, .42f), new Vector3(.2f, .56f + .14f * i, .42f), .02f, .02f, rust, Metal, 6);
            return new[] { body, head, right, left, heart, anchor };
        }
    }

    // How each of them carries itself. Pure functions of the state that the
    // authority sends, so every guest sees the same tell at the same moment.
    public static class FoeMotion
    {
        public const int MostParts = 7;
        public static int Parts(FoeKind kind) => kind switch
        {
            FoeKind.Briar or FoeKind.Moth or FoeKind.Rat => 3, FoeKind.Sentinel => 4,
            FoeKind.Pilferer or FoeKind.Lurker or FoeKind.Crawler or FoeKind.FeverSac or FoeKind.FalseCoffer => 3,
            FoeKind.Tethered or FoeKind.Listener or FoeKind.Crier or FoeKind.Doorward => 4, FoeKind.Hound => 7, _ => Foes.Boss(kind) ? 6 : 0
        };

        // How long a fallen foe is still worth drawing, in ticks.
        public const int Remains = 150;

        static Matrix4x4 At(float x, float y, float z, float pitch = 0, float yaw = 0, float roll = 0) =>
            Matrix4x4.CreateFromYawPitchRoll(yaw, pitch, roll) * Matrix4x4.CreateTranslation(x, y, z);

        // Phase is metres walked. Progress runs 0 to 1 through the state.
        public static void Pose(FoeKind kind, FoeState state, float progress, float phase, float pace, float seconds, Matrix4x4[] parts)
        {
            if (kind >= FoeKind.Pilferer) kind = Parts(kind) == 3 ? FoeKind.Rat : Foes.Boss(kind) ? FoeKind.Warden : FoeKind.Sentinel;
            float p = Rules.Clamp(progress, 0, 1), wind = state == FoeState.Windup ? Rules.Ease(p) : 0;
            float hit = state == FoeState.Strike ? 1 : state == FoeState.Recover ? 1 - Rules.Ease(p * 1.6f) : 0;
            float dizzy = state == FoeState.Stunned ? 1 : 0, dead = state == FoeState.Dead ? Rules.Ease(p * 4) : 0;
            float sink = state == FoeState.Dead ? Rules.Ease(p * 2 - 1) : 0;
            float alert = state is FoeState.Rest ? 0 : 1;
            switch (kind)
            {
                case FoeKind.Briar:
                {
                    float shiver = (.02f + .11f * wind + .03f * alert) * Sin(seconds * (18 + 26 * wind));
                    float squat = 1 - .16f * (1 - alert) - .34f * wind + .1f * hit, reach = 1 + .3f * hit - .1f * wind;
                    for (int i = 0; i < 3; i++)
                        parts[i] = Matrix4x4.CreateFromYawPitchRoll((i == 0 ? 0 : phase * (i == 1 ? 1.3f : -1)) + shiver * i, i == 0 ? 0 : phase * .9f * (3 - i), shiver) *
                            Matrix4x4.CreateScale(1 + .18f * wind + .6f * dead, squat * (1 - .85f * dead), reach) * At(0, .24f * hit - .3f * sink, .1f * hit);
                    break;
                }
                case FoeKind.Moth:
                {
                    float beat = Sin(seconds * (state == FoeState.Rest ? 3 : 15)), y = 1.45f + .13f * Sin(seconds * 2.3f) - .1f * wind;
                    y = y * (1 - dead) + .06f - .2f * sink;
                    var body = At(0, y, .3f * hit, -.25f + .5f * wind - .7f * hit + 1.2f * dead, 0, .2f * Sin(seconds * 1.7f) * (1 - dead));
                    float up = dead > 0 ? .1f : wind > 0 ? .95f : .75f * beat;
                    parts[0] = body;
                    parts[1] = Matrix4x4.CreateRotationZ(up) * At(.05f, .04f, .06f) * body;
                    parts[2] = Matrix4x4.CreateRotationZ(-up) * At(-.05f, .04f, .06f) * body;
                    break;
                }
                case FoeKind.Rat:
                {
                    float run = Rules.Clamp(pace / 2, 0, 1), bob = run * Abs(Sin(phase * 9));
                    var body = At(0, .05f * bob + .05f * hit - .2f * sink, 0, -.75f * wind + .25f * hit - .12f * bob, 0, 1.5f * dead + .25f * dizzy * Sin(seconds * 9));
                    parts[0] = body;
                    parts[1] = At(0, .2f, .19f, .2f * wind + .1f * Sin(seconds * 7) * (1 - run) * (1 - dead), .25f * Sin(seconds * 1.9f) * (1 - alert)) * body;
                    parts[2] = At(0, .16f, -.27f, 0, .35f * Sin(phase * 7 + seconds)) * body;
                    break;
                }
                case FoeKind.Sentinel:
                {
                    // Stone. Nothing about it moves to the clock.
                    float step = Sin(phase * 4.2f) * Rules.Clamp(pace / 2, 0, 1);
                    var body = At(0, .02f * Abs(step) - .9f * sink, -.5f * dead, -1.35f * dead + .1f * hit - .07f * wind, .05f * step, .05f * step);
                    parts[0] = body;
                    parts[1] = At(0, 1.6f, 0, .14f * hit + .1f * (1 - alert)) * body;
                    parts[2] = At(.43f, 1.5f, 0, .1f - 2.5f * wind + .75f * hit) * body;
                    parts[3] = At(-.43f, 1.5f, 0, .2f * wind) * body;
                    break;
                }
                case FoeKind.Hound:
                {
                    float run = Rules.Clamp(pace / 3, 0, 1), beat = phase * 3.1f, idle = 1 - alert;
                    float lie = Max(idle, 0) * .3f, low = .55f - lie - .16f * wind + .16f * hit + .05f * run * Sin(beat * 2) - .33f * dead - .3f * sink;
                    var body = At(0, low, 0, .16f * wind - .22f * hit + .07f * run * Cos(beat * 2), 0, 1.45f * dead + .12f * dizzy * Sin(seconds * 8));
                    parts[0] = body;
                    parts[1] = At(0, .12f, .42f, .5f * wind - .3f * hit + .35f * idle, dizzy * .5f * Sin(seconds * 6)) * body;
                    parts[2] = At(0, .08f, -.5f, .3f * Sin(seconds * 2) * (1 - dead) - .3f * alert, .3f * Sin(seconds * 3)) * body;
                    for (int i = 0; i < 4; i++)
                    {
                        bool front = i < 2;
                        float swing = run * .75f * Sin(beat + (i == 0 || i == 3 ? 0 : PI) + (front ? 0 : .6f)) + (front ? -.95f : .7f) * hit + (front ? .25f : -.25f) * wind +
                            (front ? -1.3f : 1.2f) * idle * .85f;
                        parts[3 + i] = At(i % 2 == 0 ? .11f : -.11f, -.03f, front ? .26f : -.38f, swing) * body;
                    }
                    break;
                }
                case FoeKind.Warden: Warden(state, p, phase, pace, seconds, parts, dead, sink); break;
            }
        }

        // Three habits. The arms say which one is coming.
        static void Warden(FoeState state, float p, float phase, float pace, float seconds, Matrix4x4[] parts, float dead, float sink)
        {
            float step = Sin(phase * 2.1f) * Rules.Clamp(pace / 1.5f, 0, 1), breath = Sin(seconds * 1.1f);
            float lean = .06f, turn = .07f * step, drop = .03f * Abs(step), headPitch = .1f, headYaw = 0;
            float rp = -.25f + .1f * step, ry = 0, rr = .1f, lp = -.2f - .1f * step, ly = 0, lr = -.12f; // arm pitch, yaw, roll
            float grip = .95f; // the anchor trails on the ground until he means it
            float Raise(float until) => Rules.Ease(p / until);
            switch (state)
            {
                case FoeState.Rest: case FoeState.Prowl:
                    headPitch = .5f; lean = .12f; rp = .1f; lp = .05f;
                    break;
                case FoeState.Notice:
                    headPitch = .5f - .6f * Rules.Ease(p * 2); lean = .12f - .2f * Rules.Ease(p); rp = -.3f * p; lp = -.3f * p; rr = .1f + .5f * Rules.Ease(p); lr = -rr;
                    break;
                case FoeState.Sweep:
                {
                    // Drawn back to his right, then across.
                    float back = Raise(.82f), go = Rules.Ease((p - .84f) / .12f);
                    turn = .95f * back - 1.9f * go; rp = -1.15f * back; ry = .85f * back - 1.5f * go; lean = .1f + .1f * go; lr = -.12f - .5f * back; grip = .95f * (1 - back);
                    break;
                }
                case FoeState.Slam:
                {
                    float up = Raise(.8f), go = Rules.Ease((p - .86f) / .08f);
                    rp = -.25f - 2.55f * up + 2.0f * go; lp = -.2f - 2.55f * up + 1.9f * go; ry = -.18f * up; ly = .22f * up;
                    lean = .06f - .24f * up + .62f * go; headPitch = .1f - .35f * up + .6f * go; grip = .95f - .95f * up;
                    break;
                }
                case FoeState.Charge:
                {
                    float down = Raise(.5f);
                    lean = .06f + .52f * down; headPitch = .55f * down; rp = .85f * down; lp = .85f * down; drop = .16f * down + .05f * Abs(Sin(phase * 2.6f)); turn = .1f * Sin(phase * 2.6f);
                    break;
                }
                case FoeState.Summon:
                    rr = .1f + 1.75f * Raise(.5f); lr = -rr; rp = lp = -.35f; headPitch = -.4f * Raise(.5f); lean = -.08f;
                    break;
                case FoeState.Exposed:
                {
                    float kneel = Rules.Ease(p * 6) * (1 - Rules.Ease(p * 8 - 7));
                    drop = .5f * kneel; lean = .06f + .16f * kneel; headPitch = .1f + .62f * kneel; rp = .1f * kneel; lp = .1f * kneel; headYaw = .1f * Sin(seconds * 2);
                    break;
                }
                case FoeState.Recover:
                    lean = .06f + .3f * (1 - Rules.Ease(p)); headPitch = .1f + .3f * (1 - p); rp = -.25f + .2f * (1 - p);
                    break;
            }
            var hips = At(0, 1.45f - drop - 1.1f * dead - .8f * sink, 0, lean + 1.0f * dead, turn, .035f * step);
            parts[0] = hips;
            parts[1] = At(0, 1.24f + .008f * breath, .06f, headPitch, headYaw - turn * .7f) * hips;
            parts[2] = Matrix4x4.CreateFromYawPitchRoll(ry, rp, rr) * Matrix4x4.CreateTranslation(.62f, .95f, 0) * hips;
            parts[3] = Matrix4x4.CreateFromYawPitchRoll(ly, lp, lr) * Matrix4x4.CreateTranslation(-.62f, .95f, 0) * hips;
            parts[5] = Matrix4x4.CreateRotationX(grip) * Matrix4x4.CreateTranslation(.05f, -1.08f, .36f) * parts[2];
            float shine = state == FoeState.Exposed ? 1.15f + .12f * Sin(seconds * 9) : .02f;
            parts[4] = Matrix4x4.CreateScale(shine, shine, state == FoeState.Exposed ? 1.12f : .02f) * hips;
        }
    }
}

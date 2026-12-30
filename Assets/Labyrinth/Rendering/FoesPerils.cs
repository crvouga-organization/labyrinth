using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;
using static Labyrinth.Rendering.Rig;

namespace Labyrinth.Rendering
{
    // What foes leave lying about or send across a court. Each shape is one
    // metre in radius, or one metre of a lane, and is stretched to the size
    // that the authority hurts by. Nothing here reaches further than it does.
    internal static partial class FoesForms
    {
        static Flesh Piece(Action<Sculptor> form) { var s = new Sculptor(); s.Joint(-1, 0, 0, 0); form(s); return s.Finish(); }

        static float Chance(int i, int salt) => .5f + .5f * Sculptor.Noise(V(i * 7.31f + .5f, salt * 3.7f + .5f, i * .77f + salt));

        // A cloud: thousands of spores are too many, so a few hundred specks
        // in three shells that turn against each other, and their dust below.
        public static Flesh Spores(int shell) => Piece(s =>
        {
            s.Hide = Hide.Rock; s.Mottle = 0;
            for (int i = 0; i < 110; i++)
            {
                float a = i * 2.39996f + shell, y = Chance(i, shell), r = Sqrt(Chance(i, shell + 9)) * (.96f - .35f * y * y);
                float size = .0045f + .011f * Pow(Chance(i, shell + 4), 4);
                s.Ball(0, V(Sin(a) * r, .04f + .62f * y, Cos(a) * r), size, Blend(0x9c9440, 0xe8dd9a, Chance(i, 3)), 4, 3);
            }
            if (shell == 0) Stain(s, .97f, .006f, 0x8d8338, 0xa59b52, 3);
        });

        // A ragged patch on the ground, thin at the edge.
        static void Stain(Sculptor s, float r, float high, uint dye, uint rim, int salt, int around = 30)
        {
            float Edge(float u) { float a = u * 2 * PI; return r * (.86f + .14f * Sculptor.Noise(V(Sin(a) * 2.6f + salt, 1, Cos(a) * 2.6f))); }
            s.Sheet((u, v) => { float a = u * 2 * PI, w = Edge(u) * v; return V(Sin(a) * w, high * (1 - v * v * v) + .012f - .02f * v * v * v, Cos(a) * w); },
                (u, v) => (0, 0, 0), around, 5, (u, v) => Blend(dye, rim, v * v), .001f);
        }

        // The floor heaves for a metre of its length before the root comes.
        public static Flesh Heave(int way) => Piece(s =>
        {
            s.Hide = Hide.Rock; s.Dye = 0x4a3c2d; s.Mottle = .4f; s.Grain = 9;
            for (int i = 0; i < 9; i++)
            {
                float z = Chance(i, way) - .5f, x = (i % 3 - 1) * .4f + .2f * (Chance(i, way + 5) - .5f), r = .13f + .11f * Chance(i, way + 2);
                s.Slab(0, V(x, .03f + .1f * (1 - Abs(x)), z), V(r, .045f, r * .8f), .02f, Q(.5f * (Chance(i, 1) - .5f), i * 1.3f + way, -x * .8f));
            }
            s.Grow(.05f, .01f, .4f);
        });

        public static Flesh Uprush(int way) => Piece(s =>
        {
            s.Hide = Hide.Bark;
            for (int i = 0; i < 6; i++)
            {
                float z = (i + .5f) / 6 - .5f, side = i % 2 == 0 ? -1 : 1, x = side * (.12f + .42f * Chance(i, way)), tall = .75f + .6f * Chance(i, way + 3);
                Vector3 a = V(x, -.25f, z), b = V(x * .8f, tall * .45f, z + .12f), c = V(x * .8f - side * .1f, tall * .8f, z + .05f), d = V(x * .5f - side * .22f, tall, z + .3f * (Chance(i, way + 6) - .3f));
                s.Horn(0, new[] { a, b, c, d }, .075f, .006f, 0x57473a, 0xa08c6e, 7);
                s.Horn(0, b, b + V(side * .2f, .26f, .1f), .03f, .004f, 0x57473a, 0xa08c6e, 5);
            }
        });

        // A ring that runs outward along the floor. The tolling throws dust and chips.
        public static Flesh Ripple(float r) => Piece(s =>
        {
            float half = Perils.WaveHalf / r; // of the ring itself, at the radius it is shown
            int around = 54;
            s.Hide = Hide.Rock;
            s.Sheet((u, v) =>
            {
                float a = u * 2 * PI, w = (v - .5f) * 2, ragged = .75f + .25f * Sculptor.Noise(V(Sin(a) * 9, r, Cos(a) * 9));
                float at = 1 + w * half * .8f + (w > 0 ? 0 : -.2f * half), high = half * 1.05f * (1 - w * w) * ragged;
                return V(Sin(a) * at, high - .01f, Cos(a) * at);
            }, (u, v) => (0, 0, 0), around, 4, (u, v) => Blend(0x8f8573, 0xd8ccb2, v < .5f ? v : 1 - v), .001f);
            for (int i = 0; i < 64; i++)
            {
                float a = i * 2 * PI / 64 + .05f * Sin(i * 3), k = half * (.5f + .9f * Chance(i, 2)), at = 1 + half * (Chance(i, 5) - .5f);
                Vector3 way = V(Sin(a), 0, Cos(a)), p = way * at + Y * half * (.5f + 1.3f * Chance(i, 7));
                s.Horn(0, p, p + (way * .6f + Y * .5f) * k * .45f, half * .13f, half * .02f, 0x6f675a, 0xa79c88, 4);
            }
        });

        // Something is about to land here: the wet shadow of it, the thing itself, what it becomes.
        public static Flesh Shadow() => Piece(s => { s.Hide = Hide.Wet; Stain(s, .98f, .008f, 0x23292a, 0x3f4844, 5); });
        public static Flesh Gob() => Piece(s =>
        {
            s.Hide = Hide.Wet; s.Dye = 0x9fae8f; s.Mottle = .3f;
            s.Lump(0, V(0, .3f, 0), .3f); s.Lump(0, V(.12f, .5f, .05f), .2f); s.Lump(0, V(-.1f, .72f, 0), .13f); s.Lump(0, V(.03f, .95f, 0), .07f);
            s.Grow(.06f, .06f, .4f);
        });
        public static Flesh Splash() => Piece(s =>
        {
            s.Hide = Hide.Wet;
            for (int i = 0; i < 34; i++)
            {
                float a = i * 2.39996f, out1 = .35f + .6f * Chance(i, 1), tall = .16f + .5f * Chance(i, 2) * (1.1f - out1);
                Vector3 way = V(Sin(a), 0, Cos(a));
                s.Horn(0, new[] { way * out1 * .55f, way * out1 * .85f + Y * tall * .7f, way * out1 + Y * tall }, .05f, .012f, 0x8d9c80, 0xc3cdb2, 5);
                s.Ball(0, way * out1 * 1.04f + Y * (tall + .06f), .022f + .02f * Chance(i, 3), 0xb9c4a8, 5, 4);
            }
            Stain(s, .95f, .02f, 0x8d9c80, 0xa9b597, 8);
        });

        public static Flesh Web() => Piece(s =>
        {
            const int spokes = 13, turns = 9;
            s.Hide = Hide.Cloth;
            float Far(int k) => .82f + .16f * Chance(k % spokes, 4);
            Vector3 On(float k, float r)
            {
                int i = (int)k; float a = k * 2 * PI / spokes, u = k - i, far = Far(i) + (Far(i + 1) - Far(i)) * u;
                return V(Sin(a), 0, Cos(a)) * (r * far * (1 - .16f * Sin(u * PI) * r)) + Y * (.035f + .05f * (1 - r) + .008f * Sin(k * 5));
            }
            for (int k = 0; k < spokes; k++) { int i = k; s.Tube(t => On(i, t), t => (0, 0, 0), t => .0055f - .002f * t, 5, 3, (t, a) => 0xdcd8c8); }
            for (int j = 0; j < turns; j++)
            {
                float r = .14f + .84f * j / (turns - 1);
                s.Tube(t => On(Min(spokes - .001f, t * spokes), r + .06f * t * (j < turns - 1 ? 1 : 0)), t => (0, 0, 0), t => .0034f, spokes * 3, 3, (t, a) => 0xc9c6b8);
            }
        });

        public static Flesh Slime() => Piece(s =>
        {
            s.Hide = Hide.Wet; s.Dye = 0x7f8c78; s.Mottle = .35f; s.Grain = 6;
            for (int i = 0; i < 11; i++)
            {
                float a = i * 2.39996f, r = .68f * Sqrt((i + .3f) / 11), k = .2f + .14f * Chance(i, 6);
                s.Lump(0, V(Sin(a) * r, 0, Cos(a) * r), V(k, .035f + .03f * Chance(i, 2), k));
            }
            s.Grow(.055f, .05f, .4f);
        });

        // An eel's water, level, lying in whatever hollow the floor has here, with wet stones round it.
        public static Flesh Sump(Func<float, float, float> floor, ulong seed)
        {
            foreach (var pool in SumpSteps(floor, seed)) if (pool != null) return pool;
            throw new InvalidOperationException("Missing eel water");
        }

        public static IEnumerable<Flesh> SumpSteps(Func<float, float, float> floor, ulong seed)
        {
            var s = new Sculptor();
            s.Joint(-1, 0, 0, 0);
            const float r = FoeRules.Sump;
            int salt = (int)(seed % 997);
            float Edge(float a) => r * (.96f + .07f * Sculptor.Noise(V(Sin(a) * 1.7f + salt, 0, Cos(a) * 1.7f)));
            s.Hide = Hide.Wet;
            s.Sheet((u, v) => { float a = u * 2 * PI, w = Edge(a) * v; return V(Sin(a) * w, .045f, Cos(a) * w); }, (u, v) => (0, 0, 0), 40, 4,
                (u, v) => Blend(0x0c1614, 0x26332c, v * v), .001f);
            s.Hide = Hide.Rock; s.Mottle = .3f; s.Grain = 8;
            for (int i = 0; i < 38; i++)
            {
                float a = (i + .5f * Chance(i, salt)) * 2 * PI / 38, w = Edge(a) + .12f * (Chance(i, salt + 1) - .3f), k = .1f + .12f * Chance(i, salt + 2);
                float x = Sin(a) * w, z = Cos(a) * w;
                s.Dye = Blend(0x55564c, 0x34423a, Chance(i, salt + 3));
                s.Slab(0, V(x, Max(.02f, floor(x, z)) + k * .16f, z), V(k * 1.15f, k * .32f, k * .8f), k * .28f, Q(.2f * (Chance(i, 1) - .5f), a + 1.5f * Chance(i, 9), .25f * (Chance(i, 2) - .5f)));
            }
            foreach (var _ in s.GrowSteps(.055f, .012f, .35f)) yield return null;
            yield return s.Finish();
        }

        // Four and a half metres of chain between two who cannot leave each other.
        public const int ChainBones = 12;
        const float ChainBone = FoeRules.Chain / (ChainBones - 1);
        public static Flesh Chain()
        {
            var s = new Sculptor();
            for (int i = 0; i < ChainBones; i++) s.Joint(i - 1, 0, 0, i * ChainBone);
            for (int i = 0; i + 1 < ChainBones; i++) s.Links(i, s[i], s[i + 1], 4, .034f, i % 3 == 0 ? 0x6e4a31u : 0x4b4540u);
            return s.Finish();
        }

        // It hangs from both hands, and lies along the floor for as much as is left over.
        public static void Hang(Vector3 a, Vector3 b, float floor, Flesh.Bone[] bones)
        {
            float gap = (b - a).Length(), slack = Sqrt(Max(0, FoeRules.Chain * FoeRules.Chain - gap * gap)) * .5f;
            Vector3 On(int i)
            {
                float t = i / (ChainBones - 1f), sag = 4 * t * (1 - t);
                var p = Vector3.Lerp(a, b, t) - Y * (slack * sag);
                if (p.Y >= floor + .03f) return p;
                // What will not fit under it swings out sideways.
                Vector3 side = Vector3.Normalize(Vector3.Cross(b - a + X * .001f, Y));
                return new Vector3(p.X, floor + .03f, p.Z) + side * ((floor + .03f - p.Y) * .3f * Sin(t * 9));
            }
            for (int i = 0; i < ChainBones; i++)
            {
                Vector3 at = On(i), next = i + 1 < ChainBones ? On(i + 1) : at + (at - On(i - 1)), way = next - at;
                bones[i] = new Flesh.Bone(at, Aim(Z, X, way.LengthSquared() < 1e-8f ? Z : way, Abs(way.X) > Abs(way.Z) ? Z : X)) { Size = V(1, 1, Max(.05f, way.Length() / ChainBone)) };
            }
        }
    }
}

using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // What a great stone leaves in the air when it moves. Each kind is one mesh
    // of cards about a metre wide, written once. LabyrinthDust.shader moves
    // them from the seconds since it began, so nothing is made during play.
    // A fire and a jet of water never end: their cards go round and round.
    internal enum AirKind { Roll, Fall, Spark, Plume, Fire, Jet, Count }

    internal static class PuzzleAir
    {
        public const float Lasts = 6.2f;                 // seconds until the last card is gone
        const byte Dust = 0, Falling = 1, Mote = 2, Steam = 3, Shaft = 4, Tongue = 5, Stem = 6, Drop = 7;

        public static void Write(AirKind kind, List<MarkCorner> corners, List<int> faces)
        {
            int die = 0;
            float Die() => Rules.Unit(977 + (ulong)kind, (ulong)die++);
            void Card(byte what, Vector3 at, Vector3 drift, float first, float last, float wait, float life, float strength)
            {
                int from = corners.Count;
                byte seed = (byte)(Die() * 255);
                for (int i = 0; i < 4; i++)
                    corners.Add(new MarkCorner
                    {
                        Position = at, Motion = new Vector4(drift, wait), Shape = new Vector4(i % 2 * 2 - 1, i / 2 * 2 - 1, first, last),
                        Kind = what, Strength = (byte)(strength * 255), Seed = seed, Marine = (byte)Rules.Clamp(life * 50, 1, 255)
                    });
                WaterMarks.Card(faces, from);
            }
            switch (kind)
            {
                case AirKind.Roll:
                    // Out along the ground, and a little that hangs over the place.
                    for (int i = 0; i < 24; i++)
                    {
                        float a = i * 2.4f, r = .45f + .4f * Die(), far = .5f + 1.1f * Die();
                        Card(Dust, new Vector3(Sin(a) * r, .1f + .25f * Die(), Cos(a) * r), new Vector3(Sin(a) * far, .12f + .45f * Die(), Cos(a) * far),
                            .16f, .5f + .35f * Die(), .5f * Die(), 1.8f + 1.8f * Die(), .5f + .35f * Die());
                    }
                    for (int i = 0; i < 8; i++)
                    {
                        float a = i * 2.4f, r = .5f * Die();
                        Card(Dust, new Vector3(Sin(a) * r, .5f + 1.1f * Die(), Cos(a) * r), new Vector3(.3f * Sin(a), .35f, .3f * Cos(a)), .22f, .85f, .3f + .8f * Die(), 3 + 1.8f * Die(), .34f);
                    }
                    break;
                case AirKind.Fall:
                    // Out of the joints, from a metre up to the ground.
                    for (int i = 0; i < 26; i++)
                    {
                        float x = Die() - .5f, z = (Die() - .5f) * .5f;
                        Card(Falling, new Vector3(x, 1, z), new Vector3(x * .25f, -.95f, z * .4f + .06f), .035f, .16f + .12f * Die(), 1.7f * Die(), .7f + .6f * Die(), .75f);
                    }
                    break;
                case AirKind.Spark:
                    for (int i = 0; i < 46; i++)
                    {
                        float a = i * 2.4f, r = .15f + 1.15f * Sqrt(Die());
                        Card(Mote, new Vector3(Sin(a) * r, .1f + .5f * Die(), Cos(a) * r), new Vector3(Sin(a + 1) * .35f, 1.1f + 1.7f * Die(), Cos(a + 1) * .35f),
                            .022f + .02f * Die(), .02f, 1.3f * Die(), 2 + 2.6f * Die(), 1);
                    }
                    for (int i = 0; i < 3; i++) { float a = i * 2.1f; Card(Shaft, new Vector3(Sin(a) * .16f, 0, Cos(a) * .16f), default, .34f + .16f * i, 2.4f + .5f * i, .2f * i, 4.6f, .6f); }
                    break;
                case AirKind.Fire:
                    // Tongues off a bed of coals, tallest in the middle, leaning together.
                    for (int i = 0; i < 18; i++)
                    {
                        float a = i * 2.4f, r = .19f * Sqrt((i + .5f) / 18), life = .55f + .45f * Die();
                        Card(Tongue, new Vector3(Sin(a) * r, -.06f, Cos(a) * r), new Vector3(-Sin(a) * r * .6f, .66f - 1.7f * r + .18f * Die(), -Cos(a) * r * .6f),
                            .15f + .05f * Die(), .08f, life * Die(), life, 1);
                    }
                    break;
                case AirKind.Jet:
                    // A metre of water going up, the drops and veils that fall round it, and where they land.
                    Card(Stem, default, new Vector3(0, .98f, 0), .026f, .06f, 0, 1, .9f);
                    Card(Stem, default, new Vector3(0, 1.02f, 0), .014f, .045f, .37f, .8f, .9f);
                    for (int i = 0; i < 98; i++)
                    {
                        bool veil = i >= 64, foot = i >= 86;
                        float a = i * 2.4f, r = foot ? .05f : veil ? .04f + .10f * Die() : .03f + .15f * Die(), from = foot ? .06f + .08f * Die() : 0;
                        float high = foot ? .05f + .05f * Die() : .8f + .2f * Die(), life = foot ? .4f + .2f * Die() : .73f + .2f * Die();
                        Card(Drop, new Vector3(Sin(a) * from, foot ? 0 : .02f, Cos(a) * from), new Vector3(Sin(a) * r, high, Cos(a) * r),
                            veil ? .021f : .004f, veil ? .045f + .025f * Die() : .005f + .005f * Die(), Die(), life, foot ? .32f : veil ? .28f : 1);
                    }
                    break;
                default:
                    // Breath out of a pipe, or spray off a jet.
                    for (int i = 0; i < 16; i++)
                    {
                        float a = i * 2.4f;
                        Card(Steam, new Vector3(Sin(a) * .06f, 0, Cos(a) * .06f), new Vector3(Sin(a) * .28f, 1 + .8f * Die(), Cos(a) * .28f), .07f, .3f + .16f * Die(), 1.1f * Die(), 1.1f + .9f * Die(), .5f);
                    }
                    break;
            }
        }
    }
}

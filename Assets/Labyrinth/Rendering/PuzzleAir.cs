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
    internal enum AirKind { Roll, Fall, Spark, Plume, Fire, Jet, Candle, Afar, Pollen, Count }

    internal static class PuzzleAir
    {
        public const float Lasts = 6.2f;                 // seconds until the last card is gone
        const byte Dust = 0, Falling = 1, Mote = 2, Steam = 3, Shaft = 4, Tongue = 5, Stem = 6, Drop = 7;

        // The light of a fire so many metres wide. It comes from the middle of the flames.
        public const float Middle = .35f;
        // How yellow and green the dust is.
        public static float Green(AirKind kind) => kind == AirKind.Pollen ? 1 : 0;
        public static (float Range, float Power) Light(float size) => (3.2f + 4 * size, 2.4f * size);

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
                    for (int i = 0; i < 20; i++)
                    {
                        float a = i * 2.4f, r = .25f * Sqrt((i + .5f) / 20), life = .6f + .45f * Die();
                        Card(Tongue, new Vector3(Sin(a) * r, 0, Cos(a) * r), new Vector3(-Sin(a) * r * .7f, .80f - 1.5f * r + .2f * Die(), -Cos(a) * r * .7f),
                            .18f + .06f * Die(), .09f, life * Die(), life, 1);
                    }
                    break;
                case AirKind.Candle:
                    // One quiet flame, as tall as its scale: each tongue takes over from the last.
                    for (int i = 0; i < 5; i++) Card(Tongue, default, new Vector3(0, .80f, 0), .20f, .14f, i * .22f, 1.1f, 1);
                    break;
                case AirKind.Afar:
                    // A fire across a court, in a third of the cards.
                    for (int i = 0; i < 6; i++)
                    {
                        float a = i * 2.4f, r = i == 0 ? 0 : .13f;
                        Card(Tongue, new Vector3(Sin(a) * r, 0, Cos(a) * r), new Vector3(-Sin(a) * r * .7f, (i == 0 ? .92f : .72f) + .1f * Die(), -Cos(a) * r * .7f), .30f, .16f, i * .17f, .95f, 1);
                    }
                    break;
                case AirKind.Jet:
                    // A metre of water going up, and the drops it breaks into, each on its own arc.
                    Card(Stem, default, new Vector3(0, .90f, 0), .020f, .04f, 0, 1, .75f);
                    Card(Stem, default, new Vector3(0, .97f, 0), .010f, .05f, .37f, .8f, .6f);
                    for (int i = 0; i < 96; i++)
                    {
                        float a = i * 2.4f, b = Die(), r = .02f + .17f * b * b + .05f * Die(), big = Die();
                        Card(Drop, new Vector3(0, .01f, 0), new Vector3(Sin(a) * r, .80f + .22f * Die(), Cos(a) * r),
                            .0035f + .004f * big, .006f + .010f * big, Die(), .74f + .2f * Die(), .75f - .4f * big);
                    }
                    // A little mist round it, and what splashes up where it lands.
                    for (int i = 0; i < 10; i++)
                    {
                        float a = i * 2.4f, r = .05f + .10f * Die();
                        Card(Drop, new Vector3(0, .02f, 0), new Vector3(Sin(a) * r, .82f + .14f * Die(), Cos(a) * r), .02f, .05f, Die(), .75f + .2f * Die(), .12f);
                    }
                    for (int i = 0; i < 26; i++)
                    {
                        float a = i * 2.4f, r = .03f + .16f * Die(), far = .03f + .07f * Die();
                        Card(Drop, new Vector3(Sin(a) * r, 0, Cos(a) * r), new Vector3(Sin(a) * far, .04f + .10f * Die(), Cos(a) * far),
                            .004f + .004f * Die(), .008f + .006f * Die(), Die(), .28f + .2f * Die(), .55f);
                    }
                    break;
                case AirKind.Pollen:
                    // Breathed out by flowers in a ring, as wide as it reaches: a haze, and the grains in it.
                    for (int i = 0; i < 22; i++)
                    {
                        float a = i * 2.4f, r = .18f + .22f * Die(), far = .62f * Sqrt((i + .5f) / 22);
                        Card(Dust, new Vector3(Sin(a) * r, .55f + .5f * Die(), Cos(a) * r), new Vector3(Sin(a) * far, -.35f + .75f * Die(), Cos(a) * far),
                            .16f, .50f + .28f * Die(), .30f * Die(), 2.9f + .8f * Die(), .30f + .16f * Die());
                    }
                    for (int i = 0; i < 90; i++)
                    {
                        float a = i * 2.4f, r = .15f + .2f * Die(), far = .85f * Sqrt((i + .5f) / 90);
                        Card(Dust, new Vector3(Sin(a) * r, .5f + .6f * Die(), Cos(a) * r), new Vector3(Sin(a) * far, -.5f + 1.05f * Die(), Cos(a) * far),
                            .010f, .009f + .009f * Die(), .5f * Die(), 2.7f + .9f * Die(), .9f);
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

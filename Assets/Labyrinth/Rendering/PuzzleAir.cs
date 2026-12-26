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
    internal enum AirKind { Roll, Fall, Spark, Plume, Fire, Jet, Candle, Afar, Pollen, Knock, Salt, Smoke, Count }

    internal static class PuzzleAir
    {
        public const float Lasts = 6.2f;                 // seconds until the last card is gone
        const byte Dust = 0, Falling = 1, Mote = 2, Steam = 3, Shaft = 4, Tongue = 5, Stem = 6, Drop = 7;

        // The light of a fire so many metres wide. It comes from the middle of the flames.
        public const float Middle = .35f;
        // What hangs there: at 1 dust is pollen, and steam is smoke.
        public static float Dye(AirKind kind) => kind is AirKind.Pollen or AirKind.Smoke ? 1 : 0;

        // Lighting a wick and breaking a jar both sound a burst. A lamp
        // already has its own living fire. Test the actual hand, the place
        // and the range of a first pour before looking for a lost missile.
        public static int Projectile(RunPlan plan, Missile[] before, in PlayContact hit)
        {
            if ((uint)hit.Source < Rules.Crew && Abs(hit.Loudness * 100 - Puzzles.Kindling) < .1f)
            {
                for (int index = 0; index < plan.Puzzles.Count; index++)
                {
                    var p = plan.Puzzles[index];
                    if (p.Kind != PuzzleKind.Lamps) continue;
                    for (int i = 0; i < p.Parts; i++)
                    {
                        var bowl = plan.Spots[p.First + i];
                        if (!bowl.At.Equals(hit.At)) continue;
                        float spent = (Puzzles.OilBeat - 1f) / (Puzzles.Burn(p.Fact(i)) * Puzzles.OilBeat);
                        float rise = hit.Y - bowl.Y;
                        if (rise >= Puzzles.Wick(1 - spent) - .001f && rise <= Puzzles.Wick(1) + .001f) return 0;
                    }
                }
            }
            // A missile can be gone by now. The previous view still has it.
            int kind = 1;
            float near = 9;
            foreach (var m in before)
                if (m.Kind != 0 && (m.At - hit.At).Squared < near) { near = (m.At - hit.At).Squared; kind = m.Kind; }
            return kind;
        }

        // What a blow or a thrown jar leaves for a moment: which air, how wide,
        // how tall for its width and how strong. With no strength left it is over.
        public static (AirKind Kind, float Size, float Tall, float Strength) Burst(int thrown, float reach, float since)
        {
            float Left(float lasts) { float t = Rules.Clamp(since / lasts, 0, 1); return 1 - t * t * t; }
            if (thrown < 3) return (AirKind.Fire, reach * 1.3f * Rules.Ease(.5f + since * 5), .7f, Left(.6f));
            return reach < 1 ? (AirKind.Knock, reach * 1.1f, 1, Left(.8f)) : (AirKind.Salt, thrown == 4 ? reach * .55f : reach, 1, Left(1.8f));
        }

        // Smoke wells up for as long as there is any. The mesh is one breath of
        // it, and three breaths, each turned from the last, are always about.
        public const int Breaths = 3;
        const float Breath = 2.4f;
        public static (float Turn, float Size, float Age, float Strength) Smoke(int breath, float age, float left)
        {
            int nth = (int)Floor(age / Breath);
            return ((nth - breath) * 1.9f, Rules.Ease(Min(1, age * 1.4f)), age - nth * Breath + breath * Breath, Rules.Ease(Min(1, left * .5f)));
        }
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
                    // Wide and faint, so that one runs into the next and none is a puff of its own.
                    for (int i = 0; i < 18; i++)
                    {
                        float a = i * 2.4f, r = .16f + .2f * Die(), far = .6f * Sqrt((i + .5f) / 18);
                        Card(Dust, new Vector3(Sin(a) * r, .6f + .4f * Die(), Cos(a) * r), new Vector3(Sin(a) * far, -.2f + .5f * Die(), Cos(a) * far),
                            .34f, .95f + .4f * Die(), .30f * Die(), 2.9f + .8f * Die(), .15f + .09f * Die());
                    }
                    for (int i = 0; i < 140; i++)
                    {
                        float a = i * 2.4f, r = .15f + .2f * Die(), far = .85f * Sqrt((i + .5f) / 140);
                        Card(Dust, new Vector3(Sin(a) * r, .5f + .6f * Die(), Cos(a) * r), new Vector3(Sin(a) * far, -.5f + 1.05f * Die(), Cos(a) * far),
                            .018f, .014f + .012f * Die(), .5f * Die(), 2.7f + .9f * Die(), 1);
                    }
                    break;
                case AirKind.Knock:
                    // A blow lands: dust flies off the place, and some grit.
                    for (int i = 0; i < 9; i++)
                    {
                        float a = i * 2.4f, far = .35f + .45f * Die();
                        Card(Dust, new Vector3(Sin(a) * .12f, .2f * Die() - .1f, Cos(a) * .12f), new Vector3(Sin(a) * far, .75f * Die() - .15f, Cos(a) * far),
                            .16f, .42f + .22f * Die(), .03f * Die(), .45f + .3f * Die(), .5f + .3f * Die());
                    }
                    for (int i = 0; i < 26; i++)
                    {
                        float a = i * 2.4f, far = .7f + .9f * Die();
                        Card(Dust, new Vector3(Sin(a) * .1f, .2f * Die() - .1f, Cos(a) * .1f), new Vector3(Sin(a) * far, 1.3f * Die() - .5f, Cos(a) * far),
                            .032f, .020f, .02f * Die(), .30f + .3f * Die(), 1);
                    }
                    break;
                case AirKind.Salt:
                    // A bag or a jar breaks: a white cloud as wide as it reaches, and what falls out of it.
                    for (int i = 0; i < 20; i++)
                    {
                        float a = i * 2.4f, far = .62f * Sqrt((i + .5f) / 20);
                        Card(Steam, new Vector3(Sin(a) * .06f, .1f * Die(), Cos(a) * .06f), new Vector3(Sin(a) * far, .42f * Die() - .06f, Cos(a) * far),
                            .09f, .26f + .14f * Die(), .05f * Die(), .9f + .8f * Die(), .55f + .25f * Die());
                    }
                    for (int i = 0; i < 60; i++)
                    {
                        float a = i * 2.4f, far = .95f * Sqrt((i + .5f) / 60);
                        Card(Steam, new Vector3(Sin(a) * .05f, .08f * Die(), Cos(a) * .05f), new Vector3(Sin(a) * far, .40f * Die() - .18f, Cos(a) * far),
                            .007f, .005f, .04f * Die(), .5f + .6f * Die(), 1);
                    }
                    break;
                case AirKind.Smoke:
                    // One breath, in metres: thick enough that nobody sees through three of them.
                    for (int i = 0; i < 12; i++)
                    {
                        float a = i * 2.4f, r = 1.5f * Sqrt((i * 5 % 12 + .5f) / 12);
                        Card(Steam, new Vector3(Sin(a) * r, .3f + .5f * Die(), Cos(a) * r), new Vector3(Sin(a) * .7f, .45f + .6f * Die(), Cos(a) * .7f),
                            .60f, 1.10f + .35f * Die(), i * Breath / 12, 3.3f + 1.2f * Die(), .85f);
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

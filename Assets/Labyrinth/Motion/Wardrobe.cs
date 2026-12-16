using System;
using Labyrinth.Contracts;

namespace Labyrinth.Motion
{
    public enum Garment : byte { Vest, Smock, Apron, Mantle, Jacket }

    // Colours are sRGB. Recorded complexion changes skin pigment alone.
    public readonly struct Wardrobe
    {
        public readonly uint Skin, Hair, Coat, Sash, Linen;
        public readonly Garment Cut;
        public readonly int Age;
        public readonly ulong People;

        public Wardrobe(uint skin, uint hair, uint coat, uint sash, uint linen = 0xffe3a2,
                        Garment cut = Garment.Vest, int age = 36, ulong people = 0)
        {
            Skin = skin; Hair = hair; Coat = coat; Sash = sash; Linen = linen;
            Cut = cut; Age = age; People = people;
        }

        static readonly uint[] HairTones = { 0x33242a, 0x5c372b, 0x6f4731, 0x282333, 0x875439, 0x452f30 };
        static readonly uint[] Dyes = { 0x398c80, 0x386183, 0x914835, 0x704660, 0x38696d, 0x436253, 0xb3633c };
        static readonly uint[] Trims = { 0xf4ac50, 0xf1ce84, 0xc55a38, 0xcb8549, 0x64ae9a };

        internal static uint Mix(uint a, uint b, float t)
        {
            uint Channel(int shift)
            {
                float start = (a >> shift) & 255, end = (b >> shift) & 255;
                return (uint)(start + (end - start) * Rules.Clamp(t, 0, 1) + 0.5f) << shift;
            }
            return Channel(16) | Channel(8) | Channel(0);
        }

        public static Wardrobe For(ulong identity) =>
            Dye(identity, 0, 36, Rules.Unit(identity, 0x51), (Garment)(Rules.Stream(identity, 0x72) % 5));

        public static Wardrobe For(ulong face, ulong people, int age, float complexion, Trade occupation)
        {
            if (age < 0 || age > 125 || !(complexion >= 0 && complexion <= 1) || occupation > Trade.Grain)
                throw new ArgumentException("Invalid appearance");
            // Practical cuts recur among people sharing work. Not every worker
            // at the same stall wears the same thing.
            var cut = (Garment)(Rules.Stream(face, 0x72) % 5);
            if (Rules.Unit(face, 0x73) < 0.42f)
                cut = occupation switch
                {
                    Trade.Mill => Garment.Vest,
                    Trade.Inn => Garment.Apron,
                    Trade.Garden => Garment.Apron,
                    Trade.Fish => Garment.Smock,
                    Trade.Grain => Garment.Mantle,
                    _ => Garment.Jacket
                };
            return Dye(face, people, age, complexion, cut);
        }

        static Wardrobe Dye(ulong face, ulong people, int age, float complexion, Garment cut)
        {
            uint skin = complexion < 0.5f ? Mix(0xecbb8f, 0xb87452, 2 * complexion) :
                                            Mix(0xb87452, 0x60362b, 2 * complexion - 1);
            uint hair = HairTones[Rules.Stream(face, 0x52) % (ulong)HairTones.Length];
            float ageSilver = Rules.Ease((age - 44 + 12 * (Rules.Unit(face, 0x74) - 0.5f)) / 33);
            hair = Mix(hair, 0xada594, ageSilver);
            uint coat = Dyes[Rules.Stream(face, 0x53) % (ulong)Dyes.Length];
            uint trim = Trims[Rules.Stream(people, 0x75) % (ulong)Trims.Length];
            uint sash = Mix(trim, Trims[Rules.Stream(face, 0x54) % (ulong)Trims.Length], 0.39f);
            return new Wardrobe(skin, hair, coat, sash, Mix(0xead6a8, trim, 0.093f), cut, age, people);
        }
    }
}

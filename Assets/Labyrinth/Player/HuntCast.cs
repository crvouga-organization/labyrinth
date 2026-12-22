using System.Collections.Generic;
using Labyrinth.Contracts;
using Labyrinth.Motion;

namespace Labyrinth.Player
{
    // Clothes for everybody a run adds. Cut once on the loading worker.
    // The people have names. The rest wear what they serve.
    internal sealed class HuntCast
    {
        public readonly Outfit[] People = new Outfit[(int)Person.Count];
        public readonly Outfit[] Acolytes = new Outfit[2], Rivals = new Outfit[2];
        public readonly Outfit Porter;

        public HuntCast(RunPlan plan)
        {
            Outfit Cut(ulong face, uint skin, uint hair, uint coat, uint sash, Garment cut, int age, uint linen = 0xead6a8) =>
                new Outfit(BodyShape.For(face), new Wardrobe(skin, hair, coat, sash, linen, cut, age));
            People[(int)Person.Smith] = Cut(0x51, 0x8a5a40, 0x2a2325, 0x4a4f55, 0x9e522f, Garment.Apron, 47);
            People[(int)Person.Healer] = Cut(0x52, 0xb87452, 0xada594, 0x5f7f62, 0xf1ce84, Garment.Mantle, 58);
            People[(int)Person.Builder] = Cut(0x53, 0xecbb8f, 0x875439, 0xa8713a, 0x386183, Garment.Vest, 33);
            People[(int)Person.Keeper] = Cut(0x54, 0x60362b, 0x1a1412, 0x7a2f35, 0xf4ac50, Garment.Apron, 44);
            People[(int)Person.Sedge] = Cut(0x55, 0xc48a64, 0xc9c3b4, 0x3f4f3a, 0x6b4a30, Garment.Mantle, 79);
            People[(int)Person.Peddler] = Cut(0x56, 0xdaa577, 0x6f4731, 0x704660, 0x64ae9a, Garment.Jacket, 38);
            People[(int)Person.Tobin] = Cut(0x57, 0x6b4030, 0x1a1412, 0x38696d, 0xcb8549, Garment.Smock, 29);
            People[(int)Person.Ansel] = Cut(0x58, 0xe2b48c, 0x452f30, 0x5b5147, 0xb3262e, Garment.Mantle, 41, 0xb3262e);
            People[(int)Person.Quint] = Cut(0x59, 0xdaa577, 0x6f4731, 0x4f6a52, 0xd9a04a, Garment.Jacket, 38);
            for (int i = 0; i < 2; i++)
            {
                Acolytes[i] = Cut(0x60 + (ulong)i, i == 0 ? 0xb87452u : 0x7a4a38u, 0x282333, i == 0 ? 0x5a1f26u : 0x43222eu, 0xb3262e, Garment.Mantle, 36, 0x8a2a30);
                Rivals[i] = Cut(0x68 + (ulong)i, i == 0 ? 0xd79f74u : 0x8a5a40u, 0x33242a, i == 0 ? 0x2b3340u : 0x3a3328u, 0xc4a15a, Garment.Jacket, 34);
            }
            Porter = Cut(0x70, 0xcf9a70, 0x5c372b, 0xc4a15a, 0x386183, Garment.Vest, 30);
        }
    }
}

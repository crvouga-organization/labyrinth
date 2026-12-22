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
        public readonly Outfit[] Mates = new Outfit[(int)MateKind.Count]; // Bram wears what he always wore
        public readonly Outfit Porter;

        public HuntCast(RunPlan plan)
        {
            Outfit Cut(ulong face, uint skin, uint hair, uint coat, uint sash, Garment cut, int age, uint linen = 0xead6a8, float height = 0) =>
                new Outfit(height > 0 ? BodyShape.Resident(face, height) : BodyShape.For(face), new Wardrobe(skin, hair, coat, sash, linen, cut, age));
            People[(int)Person.Smith] = Cut(0x51, 0x8a5a40, 0x2a2325, 0x4a4f55, 0x9e522f, Garment.Apron, 47);
            People[(int)Person.Healer] = Cut(0x52, 0xb87452, 0xada594, 0x5f7f62, 0xf1ce84, Garment.Mantle, 58);
            People[(int)Person.Builder] = Cut(0x53, 0xecbb8f, 0x875439, 0xa8713a, 0x386183, Garment.Vest, 33);
            People[(int)Person.Keeper] = Cut(0x54, 0x60362b, 0x1a1412, 0x7a2f35, 0xf4ac50, Garment.Apron, 44);
            People[(int)Person.Sedge] = Cut(0x55, 0xc48a64, 0xc9c3b4, 0x3f4f3a, 0x6b4a30, Garment.Mantle, 79);
            People[(int)Person.Peddler] = Cut(0x56, 0xdaa577, 0x6f4731, 0x704660, 0x64ae9a, Garment.Jacket, 38);
            People[(int)Person.Tobin] = Cut(0x57, 0x6b4030, 0x1a1412, 0x38696d, 0xcb8549, Garment.Smock, 29);
            People[(int)Person.Ansel] = Cut(0x58, 0xe2b48c, 0x452f30, 0x5b5147, 0xb3262e, Garment.Mantle, 41, 0xb3262e);
            People[(int)Person.Quint] = Cut(0x59, 0xdaa577, 0x6f4731, 0x4f6a52, 0xd9a04a, Garment.Jacket, 38);
            People[(int)Person.Captain] = Cut(0x5a, 0xb87452, 0x7a2f1c, 0x23222b, 0xb3262e, Garment.Jacket, 46, 0xd8c9a2);
            People[(int)Person.Issa] = Cut(0x5b, 0x6b4030, 0x1a1412, 0x5c3b32, 0x9aa0a4, Garment.Vest, 32, 0xc9b99a);
            People[(int)Person.Corin] = Cut(0x5c, 0xecbb8f, 0xb98a4a, 0x46603f, 0xa8713a, Garment.Jacket, 27);
            People[(int)Person.Wren] = Cut(0x5d, 0xd79f74, 0x402a22, 0x4a5a78, 0xf4ac50, Garment.Smock, 22);
            People[(int)Person.Perrin] = Cut(0x5e, 0xc48a64, 0x5c372b, 0xb0522f, 0x386183, Garment.Smock, 12, height: 1.38f);
            // The people of the maze. The sisters share a face.
            People[(int)Person.Una] = Cut(0x72, 0x8a5a40, 0x6f6a62, 0x6a7a45, 0xc98a3a, Garment.Apron, 61, 0xd8ccaa);
            People[(int)Person.Halvard] = Cut(0x73, 0xe2b48c, 0xb98a4a, 0x7a6a4e, 0x386183, Garment.Jacket, 36, 0xb9ad92);
            People[(int)Person.Merrit] = Cut(0x74, 0xd79f74, 0xb8b0a4, 0x8d3f38, 0xd8c9a2, Garment.Mantle, 67);
            People[(int)Person.Merrow] = Cut(0x74, 0xd79f74, 0xb8b0a4, 0x3f5f7a, 0xd8c9a2, Garment.Mantle, 67);
            People[(int)Person.Dask] = Cut(0x75, 0x7a4a38, 0x1a1412, 0x2f3a4a, 0xc4a15a, Garment.Jacket, 42, 0xe4d8b8);
            People[(int)Person.Maren] = Cut(0x76, 0xecbb8f, 0x5c372b, 0x5a1f26, 0xb3262e, Garment.Mantle, 30, 0x8a2a30);
            People[(int)Person.Ibb] = Cut(0x77, 0xc48a64, 0xd8d2c4, 0x4a4436, 0x7a2f35, Garment.Vest, 72, 0xe4dcc4);
            People[(int)Person.Esker] = Cut(0x78, 0x60362b, 0x8a8378, 0x4f4a42, 0xc49a4a, Garment.Apron, 55);
            Mates[(int)MateKind.Issa] = People[(int)Person.Issa];
            Mates[(int)MateKind.Corin] = People[(int)Person.Corin];
            Mates[(int)MateKind.Wren] = People[(int)Person.Wren];
            Mates[(int)MateKind.Perrin] = People[(int)Person.Perrin];
            Mates[(int)MateKind.Friend] = Cut(0x71, 0x8a5a40, 0x33242a, 0x5f7f62, 0xf1ce84, Garment.Jacket, 40);
            for (int i = 0; i < 2; i++)
            {
                Acolytes[i] = Cut(0x60 + (ulong)i, i == 0 ? 0xb87452u : 0x7a4a38u, 0x282333, i == 0 ? 0x5a1f26u : 0x43222eu, 0xb3262e, Garment.Mantle, 36, 0x8a2a30);
                Rivals[i] = Cut(0x68 + (ulong)i, i == 0 ? 0xd79f74u : 0x8a5a40u, 0x33242a, i == 0 ? 0x2b3340u : 0x3a3328u, 0xc4a15a, Garment.Jacket, 34);
            }
            Mates[(int)MateKind.Bram] = Porter = Cut(0x70, 0xcf9a70, 0x5c372b, 0xc4a15a, 0x386183, Garment.Vest, 30);
        }
    }
}

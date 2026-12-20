using V = System.Numerics.Vector3;
using static System.MathF;

namespace Labyrinth.Art
{
    public sealed partial class GuardianSkin
    {
        void OrroHead()
        {
            mesh.Loft(fine ? 22 : 11, Fibre, new V(0, 1.489f, -.144f), new V(0, 1.437f, .372f),
                Face(Head, -.112f, 1.503f, .081f, .074f, Bark),
                Face(Head, -.072f, 1.51f, .147f, .117f, Bark, Russet),
                Face(Head, -.018f, 1.495f, .165f, .137f, Bark, Russet),
                Face(Head, .062f, 1.491f, .178f, .144f, 0x87422b, 0xc67542),
                Face(Head, .116f, 1.489f, .158f, .127f, Russet, Flax),
                Face(Head, .158f, 1.49f, .134f, .104f, 0x703827, 0xc47843),
                Face(Head, .208f, 1.482f, .093f, .082f, Russet, Flax),
                Face(Head, .255f, 1.469f, .076f, .069f, 0xb96736, Cream),
                Face(Head, .313f, 1.45f, .075f, .048f, Flax, Cream),
                Face(Head, .352f, 1.441f, .06f, .038f, 0xcc904f, Cream));
            mesh.Loft(fine ? 14 : 6, Hide, new V(0, 1.422f, .16f), new V(0, 1.4f, .364f),
                Face(Head, .211f, 1.407f, .072f, .031f, Bark),
                Face(Head, .276f, 1.403f, .068f, .017f, 0x3a1d21),
                Face(Head, .338f, 1.402f, .058f, .011f, 0x2d1720));
            mesh.Loft(fine ? 14 : 7, Fibre, new V(0, 1.402f, .09f), new V(0, 1.397f, .356f),
                Face(Jaw, .163f, 1.392f, .105f, .05f, Russet, Flax),
                Face(Jaw, .222f, 1.382f, .079f, .042f, 0x7a3e31, Cream),
                Face(Jaw, .306f, 1.38f, .065f, .029f, 0x612935, Cream),
                Face(Jaw, .34f, 1.389f, .043f, .014f, Bark, 0xeeba78));
            mesh.Loft(fine ? 16 : 7, Wet, new V(0, 1.448f, .306f), new V(0, 1.427f, .399f),
                Face(Head, .341f, 1.445f, .064f, .038f, 0x754734, 0x332126),
                Face(Head, .371f, 1.444f, .072f, .037f, 0x433134, 0x301f24),
                Face(Head, .393f, 1.433f, .044f, .024f, 0x39282d, 0x231921));
            if (fine)
            {
                mesh.Loft(11, Wet, new V(0, 1.407f, .18f), new V(0, 1.406f, .349f),
                    Face(Jaw, .217f, 1.410f, .055f, .011f, 0x582033, 0x311824),
                    Face(Jaw, .296f, 1.408f, .046f, .012f, 0xa0484b, 0x812e43),
                    Face(Jaw, .329f, 1.406f, .030f, .008f, 0xb05c50, 0x813945));
            }
            foreach (int s in Sides)
            {
                FaceEye(s, 0x532d24, 0xcd8045, 0x42aa92, 0xcdd474);
                Blade(Brow + Side(s), P(s, .033f, 1.525f, .181f), P(s, .122f, 1.548f, .178f),
                    P(s, .193f, 1.568f, .036f), Y * .019f, .029f, 0x66321e, Flax, Cream);
                Blade(Head, P(s, .051f, 1.471f, .222f), P(s, .129f, 1.455f, .173f),
                    P(s, .199f, 1.419f, -.023f), Y * .027f, .021f, 0xb3582e, Cream, Flax);
                for (int i = 0; i < (fine ? 4 : 2); ++i)
                {
                    float y = 1.486f - .028f * i;
                    Blade(Head, P(s, .068f, y, .103f), P(s, .152f, y - .012f, .079f),
                        P(s, .224f - .014f * i, y - .076f, -.063f - i * .014f),
                        P(s, .018f, .036f, 0), .036f, Russet, i < 2 ? Russet : Flax, Cream);
                }
                OrroEar(s);
                Antler(s);
                if (!fine) continue;
                for (int i = 0; i < 4; ++i)
                {
                    float x = i * .031f;
                    Blade(Head, P(s, x, 1.578f, -.026f), P(s, x + .014f, 1.529f, -.151f + .62f * x),
                        P(s, x + .042f, 1.375f + .015f * i, -.171f),
                        X * .038f, .024f, Bark, i % 2 == 0 ? 0x7b402e : Russet, Flax);
                }
                mesh.Oval(Head, P(s, .039f, 1.445f, .389f), new V(.015f, .009f, .006f), 0x140f14, Wet, 10);
                Strand(Head, Hide, P(s, .023f, 1.44f, .393f), P(s, .033f, 1.473f, .388f),
                    P(s, .061f, 1.449f, .387f), P(s, .065f, 1.428f, .374f),
                    .006f, .002f, 0x715049, 0x59312a);
                // The pale blaze stops above the nose pad.
                Strand(Head, Fibre, P(s, .022f, 1.608f, .139f), P(s, .02f, 1.565f, .209f),
                    P(s, .009f, 1.524f, .253f), P(s, 0, 1.498f, .314f),
                    .017f, .003f, Cream, Flax, 10, 6);
                for (int i = 0; i < 4; ++i)
                {
                    V follicle = P(s, .064f, 1.432f + i * .005f, .326f - .014f * i);
                    mesh.Oval(Head, follicle, new V(.004f, .003f, .004f), Bark, Hide, 5);
                    mesh.Reed(Head, follicle, follicle + P(s, .086f, .006f - .011f * i, -.042f - .009f * i),
                        .0012f, .0003f, 0xc8ad83, Fibre, 4);
                }
            }
            for (int i = -2; i <= 2; ++i)
            {
                float x = .029f * i;
                Blade(Head, new V(x, 1.574f, .073f), new V(x, 1.634f, .106f),
                    new V(x * .54f + .014f, 1.56f + .015f * Abs(i), .207f - .018f * Abs(i)),
                    X * .033f, .022f, Bark, i == 0 ? Olive : Moss, i == 0 ? Flax : Reed);
            }
        }

        void OrroEar(int s)
        {
            int ear = Ear + Side(s);
            V start = Pin(s), tip = P(s, .401f, 1.67f, -.029f);
            V side = P(s, -.44f, .90f, 0);
            Section Pinna(float t, float r, float d, int dye, float z = 0) =>
                new Section(ear, V.Lerp(start, tip, t) + Z * z, side * r, Z * d, dye, Bark);
            mesh.Loft(fine ? 12 : 5, Fibre, start - X * (.033f * s), tip,
                Pinna(.06f, .033f, .042f, Russet), Pinna(.32f, .065f, .052f, fine ? Flax : 0xba724f),
                Pinna(.57f, .073f, .045f, fine ? Cream : 0xce9866), Pinna(.81f, .046f, .026f, Flax),
                Pinna(.94f, .017f, .015f, Loam));
            if (!fine) return;
            mesh.Loft(10, Hide, start + Z * .03f, V.Lerp(start, tip, .89f) + Z * .021f,
                Pinna(.23f, .023f, .012f, 0x6b3230, .048f),
                Pinna(.47f, .051f, .013f, 0xb9694f, .041f),
                Pinna(.67f, .042f, .011f, 0xc4825a, .037f),
                Pinna(.80f, .021f, .009f, 0x87412f, .027f));
            for (int i = -1; i <= 1; ++i)
                Blade(ear, start + Z * .049f, V.Lerp(start, tip, .26f) + Z * .065f + side * (.014f * i),
                    V.Lerp(start, tip, .46f) + Z * .056f + side * (.033f * i),
                    side * .013f, .009f, Russet, Flax, Cream);
        }

        void Antler(int s)
        {
            // Each beam grows out of a rough burr at the frontal bone.
            // Stagger the forks and leave sky between them and the ears.
            V start = P(s, .093f, 1.571f, .002f);
            V fork = P(s, .221f, 1.768f, -.049f);
            V tip = P(s, .407f, 1.836f + .011f * s, -.092f);
            Strand(Head, Hide, start, P(s, .111f, 1.752f, -.014f), P(s, .184f, 1.742f, -.016f),
                fork, .043f, .025f, 0x543425, 0xa56a39, 10, 9);
            Strand(Head, Hide, fork - X * (s * .015f), P(s, .265f, 1.798f, -.088f),
                P(s, .346f, 1.747f, -.099f), tip, .027f, .003f, 0xb07341, Cream, 11, 8);
            Strand(Head, Hide, P(s, .113f, 1.661f, -.01f), P(s, .115f, 1.713f, .049f),
                P(s, .065f, 1.759f, .078f), P(s, .057f, 1.807f - .014f * s, .055f),
                .025f, .002f, 0x784324, Flax, 8);
            Strand(Head, Hide, P(s, .167f, 1.742f, -.023f), P(s, .195f, 1.77f, -.012f),
                P(s, .169f, 1.813f, .025f), P(s, .203f, 1.85f + .007f * s, .051f),
                .022f, .002f, 0x99502f, Cream, 8);
            Strand(Head, Hide, P(s, .289f, 1.772f, -.086f), P(s, .318f, 1.791f, -.084f),
                P(s, .283f, 1.83f, -.056f), P(s, .299f, 1.854f - .007f * s, -.031f),
                .015f, .002f, 0xb8743d, Cream);
            if (!fine) return;
            for (int i = 0; i < 3; ++i)
            {
                V burr = start + P(s, .006f * i, .039f + .013f * i, -.003f * i);
                mesh.Oval(Head, burr, new V(.049f - .003f * i, .013f, .046f - .004f * i),
                          i == 1 ? 0x7e4d2c : Bark, Hide, 12);
            }
            for (int i = -1; i <= 1; ++i)
                Strand(Head, Hide, start + P(s, .008f * i, .061f, .031f),
                    P(s, .119f + .007f * i, 1.72f, .027f), P(s, .161f, 1.731f + .008f * i, .011f),
                    fork + P(s, 0, .007f * i, .022f), .003f, .001f, 0xb27341, 0xda9d57, 8, 4);
        }
    }
}

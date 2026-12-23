using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // The chests of a run, and the jaws of the one that is no chest. The
    // workshop builds this file too, for the body of that one.
    internal sealed partial class Fittings
    {
        const byte Weave = 3;
        const uint Pale = 0x9a9682, Shade = 0x6f7468, Char = 0x2a2523, Bronze = 0x9a6a34;

        // Body and lid apart. The lid turns about its back edge.
        public static Fittings Casket(SpotKind kind, bool lid)
        {
            var f = new Fittings();
            const float w = .92f, d = .56f;
            bool carved = kind is SpotKind.RuneCoffer or SpotKind.Prize, iron = kind == SpotKind.KeyCoffer, bronze = kind == SpotKind.BellCoffer;
            uint side = carved ? Pale : iron ? 0x3b474fu : bronze ? Bronze : Cedar, trim = carved ? Shade : iron ? 0x6b7a80u : Bright;
            byte make = carved ? Matte : iron || bronze ? Metal : Wood;
            if (!lid)
            {
                f.Block(Y * .05f, w, .1f, d, side, make, .02f);
                foreach (int s in Sides)
                {
                    f.Block(new Vector3(0, .28f, s * (d / 2 - .03f)), w, .36f, .06f, side, make, .01f);
                    f.Block(new Vector3(s * (w / 2 - .03f), .28f, 0), .06f, .36f, d - .1f, side, make, .01f);
                    f.Block(new Vector3(s * .3f, .27f, d / 2 + .005f), .07f, .4f, .02f, trim, carved ? Matte : Metal);
                }
                f.Block(Y * .13f, w - .1f, .02f, d - .1f, Char, Weave);
                if (carved) for (int i = 0; i < 3; i++) f.Rod(new Vector3(-.12f + .12f * i, .3f, d / 2), new Vector3(-.12f + .12f * i, .3f, d / 2 + .03f), .035f, .03f, Bronze, Metal, 8);
                else f.Block(new Vector3(0, .36f, d / 2 + .02f), .14f, .16f, .04f, iron ? 0x20282cu : trim, Metal);
                return f;
            }
            const int staves = 6;
            for (int i = 0; i < staves; i++)
            {
                float a = PI * i / staves, b = PI * (i + 1) / staves;
                Vector3 Rim(float t, float x) => new Vector3(x, .2f * Sin(t), d / 2 + d / 2 * Cos(t));
                Face(f, Rim(a, -w / 2), Rim(a, w / 2), Rim(b, w / 2), Rim(b, -w / 2), side, make);
                foreach (int s in Sides)
                {
                    var hub = new Vector3(s * w / 2, 0, d / 2);
                    if (s > 0) f.Face(hub, Rim(b, w / 2), Rim(a, w / 2), side, make); else f.Face(hub, Rim(a, -w / 2), Rim(b, -w / 2), side, make);
                    float x = s * .3f;
                    Vector3 Strap(float t, float o) => new Vector3(x + o, .212f * Sin(t), d / 2 + (d / 2 + .012f) * Cos(t));
                    Face(f, Strap(a, -.035f), Strap(a, .035f), Strap(b, .035f), Strap(b, -.035f), trim, carved ? Matte : Metal);
                }
            }
            f.Face(new Vector3(-w / 2, 0, 0), new Vector3(w / 2, 0, 0), new Vector3(w / 2, 0, d), Char, Matte, new Vector3(-w / 2, 0, d));
            return f;

            static void Face(Fittings f, Vector3 a, Vector3 b, Vector3 c, Vector3 e, uint color, byte kind) => f.Face(a, b, c, color, kind, e);
        }
        public const float CasketRim = .46f, CasketBack = -.28f;
    }
}

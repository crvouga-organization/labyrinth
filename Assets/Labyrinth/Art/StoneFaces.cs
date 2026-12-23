using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // A mitre often has four edges in different planes. Resolve the
        // break on the diagonal instead of smoothing it into a warped face.
        void Facet(V a, V b, V c, V d, V n, int heel, int top)
        {
            Tri(a, b, c, n, heel, Matte, top);
            Tri(c, d, a, n, top, Matte, heel);
        }

        // Across deep banks the end of a long tie alternates with the
        // broad face of the stretcher beside it. Give both a common bed.
        void Header(V a, V b, V c, V d, V n, int heel, int face, float wear, bool end)
        {
            V step = n * (end ? .062f - .017f * wear : .024f);
            float seat = end ? .39f : .19f;
            V p = V.Lerp(a, d, seat) + step, q = V.Lerp(b, c, seat) + step;
            V r = V.Lerp(b, c, .89f) + step, s = V.Lerp(a, d, .89f) + step;
            V jamb = V.Normalize(b - a);
            V rake = (q - p) * (end ? .084f : .039f);
            p += rake; q -= rake;
            V head = (r - s) * (end ? .057f : .039f);
            s += head; r -= head;
            int lip = Mix(face, 0xd6b98d, end ? .48f : .19f);
            Panel(a, b, q, p, n, Tint(heel, .86f), Matte, heel);
            Panel(p, q, r, s, n, heel, Matte, lip);
            Facet(s, r, c, d, n, lip, face);
            Facet(a, p, s, d, -jamb, Tint(heel, .89f), face);
            Facet(b, q, r, c, jamb, Tint(heel, .89f), face);
        }

        // Keep the broad bed plumb. A tilted fourth corner on a tall ashlar
        // was enough to select the lime finish of a tapered harbour wall.
        // Put the fracture on the margin, where the stone has actually lost
        // section. The four fillets share every edge with their neighbours.
        void Boss(V a, V b, V c, V d, V n, int heel, int face, float loss, float grain, bool dressed)
        {
            float cut = dressed ? .115f : .11f + .18f * loss;
            V push = n * (dressed ? .031f : .044f - .017f * loss);
            V mid = (a + b + c + d) * .25f;
            V p = V.Lerp(a, mid, cut * (.98f + .39f * grain)) + push;
            V q = V.Lerp(b, mid, cut) + push;
            V r = V.Lerp(c, mid, cut * (.94f + .51f * loss)) + push;
            V s = V.Lerp(d, mid, cut * (.86f + grain)) + push;
            int joint = Tint(heel, .84f);
            Panel(a, b, q, p, n, joint, Matte, heel);
            Facet(b, c, r, q, n, joint, Tint(face, .93f));
            Panel(c, d, s, r, n, Tint(face, 1.04f));
            Facet(d, a, p, s, n, joint, Tint(heel, .94f));
            Panel(p, q, r, s, n, heel, Matte, face);
        }

        // A thick drip over a protected bed. Quoins keep their full head.
        // Loose arrises retreat only into the measured surviving section.
        void Coping(IslandAtlas atlas, StoneArm arm)
        {
            float w = arm.End;
            int count = 2 * (int)Max(1, Round(w / (1.75f + .59f * arm.Hard)));
            V u = At(arm.Along, 0), n = At(arm.Along.Right, 0);
            V center = At(arm.Wall.Center, arm.Spring);
            V rear = default, ridge = default, front = default, bed = default;
            for (int i = 0; i <= count; ++i)
            {
                float x = w * (2f * i / count - 1);
                Point p = island.Frame.ToGeographic(arm.Wall.Center + arm.Along * x);
                var state = atlas.Ruins[SurveyGrid.Index(p)];
                float vein = Vein(p, arm.Wall.Top, arm.Hard);
                float loss = arm.Loss * (.48f + .32f * vein + .39f * state.Fracture / 255f);
                bool corner = i == 0 || i == count;
                if (!corner && i != count / 2) x += (vein - .5f) * .69f;
                // Keep the centre survey and the two returns at full
                // height. Where an exposed bed breaks away the surviving
                // ridge sags with it, leaving a thicker edge underneath.
                float edge = corner ? 0 : Min(arm.Cap * 1.44f, .18f + .91f * loss);
                V root = center + u * x, top = root + Y * arm.Cap;
                V a = top - n * WallRadius + (n * .18f - Y * (.39f + .21f * vein)) * edge;
                V b = top + n * WallRadius - (n * .17f + Y * (.52f - .19f * vein)) * edge;
                V peak = i == count / 2 ? top : top - Y * (edge * (.20f + .27f * vein));
                int cap = Mix(Tint(arm.Rock, 1.17f), 0x52603b, state.Damp / 255f * (.31f + .49f * loss));
                if (i > 0)
                {
                    int wash = Tint(cap, .85f);
                    Panel(bed - n * WallRadius, root - n * WallRadius, a, rear, -n, wash);
                    Panel(bed + n * WallRadius, root + n * WallRadius, b, front, n, wash);
                    Panel(rear, a, peak, ridge, Y, cap);
                    Panel(front, b, peak, ridge, Y, cap);
                }
                rear = a; front = b; ridge = peak; bed = root;
            }
        }
    }
}

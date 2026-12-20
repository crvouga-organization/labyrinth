using V = System.Numerics.Vector3;
using static System.MathF;

namespace Labyrinth.Art
{
    public sealed partial class GuardianSkin
    {
        V Canthus(int s) => vey ? P(s, .091f, 1.333f, .192f) : P(s, .113f, 1.504f, .193f);
        float EyeAngle => vey ? .45f : .59f;
        float EyeHeight => vey ? .026f : .025f;
        V EyeAxis(int s) => V.Normalize(new V(Cos(EyeAngle), s * (vey ? .091f : .052f), -s * Sin(EyeAngle)));

        void FaceEye(int s, int brow, int cheek, int iris, int inner)
        {
            int j = Side(s);
            V center = Canthus(s);
            V forward = P(s, Sin(EyeAngle), 0, Cos(EyeAngle)), side = EyeAxis(s), up = V.Cross(forward, side);
            float w = vey ? .045f : .043f, h = EyeHeight;
            Section Ring(int joint, float z, float width, float height, int top, int low = -1) =>
                new Section(joint, center + forward * z, side * (width * w), up * (height * h), top, low);
            // Roll the cheek under a dark waterline. Recess the iris under
            // the upper lid, leaving the brighter lower crescent exposed.
            mesh.Loft(fine ? 18 : 7, vey ? Hide : Fibre, center - forward * .071f, center + forward * .005f,
                Ring(Head, -.049f, 1.85f, 2.38f, brow, cheek),
                Ring(Head, -.020f, 1.51f, 1.88f, brow, cheek),
                Ring(Head, -.005f, 1.24f, 1.30f, brow, 0x7b5b49),
                Ring(Head, .004f, 1.04f, 1.07f, 0x1b141c, 0x3e2a2a));
            if (!fine)
            {
                mesh.Loft(7, Wet, center, center + forward * .019f,
                    Ring(Head, .007f, .92f, .89f, iris, inner),
                    Ring(Head, .014f, .47f, .51f, 0x18161b));
                return;
            }
            mesh.Loft(20, Wet, center - forward * .014f, center + forward * .009f,
                Ring(Head, .004f, .95f, .90f, 0x352628, 0x82634d),
                Ring(Head, .007f, .78f, .89f, 0x27252c, 0x6c5439),
                Ring(Head, .008f, .56f, .78f, 0x181823));
            // A continuous convex cap. Narrow the pupil vertically in Vey
            // and along the horizon in Orro. Fine rays stop at the pupil.
            V pivot = center - forward * .009f;
            mesh.Coat(Eye + j, Wet, 7, 26, pivot, center + forward * .021f, 0x191622, 0x050810, (t, a) =>
            {
                float cx = Cos(a), cy = Sin(a);
                V outer = side * (.024f * cx) + up * (.022f * cy);
                V pupil = side * ((vey ? .0085f : .017f) * cx) + up * ((vey ? .0175f : .0085f) * cy);
                float spoke = Cos(11 * a + .9f * Sin(7 * a));
                float r = .91f - .22f * cy + .08f * spoke;
                V xy = t < .25f ? outer * .92f : t < .375f ? outer :
                       t < .50f ? outer * .95f : t < .625f ? V.Lerp(outer, pupil, .31f + .09f * spoke) :
                       t < .75f ? pupil * 1.11f : t < .875f ? pupil : pupil * .53f;
                int dye = t < .375f ? 0x24151f : t < .50f ? Workshop.Tint(iris, .69f * r) :
                          t < .625f ? Workshop.Tint(iris, r) : t < .75f ? Workshop.Tint(inner, r) :
                          t < .875f ? 0x120f19 : 0x050810;
                float z = t < .25f ? .009f : Sqrt(.030f * .030f - xy.LengthSquared());
                return (pivot + xy + forward * z, dye);
            });

            // A rigid, hollow lid turns about the line between the two
            // corners. Its arc clears the iris even at the end of a glance.
            int lid = Lid + j;
            V left = pivot - side * w, right = pivot + side * w;
            const float angle = .79f;
            mesh.Coat(lid, Hide, 15, 14, left, right, brow, brow, (t, a) =>
            {
                float x = 2 * t - 1, rise = Sqrt(1 - x * x);
                float arc = angle + 1.04f * (1 - Cos(a));
                V radial = up * Sin(arc) + forward * Cos(arc);
                V p = pivot + side * (x * w) + radial * ((.035f - .003f * Sin(a)) * rise);
                return (p, Workshop.Tint(brow, .76f + .16f * Cos(3 * arc)));
            });
            const int n = 15;
            var lash = new Section[n];
            var lower = new Section[n];
            for (int i = 0; i < n; ++i)
            {
                float t = (i - 7) / 7.25f, rise = Sqrt(1 - t * t);
                V rim = pivot + side * (w * t) + forward * (.035f * Cos(angle) * rise);
                V edge = up * (.035f * Sin(angle) * rise);
                lash[i] = new Section(lid, rim + edge, up * (.0041f * rise), forward * (.0051f * rise), 0x19141b);
                lower[i] = new Section(Head, rim - edge - forward * (.004f * rise),
                    up * (.0038f * rise), forward * (.0042f * rise), 0x432829, 0x885551);
            }
            mesh.Loft(6, Hide, left, right, lash);
            mesh.Loft(6, Wet, left, right, lower);
        }
    }
}

using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    // What keeps the rain out. Straw comes off the fields, shakes out of the
    // wood, slate where the bedrock is hard enough to split, and clay where
    // the ground is soft enough to dig and the household can pay a kiln.
    internal enum RoofCover : byte { Clay, Shake, Thatch, Slate }

    internal sealed partial class Workshop
    {
        const float StrawDepth = .25f;

        internal static RoofCover CoverFor(Trade shell, bool timber, float exposure, float resistance, float luck)
        {
            bool farm = shell == Trade.Grain || shell == Trade.Garden;
            // A gale lifts straw. Farms on the open ridge pay for a heavier roof.
            if (farm && exposure < .55f) return RoofCover.Thatch;
            if (resistance > .5f && luck < .35f + .4f * resistance) return RoofCover.Slate;
            if (timber || shell == Trade.Fish || shell == Trade.Mill) return RoofCover.Shake;
            return luck > .8f && exposure < .55f ? RoofCover.Thatch : RoofCover.Clay;
        }

        static int CoverDye(in Frontage face, int tile, float wet)
        {
            switch (face.Cover)
            {
                case RoofCover.Thatch: return Mix(Mix(0xae9767, 0x81745a, .25f + .75f * face.Wear), 0x5b5a40, .35f * wet);
                case RoofCover.Shake: return Mix(Mix(0x94836a, 0x7f7c74, .3f + .7f * face.Exposure), 0x57563f, .3f * wet);
                case RoofCover.Slate: return Mix(Mix(0x60676c, 0x716c66, face.Lean), 0x4e5648, .25f * wet);
                default: return tile;
            }
        }

        internal void Covering(V a, V b, V l, V r, V down, RoofCover cover, int dye, ulong key)
        {
            switch (cover)
            {
                case RoofCover.Thatch: StrawPlane(a, b, l, r, down, dye, key); break;
                case RoofCover.Shake: CoursedPlane(a, b, l, r, down, dye, key, Shake, .39f, .62f, .030f, .045f); break;
                case RoofCover.Slate: CoursedPlane(a, b, l, r, down, dye, key, Slate, .33f, .41f, .017f, .016f); break;
                default: TilePlane(a, b, l, r, down, dye, key); break;
            }
        }

        // Split courses, laid from the eave up. No two pieces are the same
        // width and none was trimmed to a line, so every course ends ragged.
        void CoursedPlane(V a, V b, V l, V r, V down, int dye, ulong key, int cladding,
                          float exposure, float broad, float butt, float ragged)
        {
            V fall = V.Normalize((l + r - a - b) * .5f);
            l += fall * .085f; r += fall * .085f;
            int rows = (int)Rules.Clamp(Ceiling(((l + r - a - b) * .5f).Length() / exposure), 3, 18);
            for (int i = 0; i < rows; i++)
            {
                float start = (float)i / rows, finish = (i + 1f) / rows;
                V left = V.Lerp(a, l, start), right = V.Lerp(b, r, start);
                V toe = V.Lerp(a, l, finish), far = V.Lerp(b, r, finish);
                int count = (int)Rules.Clamp(Round((far - toe).Length() / broad), 1, 26);
                float x = 0;
                for (int j = 0; j < count; j++)
                {
                    ulong piece = Rules.Stream(key, (ulong)(64 * i + j));
                    float y = j + 1 == count ? 1 : (j + 1 + .55f * (Rules.Unit(piece, 1) - .5f) + .22f * ((i & 1) * 2 - 1)) / count;
                    V longer = fall * (ragged * (Rules.Unit(piece, 2) - .35f));
                    V lift = Y * (butt * (.8f + .5f * Rules.Unit(piece, 3)));
                    int shade = Tint(dye, .84f + .30f * Rules.Unit(piece, 4));
                    V p = V.Lerp(toe, far, x) + longer + lift, q = V.Lerp(toe, far, y) + longer + lift;
                    // The first course on a hip ends at one ridge point.
                    // A second interpolated corner here can fold a sliver
                    // back over the face far from the map origin.
                    if (i == 0 && a == b) Tri(p, q, a, Y, shade, cladding, Tint(shade, .85f));
                    else Panel(V.Lerp(left, right, x), V.Lerp(left, right, y), q, p, Y, Tint(shade, .85f), cladding, shade);
                    Panel(p, q, q - lift * 1.4f, p - lift * 1.4f, down, Tint(shade, .55f), cladding);
                    x = y;
                }
            }
        }

        // A coat of reed a forearm thick. It is combed round at the eave and
        // at an open verge, and dips a little wherever a rafter has settled.
        // Its depth depends only on the place, so two slopes meet on a hip.
        void StrawPlane(V a, V b, V l, V r, V down, int dye, ulong key)
        {
            const int inner = 9, cols = inner + 3;
            V along = V.Normalize(r - l), fall = V.Normalize((l + r - a - b) * .5f);
            bool openLeft = Abs(V.Dot(a - l, along)) < .02f, openRight = Abs(V.Dot(b - r, along)) < .02f;
            l += fall * .13f; r += fall * .13f;
            if (openLeft) { a -= along * .085f; l -= along * .085f; }
            if (openRight) { b += along * .085f; r += along * .085f; }
            float inset = Min(.2f, .13f / (r - l).Length());
            System.ReadOnlySpan<float> steps = stackalloc float[] { 0, .15f, .32f, .5f, .68f, .84f, .95f, 1 };
            int rows = steps.Length;
            float Across(int i) => i == 0 ? 0 : i == cols - 1 ? 1 : inset + (1 - 2 * inset) * (i - 1) / inner;
            // At a hip a and b are the very same ridge point. A weighted
            // sum of two large map coordinates can move that point by
            // one unit in the last place, inverting the first strip.
            // Interpolate distances from a common origin, preserving zero.
            V Bed(float x, float t)
            {
                V ridge = a + (b - a) * x;
                return ridge + (l + (r - l) * x - ridge) * t;
            }
            float Depth(V p) => StrawDepth + .021f * Sin(p.X * 1.7f + p.Z * 1.1f + p.Y * .9f) + .014f * Sin(p.Z * 3.7f - p.X * 2.9f);
            var top = new V[cols * rows];
            for (int j = 0; j < rows; j++)
            for (int i = 0; i < cols; i++)
            {
                V bed = Bed(Across(i), steps[j]);
                float depth = Depth(bed);
                if (j == rows - 1) depth *= .60f; else if (j == rows - 2) depth *= .93f;
                if (i == 0 && openLeft || i == cols - 1 && openRight) depth *= .68f;
                top[j * cols + i] = bed + Y * depth;
            }
            int first = vertices.Count;
            for (int j = 0; j < rows; j++)
            for (int i = 0; i < cols; i++)
            {
                V p = top[j * cols + i];
                V u = top[j * cols + System.Math.Min(cols - 1, i + 1)] - top[j * cols + System.Math.Max(0, i - 1)];
                V w = top[System.Math.Min(rows - 1, j + 1) * cols + i] - top[System.Math.Max(0, j - 1) * cols + i];
                V n = V.Cross(w, u);
                if (n.LengthSquared() < 1e-9f) n = V.Cross(l - a, along);
                if (n.Y < 0) n = -n;
                n = V.Normalize(n);
                if (j == rows - 1) n += down * .9f; else if (j == rows - 2) n += down * .25f;
                if (i == 0 && openLeft) n -= along * .9f;
                if (i == cols - 1 && openRight) n += along * .9f;
                float age = .90f + .20f * Rules.Unit(key, (ulong)(j * 40 + i));
                Add(p, V.Normalize(n), Tint(dye, j == rows - 1 ? .74f : age), Reed);
            }
            bool turned = V.Dot(V.Cross(top[1] - top[0] + along * 1e-4f, top[cols] - top[0]), Y) < 0;
            // Two hips meet in one point, where a course of reed has no width.
            void Lay(int o, int p, int q)
            {
                V corner = top[o];
                if (V.Cross(top[p] - corner, top[q] - corner).LengthSquared() > 1e-11f) Face(first + o, first + p, first + q);
            }
            for (int j = 0; j + 1 < rows; j++)
            for (int i = 0; i + 1 < cols; i++)
            {
                int k = j * cols + i;
                if (turned) { Lay(k, k + cols, k + 1); Lay(k + 1, k + cols, k + cols + 1); }
                else { Lay(k, k + 1, k + cols); Lay(k + 1, k + cols + 1, k + cols); }
            }
            // The cut ends, dark with the damp they shed.
            int cut = Tint(dye, .52f);
            void End(V p, V q, V e, V f, V n) => Panel(e, f, q, p, n, Tint(cut, .7f), Reed, cut);
            for (int i = 0; i + 1 < cols; i++)
            {
                int k = (rows - 1) * cols + i;
                V sink = fall * -.07f - Y * .075f;
                End(top[k], top[k + 1], Bed(Across(i), 1) + sink, Bed(Across(i + 1), 1) + sink, down - Y * .5f);
            }
            for (int j = 0; j + 1 < rows; j++)
            {
                V sink = Y * -.075f;
                if (openLeft) End(top[j * cols], top[(j + 1) * cols], Bed(0, steps[j]) + sink, Bed(0, steps[j + 1]) + sink, -along);
                if (openRight) End(top[(j + 1) * cols - 1], top[(j + 2) * cols - 1], Bed(1, steps[j]) + sink, Bed(1, steps[j + 1]) + sink, along);
            }
        }

        // The ridge takes the most weather. Straw is folded over it and held
        // with split hazel, which has to be cut fresh every few years.
        void StrawRidge(V a, V b, V side, float pitch, int dye)
        {
            V along = V.Normalize(b - a);
            a -= along * .10f; b += along * .10f;
            System.ReadOnlySpan<float> reach = stackalloc float[] { -.60f, -.34f, -.13f, 0, .13f, .34f, .60f };
            V At(float x) => side * x + Y * (StrawDepth + .075f - pitch * (Sqrt(x * x + .0144f) - .12f));
            int spans = (int)Rules.Clamp(Ceiling((b - a).Length() / 1.3f), 2, 9);
            int first = vertices.Count, wide = reach.Length;
            for (int i = 0; i <= spans; i++)
            for (int j = 0; j < wide; j++)
            {
                float x = reach[j], slope = pitch * x / Sqrt(x * x + .0144f);
                V n = V.Normalize(Y + side * slope + along * (i == 0 ? -.5f : i == spans ? .5f : 0));
                Add(V.Lerp(a, b, (float)i / spans) + At(x), n, Tint(dye, 1.02f + .05f * (i * 3 % 4) - .10f * Abs(x)), Reed);
            }
            bool turned = V.Dot(V.Cross(along, side), Y) < 0;
            for (int i = 0; i < spans; i++)
            for (int j = 0; j + 1 < wide; j++)
            {
                int k = first + i * wide + j;
                if (turned) { Face(k, k + 1, k + wide); Face(k + 1, k + wide + 1, k + wide); }
                else { Face(k, k + wide, k + 1); Face(k + 1, k + wide, k + wide + 1); }
            }
            int dark = Tint(dye, .5f), hazel = 0x6d5438;
            foreach (int s in Sides)
            {
                // The lower lip, cut square a hand above the coat.
                V lip = At(reach[0] * s), under = lip - Y * .085f;
                Panel(a + under, b + under, b + lip, a + lip, side * -s, dark, Reed, Tint(dye, .8f));
                V end = s < 0 ? a : b;
                for (int j = 0; j + 1 < wide; j++)
                    Tri(end + At(reach[j]), end + At(reach[j + 1]), end + Y * (StrawDepth - pitch * .5f), along * s, dark, Reed);
                V Rod(float x, V foot) => foot + At(x * s) + Y * .012f + side * (s * .006f);
                Beam(Rod(.24f, a + along * .05f), Rod(.24f, b - along * .05f), .020f, hazel, Wood, .016f);
                Beam(Rod(.52f, a + along * .05f), Rod(.52f, b - along * .05f), .020f, hazel, Wood, .016f);
                int crosses = (int)Rules.Clamp(Ceiling((b - a).Length() / .42f), 4, 30);
                V half = along * .011f;
                for (int i = 0; i < crosses; i++)
                {
                    V p = Rod(.24f, V.Lerp(a, b, (i + .12f) / crosses)), q = Rod(.52f, V.Lerp(a, b, (i + .88f) / crosses));
                    Panel(p - half, p + half, q + half, q - half, Y + side * s, hazel, Wood, 0x826748);
                    p = Rod(.52f, V.Lerp(a, b, (i + .12f) / crosses)); q = Rod(.24f, V.Lerp(a, b, (i + .88f) / crosses));
                    Panel(p - half, p + half, q + half, q - half, Y + side * s, hazel, Wood, 0x826748);
                }
            }
        }

        // Green timber creeps under its own roof for a generation. The ends
        // stay on their gables and the middle of the ridge comes down.
        void Settle(int first, V plate, V across, V run, float w, float d, float sag)
        {
            for (int i = first; i < vertices.Count; i++)
            {
                ref readonly Vertex v = ref vertices[i];
                V p = new V(v.X, v.Y, v.Z) - plate;
                if (p.Y <= .02f) continue;
                float x = V.Dot(p, across) / (w + RoofVerge), z = V.Dot(p, run) / (d + RoofVerge);
                float loose = Max(0, 1 - x * x) * Max(0, 1 - z * z) * Rules.Ease(p.Y / .5f);
                if (loose > 0) vertices[i] = new Vertex(v, v.Y - sag * loose);
            }
        }

        // Dressed corners on a rubble wall, long and short by turns.
        void Quoins(V root, V outwards, V across, float eave, int stone, ulong key)
        {
            float low = .371f, rise = eave - low;
            int count = (int)Max(2, Round(rise / .33f));
            for (int i = 0; i < count; i++)
            {
                ulong cut = Rules.Stream(key, (ulong)i);
                float foot = low + rise * i / count, top = low + rise * (i + 1f) / count - .008f;
                float one = (i & 1) == 0 ? .41f : .25f, two = .66f - one;
                one += .05f * (Rules.Unit(cut, 1) - .5f); two += .05f * (Rules.Unit(cut, 2) - .5f);
                float proud = .004f + .014f * Rules.Unit(cut, 3);
                int dye = Tint(stone, .88f + .26f * Rules.Unit(cut, 4));
                V corner = root + (outwards + across) * proud;
                V a = Y * foot, b = Y * top;
                Panel(corner - across * one + a, corner + a, corner + b, corner - across * one + b, outwards, Tint(dye, .86f), Matte, dye);
                Panel(corner - outwards * two + a, corner + a, corner + b, corner - outwards * two + b, across, Tint(dye, .86f), Matte, dye);
                Panel(corner - across * one + a, corner - across * one + b, corner - across * one - outwards * .06f + b,
                      corner - across * one - outwards * .06f + a, -across, Tint(dye, .6f), Matte);
                Panel(corner - outwards * two + a, corner - outwards * two + b, corner - outwards * two - across * .06f + b,
                      corner - outwards * two - across * .06f + a, -outwards, Tint(dye, .6f), Matte);
            }
        }

        // Field stone laid to knee height, where splash and barrows wear lime away.
        void Plinth(V p, V n, float width, int stone)
        {
            V u = V.Cross(Y, n) * (width * .5f);
            V foot = p + Y * .30f + n * .030f, top = p + Y * .80f + n * .008f;
            Panel(foot - u, foot + u, top + u, top - u, n, Tint(stone, .74f), Rubble, stone);
            Slab(p + Y * .822f - n * .012f, u * 2, Y * .046f, n * .098f - Y * .022f, Tint(stone, 1.12f), Matte);
        }
    }
}

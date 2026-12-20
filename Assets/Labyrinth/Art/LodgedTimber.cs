using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // The fall split the stem above the heart. Fit the damp bark
        // and newly exposed fibres to the same sections as the contacts.
        void LodgedTimber(LogCrossing log, SiteRecord tree, int parent)
        {
            var atlas = ((ILayeredIsland)island).Atlas;
            var cell = atlas.Land[tree.Cell];
            var stand = atlas.Plants[tree.Cell];
            var plant = new PlantObservation(tree, PlantTier.Tree, Rooting.Bank, tree.Cell, stand.Source,
                                             parent, stand.Canopy, cell.Sun, cell.Moisture);
            int bark = Tint(BoleColour(plant), .83f), split = Mix(bark, 0x211712, .73f);
            int heart = Mix(bark, 0xca7848, .70f), sap = Mix(heart, 0xffdf91, .60f);
            V forward = At(log.Along, 0);
            float length = 2 * log.HalfLength / tree.Height;
            float turn = tree.Direction.Yaw - length;
            const int sides = LogCrossing.Sides, cuts = LogCrossing.Runs * 2;

            V Edge(int i, int j)
            {
                Point at = log.Corner(i, j, out float y);
                return At(at, y);
            }

            V Rib(int k, int j)
            {
                int i = k / 2;
                if (k % 2 == 0) return Edge(i, j);
                float curl = Sin(turn + k * 1.73f + j * 3.81f);
                return V.Lerp(Edge(i, j), Edge(i + 1, j), .5f + .21f * curl);
            }

            // Opening and closing fissures, highest along the sapwood.
            V Grain(int k, int j)
            {
                if (j == 0 || j == 8) return Rib(k, j / 8);
                float t = k / (float)cuts;
                float twist = Sin(turn + 8 * t + j * .61f) + .52f * Sin(17 * t + j * 5.3f);
                float u = j * .125f + .057f * twist;
                // Keep a break in the grain at the centre bearing.
                if (k * 2 == cuts && j == 4) u = .5f;
                float ridge = .018f * (1 - 4 * (u - .5f) * (u - .5f)) + .007f * twist;
                if (k == 0 || k == cuts) return V.Lerp(Rib(k, 0), Rib(k, 1), u);
                return V.Lerp(Rib(k, 0), Rib(k, 1), u) + Y * (ridge - (j == 3 ? .021f : 0));
            }

            int Split(int k, int j)
            {
                float t = k / (float)cuts;
                float grain = Sin(turn + t * 10 + j * .86f);
                float wound = 1 - Abs(j - 3.5f + grain * 1.61f) * .56f;
                float opening = Rules.Ease(wound + .38f * Sin(turn - 13 * t)) * .70f;
                float splinter = Rules.Ease(1 - (1 - t) * (j % 3 + 1) * 2.5f);
                int hue = Mix(j == 2 ? split : bark, j % 2 == 0 ? sap : heart, Max(opening, splinter));
                hue = Mix(hue, 0x545333, Rules.Ease(1.5f - 6 * t + .40f * grain) * .46f);
                return Tint(hue, .88f + .17f * Cos(t * 21 + j * 2 + turn));
            }

            for (int k = 0; k < cuts; ++k)
            {
                for (int j = 0; j < 8; ++j)
                    Panel(Grain(k, j), Grain(k, j + 1), Grain(k + 1, j + 1), Grain(k + 1, j), Y,
                          Split(k, j), Wood, Split(k + 1, j));
                for (int j = 1; j < sides; ++j)
                {
                    int next = (j + 1) % sides;
                    V a = Rib(k, j), b = Rib(k, next), c = Rib(k + 1, next), d = Rib(k + 1, j);
                    V normal = V.Normalize(V.Cross(d - a, b - a));
                    V middle = (a + b + c + d) * .25f;
                    float wet = Rules.Ease(1 - (middle.Y - island.Sample(Horizontal(middle)).Water) * 3);
                    float light = .95f + .13f * Sin(turn + k * .50f + j * 1.6f);
                    int tone = Tint(Mix(bark, 0x333226, wet * .67f), light);
                    V Ridge(int n, V top, V bottom)
                    {
                        float wave = Sin(n * .87f + j * 4.3f + turn);
                        V radial = V.Normalize(V.Cross(forward, bottom - top));
                        return V.Lerp(top, bottom, .5f + .28f * wave) + radial * (.010f + .009f * wave);
                    }
                    V lo = Ridge(k, a, b), hi = Ridge(k + 1, d, c);
                    int shade = Mix(tone, split, .40f);
                    int lint = Mix(tone, heart, .53f * Rules.Ease(light - .23f));
                    Panel(a, lo, hi, d, normal, tone, Wood, Mix(tone, lint, .62f));
                    Panel(lo, b, c, hi, normal, shade, Wood, Mix(shade, tone, .34f));
                    // Branch collars widen into the outer bark. The
                    // broken end sits just proud of the rolled grain.
                    float bearing = k * Divergence + turn;
                    if ((j == 2 || j == 6) && length * k / cuts > .24f && k < cuts - 2 &&
                        Sin(bearing + j) > .94f)
                        Scar(a, b, c, d, normal, tone, split, heart, bearing);
                }
            }
            foreach (int side in Sides)
            {
                int i = side < 0 ? 0 : LogCrossing.Runs;
                for (int j = 1; j < sides - 1; ++j)
                    Tri(Edge(i, 0), Edge(i, j), Edge(i, j + 1), forward * side, heart, Wood, sap);
            }
            TornRoots(log, turn, bark, split, heart);
        }

        void Scar(V a, V b, V c, V d, V normal, int tone, int split, int heart, float turn)
        {
            V center = (a + b + c + d) * .25f;
            V along = (c + d - a - b) * .16f, up = (a + d - b - c) * .24f;
            V PointOn(int i, float size, float lift)
            {
                float t = turn + i * Tau / 8;
                float r = size * (.85f + .11f * Sin(t * 3) + .16f * Cos(turn));
                return center + (along * Cos(t) + up * Sin(t)) * r + normal * lift;
            }
            for (int i = 0; i < 8; i++)
            {
                int j = (i + 1) % 8;
                V outer = PointOn(i, 1, -.002f), next = PointOn(j, 1, -.002f);
                V cut = PointOn(i, .63f, .032f), end = PointOn(j, .63f, .032f);
                V ring = PointOn(i, .42f, .033f), far = PointOn(j, .42f, .033f);
                Panel(outer, next, end, cut, normal, tone, Wood, split);
                Panel(cut, end, far, ring, normal, Mix(heart, tone, .12f), Wood, heart);
                Tri(ring, far, center + normal * .031f, normal, heart, Wood, split);
            }
        }

        // Flared roots run into crushed soil. On the other bank only
        // short, parallel shards are left where the crown broke away.
        void TornRoots(LogCrossing log, float turn, int bark, int split, int heart)
        {
            foreach (int end in Sides)
            for (int j = -3; j <= 3; ++j)
            {
                bool butt = end < 0;
                float twist = .24f * Sin(turn + j);
                float angle = butt ? j * .46f + twist : j * .052f + twist * .18f;
                Point axis = log.Along.Right * Sin(angle) + log.Along * (end * Cos(angle));
                Point seat = (butt ? log.Root : log.Tip) + log.Along.Right * (log.Diameter * j * .083f);
                Point root = seat;
                // Start inside the timber, where it emerges from the
                // fitted bank. The two seats can have different slopes.
                for (int n = 0; n < 16; n++)
                {
                    if (log.Supports(root, out float top) && top > StoneBed(root) + .052f) break;
                    root -= log.Along * (end * .07f);
                }
                float reach = log.Diameter * (butt ? 1.64f + .67f * Sin(turn + 2 * j) :
                    .52f + .34f * Sin(turn + j * Divergence));
                Point delta = seat + axis * reach - root, foot = root;
                float size = log.Diameter * (butt ? .24f : .065f);
                int tone = butt ? Mix(bark, heart, .21f) : Tint(heart, 1.06f + twist);
                int steps = (int)Max(2, Ceiling(delta.Length / .16f));
                for (int i = 0; i < steps; ++i)
                {
                    float t = (i + 1) / (float)steps;
                    Point tip = root + delta * t;
                    if (butt) tip += axis.Right * (size * .5f * Sin(6 * t + turn + j));
                    float thin = 1 - t, thick = thin + 1f / steps;
                    V from = OnBed(foot, .036f * thick), to = OnBed(tip, .036f * thin);
                    foreach (int side in Sides)
                    {
                        Point wide = axis.Right * (size * side);
                        V a = OnBed(foot + wide * thick, -.004f);
                        V b = OnBed(tip + wide * thin, -.004f);
                        if (!Seated(a, from, to) || thin > 0 && !Seated(a, to, b)) continue;
                        int shadow = butt ? split : bark;
                        Tri(a, from, to, Y, side < 0 ? tone : shadow, Wood, tone);
                        if (thin > 0) Tri(a, to, b, Y, shadow, Wood, tone);
                    }
                    foot = tip;
                }
            }
        }
    }
}

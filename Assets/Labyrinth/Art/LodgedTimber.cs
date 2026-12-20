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
            TornRoots(log, tree, bark, split, heart);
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

        // The leading roots shear under the trunk. Those facing away
        // from the fall hold more of their original reach and fork.
        void TornRoots(LogCrossing log, SiteRecord tree, int bark, int split, int heart)
        {
            float size = log.Diameter;
            var fan = new PlantSupport.RootFan(island, tree);
            int earth = Mix(split, 0x67492c, .55f);
            for (int i = 0; i < fan.Count; ++i)
            {
                var arm = fan[i];
                Point ray = arm.Toe - fan.Origin;
                Point radial = ray.Unit;
                float hold = .88f - .61f * Max(0, radial.Dot(log.Along));
                float phase = fan.Turn + i * Divergence;
                Point heel = log.Root + log.Along.Right * (.31f * size * radial.Dot(log.Along.Right));
                if (!UnderBark(heel, log.Along, out Point start)) continue;
                float width = Min(.19f * size, arm.HeelRadius * .42f);
                Point end = log.Root + ray * hold;
                Point fork = Ridge(start, end, width, phase, Mix(bark, heart, .13f), true);
                if (hold < .56f) continue;
                Point spur = arm.HasSpur ? arm.Spur :
                    arm.Bend + ray.Right * (.46f * Sin(phase)) + ray * .25f;
                Ridge(fork, log.Root + (spur - fan.Origin) * hold, width * .38f, phase + 1, bark, true);
            }
            // Splinters follow the grain. The leading side of an
            // oblique break extends farther over the bank. A palm
            // has a compact fibrous heel instead of root arms.
            float shear = Sin(tree.Direction.Yaw + island.Frame.North.Yaw - log.Along.Yaw);
            int fibres = (int)Ceiling(size / .096f);
            float spacing = .67f * size / fibres;
            foreach (int sign in Sides)
            {
                if (sign < 0 && fan.Count > 0) continue;
                Point axis = log.Along * sign;
                Point end = sign < 0 ? log.Root : log.Tip;
                for (int i = 0; i < fibres; ++i)
                {
                    float phase = fan.Turn + i * Divergence + .82f * Sin(.93f * i + shear);
                    float offset = (i + .5f - fibres * .5f) * spacing;
                    Point seat = end + log.Along.Right * offset;
                    float reach = .6f * shear * offset + size * (.068f + .12f * Cos(phase) + .06f * Sin(3 * phase));
                    Point tip = seat + axis * reach + log.Along.Right * (.29f * spacing * Cos(phase));
                    int tone = sign < 0 ? bark : Mix(heart, 0xffdf91, .25f * (1 + Sin(phase)));
                    float width = spacing * (.72f + .21f * Cos(phase));
                    if (UnderBark(seat, -axis, out Point start)) Ridge(start, tip, width, phase, tone, false);
                }
            }

            // Begin inside the wood, just where it leaves the soil.
            // A buried end can hide an entire strip of broken grain.
            bool UnderBark(Point seat, Point inward, out Point start)
            {
                start = seat;
                for (float distance = 0; distance < 2 * size; distance += .07f)
                {
                    start = seat + inward * distance;
                    float ground = StoneBed(start);
                    if (log.Supports(start, out float top) && top > ground + .052f &&
                        log.Blocks(start, ground, start, ground, 0, 0)) return true;
                }
                return false;
            }

            Point Ridge(Point start, Point end, float width, float phase, int tone, bool root)
            {
                Point run = end - start;
                if (run.Length < .10f) return start;
                Point across = run.Unit.Right;
                int steps = (int)Max(3, Ceiling(run.Length / .14f));
                Point fork = start;
                Point Path(float t)
                {
                    float bend = root ? Sin(phase + 6 * t) * .66f + Sin(phase - 10 * t) * .18f : .05f;
                    return start + run * t + across * (width * bend * Sin(PI * t));
                }
                float taper = .72f + .19f * Cos(phase);
                float Breadth(float t) => width * (1 - (root ? .91f * t : taper * t * t * t)) *
                                          (1 + .09f * Sin(phase + t * 15));
                for (int i = 0; i < steps; ++i)
                {
                    float t = i / (float)steps, u = (i + 1f) / steps;
                    Point a = Path(t), b = Path(u);
                    if (i == steps / 2) fork = a;
                    float w = Breadth(t), v = Breadth(u);
                    float lift = root ? .035f : .025f;
                    float h = Min(lift, w * .66f), k = Min(lift, v * .66f);
                    if (i + 1 == steps) k = -.005f;
                    foreach (int sign in Sides)
                    {
                        Point side = across * sign;
                        V from = OnBed(a, h), to = OnBed(b, k);
                        V left = OnBed(a + side * (.60f * w), h * .67f);
                        V right = OnBed(b + side * (.60f * v), k * .67f);
                        int colour = Tint(tone, .90f + .08f * sign + .04f * Cos(phase + 7 * t));
                        int flank = Mix(colour, split, root ? .37f : .16f);
                        // Clods skirt the heavy roots and die away before the new tips.
                        if (root && width > .10f * size)
                        {
                            float Rim(float f) => 1 + (1 - f) * (.92f + .55f * Sin(phase + sign + 17 * f));
                            Strip(OnBed(a, h * .53f), OnBed(b, k * .53f),
                                OnBed(b + side * (Rim(u) * v), -.005f), OnBed(a + side * (Rim(t) * w), -.005f),
                                split, earth, Matte);
                        }
                        Strip(from, to, right, left, colour, flank);
                        Strip(left, right, OnBed(b + side * v, -.006f), OnBed(a + side * w, -.006f), flank, split);
                    }
                }
                return fork;
            }

            void Strip(V a, V b, V c, V d, int light, int dark, int material = Wood)
            {
                if (V.Cross(c - a, d - b).Y < 0) { (a, b) = (b, a); (c, d) = (d, c); }
                if (Seated(a, b, c) && Seated(a, c, d)) Panel(a, b, c, d, Y, light, material, dark);
            }
        }
    }
}

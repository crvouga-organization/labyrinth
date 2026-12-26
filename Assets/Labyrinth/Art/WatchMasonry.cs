using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // A square turret with a round newel. Keep the battered faces inside
        // the old plinth. The reveals, treads and sill are open all the way
        // through, including the back of every loop from the winding stair.
        void SignalTower(GateWatch watch, SiteRecord s, IslandAtlas atlas)
        {
            var state = atlas.Ruins[s.Cell];
            var rock = atlas.Land[s.Source];
            float wet = state.Damp / 255f, crack = state.Fracture / 255f;
            int stone = QuarryStone(rock.Rock), dark = Mix(stone, 0x304039, .32f + .48f * wet);
            int tip = Mix(stone, 0xe9d5aa, .34f), patina = Mix(0x836440, 0x406353, wet);
            float half = watch.Half, face = half - .05f;
            const float bore = GateWatch.Bore;

            foreach (var w in watch.Walls)
            {
                Point side = w.Along.Right;
                V n = At(w.Along, 0), u = At(side, 0);
                float x = (w.Center - watch.Center).Dot(side);
                float lo = Max(-face, x - w.Half.Z), hi = Min(face, x + w.Half.Z);
                float h = w.Top - w.Bottom;
                V Corner(float width, float depth, float high) => At(watch.Center, high) + n * depth + u * width;

                // Alternate long and short return stones. The mortar joints
                // line up across the two jambs on either side of a door.
                int rows = System.Math.Max(1, (int)Round(h / .435f));
                for (int i = 0; i < rows; i++)
                {
                    float a = w.Bottom + i * h / rows, b = w.Bottom + (i + 1) * h / rows;
                    float grain = Vein(s.At, a, rock.Resistance / 255f);
                    float damp = Max(0, 1 - (a - watch.Base) * .72f);
                    int baseCoat = Mix(stone, dark, damp);
                    V l = Corner(lo, face, a), r = Corner(hi, face, a), rise = Y * (b - a);
                    int slices = System.Math.Max(1, (int)Round((hi - lo) / .86f));
                    V prev = l;
                    for (int j = 1; j <= slices; j++)
                    {
                        float set = ((i & 1) == 0 ? .21f : -.21f) + .11f * grain;
                        V end = j == slices ? r : V.Lerp(l, r, (j + set) / slices);
                        bool dressed = j == 1 || j == slices;
                        int shade = Tint(baseCoat, .81f + .16f * grain + (dressed ? .1f : 0));
                        Boss(prev, end, end + rise, prev + rise, n, shade, Mix(shade, tip, .25f), crack, grain, dressed);
                        prev = end;
                    }

                    V p = Corner(Max(lo, -bore), bore, a), q = Corner(Min(hi, bore), bore, a);
                    Panel(p, q, q + rise, p + rise, -n, Tint(baseCoat, .79f), Matte, Mix(baseCoat, tip, .24f));
                }
            }

            // The ledge projects only to the original edge. Four mitres
            // keep the open well below it free of overlapping cap faces.
            foreach (var side in WallSides)
            {
                V n = At(side, 0), u = At(side.Right, 0);
                V l = n - u, r = n + u, top = At(watch.Center, watch.Top);
                V head = top - Y * .19f, under = head - Y * .12f;
                Panel(under + l * face, under + r * face, head + r * half, head + l * half,
                    n, dark, Matte, tip);
                Panel(head + l * half, head + r * half, top + r * half, top + l * half,
                    n, stone, Matte, tip);
                Panel(top + l * bore, top + r * bore, top + r * half, top + l * half, Y, stone, Matte, tip);
            }

            void Reveal(Point normal, float width, float low, float high, bool entry)
            {
                V n = At(normal, 0), u = At(normal.Right, 0);
                V a = At(watch.Center, low), b = At(watch.Center, high);
                V outer = n * face, inner = n * bore, span = u * width;
                Panel(a + outer - span, a + outer + span, a + inner + span, a + inner - span, Y, tip);
                Panel(b + outer - span, b + outer + span, b + inner + span, b + inner - span, -Y, dark);
                foreach (int side in Sides)
                {
                    V p = outer + span * side, q = inner + span * side;
                    Panel(a + p, a + q, b + q, b + p, -u * side, stone, Matte, tip);
                    float size = entry ? .253f : .105f;
                    V axis = u * side * (width + size * .5f) + n * (half - (entry ? .074f : .035f));
                    int count = entry ? 6 : 2;
                    float rise = (high - low) / count;
                    for (int k = 0; k < count; k++)
                        Slab(a + axis + Y * (rise * (k + .5f)), u * size, Y * (rise - .011f), n * .07f,
                            k % 2 == 0 ? tip : Mix(tip, stone, .33f), Matte);
                }
                if (!entry)
                {
                    const float band = .121f;
                    Slab(b + n * (half - .043f) + Y * (band * .5f), u * (2 * (width + band)), Y * band, n * .086f, tip, Matte);
                    Slab(a + n * (half - .043f) - Y * .06f, u * (2 * width + .39f), Y * .12f, n * .086f, tip, Matte);
                    return;
                }

                // The oak frame survives inside the old stone rebate. Keep
                // the flags and the whole measured opening clear. A lintel
                // under the relieving arch carries the old drawbar sockets.
                int oak = Mix(0x785334, 0x423c30, wet);
                V foot = a + n * (half - .106f), crown = b + n * (half - .106f);
                Slab(crown + Y * .127f, u * (2 * width + .61f), Y * .254f, n * .196f, oak);
                foreach (int hand in Sides)
                {
                    V post = foot + u * ((width + .092f) * hand);
                    Slab(post + Y * ((high - low) * .5f), u * .184f, Y * (high - low), n * .196f,
                        Tint(oak, .91f));
                    foreach (float level in new[] { .24f, 1.91f, high - low + .126f })
                    {
                        V pad = post + Y * level + n * .101f;
                        Slab(pad, u * .186f, Y * .083f, n * .008f, patina, Metal);
                        foreach (int pin in Sides)
                        {
                            V bolt = pad + u * (.052f * pin);
                            Spar(bolt, bolt + n * .005f, .017f, .014f, Iron, Metal, 6);
                        }
                    }
                }

                // A shallow fan of voussoirs unloads the timber. The
                // iron pivot sockets and straps outlived the door itself.
                V centre = b + n * face - Y * .292f;
                V Wedge(float angle, float radius) => centre + (n * .05f + (Y * Cos(angle) + u * Sin(angle)) * radius);
                for (int j = -4; j <= 4; j++)
                {
                    float t = j * .218f;
                    V l = Wedge(t - .104f, .87f), r = Wedge(t + .104f, .87f);
                    V q = Wedge(t + .104f, j == 0 ? 1.138f : 1.046f), p = Wedge(t - .104f, j == 0 ? 1.138f : 1.046f);
                    Panel(l, r, q, p, n, j == 0 ? tip : Mix(stone, tip, .41f), Matte, tip);
                    Panel(l, r, r - n * .052f, l - n * .052f, -Y, dark);
                    Panel(p, q, q - n * .052f, p - n * .052f, Y, stone);
                }
                foreach (float offset in new[] { .24f, 1.91f })
                {
                    V hinge = a + Y * offset + n * (face - .119f) - u * (width - .031f);
                    Spar(hinge - Y * .046f, hinge + Y * .124f, .027f, .024f, Iron, Metal, 7);
                    Beam(hinge - u * .039f, hinge, .061f, patina, Metal);
                    Beam(hinge - u * .037f, hinge - u * .037f - n * .153f, .028f, patina, Metal, .073f);
                }
            }
            Reveal(watch.Door, GateWatch.Jamb, watch.Floor, watch.Floor + GateWatch.Lintel, true);
            foreach (var slot in watch.Openings)
                Reveal(slot.Normal, GateWatch.Arrow, slot.Foot, slot.Foot + GateWatch.Light, false);
            // A stone sill ties the entrance to the lowest drum. The last
            // flags turn to meet the surviving road, even on a diagonal.
            V sill = At(watch.SillAt, watch.Floor - .08f);
            Slab(sill - At(watch.Door, 0) * .26f, At(watch.Door.Right, 0) * (GateWatch.Jamb * 2),
                Y * .158f, At(watch.Door, 0) * .52f, tip, Matte);
            void Flags(Point a, Point b)
            {
                float length = a.Distance(b);
                if (length < .16f) return;
                Point way = (b - a).Unit;
                int count = (int)Ceiling(length / .55f);
                for (int i = 0; i < count; i++)
                    foreach (int side in Sides)
                    {
                        Point at = a + (b - a) * ((i + .5f) / count) + way.Right * (side * .265f);
                        Flag(at, way, length / (2 * count) - .008f, .255f, dark, stone, .012f);
                    }
            }
            Flags(watch.SillAt, watch.Entry);
            Flags(watch.Entry, watch.RoadEnd);
            WatchFlight(watch, stone, tip, dark, patina);
        }

        void WatchFlight(GateWatch watch, int stone, int tip, int shade, int metal)
        {
            var stair = watch.Stair;
            V bottom = At(watch.Center, watch.Base), top = At(watch.Center, watch.Top);
            const float core = WindingStair.Core, rim = WindingStair.Rim;
            V Edge(float i, float r, float y) => At(watch.Center + stair.Radial(i) * r, y);

            // The same square plinth supports the corners and the sill.
            // Leave the outer wall faces to the ashlar course above.
            float half = GateWatch.Bore;
            V floor = At(watch.Center, watch.Floor);
            Panel(floor - X * half - Z * half, floor + X * half - Z * half,
                floor + X * half + Z * half, floor - X * half + Z * half, Y, stone, Matte, shade);
            // The inner drums tie the masonry together. Keep the worn
            // treads separate from their supports so light can fall between.
            Spar(bottom, top, core, core, stone, Matte, WindingStair.PerTurn);
            // The upper chain binds the drum where the iron guard starts.
            // A second one protects the base against the opening door.
            foreach (float y in new[] { watch.Floor + .38f, watch.Deck + .12f })
            {
                V ring = At(watch.Center, y);
                Spar(ring - Y * .047f, ring + Y * .047f, core + .011f, core + .011f, metal, Metal, WindingStair.PerTurn, false);
            }
            for (int i = 0; i < stair.End; i++)
            {
                float y = stair.Nosing(i);
                V a = Edge(i, core - .012f, y), b = Edge(i, rim, y);
                V c = Edge(i + 1, rim, y), d = Edge(i + 1, core - .012f, y);
                V down = -Y * stair.Slab;
                V toward = At(stair.Radial(i).Right, 0);
                int color = Mix(stone, tip, i % 3 == 0 ? .38f : .21f);
                // The exposed front edge takes the wear. Keep both ends
                // of the bevel on the radial boundaries of the same wedge.
                bool step = i < stair.Steps;
                V wear = step ? -Y * .021f : V.Zero;
                V heel = step ? V.Lerp(a, d, .13f) : a;
                V toe = step ? V.Lerp(b, c, .13f) : b;
                if (step)
                {
                    Panel(a + wear, b + wear, toe, heel, toward + Y, tip, Matte, Mix(tip, 0xf5e9cd, .46f));
                    Tri(b + wear, toe, b + down, b - a, tip, Matte, shade);
                }
                Panel(heel, toe, c, d, Y, color, Matte, stone);
                Panel(a + down, b + down, c + down, d + down, -Y, shade, Matte, stone);
                Panel(a + wear, b + wear, b + down, a + down, toward, tip, Matte, shade);
                Panel(d, c, c + down, d + down, -toward, stone, Matte, shade);
                Panel(toe, c, c + down, b + down, b - a, stone, Matte, shade);
            }
            for (int i = 0; i < 5; i++)
            {
                Point p = watch.Rail(i);
                Spar(At(p, watch.Deck), At(p, watch.Top), GateWatch.Post, GateWatch.Post, metal, Metal, 7);
            }
            Beam(At(watch.Rail(0), watch.Top - .042f), At(watch.Rail(4), watch.Top - .042f), .08f, metal, Metal);
        }
    }
}

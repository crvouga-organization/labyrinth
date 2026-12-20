using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // A square contact constrains the whole pier. Cut its exposed
        // corners back and carry the drip on a thicker margin. The sill,
        // sentry recess and carving are part of that same surface.
        void Monument(HistoricalSlab pier, SiteRecord s, IslandAtlas atlas)
        {
            bool tower = pier.Kind == Feature.Watchtower;
            bool altar = !tower && s.Subtype == 1;
            float half = pier.Half.X, rise = pier.Top - pier.Bottom;
            var state = atlas.Ruins[s.Cell];
            var bed = atlas.Land[s.Source];
            float fracture = state.Fracture / 255f, hard = bed.Resistance / 255f;
            int stone = QuarryStone(bed.Rock);
            int wet = Mix(stone, 0x384939, .25f + .46f * state.Damp / 255f);
            int worn = Mix(stone, 0xebce99, tower ? .28f : .54f);
            float plinth = Min(.67f, rise * .19f), crown = Min(.47f, rise * .17f);
            V baseAt = At(pier.Center, pier.Bottom);
            V foot = baseAt + Y * plinth, head = baseAt + Y * (rise - crown);
            float wall = rise - plinth - crown;
            float width = half * (tower ? .658f : .582f);
            float depth = half - (tower ? .268f : .197f);
            Point direction = WorkAxis(s.Direction);
            V front = Abs(direction.X) > Abs(direction.Z) ? X * System.MathF.Sign(direction.X) :
                Z * System.MathF.Sign(direction.Z);
            foreach (Point side in WallSides)
            {
                V n = At(side, 0), u = V.Cross(Y, n);
                void Plinth(float h, float x, float to, float z, int heel, int face)
                {
                    V a = baseAt + Y * (plinth * h) + n * x, b = baseAt + Y * (plinth * to) + n * z;
                    Facet(a - u * x, a + u * x, b + u * z, b - u * z, n, heel, face);
                }
                Plinth(0, half, .54f, half, Tint(wet, .79f), wet);
                Plinth(.54f, half, .81f, half - .07f, wet, stone);
                Plinth(.81f, half - .07f, 1, half - .07f, stone, worn);

                V root = foot + n * depth;
                float shoulder = half - .112f;
                float nick = half * (.072f + .035f * fracture);
                float corner = shoulder - nick;
                // Return across the cut corner to the next side. Expose
                // only the annulus of the plinth and the head below the lip.
                void Ring(V center, float r, V outwards)
                {
                    V a = center + n * depth, b = center + n * r;
                    Panel(a - u * width, a + u * width, b + u * width, b - u * width, outwards, wet);
                    foreach (int sign in Sides)
                    {
                        V along = u * sign;
                        V point = center + n * shoulder + along * corner;
                        V rim = b + along * corner;
                        Panel(a + along * width, point, rim, b + along * width, outwards, stone);
                        Tri(point, rim, center + (n + along) * r, outwards, wet);
                    }
                    Tri(center + n * shoulder + u * corner, center + u * shoulder + n * corner,
                        center + (n + u) * r, outwards, stone);
                }
                Ring(foot, half - .07f, Y);
                Ring(head, half - (tower ? .083f : .099f), -Y);
                int rows = (int)Max(1, Round(wall / (tower ? .98f : .69f)));
                V left = root - u * width, right = root + u * width;
                V turn = foot + n * shoulder + u * corner, back = foot + u * shoulder + n * corner;
                V far = foot + n * shoulder - u * corner;
                float shift = 0;
                for (int i = 0; i < rows; ++i)
                {
                    float h = wall * i / rows, y = wall * (i + 1) / rows;
                    float grain = Vein(s.At, foot.Y + h, hard);
                    float loss = i + 1 == rows ? 0 : .021f + .069f * fracture * grain;
                    V bottom = Y * h, top = Y * y;
                    V a = (u + n) * shift, b = (u + n) * loss;
                    int heel = Mix(wet, stone, h / wall), face = Tint(worn, .69f + .27f * grain);
                    Facet(turn + bottom - a, back + bottom - a, back + top - b, turn + top - b, n + u, heel, face);
                    Facet(right + bottom, turn + bottom - a, turn + top - b, right + top, n, heel, face);
                    Facet(left + bottom, far + bottom - (n - u) * shift, far + top - (n - u) * loss,
                          left + top, n, heel, face);
                    shift = loss;
                }

                if (n == front && !tower)
                {
                    CarvedLeaf(root, n, u, width, wall, altar, wet, stone, worn);
                    continue;
                }
                float height = wall;
                if (n == front) height = Lookout(root, n, u, width, wall, stone, wet, worn);
                int courses = (int)Max(1, Round(height / (tower ? .91f : .68f)));
                for (int i = 0; i < courses; ++i)
                {
                    V a = left + Y * (height * i / courses), b = left + Y * (height * (i + 1) / courses);
                    float vein = Vein(s.At, a.Y, hard);
                    int heel = Mix(wet, stone, i / (float)courses);
                    int face = Mix(stone, worn, .67f * vein);
                    if (tower && i + 1 == courses)
                        Header(a, a + u * (2 * width), b + u * (2 * width), b, n, heel, face, fracture, true);
                    else
                    {
                        float cut = width * ((i & 1) != 0 ? .67f : 1.33f);
                        Boss(a, a + u * cut, b + u * cut, b, n, heel, face, fracture, vein, true);
                        Boss(a + u * cut, a + u * (2 * width), b + u * (2 * width), b + u * cut,
                             n, heel, stone, fracture, 1 - vein, true);
                    }
                }
            }
            Cornice(head, half, crown, tower, altar, stone, wet, worn, fracture);
        }

        // Keep the half-width, sill, head and back of the surviving blind
        // slit. Run its jambs under a single lintel with a splayed drip.
        float Lookout(V root, V n, V u, float width, float wall, int stone, int wet, int worn)
        {
            float sill = wall - Min(1.54f, wall * .42f) + .06f, lintel = wall - .182f;
            const float lip = .154f;
            void Band(float low, float x, float high, float z, int face)
            {
                V a = root + Y * low, b = root + Y * high;
                V c = a + n * x, d = b + n * z;
                Panel(c - u * width, c + u * width, d + u * width, d - u * width, n, face);
                foreach (int sign in Sides)
                {
                    V p = u * (width * sign);
                    if (x > 0) Tri(a + p, c + p, b + p, p, stone);
                    if (z > 0) Tri(c + p, d + p, b + p, p, stone);
                }
            }
            Band(sill - .239f, 0, sill - .096f, lip, wet);
            Band(sill - .096f, lip, sill, lip, worn);
            Band(lintel, lip, lintel + .111f, lip, worn);
            Band(lintel + .111f, lip, wall, 0, stone);
            V center = root + Y * sill, height = Y * (lintel - sill);
            V rear = center - n * .224f, extent = u * .28f;
            Panel(rear - extent, rear + extent, rear + extent + height, rear - extent + height, n, 0x282c2b);
            V edge = center + n * lip;
            Panel(rear - extent, rear + extent, edge + extent, edge - extent, Y, wet, Matte, worn);
            Panel(rear - extent + height, rear + extent + height, edge + extent + height, edge - extent + height,
                  -Y, Tint(wet, .74f));
            foreach (int sign in Sides)
            {
                V along = u * sign;
                V a = rear + along * .28f;
                float left = .28f;
                void Jamb(float x, float z, int color)
                {
                    V b = center + along * x + n * z;
                    V facing = n * (x - left) - along * V.Dot(b - a, n);
                    Panel(a, b, b + height, a + height, facing, Tint(color, .73f), Matte, color);
                    if (x > left)
                    {
                        V p = edge + along * left, q = edge + along * x;
                        Panel(a, b, q, p, Y, stone, Matte, worn);
                        Panel(a + height, b + height, q + height, p + height, -Y, wet);
                    }
                    a = b; left = x;
                }
                Jamb(.28f, .088f, Tint(wet, .58f));
                Jamb(.337f, .116f, worn);
                Jamb(.446f, .116f, stone);
                Jamb(.493f, .046f, wet);
                Jamb(.556f, .075f, worn);
                Jamb(width - .089f, .075f, stone);
                Jamb(width, 0, wet);
            }
            return sill - .239f;
        }

        // The existing eight water leaves and the outer shrine's alloy
        // ring share each arris with the bed. Nothing is laid over the cut.
        void CarvedLeaf(V root, V n, V u, float width, float wall, bool altar, int wet, int stone, int worn)
        {
            V center = root + Y * (.5f * wall);
            float size = Min(width, .5f * wall) * .88f;
            int rim = altar ? wet : 0x649080;
            V hub = center + n * .103f;
            V a = default, b = default, c = default, d = default;
            for (int i = 0; i <= 16; ++i)
            {
                float angle = i * Tau / 16;
                float x = i == 16 ? 0 : Sin(angle), y = i == 16 ? 1 : Cos(angle);
                V ray = u * x + Y * y;
                V p = center + (u * (x * width) + Y * (y * (.5f * wall))) / Max(Abs(x), Abs(y));
                V q = center + ray * (size * 1.067f) + n * .054f;
                V r = center + ray * size + n * .021f;
                V s = center + ray * (size * ((i & 1) == 0 ? .94f : .42f)) + n * .047f;
                if (i != 0)
                {
                    Facet(a, p, q, b, n, stone, wet);
                    Panel(b, q, r, c, n, rim, altar ? Matte : Metal);
                    Facet(c, r, s, d, n, wet, Tint(stone, .77f));
                    V tip = (i & 1) == 0 ? s : d;
                    V ridge = V.Lerp(hub, tip, .65f) + n * .063f;
                    Tri(hub, (i & 1) == 0 ? d : s, ridge, n, stone, Matte, worn);
                    Tri(tip, (i & 1) == 0 ? d : s, ridge, n, worn);
                }
                a = p; b = q; c = r; d = s;
            }
        }

        // The drip comes forward in three steps from the shaft. The outer
        // shrine has a raised moulding. The screened altar, low enough to see
        // into, has a dished stone bowl instead of a second vertical emblem.
        void Cornice(V head, float half, float rise, bool tower, bool altar,
                     int stone, int wet, int worn, float fracture)
        {
            float step = tower ? .083f : .099f;
            V top = head + Y * rise, baseOfBowl = head + Y * (rise * (altar ? .43f : .68f));
            int patina = Mix(stone, wet, .38f + .55f * fracture);
            float gouge = fracture * (tower ? .056f : .029f);
            float lip = half - .022f - gouge;
            float throat = half * (tower ? .71f : altar ? .66f : .61f);
            float root = half - step;

            foreach (V n in new[] { X, -X, Z, -Z })
            {
                V u = V.Cross(Y, n), left = n - u, right = n + u;
                void Band(float low, float a, float high, float b, int from, int to)
                {
                    V p = head + Y * (rise * low), q = head + Y * (rise * high);
                    Facet(p + left * a, p + right * a, q + right * b, q + left * b, n, from, to);
                }
                Band(0, root, .12f, root, wet, stone);
                Band(.12f, root, .34f, half, patina, worn);
                Band(.34f, half, .47f, half, stone, worn);
                Band(.47f, half, .53f, half - .035f, worn, wet);
                const int segments = 4;
                for (int i = 0; i < segments; i++)
                {
                    V a = n + u * (2f * i / segments - 1), b = a + u * (2f / segments);
                    V c = top + a * lip, d = top + b * lip;
                    V e = head + Y * (.53f * rise) + a * (half - .035f);
                    V f = head + Y * (.53f * rise) + b * (half - .035f);
                    int shade = i < 2 ? stone : Mix(stone, worn, .21f);
                    float notch = gouge * ((i & 1) == 0 ? 1 : .46f);
                    V h = top - Y * (rise * .12f + notch) + a * half;
                    V j = top - Y * (rise * .12f + gouge * ((i & 1) == 0 ? .46f : 1)) + b * half;
                    Facet(e, f, j, h, n, patina, shade);
                    Facet(h, j, d, c, n, shade, worn);
                    V l = (tower ? a : V.Normalize(a)) * throat;
                    V r = (tower ? b : V.Normalize(b)) * throat;
                    Panel(c, d, top + r, top + l, Y, worn, Matte, shade);
                    float taper = altar ? .51f : .94f;
                    V low = baseOfBowl + l * taper, high = baseOfBowl + r * taper;
                    Facet(low, high, top + r, top + l, -n, wet, shade);
                    Tri(low, high, baseOfBowl, Y, patina, Matte, wet);
                }
            }
        }
    }
}

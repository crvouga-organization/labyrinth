using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        const float JambWidth = 1.2f;

        // The measured gap locates the plumb edge. Replace only a return
        // which actually lands at a portal, even for the short screen wall.
        int DoorGuides(IslandAtlas atlas, Block block, Point along, float half, float width,
                       float low, float high, int stone, float decay)
        {
            if (half >= Stonework.Bay * .5f) return 0;
            Works works = island.Works;
            foreach (var s in atlas.Ancients.Sites)
            {
                if (s.Kind != Feature.Gate) continue;
                Portal gate = s.Subtype switch
                {
                    0 => works.Entrance,
                    1 => works.Lock,
                    2 => works.Shortcut,
                    _ => works.Sluice
                };
                Point gap = gate.Center - block.Center;
                int sign = gap.Dot(along) < 0 ? -1 : 1;
                Point edge = block.Center + along * (sign * half);
                Point inward = along * sign;
                if ((edge + inward * gate.HalfWidth).Distance(gate.Center) > .001f) continue;
                GateSize leaf = s.Subtype == 0 ? GateSize.Outer : s.Subtype == 3 ? GateSize.Sluice : GateSize.Grille;
                GatePier(edge, -inward, width, gate, leaf, low, high, stone, decay);
                return sign;
            }
            return 0;
        }

        void GatePier(Point edge, Point into, float width, Portal gate, GateSize leaf,
                      float low, float high, int stone, float decay)
        {
            V axis = At(into, 0), front = At(gate.Outward, 0);
            float bearing = width - Mortar, seat = Min(high - .64f, gate.Base + .49f);
            float cap = Min(high, gate.Base + leaf.Height);
            float rise = cap - seat;
            V foot = At(edge, low) + axis * Mortar;
            V toe = foot + Y * (seat - low);
            V head = toe + Y * rise;
            int deep = Mix(stone, 0x3d5144, .62f), pale = Mix(stone, 0xe9cd94, .51f);
            // Opening return, from the buried heel to the cap of this wall.
            int count = (int)Max(1, Round((high - low) / .91f));
            float step = (high - low) / count;
            for (int j = 0; j < count; ++j)
                DressedStone(foot - front * bearing + Y * (step * j), front, -axis,
                    2 * bearing, step, j == 0 ? deep : stone, j == 0 ? Tint(deep, .72f) : deep, decay, .5f);

            foreach (int side in Sides)
            {
                V n = front * side;
                DressedStone(foot + n * bearing, axis, n, JambWidth, seat - low, deep,
                             Tint(deep, .74f), decay, .72f);
                V baseAt = toe + n * bearing;
                const float shoulder = .26f, setback = .17f;
                float clear = JambWidth - 2 * shoulder;
                V a = baseAt + axis * shoulder, b = a + axis * clear;
                Slab((a + b) * .5f + Y * (rise * .5f) - n * (setback + .04f),
                     axis * clear, Y * rise, n * .08f, deep, Matte);
                int courses = (int)Max(1, Round(rise / .82f));
                float h = rise / courses;
                foreach (int flute in Sides)
                {
                    V start = flute < 0 ? baseAt : b;
                    for (int j = 0; j < courses; ++j)
                        DressedStone(start + Y * (j * h), axis, n, shoulder, h,
                                     stone, Tint(stone, .75f), decay, .46f);
                    V jamb = flute < 0 ? a : b;
                    Panel(jamb, jamb + Y * rise, jamb + Y * rise - n * setback,
                          jamb - n * setback, -axis * flute, stone, Matte, deep);
                }

                V center = (a + b) * .5f;
                V sill = center - n * .063f;
                Slab(sill + Y * .085f, axis * clear, Y * .17f, n * .213f, stone, Matte);
                Slab(sill + Y * (rise - .141f), axis * clear, Y * .282f, n * .214f, pale, Matte);
                V socket = sill + Y * .17f;
                for (int j = -1; j <= 1; j++)
                {
                    V rib = socket + axis * (.205f * j);
                    Spar(rib, rib + Y * (rise - .452f), .105f, .086f,
                         j == 0 ? pale : stone, Matte, 7, false);
                }
                V boss = center + Y * (rise * .66f) - n * .015f;
                Slab(boss - n * .033f, axis * .649f, Y * .645f, n * .108f, deep, Matte);
                Relief(boss + n * .021f, axis, n, .261f, stone, pale);

                // The deep outer shutter is wider than the wall. Its rub
                // plates bear directly on the reveal, inside the masonry.
                float slot = Min(bearing - .095f, leaf.HalfDepth + .073f);
                V guide = At(edge, gate.Base) + n * slot + axis * .047f;
                float travel = cap - gate.Base;
                Slab(guide + Y * (travel * .5f), axis * .074f, Y * travel, n * .134f, Iron, Metal);
                Slab(guide - axis * .039f + Y * (travel * .5f), axis * .012f,
                     Y * travel, n * .041f, 0xb48750, Metal);
                if (high > cap + .001f)
                {
                    int above = (int)Max(1, Round((high - cap) / 1.49f));
                    float height = (high - cap) / above;
                    for (int j = 0; j < above; ++j)
                        HighStone(head + n * bearing + Y * (j * height), axis, n,
                                  JambWidth, height, stone, deep, decay);
                }
            }
        }

        // The transverse headers bear in both walls. The planks are
        // continuous over each header, below a thin earthen weathering bed.
        void GalleryRoof(HistoricalSlab roof, Point through, RuinCell state)
        {
            V u = At(through.Right, 0), v = At(through, 0);
            float length = 2 * roof.Half.X, span = 2 * roof.Half.Z;
            float depth = roof.Top - roof.Bottom, beam = depth * .66f;
            V mid = At(roof.Center, roof.Bottom);
            int wet = Mix(0x89654b, 0x464338, state.Damp / 255f);
            int planks = Mix(0xb49665, 0x776a53, state.Damp / 255f);
            int bays = (int)Max(1, Round(length * .5f));
            float pitch = length / bays;
            for (int i = 0; i < bays; ++i)
            {
                V header = mid + v * ((i + .5f) * pitch - length * .5f);
                Slab(header + Y * ((beam + .009f) * .5f), u * span, Y * (beam - .009f), v * .33f, wet);
                foreach (int side in Sides)
                {
                    V tip = header + u * ((span * .5f - .89f) * side);
                    Slab(tip + Y * (beam * .5f), u * .102f, Y * beam, v * .35f, 0x48584f, Metal);
                }
            }
            float cover = depth - beam;
            V bed = mid + Y * beam;
            // A common fascia binds the plank ends. Carry just the outer
            // shell of the weathering course over the boards. Its underside
            // and the individual end grain are buried in the assembly.
            V edge = u * roof.Half.Z, eave = v * roof.Half.X, cap = Y * cover;
            V reach = eave - v * .12f;
            Panel(bed - edge - eave + cap, bed + edge - eave + cap, bed + edge + eave + cap,
                  bed - edge + eave + cap, Y, 0x615542);
            foreach (int side in Sides)
            {
                V end = bed + eave * side, lip = bed + reach * side, verge = bed + edge * side;
                Panel(end - edge, end + edge, end + edge + cap, end - edge + cap,
                      v * side, wet, Wood, planks);
                Panel(end - edge, end + edge, lip + edge, lip - edge, -Y, wet, Wood, Tint(wet, .78f));
                Panel(lip - edge, lip + edge, lip + edge + cap * .58f, lip - edge + cap * .58f,
                      -v * side, wet, Wood);
                Panel(verge - eave, verge + eave, verge + eave + cap, verge - eave + cap,
                      u * side, wet, Wood, planks);
            }
            // Four boards to a two-metre bay. The two sides of a cut meet
            // at the same recessed joint all the way between the fascias.
            int boards = (int)Max(1, Round(span * 2));
            float width = span / boards;
            for (int j = 0; j < boards; ++j)
            {
                V start = bed + u * (j * width - roof.Half.Z);
                V end = bed + u * ((j + 1) * width - roof.Half.Z);
                float tone = Abs(2 * j + 1 - boards) / (float)boards;
                V a = j == 0 ? start : start + u * .014f;
                V b = j + 1 == boards ? end : end - u * .014f;
                int cut = Mix(planks, wet, tone);
                Panel(a - reach, b - reach, b + reach, a + reach, -Y, cut, Wood, Tint(cut, .88f));
                if (j + 1 == boards) break;
                V recess = end + cap * .58f, next = end + u * .014f;
                Panel(b - reach, b + reach, recess + reach, recess - reach,
                      -Y, wet, Wood, Tint(wet, .51f));
                Panel(next - reach, next + reach, recess + reach, recess - reach,
                      -Y, wet, Wood, Tint(wet, .51f));
            }
        }

        // Longitudinal beams and transversely pinned planks. The tread
        // meets the contact height along the crown and sheds rain outwards.
        void TimberSpan(HistoricalSlab deck, RuinCell state)
        {
            float length = 2 * deck.Half.X;
            V u = At(deck.Along, 0), v = At(deck.Along.Right, 0);
            V root = At(deck.Center, deck.Bottom);
            float thickness = deck.Top - deck.Bottom, beam = thickness * .68f;
            int wet = Mix(0x886e52, 0x4e5148, state.Damp / 255f);
            int worn = Mix(0xc29d67, 0x92836a, state.Damp / 255f);
            for (int j = -2; j <= 2; ++j)
            {
                V girder = root + v * ((deck.Half.Z - .179f) * j * .5f);
                Slab(girder + Y * (beam * .5f), u * length, Y * beam, v * .312f, wet);
            }
            int boards = (int)Max(1, Round(length / .349f));
            float pitch = length / boards;
            V top = At(deck.Center, deck.Top);
            float height = thickness - beam;
            for (int k = 0; k < boards; ++k)
            {
                float x = (k + .5f) * pitch - deck.Half.X;
                float bearing = 1 - Rules.Ease((deck.Half.X - Abs(x)) / 1.94f);
                V p = top + u * x;
                int crown = Mix(worn, wet, .56f * bearing);
                V tread = u * (pitch * .5f - .014f), baseAt = p - Y * height;
                V seat = u * (pitch * .5f - .004f), flank = v * deck.Half.Z;
                Panel(baseAt - seat - flank, baseAt + seat - flank, baseAt + seat + flank,
                      baseAt - seat + flank, -Y, wet, Wood);
                foreach (int side in Sides)
                {
                    V end = baseAt + flank * side;
                    V lip = p + flank * side - Y * .012f;
                    Panel(p - tread, p + tread, lip + tread, lip - tread, Y, crown, Wood, wet);
                    Panel(end - seat, end + seat, lip + tread, lip - tread, v * side, wet, Wood, crown);
                    foreach (int face in Sides)
                        Panel(baseAt + seat * face, end + seat * face, lip + tread * face, p + tread * face,
                              u * face, Tint(wet, .51f), Wood, wet);
                    V pin = p + flank * (side * .88f);
                    Spar(pin - Y * .028f, pin - Y * .004f, .029f, .029f, 0x64583f, Metal, 6);
                }
            }
        }

        void Monument(HistoricalSlab pier, SiteRecord s, IslandAtlas atlas)
        {
            bool tower = pier.Kind == Feature.Watchtower;
            bool altar = !tower && s.Subtype == 1;
            V baseAt = At(pier.Center, pier.Bottom);
            float half = pier.Half.X, rise = pier.Top - pier.Bottom;
            var state = atlas.Ruins[s.Cell];
            int stone = QuarryStone(atlas.Land[s.Source].Rock);
            int wet = Mix(stone, 0x384939, .25f + .46f * state.Damp / 255f);
            int worn = Mix(stone, 0xebce99, tower ? .24f : .54f);
            float plinth = Min(.67f, rise * .19f), crown = Min(.47f, rise * .17f);
            V foot = baseAt + Y * plinth, head = baseAt + Y * (rise - crown);
            float wall = rise - plinth - crown;
            // A square contact constrains the stone. The deepest reveal faces
            // the approach, even where it meets a corner of the tower.
            Point direction = WorkAxis(s.Direction);
            Point aim = Abs(direction.X) > Abs(direction.Z)
                ? new Point(System.MathF.Sign(direction.X), 0) : new Point(0, System.MathF.Sign(direction.Z));
            V front = At(aim, 0), right = At(aim.Right, 0);
            // Bed, battered foot and fillet share their horizontal edges.
            foreach (V n in new[] { front, -front, right, -right })
            {
                V u = V.Cross(Y, n);
                V low = baseAt + n * half, a = low + Y * (plinth * .54f);
                V b = a + Y * (plinth * .27f) - n * .07f;
                V c = foot + n * (half - .07f);
                Panel(low - u * half, low + u * half, a + u * half, a - u * half,
                      n, Tint(wet, .79f), Matte, wet);
                Panel(a - u * half, a + u * half, b + u * (half - .07f), b - u * (half - .07f),
                      n, wet, Matte, stone);
                Panel(b - u * (half - .07f), b + u * (half - .07f), c + u * (half - .07f),
                      c - u * (half - .07f), n, stone, Matte, worn);
            }
            V ledge = X * (half - .07f), flank = Z * (half - .07f);
            Panel(foot - ledge - flank, foot + ledge - flank, foot + ledge + flank, foot - ledge + flank, Y, wet);
            float side = half - (tower ? .102f : .145f);
            foreach (V n in new[] { front, -front, right, -right })
            {
                V u = V.Cross(Y, n);
                V left = foot + (n - u) * side;
                if (!altar)
                {
                    // Bonded quoins frame the sentry slit. Each moulding
                    // has a square-backed foot and carries the drip above.
                    float trim = tower ? .082f : .109f;
                    V post = left - (n - u) * (tower ? .049f : .031f);
                    Turn(post, Matte, 7, (0, trim, wet), (wall * .081f, trim, wet),
                         (wall * .109f, trim * .75f, worn), (wall * .851f, trim * .68f, stone),
                         (wall * .89f, trim * .91f, worn), (wall * .94f, trim, stone), (wall, trim, worn));
                }
                float lookout = Min(1.54f, wall * .42f);
                float shaft = tower && n == front ? wall - lookout : wall;
                int rows = (int)Max(1, Round(shaft / (tower ? .747f : .71f)));
                for (int j = 0; j < rows; ++j)
                {
                    float step = shaft / rows;
                    float cut = side * (1 + ((j & 1) == 1 ? -.23f : .23f));
                    V bed = left + Y * (j * step);
                    float t = (j + 1f) / rows;
                    int heel = Mix(wet, stone, t * .89f);
                    int face = Mix(stone, worn, t);
                    DressedStone(bed, u, n, cut, step, face, heel, state.Fracture / 255f, t);
                    DressedStone(bed + u * cut, u, n, side * 2 - cut, step,
                                 stone, heel, state.Fracture / 255f, 1 - t);
                }
                if (n != front) continue;
                V center = left + u * side;
                if (tower)
                {
                    V opening = center + Y * shaft;
                    float width = .28f;
                    foreach (int sign in Sides)
                    {
                        V towards = u * sign;
                        V edge = opening + towards * width;
                        DressedStone(edge, towards, n, side - width, lookout, stone,
                                     wet, state.Fracture / 255f, .54f);
                        Panel(edge, edge + Y * lookout, edge + Y * lookout - n * .39f, edge - n * .39f,
                              -towards, stone, Matte, 0x302e28);
                    }
                    Slab(opening - n * .423f + Y * (lookout * .5f), u * (.56f), Y * lookout,
                         n * .066f, 0x282c2b, Matte);
                    Slab(opening - n * .19f, u * .79f, Y * .12f, n * .55f, worn, Matte);
                    Slab(opening + Y * (lookout - .091f) - n * .17f, u * 1.1f,
                         Y * .182f, n * .513f, worn, Matte);
                    foreach (int sign in Sides)
                    {
                        V jamb = opening + u * (sign * .362f) + n * .016f;
                        Slab(jamb + Y * (lookout * .5f - .061f), u * .13f,
                             Y * (lookout - .242f), n * .111f, wet, Matte);
                        V sill = jamb + n * .026f;
                        Slab(sill - Y * .167f, u * .11f, Y * .214f, n * .09f, stone, Matte);
                    }
                }
                else
                {
                    V axis = center + Y * (wall * .497f);
                    float radius = Min(wall * .371f, side * (altar ? .574f : .601f));
                    Slab(axis + n * .045f, u * (radius * 2.3f), Y * (radius * 2.3f), n * .077f, wet, Matte);
                    V face = axis + n * .083f;
                    if (!altar)
                    {
                        Hoop(face, u, Y, radius, .025f, 0x649080, Metal);
                        float column = 1.23f * radius;
                        foreach (int sign in Sides)
                        {
                            V flute = axis + u * (sign * column) + n * .043f;
                            Turn(flute - Y * (wall * .497f), Matte, 7,
                                 (0, .086f, wet), (wall * .14f, .086f, wet), (wall * .19f, .059f, stone),
                                 (wall * .85f, .059f, worn), (wall * .91f, .082f, stone), (wall, .089f, worn));
                        }
                    }
                    Relief(face, u, n, radius * (altar ? 1.03f : .86f), stone, worn);
                }
            }
            Cornice(head, half, crown, tower, s.Subtype == 1, stone, wet, worn, state.Fracture / 255f);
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
            V x = X * root, z = Z * root;
            Panel(head - x - z, head + x - z, head + x + z, head - x + z, -Y, wet);

            foreach (V n in new[] { X, -X, Z, -Z })
            {
                V u = V.Cross(Y, n), left = n - u, right = n + u;
                void Band(float low, float a, float high, float b, int from, int to)
                {
                    V p = head + Y * (rise * low), q = head + Y * (rise * high);
                    Panel(p + left * a, p + right * a, q + right * b, q + left * b, n, from, Matte, to);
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
                    Panel(e, f, j, h, n, patina, Matte, shade);
                    Panel(h, j, d, c, n, shade, Matte, worn);
                    V l = (tower ? a : V.Normalize(a)) * throat;
                    V r = (tower ? b : V.Normalize(b)) * throat;
                    Panel(c, d, top + r, top + l, Y, worn, Matte, shade);
                    float taper = altar ? .51f : .94f;
                    V low = baseOfBowl + l * taper, high = baseOfBowl + r * taper;
                    Panel(low, high, top + r, top + l, -n, wet, Matte, shade);
                    Tri(low, high, baseOfBowl, Y, patina, Matte, wet);
                }
            }
        }
    }
}

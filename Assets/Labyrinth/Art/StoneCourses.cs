using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        const float BeamSeat = .49f;

        enum BedCut : byte { Foundation, Split, Facing, Through, Pairs, Breaking, Tie, Liner, Belt }

        float WeatherFace(Point normal, byte wind)
        {
            float driven = island is IRockSurvey rock ? Max(0, -normal.Dot(rock.PrevailingWind)) : 0;
            return (.25f + .75f * driven) * wind / 255f;
        }

        // Each side serves the room it fronts. The arrises meet the square
        // returns at full thickness. Cut back the field between them, keeping
        // the boss, battered foot and drip inside the fitted collision face.
        sealed class WallFace
        {
            readonly Workshop shop;
            readonly IslandAtlas atlas;
            readonly StoneArm arm;
            readonly Point face, source;
            readonly V u, n, mid;
            readonly float end, head, foot, floor, left, right, wing, barrel;
            readonly float load, haul, scale, highBond, exposure, salt;
            readonly SiteRecord roof, cargo;
            readonly bool bank, store, water, sled, court, gallery, close, covered, plate;
            int row;

            public WallFace(Workshop shop, IslandAtlas atlas, StoneArm arm, Point normal, WallBay room, float highBond)
            {
                this.shop = shop;
                this.atlas = atlas;
                this.arm = arm;
                this.highBond = highBond;
                u = At(arm.Along, 0);
                n = At(normal, 0);
                mid = At(arm.Wall.Center, 0);
                end = arm.End;
                head = arm.Spring;
                foot = arm.Foot;
                face = arm.Wall.Center + normal * WallRadius;
                floor = shop.StoneBed(face);
                left = arm.Left?.Shoulder(normal, head) ?? 0;
                right = arm.Right?.Shoulder(normal, head) ?? 0;
                bank = room.Use == WallUse.Bank && !arm.Screen && room.Original.Kind != Feature.Roof;
                store = room.Use == WallUse.Store;
                water = room.Use == WallUse.Water;
                cargo = room.Load;
                sled = room.Use == WallUse.Sled;
                close = water || store || sled;
                court = room.Use == WallUse.Yard;
                gallery = room.Use == WallUse.Gallery;
                covered = room.Cover.Kind == Feature.Roof;
                roof = covered ? room.Cover : room.Original;
                plate = roof.Kind == Feature.Roof && roof.Y + roof.Height < head;
                wing = Min(1, end * .39f);
                // Leave room for the drip within the measured arris.
                // A bare bank can take a deeper rebate than a lining.
                barrel = arm.Screen ? .575f :
                    bank ? .498f + .034f * arm.Hard : .550f + .027f * arm.Hard;
                load = Rules.Ease((head - floor - 3) / 13);
                // Wider beds arrive along easier, well used links.
                // A bank without a haul route retains the broad local cut.
                haul = room.Traffic * Stonework.Bay / Max(room.Haul, Stonework.Bay);
                scale = shop.bond * (room.Traffic == 0 ? 1.05f : .83f + .27f * haul);
                source = shop.island.Frame.ToGeographic(face);
                var land = atlas.Land[arm.Ruin.Cell];
                exposure = shop.WeatherFace(normal, land.Wind);
                salt = land.Salt / 255f;
            }

            public void Build()
            {
                float at = close || plate ? Lining() : Bank();
                if (at >= head) return;

                // Through courses from the fit remain one thickness high. The
                // less worked stone between them follows the resistance of the
                // parent bed. No full layer is added to a broken remnant.
                float upper = Max(at, head - arm.Lifts * Stonework.Thickness);
                float belt = 0;
                if (!arm.Screen && upper - at > Stonework.Bay / 2)
                {
                    Point normal = arm.Along.Right;
                    float low = at + 2 * Stonework.Thickness;
                    float high = upper - Stonework.Thickness;
                    float seam = arm.Left?.Cross(normal, low, high) ?? low;
                    seam = arm.Right?.Cross(normal, seam, high) ?? seam;
                    if (seam > low) belt = seam;
                }
                if (belt > 0)
                {
                    float bed = belt - Stonework.Thickness * (.58f + .28f * arm.Hard);
                    Rockwork(at, bed);
                    Course(bed, barrel, belt, barrel, 2.21f, BedCut.Belt);
                    at = belt;
                }
                Rockwork(at, upper);
                for (int k = 0; k < arm.Lifts; ++k)
                {
                    float high = k + 1 == arm.Lifts ? head : upper + (k + 1) * Stonework.Thickness;
                    Course(upper + k * Stonework.Thickness, barrel, high, high == head ? WallRadius : barrel,
                           2.41f, k == 0 && arm.Lifts > 1 ? BedCut.Belt : BedCut.Through);
                }
            }

            void Rockwork(float at, float upper)
            {
                int count = (int)Max(1, Round((upper - at) / ((1.49f + .68f * arm.Hard) * highBond)));
                float baseY = at;
                for (int k = 0; k < count; ++k)
                {
                    bool key = k + 2 < count && (!close || k > 1);
                    if (key) ++k;
                    float high = k + 1 == count ? upper : at + (upper - at) * (k + 1) / count;
                    if (k + 1 < count) high += (Vein(source, high, arm.Hard) - .5f) * .67f;
                    Course(baseY, barrel, high, high == head ? WallRadius : barrel,
                           2.71f, key ? BedCut.Breaking : BedCut.Split);
                    baseY = high;
                }
            }

            // A shallow bed protects the foot. The court carries ties
            // immediately above it. A high retaining wall needs them too.
            float Bank()
            {
                float flat = Min(head - 1.15f, floor - .32f);
                if (flat - foot < .59f) flat = foot;
                float toe = barrel, shoulder = floor + (court ? 2.18f : gallery ? 2.88f : 2.57f) + .78f * arm.Hard;
                if (bank)
                {
                    // The projecting heel spreads the load across the
                    // grade. Base the split on the high side of this
                    // ledge, leaving room for the dressed stone face.
                    float a = shop.StoneBed(face - arm.Along * end);
                    float b = shop.StoneBed(face + arm.Along * end);
                    float rock = Max(floor, Max(a, b)), rise = rock - Min(floor, Min(a, b));
                    float depth = Stonework.Thickness * (1 + arm.Hard - arm.Loss);
                    shoulder = rock + depth + Min(Stonework.Thickness, rise);
                    toe = WallRadius - .045f;
                }
                Course(foot, barrel, flat, toe, 2.94f, BedCut.Foundation);
                float at = Min(head - .26f, shoulder);
                Course(flat, toe, at, barrel, 2.1f, BedCut.Pairs);
                if (!arm.Screen && head - at > 2.15f && (court || load > .39f))
                {
                    float tie = at + Stonework.Thickness * (.68f + .32f * load);
                    Course(at, barrel, tie, barrel, 1.51f, BedCut.Tie);
                    at = tie;
                }
                return at;
            }

            // Close-set lining stones in the store and water courts.
            // A surviving roof determines the seat, down to each mortise.
            float Lining()
            {
                float lintel = plate ? roof.Y : Min(head - .32f, floor + 2.42f + .76f * arm.Hard);
                float band = Min(.53f, (lintel - foot) * .23f);
                float ledge = lintel - band;
                // Keep a smooth, massive dado as high as the working
                // load, then return to the ordinary bond. In the other
                // chambers protect just the foot of the upright slabs.
                float height = cargo.Kind == Feature.Mechanism ? cargo.Y + cargo.Height : floor + .69f;
                float baseAt = Rules.Clamp(height - .16f, foot + .31f, ledge - .56f);
                float plinth = sled ? .623f : water ? .616f : .600f;
                if (sled)
                {
                    Course(foot, plinth, baseAt - .22f, plinth, 3.21f, BedCut.Foundation);
                    Course(baseAt - .22f, plinth, baseAt, plinth, 2.74f, BedCut.Through);
                }
                else Course(foot, plinth, baseAt, plinth, water ? 2.09f : 2.85f, BedCut.Foundation);
                float at = baseAt + .16f;
                Course(baseAt, plinth, at, barrel, 2.07f, BedCut.Through);
                if (water) Course(at, barrel, ledge, barrel, 2.13f, BedCut.Liner);
                else if (sled) Course(at, barrel, ledge, barrel, 1.83f, BedCut.Tie);
                else
                {
                    int rows = (int)Max(1, Round((ledge - at) / (store ? 2.65f : 1.09f + .35f * arm.Hard)));
                    for (int k = 0; k < rows; ++k)
                        Course(at + (ledge - at) * k / rows, barrel, at + (ledge - at) * (k + 1) / rows,
                            barrel, store ? .97f : 2.24f, BedCut.Facing);
                }
                float brow = plate || store ? WallRadius : .618f;
                if (store)
                {
                    // Leave a plumb bed under the ends of the roof
                    // timbers. A ramp up to the arris leaves a thin lip.
                    float step = ledge + band * (plate ? .48f : .69f);
                    float seat = plate ? ledge + band * .78f : lintel;
                    Course(ledge, barrel, step, barrel, 1.36f, BedCut.Tie);
                    Course(step, barrel, seat, brow, 2.6f, BedCut.Foundation);
                    if (plate) Course(seat, brow, lintel, brow, 2.6f, BedCut.Through);
                }
                else
                {
                    Course(ledge, barrel, ledge + band * .44f, brow, 3.54f, BedCut.Foundation);
                    Course(ledge + band * .44f, brow, lintel, brow, 2.28f, BedCut.Through);
                }
                if (plate) lintel += Landing(lintel);
                at = Min(lintel + .24f, head);
                Course(lintel, brow, at, at == head ? WallRadius : barrel, 3.4f, BedCut.Split);
                return at;
            }

            float Landing(float lintel)
            {
                // An end wall meets the raked fascia. The header
                // sockets belong only to the walls along the gallery.
                if (Abs(shop.WorkAxis(roof.Direction).Dot(arm.Along)) < .99f)
                {
                    Course(lintel, WallRadius, lintel + roof.Height, WallRadius, 2.6f, BedCut.Through);
                    return roof.Height;
                }
                // Partition the actual landing at the two arrises of
                // every timber. Omit the buried stone behind each end.
                V rise = Y * (roof.Height * BeamFraction);
                V a = mid + Y * lintel + n * WallRadius;
                V b = a - n * (WallRadius - BeamSeat);
                void Rebate(float x, float z, bool opening)
                {
                    V l = a + u * x, r = a + u * z;
                    if (covered && opening) return;
                    if (!covered && !opening)
                    {
                        shop.Panel(l, r, r + rise, l + rise, n, Tint(arm.Rock, .78f), Matte, arm.Rock);
                        return;
                    }
                    V g = b + u * Min(end - .142f, z), h = b + u * Max(.142f - end, x);
                    shop.Panel(l, r, g, h, Y, arm.Rock);
                    shop.Panel(h, g, g + rise, h + rise, n, Tint(arm.Rock, .59f));
                    shop.Panel(l + rise, r + rise, g + rise, h + rise, -Y, Tint(arm.Rock, .52f));
                    if (opening || x == -end) shop.Panel(l, h, h + rise, l + rise, u, arm.Rock);
                    if (opening || z == end) shop.Panel(r, g, g + rise, r + rise, -u, arm.Rock);
                }
                float length = roof.Radius * 2, start = -end;
                int bays = HeaderCount(length);
                for (int i = 0; i < bays; ++i)
                {
                    float x = (i + .5f) * (length / bays) - roof.Radius;
                    Rebate(start, x - BeamWidth / 2, false);
                    Rebate(x - BeamWidth / 2, x + BeamWidth / 2, true);
                    start = x + BeamWidth / 2;
                }
                Rebate(start, end, false);
                return covered ? roof.Height : rise.Y;
            }

            float Shoulder(float at, float breadth)
            {
                if (plate && at >= roof.Y - .001f && at <= roof.Y + roof.Height + .001f)
                    return .142f;
                float spread = Rules.Ease(1 - (at - floor) / (3.1f + 4.9f * load));
                float level = Vein(source, at, arm.Hard);
                return (.16f + breadth * (.37f + .69f * level + 1.09f * spread + .34f * load)) * wing;
            }

            // Project the broken edge of the coping down the face.
            // Rain collects on exposed fractures. Longer dry runs leave
            // a paler salt bloom. A roof interrupts both below its seat.
            int Wash(int stone, Point p, float y, RuinCell state)
            {
                if (covered && y < roof.Y) return stone;
                // The leading edge of the upper courses dries first.
                // Below the drip the face is in shade and retains the
                // dust and damp splashed up at the toe of the bank.
                if (bank)
                {
                    float sky = Rules.Ease(1 - (head - y) / (Stonework.Thickness * 2));
                    float weather = Rules.Ease(1 - (y - floor) / (2 + 2 * state.Damp / 255f));
                    // Runoff from the coping follows the open seams. On
                    // the bank that collects the rain it reaches the
                    // sheltered heel. The exposed rim bleaches clean.
                    float seam = Vein(p, head, arm.Hard);
                    float drain = Rules.Ease(seam + state.Fracture / 510f - .32f) *
                        (.42f + .58f * exposure) * (1 - sky * .74f);
                    int runnel = Mix(0x674228, 0x283b36, .33f + .67f * state.Damp / 255f);
                    stone = Mix(stone, runnel, drain * (.45f + .48f * weather));
                    stone = Tint(stone, 1 + sky * (.19f + .16f * arm.Hard) - .32f * weather);
                }
                float bare = Rules.Ease((y - floor - 1.15f) / 4.5f);
                if (bare > 0 && !arm.Screen)
                {
                    float vein = Vein(p, arm.Spring, arm.Hard);
                    float cleft = Rules.Ease((vein - .36f) * 2.35f);
                    float patina = (.28f + .52f * cleft) * (.78f + .22f * exposure);
                    int mineral = Mix(0x675544, 0x1d3f37, .22f + .69f * state.Damp / 255f);
                    stone = Mix(stone, mineral, patina * bare);
                }
                float cut = Vein(p, arm.Wall.Top, arm.Hard);
                float run = Rules.Ease(1 - (head - y) / (3.5f + exposure * 8));
                float damp = state.Damp / 255f;
                float split = state.Fracture / 255f;
                float flow = run * (.18f + exposure + split * .54f) * cut;
                int stain = Mix(0x795239, 0x294537, damp);
                int wash = Mix(stone, stain, flow * (.29f + .49f * damp));
                return Mix(wash, 0xdbc9a8, salt * exposure * (1 - damp) * (.54f - cut * .32f));
            }

            void Return(int sign, float x, float y, float shoulder, V bottom, V top, float depth, float reach)
            {
                float low = bottom.Y, high = top.Y;
                V edge = mid + u * (end * sign) + n * WallRadius;
                V p = edge + Y * low, q = edge + Y * high;
                int tone = Mix(arm.Rock, 0xc8a574, .09f + .24f * arm.Hard);
                float t = Vein(source, high + end * sign, arm.Hard);
                tone = Tint(tone, .73f + .34f * t);
                tone = Wash(tone, source, high, atlas.Ruins[arm.Ruin.Cell]);
                float wet = atlas.Ruins[arm.Ruin.Cell].Damp / 255f;
                float contact = Rules.Ease((floor + .73f - low) * .87f);
                int heel = Mix(Tint(tone, .92f), Mix(0x794929, 0x314d34, wet), contact * .72f);
                V corner = bottom + u * x, crest = top + u * y;
                if (shoulder > .3f && !plate && wing > .8f)
                {
                    // A long header runs back from the angle, with
                    // a weathered, sloping margin on the exposed end.
                    float Extent(float y) => .39f + .29f * Vein(source, y + end * sign, arm.Hard);
                    V l = p + u * ((x - end * sign) * Extent(low));
                    V h = q + u * ((y - end * sign) * Extent(high));
                    // The return is a split stone like the cut beside
                    // it. A broad, wet heel can have the blue-to-grey
                    // gradient of glazing on a single flat panel.
                    shop.Facet(p, l, h, q, n, heel, tone);
                    V f = V.Lerp(l, corner, .29f) - n * (.49f * (WallRadius - depth));
                    V g = V.Lerp(h, crest, .29f) - n * (.49f * (WallRadius - reach));
                    shop.Facet(l, f, g, h, n, Tint(heel, .90f), heel);
                    p = f; q = g;
                }
                shop.Facet(p, corner, crest, q, n, heel, Tint(tone, .94f));
            }

            void Course(float low, float depth, float high, float reach, float size, BedCut cut)
            {
                if (high - low < .0001f) return;
                V bottom = mid + Y * low + n * depth, top = mid + Y * high + n * reach;
                float a = -end + Shoulder(low, left), b = end - Shoulder(low, right);
                float c = end - Shoulder(high, right), d = -end + Shoulder(high, left);
                Return(-1, a, d, left, bottom, top, depth, reach);
                Return(1, b, c, right, bottom, top, depth, reach);
                if (cut == BedCut.Pairs || cut == BedCut.Breaking)
                {
                    Pair(a, b, c, d, bottom, top, cut == BedCut.Breaking);
                    return;
                }

                float bed = low > floor + 4.5f ? highBond : scale;
                int count = (int)Max(1, Round((b - a) / (size * bed)));
                bool lap = (row++ & 1) == 1 && count > 1;
                V l = bottom + u * a, h = top + u * d;
                for (int k = 1; k <= count + (lap ? 1 : 0); ++k)
                {
                    float t = (k - (lap ? .5f : 0)) / count;
                    Point origin = shop.island.Frame.ToGeographic(face + arm.Along * (a + t * (b - a)));
                    float grain = Vein(origin, low, arm.Hard);
                    float split = Vein(origin, high, .46f + arm.Loss * .34f);
                    float skew = t < 1 ? (grain - .5f) * .42f / count : 0;
                    float rake = t < 1 ? (split - .5f) * (close ? .067f : .23f) / count : 0;
                    V r = bottom + u * (t < 1 ? a + (b - a) * (t + skew - rake) : b);
                    V g = top + u * (t < 1 ? d + (c - d) * (t + skew + rake) : c);
                    Point p = face + arm.Along * V.Dot((l + r) * .5f - mid, u);
                    var wear = atlas.Ruins[SurveyGrid.Index(shop.island.Frame.ToGeographic(p))];
                    float fracture = Min(1, arm.Loss * (.51f + grain * .73f) +
                        wear.Roots / 255f * (arm.Ruin.Why == Cause.Roots ? .57f : .23f));
                    int rock = Mix(arm.Rock, 0xc58b56, .32f * grain * (1 - arm.Hard));
                    if (water) rock = Mix(rock, 0x527467, .36f);
                    if (store) rock = Mix(rock, 0xc9a472, .42f);
                    if (sled && cut == BedCut.Through) rock = Mix(rock, 0xac8161, .38f * haul);
                    float pale = cut == BedCut.Through ? 1.02f : cut == BedCut.Foundation ? .81f : 1;
                    float shade = (1 - wear.Shade / 255f * .15f);
                    rock = Tint(rock, (.865f + .226f * split) * pale * shade);
                    rock = Wash(rock, origin, high, wear);
                    float wet = wear.Damp / 255f;
                    float wick = low < floor + 4 ? shop.StoneBed(p) : floor;
                    if (wear.FloodCm > 0) wick = Max(wick, shop.island.Sample(p).Water);
                    wick += wet * (.66f + fracture + (arm.Ruin.Why == Cause.Seepage ? .65f : 0));
                    int stain = Mix(0x734a32, 0x34523a, wet);
                    int heel = Mix(rock, stain, .76f * Rules.Ease((wick - low + .63f) * .82f) + .26f * wet * fracture);
                    int skin = Mix(rock, stain, .62f * Rules.Ease((wick - high + .66f) * .82f) +
                        .42f * wet * Rules.Ease((high - head + 2.5f) / 3));
                    // A shallow through stone wicks across its whole bed.
                    // Average the two stains on this short face. A bright
                    // dry edge above a blue-black foot read as glazing.
                    if (bank && reach == WallRadius && high == head)
                    {
                        heel = Tint(heel, .64f);
                        skin = Mix(Tint(skin, 1.19f), 0xd9c7a6, .16f + .20f * arm.Hard);
                    }
                    if (cut == BedCut.Belt)
                        shop.CrossTie(l, r, g, h, n, arm, barrel, k == 1, t >= 1, (k & 1) == 0);
                    else if (cut == BedCut.Through && depth == reach && high - low < Stonework.Thickness / 2)
                    {
                        int bedTone = Mix(heel, skin, .52f);
                        shop.Panel(l, r, g, h, n, Tint(bedTone, .91f), Matte, bedTone);
                    }
                    else if (cut == BedCut.Split && depth == barrel && reach == WallRadius && high - low > .67f)
                        shop.HighBed(l, r, g, h, n, heel, skin, fracture, grain);
                    else if (cut == BedCut.Liner)
                    {
                        // The battered seat and the old flood level are
                        // fixed. Damp can dye the cuts without moving them.
                        float apron = Max(0, wick - low);
                        shop.Liner(l, r, g, h, n, heel, skin, fracture, wet, apron, salt);
                    }
                    else if (cut == BedCut.Tie)
                        shop.Header(l, r, g, h, n, heel, skin, fracture, (k & 1) == 0);
                    else if (cut == BedCut.Facing && store && (k & 1) == 0)
                        shop.Orthostat(l, r, g, h, n, heel, skin, fracture, load);
                    else if (cut == BedCut.Facing)
                        shop.Boss(l, r, g, h, n, heel, skin, fracture, grain, close);
                    else if (cut == BedCut.Split && depth == barrel && depth == reach && high - low < 3.4f)
                        shop.SplitFace(l, r, g, h, n, heel, skin, fracture, grain);
                    else if (reach != depth)
                        shop.Facet(l, r, g, h, n, heel, skin);
                    else shop.Panel(l, r, g, h, n, Tint(heel, .93f), Matte, skin);
                    l = r; h = g;
                }
            }

            struct Joint
            {
                public V Heel, Key, Top;
            }

            // Calculate a joint once for both courses. A narrow shoulder
            // can squeeze the end stone enough to fold a drafted margin.
            // In that case lay the same number of stones on a level bed.
            void Pair(float a, float b, float c, float d, V bottom, V top, bool rough)
            {
                float width = rough ? (2.18f + .49f * arm.Hard) * highBond :
                    (court ? 2.01f : gallery ? 2.39f : 2.17f + arm.Hard * .55f) * scale;
                int pairs = (int)Max(1, Round((b - a) / width));
                V start = bottom + u * a, stop = bottom + u * b, above = top + u * d, finish = top + u * c;
                int count = 2 * pairs;
                System.Span<Joint> seams = stackalloc Joint[count + 1];
                // Bring the joint above the sloping foot. Follow only
                // part of the grade so the loaded bed stays nearly level.
                float rise = top.Y - bottom.Y;
                float Grade(float t) => Rules.Clamp((shop.StoneBed(face + arm.Along * t) - floor) / rise, -.35f, .35f);
                float first = rough ? 0 : Grade(a), last = rough ? 0 : Grade(b);
                void Measure(System.Span<Joint> joints, float strength)
                {
                    for (int i = 0; i <= count; ++i)
                    {
                        float t = i / (float)count;
                        Point p = shop.island.Frame.ToGeographic(face + arm.Along * (a + t * (b - a)));
                        float grain = Vein(p, floor + bottom.Y, arm.Hard) - .5f;
                        float split = Vein(p, bottom.Y + .31f * top.Y, .64f) - .5f;
                        float offset = i != 0 && i != count ? strength / count : 0;
                        float lean = .34f * grain * offset;
                        float x = t + .42f * split * offset;
                        float bed = grain * (rough ? .39f : .38f) + .4f * (first + (last - first) * t);
                        float y = .5f + strength * bed;
                        joints[i] = new Joint
                        {
                            Heel = V.Lerp(start, stop, x - lean),
                            Key = V.Lerp(V.Lerp(start, stop, x), V.Lerp(above, finish, x), y),
                            Top = V.Lerp(above, finish, x + lean)
                        };
                    }
                }

                bool Dress(System.ReadOnlySpan<Joint> cuts, bool build)
                {
                    for (int j = -1; j < count; ++j)
                    {
                        bool inverse = (j & 1) != 0;
                        int x = inverse ? System.Math.Min(j + 2, count) : j;
                        int z = inverse ? System.Math.Max(j, 0) : j + 2;
                        V p = inverse ? cuts[x].Top : cuts[x].Heel;
                        V q = inverse ? cuts[z].Top : cuts[z].Heel;
                        V r = cuts[z].Key, m = cuts[j + 1].Key, s = cuts[x].Key;
                        bool whole = Abs(z - x) == 2;
                        if (build) KeyedStone(p, q, r, m, s, rough, whole);
                        else if (!CanDress(p, q, r, m, s, n, whole)) return false;
                    }
                    return true;
                }
                Measure(seams, 1);
                if (!Dress(seams, false))
                {
                    Measure(seams, .52f);
                    if (!Dress(seams, false)) Measure(seams, 0);
                }
                Dress(seams, true);
            }

            void KeyedStone(V p, V q, V r, V m, V s, bool rough, bool whole)
            {
                Point site = face + arm.Along * V.Dot((p + q + r + s) * .25f - mid, u);
                Point loc = shop.island.Frame.ToGeographic(site);
                var state = atlas.Ruins[SurveyGrid.Index(loc)];
                float grain = Vein(loc, m.Y, arm.Hard);
                if (rough)
                {
                    int upper = Tint(arm.Rock, (.77f + grain * .35f) * (1 - .17f * state.Shade / 255f));
                    float open = state.Damp / 255f * (arm.Loss + state.Fracture / 255f);
                    upper = Wash(Mix(upper, 0x405338, .35f * open), loc, m.Y, state);
                    shop.Crag(p, q, r, m, s, n, grain, arm.Loss, upper, whole);
                    return;
                }
                float soil = shop.StoneBed(site);
                if (state.FloodCm > 0) soil = Max(soil, shop.island.Sample(site).Water);
                float damp = state.Damp / 255f;
                float soak = soil + damp * (.42f + arm.Loss + state.Roots / 255f);
                float strength = (.85f + grain * .29f) * (1 - .19f * state.Shade / 255f);
                int rock = Tint(Mix(arm.Rock, 0x9f7352, .36f * grain * (1 - arm.Hard)), strength);
                rock = Wash(rock, loc, m.Y, state);
                if (court) rock = Mix(rock, 0xc3a986, .26f * haul);
                int stain = Mix(0x784f32, 0x30533b, damp);
                float footWet = Rules.Ease((soak - Min(p.Y, r.Y) + .62f) / 1.3f);
                float topWet = Rules.Ease((soak - Max(p.Y, r.Y) + .71f) / 1.21f);
                int heel = Mix(rock, stain, .13f * damp + .82f * footWet);
                int skin = Mix(rock, stain, .07f * damp + .57f * topWet);
                // A cut return shelters damp and grit where rain gets
                // behind a loose stone. Shade just the actual margins.
                float openSeam = bank ? Rules.Ease((state.Fracture / 255f + damp + exposure) * .64f) : 0;
                shop.Joggle(p, q, r, m, s, n, arm.Loss, grain, heel, skin, whole, openSeam);
            }
        }
    }
}

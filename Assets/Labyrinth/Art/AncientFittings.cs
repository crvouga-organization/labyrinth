using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // A surviving short arm is a jamb only if it actually ends at the
        // opening. The little offering screen also has two short returns.
        void FindGuide(IslandAtlas atlas, StoneArm arm)
        {
            Works w = island.Works;
            foreach (var s in atlas.Ancients.Sites)
            {
                if (s.Kind != Feature.Gate) continue;
                Portal gate = s.Subtype switch
                {
                    0 => w.Entrance,
                    1 => w.Lock,
                    2 => w.Shortcut,
                    _ => w.Sluice
                };
                Point gap = gate.Center - arm.Wall.Center;
                int sign = gap.Dot(arm.Along) < 0 ? -1 : 1;
                if (Abs(gap.Dot(arm.Along.Right)) > .001f) continue;
                float from = Abs(gap.Dot(arm.Along)) - arm.Half;
                float to = from + 2 * arm.Half;
                const float end = Stonework.Bay / 2 + WallRadius;
                float radius = Abs(arm.Wall.Half.Dot(arm.Along.Right));
                if (s.Subtype == 3 && radius < WallRadius - .001f && from > gate.HalfWidth && to < end)
                {
                    arm.Thickness = radius;
                    return;
                }
                // A narrow light splits one return. Identify its two
                // exposed ends from the actual runs on the gate plane.
                if (Abs(from - gate.HalfWidth) > .001f)
                {
                    if (s.Subtype != 3 || from <= gate.HalfWidth || Abs(to - end) > .001f) continue;
                    arm.Light = sign;
                    arm.Opening = gate;
                    return;
                }
                if (s.Subtype == 3 && to < end - .001f) arm.Light = -sign;
                arm.Jamb = sign;
                arm.Opening = gate;
                arm.Leaf = s.Subtype == 0 ? GateSize.Outer : s.Subtype == 3 ? GateSize.Sluice : GateSize.Grille;
                return;
            }
        }

        // Work into each bank from the true plumb line of the shutter.
        // The lip of each shoe is flush with this line, the bed between
        // shoes is relieved. No part spans the daylight of the opening.
        void GatePier(IslandAtlas atlas, StoneArm arm)
        {
            Portal gate = arm.Opening;
            GateSize leaf = arm.Leaf;
            Point into = arm.Along * -arm.Jamb;
            Point edge = gate.Center + into * gate.HalfWidth;
            V u = At(into, 0), root = At(edge, gate.Base);
            bool divided = arm.Light != 0;
            float span = 2 * arm.Half - (divided ? 0 : Stonework.Thickness);
            if (divided && span <= 1.2f)
                throw new System.InvalidOperationException("No seat for the shortened sluice cheek");
            float bottom = arm.Foot - gate.Base, top = arm.Wall.Top - gate.Base;
            bool outer = leaf.HalfDepth > WallRadius, water = !outer && !leaf.Grated;
            // Fit both rub strips to the flat part of the iron stile.
            float track = Min(.396f, leaf.HalfDepth - .067f);
            float travel = top <= 2 * leaf.Height + .22f ? top : 2 * leaf.Height;
            float seat = top <= leaf.Height + .22f ? top : leaf.Height;
            float rib = outer ? 1.29f : water ? 1.55f : 1.41f;
            var wear = atlas.Ruins[arm.Ruin.Cell];
            float wet = wear.Damp / 255f;
            int stone = Mix(arm.Rock, water ? 0x718688 : 0xc29962, water ? .19f : .15f);
            // What turns into the wall is a little darker. Above
            // the travel of the shutter, the beds lose the protection
            // of the guides. Fit their weathering across each course.
            int pale = Mix(stone, 0xffdfaa, .42f), turned = Tint(stone, .84f);
            float salt = atlas.Land[arm.Ruin.Cell].Salt / 255f;
            int bronze = Mix(0xbb7131, 0x3b7568, wet * (water ? 1 : .52f) + salt * .39f);
            int scale = Mix(Iron, 0x72422e, (.17f + wet + salt) * arm.Loss);
            int rub = Mix(0xefbb73, pale, arm.Loss * .42f);
            int binding = leaf.Grated ? 0x855032 : water ? 0x3e6860 : 0x404c50;
            // The same sill datum as the lifting gear. The old measuring
            // staff is cut into the shoe, outside the path of the leaf.
            var pool = island.Sample(gate.Center);
            float waterline = pool.Depth > 0 ? Max(0, pool.Water - gate.Base) : 0;
            const float back = .084f, fold = .502f;
            foreach (int sign in Sides)
            {
                V n = At(gate.Outward * sign, 0);
                float exposure = WeatherFace(gate.Outward * sign, atlas.Land[arm.Ruin.Cell].Wind);
                // Leave a socket in each cheek of the same bank. The
                // outboard keys and the drum share a through shaft.
                bool transfer = leaf.Grated && District.TransferSeat(island.Works, gate, out int side, out _) &&
                    into.Dot(gate.Outward.Right) * side > 0;
                V AtLip(float x, float z, float y) => root + u * x + n * z + Y * y;
                void RevealBed(float y, float h, int heel, int face)
                {
                    if (h - y < .0001f) return;
                    Panel(AtLip(back, 0, y), AtLip(back, fold, y), AtLip(back, fold, h),
                          AtLip(back, 0, h), -u, heel, Matte, face);
                }
                RevealBed(bottom, 0, turned, turned);
                // The thick outer leaf overhangs the wall on both sides.
                // Keep both wear strips on its solid edge. Return the
                // lips into the bed at the ends, without a buried bar.
                V start = root + u * back;
                void Rail(float x, float z, int color, int material = Metal)
                {
                    V end = AtLip(x, z, 0), rise = Y * travel;
                    V outward = n * V.Dot(end - start, u) - u * V.Dot(end - start, n);
                    Panel(start, end, end + rise, start + rise, outward, material == Matte ? color : Tint(color, .66f), material, color);
                    if (x < back || V.Dot(start - root, u) < back - .0001f)
                    {
                        V a = root + u * back + n * V.Dot(start - root, n);
                        V b = AtLip(back, z, 0);
                        if (V.DistanceSquared(a, start) > .000001f)
                        {
                            Tri(start + rise, a + rise, end + rise, Y, color, material);
                            Tri(start, a, end, -Y, turned, material);
                        }
                        if (x < back)
                        {
                            Tri(a + rise, b + rise, end + rise, Y, color, material);
                            Tri(a, b, end, -Y, turned, material);
                        }
                    }
                    start = end;
                }
                Rail(back, track - .089f, turned, Matte);
                Rail(.017f, track - .078f, scale);
                Rail(0, track - .043f, bronze);
                Rail(0, track + .008f, rub);
                Rail(.019f, track + .053f, bronze);
                Rail(back, track + .081f, scale);
                Rail(back, fold, turned, Matte);
                int upper = (int)Max(1, Round((top - travel) / 1.53f));
                for (int j = 0; j < upper; ++j)
                    RevealBed(travel + (top - travel) * j / upper, travel + (top - travel) * (j + 1) / upper,
                              turned, turned);

                // The thick shutter bears against a spreading cheek.
                // The narrow grille bed takes replaceable timber packing.
                // The wet gate has a continuous stone seat with a splayed
                // foot. The iron ties bind each shoe to the adjacent pier.
                float low = bottom;
                float Batter(float h)
                {
                    if (divided) return .993f + .107f * Rules.Ease(1 - h / (seat * .46f));
                    float spread = outer ? .91f : water ? .61f : .25f;
                    return rib + spread * Rules.Ease(1 - h / (seat * (water ? .46f : 1)));
                }
                float width = Batter(low), projection = .61f;
                void Band(float high, float reach, bool tie = false, bool seatWheel = false)
                {
                    if (high - low < .0001f) return;
                    float next = Batter(high);
                    bool guided = high <= travel && low >= 0;
                    float seam = Vein(arm.Ruin.At, high + gate.Base, arm.Hard);
                    float wash = leaf.Grated && low >= travel ? (.52f + .48f * exposure) * (.59f + .41f * wet) : 0;
                    V a = AtLip(back, fold, low), b = AtLip(back, fold, high);
                    void Cut(float x, float z, int color = -1, int material = Matte,
                             float flare = 0, float step = 0, float pin = 0)
                    {
                        V c = AtLip(x + flare * width, z + step * projection, low);
                        V d = AtLip(x + flare * next, z + step * reach, high);
                        V outward = n * V.Dot(c - a, u) - u * V.Dot(c - a, n);
                        if (tie && pin > 0)
                        {
                            V at = AtLip(pin, V.Dot(c - root, n), (low + high) * .5f);
                            Clamp(a, c, d, b, n, u, at, Min(.119f, (high - low) * .43f), color, bronze);
                        }
                        else
                        {
                            // A short, sloping fillet catches light across
                            // its entire width. On a plumb bed shade the toe.
                            if (material == Matte) color = Abs(V.Dot(c - a, u)) > Abs(V.Dot(c - a, n)) ? stone : turned;
                            int heel = material != Matte && (step == 0 || reach == projection) ? Tint(color, .78f) : color;
                            if (material == Matte && wash > 0)
                            {
                                float fracture = wear.Fracture / 255f;
                                color = Tint(color, 1 - wash * (.55f - .51f * seam));
                                heel = Tint(color, 1 - wash * (.45f + .39f * fracture));
                            }
                            Panel(a, c, d, b, outward, heel, material, color);
                        }
                        if (high == top)
                        {
                            V p = root + Y * top;
                            Panel(p + u * V.Dot(b - p, u), p + u * V.Dot(d - p, u), d, b, Y, stone, Matte, pale);
                        }
                        a = c; b = d;
                    }
                    int shoe = guided ? Metal : Matte;
                    Cut(.154f, .61f, bronze, shoe);
                    if (!guided || low >= seat) Cut(.241f, .61f, rub, shoe);
                    else
                    {
                        // File quarter metres into the brass, long at each
                        // metre. Clip to each bed so even a broken pier keeps
                        // the same readings as the opposite bank.
                        void Strip(float y0, float y1, float left, float right, int dye)
                        {
                            if (y1 - y0 < .00001f) return;
                            Panel(AtLip(left, .61f, y0), AtLip(right, .61f, y0),
                                  AtLip(right, .61f, y1), AtLip(left, .61f, y1), n,
                                  Mix(dye, bronze, Rules.Ease((waterline - y0) * 4) * .7f), Metal,
                                  Mix(dye, bronze, Rules.Ease((waterline - y1) * 4) * .7f));
                        }
                        float from = low;
                        for (int j = (int)Max(1, Floor(low * 4)); j <= Ceiling(high * 4); j++)
                        {
                            float y = j * .25f, half = j % 4 == 0 ? .024f : .012f;
                            float lo = Max(low, y - half), hi = Min(high, y + half);
                            if (hi <= lo) continue;
                            float end = j % 4 == 0 ? .241f : j % 2 == 0 ? .218f : .193f;
                            Strip(from, lo, .154f, .241f, rub);
                            Strip(lo, hi, .154f, end, scale);
                            if (end < .241f) Strip(lo, hi, end, .241f, rub);
                            from = hi;
                        }
                        Strip(from, high, .154f, .241f, rub);
                        a = AtLip(.241f, .61f, low);
                        b = AtLip(.241f, .61f, high);
                    }
                    int band = tie ? Metal : Matte;
                    if (seatWheel)
                    {
                        TransferStone(root, u, n, low, high, projection, scale, bronze, rub);
                        a = AtLip(1.061f, projection, low);
                        b = AtLip(1.061f, reach, high);
                    }
                    else
                    {
                        Cut(.31f, .54f, scale, shoe);
                        Cut(.629f, .54f, tie ? binding : scale, shoe, pin: .47f);
                        Cut(.713f, .396f, bronze, band);
                        if (leaf.Grated)
                        {
                            int pack = tie ? Metal : guided ? Wood : Matte;
                            Cut(.799f, .511f, tie ? bronze : binding, pack);
                            Cut(.934f, .511f, tie ? binding : 0xb57848, pack);
                            Cut(.992f, .396f, tie ? bronze : turned, pack);
                        }
                        Cut(leaf.Grated ? 1.061f : .853f, 0, bronze, band, 0, 1);
                    }
                    Cut(-.061f, 0, binding, band, 1, 1, divided ? 0 : Min(width, next) - .203f);
                    Cut(.059f, -.103f, bronze, band, 1, 1);
                    if (divided)
                    {
                        // Keep the first clamp. There is no longer a seat
                        // for a second washer between the splay and light.
                        Cut(1.2f, WallRadius);
                        Cut(span, WallRadius);
                    }
                    else
                    {
                        Cut(.158f, .327f, flare: 1);
                        Cut(arm.Half + .09f, .327f);
                        Cut(span - .48f, .56f);
                        Cut(span - .33f, WallRadius);
                        Cut(span, WallRadius);
                    }
                    low = high;
                    width = next;
                    projection = reach;
                }

                Band(0, .61f);
                float collar = outer ? .31f : water ? .263f : .23f;
                int ties = (int)Max(2, Ceiling(seat / 2.27f));
                float pitch = (seat - 1.12f - collar) / (ties - 1);
                for (int j = 0; j < ties; ++j)
                {
                    float y = .56f + j * pitch;
                    if (j == 0) Band(.41f, .61f);
                    else
                    {
                        if (j == 1 && transfer)
                            Band(2 * District.TransferHeight - low, projection, seatWheel: true);
                        // The stones between the clamps sit on broad beds.
                        int count = (int)Max(1, Round((y - low) / (water ? .63f : 1.04f)));
                        float step = (y - .14f - low) / count;
                        for (int i = 0; i < count; ++i) Band(low + step, .55f);
                    }
                    Band(y, .591f);
                    Band(y + collar, .591f, true);
                    Band(y + collar + .13f, .556f);
                }
                Band(seat - .24f, .639f);
                Band(seat, .639f);

                // Keep a rebate up to two leaf heights, shortened by
                // surviving masonry. The courses above it are stone.
                void Rise(float limit)
                {
                    float start = low;
                    int count = (int)Max(1, Round((limit - low) / 1.83f));
                    for (int j = 1; j <= count; ++j)
                    {
                        float y = j == count ? limit : start + (limit - start) * j / count;
                        if (y - low > .58f && projection != .55f) Band(low + .15f, .55f);
                        if (y == top && y - low > .58f) Band(y - .21f, .55f);
                        Band(y, y == top ? .639f : .55f);
                    }
                }
                // A long slide still needs its upper fixing when
                // the leaf is fully raised and the lower bed is bare.
                if (travel - seat > 1.6f)
                {
                    Rise(travel - .79f);
                    Band(travel - .66f, .591f);
                    Band(travel - .66f + collar, .591f, true);
                }
                Rise(travel);
                Rise(top);
            }
            if (divided) RevealLight(arm, stone, Mix(Tint(stone, .80f), 0x424741, .11f + .45f * wet));
        }

        // Leave the mortise open from the foot up to the real slab head.
        // The two exposed returns are the full thickness of their banks.
        void RevealLight(StoneArm pier, int rock, int toe)
        {
            V n = At(pier.Along * pier.Light, 0), v = V.Cross(n, Y);
            V root = At(pier.Wall.Center, 0) + n * pier.Half;
            StoneArm slab = pier.Socket;
            float depth = slab?.Thickness ?? 0;
            float head = slab?.Wall.Top ?? pier.Foot;
            float start = pier.Foot;
            for (int i = 0; i != 2; ++i)
            {
                float end = i == 0 ? head : pier.Wall.Top;
                float width = i == 0 ? depth : 0;
                int rows = (int)Max(1, Round((end - start) / 1.4f));
                for (int j = 1; j <= rows && end - start > .0001f; ++j)
                {
                    float low = start + (end - start) * (j - 1) / rows;
                    float high = j == rows ? end : start + (end - start) * j / rows;
                    // Damp fades upwards without a step at any bed.
                    int Damp(float y) => Mix(rock, toe, .54f * Rules.Ease(pier.Ruin.Y + 1.45f - y));
                    int heel = Damp(low), face = Damp(high);
                    foreach (int sign in Sides)
                    {
                        V a = root + v * (sign * width), b = root + v * (sign * WallRadius);
                        Panel(a + Y * low, b + Y * low, b + Y * high, a + Y * high, n, heel, Matte, face);
                    }
                }
                start = end;
            }
        }

        // Thin single-depth lights run from the shoulders to the exposed
        // throat. Only the free span is dressed, as the rest sits in stone.
        void LightScreen(IslandAtlas atlas, StoneArm slab)
        {
            StoneArm pier = slab.Socket;
            if (pier == null) throw new System.InvalidOperationException("Unseated sluice screen");
            V u = At(pier.Along * pier.Light, 0), v = V.Cross(u, Y);
            V root = At(pier.Wall.Center, 0) + u * pier.Half;
            float wet = atlas.Ruins[slab.Ruin.Cell].Damp / 255f;
            int stone = Mix(slab.Rock, 0x738e8e, .27f);
            int toe = Mix(Tint(stone, .90f), 0x244738, .31f + .56f * wet);
            int rows = (int)Max(2, Round((slab.Wall.Top - slab.Foot) / (.81f + .43f * slab.Hard)));
            float low = slab.Foot;
            for (int j = 1; j <= rows; ++j)
            {
                float high = j == rows ? slab.Wall.Top : slab.Foot + (slab.Wall.Top - slab.Foot) * j / rows;
                // Moisture rises through the full stone and thins out upwards.
                int Damp(float y) => Mix(stone, toe, .67f * Rules.Ease(slab.Ruin.Y + 1.61f - y));
                int heel = Damp(low), head = Damp(high);
                V edge = u * slab.Shoulder;
                V a = root + Y * low, b = root + Y * high;
                V d = v * slab.Thickness;
                Panel(a + edge - d, a + edge + d, b + edge + d, b + edge - d, u, heel, Matte, head);
                foreach (int side in Sides)
                {
                    V n = v * side, h = a + d * side, k = b + d * side;
                    V foot = h + u * .075f, lip = k + u * .075f;
                    V mid = h + edge - u * .061f, top = k + edge - u * .061f;
                    V back = n * (.014f + .022f * slab.Loss);
                    Panel(h, foot - back, lip - back, k, n, heel, Matte, head);
                    Panel(foot - back, mid - back, top - back, lip - back, n, heel, Matte, head);
                    Panel(mid - back, h + edge, k + edge, top - back, n, heel, Matte, head);
                    if (j == rows)
                    {
                        Panel(b, b + edge, top - back, lip - back, Y, head);
                        Tri(b, lip - back, k, Y, head);
                        Tri(b + edge, k + edge, top - back, Y, head);
                    }
                }
                low = high;
            }
        }

        // From the far reveal to the quoin, each stone turns the full
        // depth of the wall. Keep the exposed corners plumb on both sides.
        // The wet toe can darken without narrowing the light.
        void SluiceReturn(IslandAtlas atlas, StoneArm arm)
        {
            Point inward = arm.Along * -arm.Light;
            V u = At(inward, 0), end = At(arm.Wall.Center - inward * arm.Half, 0);
            float width = arm.End * 2, height = arm.Wall.Top - arm.Foot;
            if (width <= 0) throw new System.InvalidOperationException("No masonry behind the light");
            float wet = atlas.Ruins[arm.Ruin.Cell].Damp / 255f;
            int rock = Mix(arm.Rock, 0x718688, .19f);
            int toe = Mix(Tint(rock, .88f), 0x26493c, .31f + .55f * wet);
            RevealLight(arm, rock, toe);
            int rows = (int)Max(2, Round(height / (1.17f + .63f * arm.Hard)));
            V axis = At(inward.Right, 0);
            V inset = u * (width * (.13f + .11f * arm.Hard));
            float low = arm.Foot;
            for (int i = 1; i <= rows; ++i)
            {
                float y = arm.Foot + height * i / rows;
                float cut = Vein(arm.Ruin.At, y, arm.Hard);
                float high = i == rows ? arm.Wall.Top : y + (cut - .5f) * .41f;
                int Damp(float h0) => Mix(rock, toe, .63f * Rules.Ease(arm.Ruin.Y + 1.39f - h0));
                int heel = Damp(low), head = Damp(high);
                V a = end + Y * low, b = end + Y * high;
                V edge = axis * WallRadius;
                foreach (int side in Sides)
                {
                    V n = axis * side, l = a + edge * side, r = l + u * width;
                    V h = b + edge * side, k = h + u * width;
                    if (width < .48f)
                    {
                        Panel(l, r, k, h, n, heel, Matte, head);
                        if (i == rows) Panel(b, b + u * width, k, h, Y, head);
                        continue;
                    }
                    V lip = n * (.105f + .061f * arm.Loss);
                    V p = l + inset - lip, q = r - inset - lip;
                    V g = h + inset - lip, f = k - inset - lip;
                    Panel(l, p, g, h, n, heel, Matte, head);
                    Panel(q, r, k, f, n, heel, Matte, head);
                    Boss(p, q, f, g, n, heel, head, arm.Loss, cut, true);
                    if (i == rows)
                    {
                        Panel(b, b + u * width, f, g, Y, head);
                        Tri(b, g, h, Y, head);
                        Tri(b + u * width, k, f, Y, head);
                    }
                }
                low = high;
            }
        }

        // The collar, shoulder of the washer and the head of the pin
        // share their cut. The back of the pin has no buried end cap.
        void Clamp(V a, V b, V c, V d, V n, V u, V p, float radius, int iron, int bronze)
        {
            V side = p + u * V.Dot((b + c) * .5f - p, u);
            V edge = p + u * radius;
            V end = p + n * .049f;
            for (int i = 1; i <= 8; ++i)
            {
                V next = i switch
                {
                    1 => c, 2 => p + Y * (c.Y - p.Y), 3 => d, 4 => (a + d) * .5f,
                    5 => a, 6 => p + Y * (a.Y - p.Y), 7 => b, _ => (b + c) * .5f
                };
                float angle = Tau * i / 8;
                V ray = i == 8 ? u : u * Cos(angle) + Y * Sin(angle);
                V lip = p + ray * radius;
                Panel(side, next, lip, edge, n, iron, Metal, Tint(iron, .51f));
                V outer = (edge - p) * .76f, inner = (lip - p) * .76f;
                V l = p + n * .013f;
                Panel(edge, lip, l + inner, l + outer, n, Tint(bronze, .51f), Metal, bronze);
                V x = end + inner * .75f, y = end + outer * .75f;
                Panel(l + outer, l + inner, x, y, inner + outer, Tint(iron, .77f), Metal, bronze);
                Tri(x, y, end, n, bronze, Metal, Tint(bronze, 1.36f));
                side = next;
                edge = lip;
            }
        }

        const float BeamFraction = .66f, BeamWidth = .33f;
        static int HeaderCount(float length) => (int)Max(1, Round(length * .5f));

        const float FasciaSplay = .031f;

        // A transverse fall can stand higher than a surviving soffit.
        // Both the fascia and the supporting corner use this same end.
        float EaveReach(Point center, Point through, float radius, float soffit)
        {
            Point at = center + through * radius;
            if (courses.TryGetValue((Bay(at.X), Bay(at.Z)), out var neighbours))
                foreach (int j in neighbours)
                {
                    var wall = finishedWalls[j];
                    if (wall.Top > soffit && wall.Center.Distance(at) < .001f)
                        return radius - Abs(wall.Half.Dot(through));
                }
            return radius;
        }

        // The transverse headers bear in both walls. The planks are
        // continuous over each header, below a thin earthen weathering bed.
        void GalleryRoof(HistoricalSlab roof, Point through, RuinCell state)
        {
            V u = At(through.Right, 0), v = At(through, 0);
            float length = 2 * roof.Half.X, half = roof.Half.Z - WallRadius, span = 2 * half;
            float depth = roof.Top - roof.Bottom, beam = depth * BeamFraction;
            Point center = BayCenter(roof.Center);
            V mid = At(center, roof.Bottom);
            int wet = Mix(0x89654b, 0x464338, state.Damp / 255f);
            int planks = Mix(0xb49665, 0x776a53, state.Damp / 255f);
            int bays = HeaderCount(length);
            float pitch = length / bays;
            for (int i = 0; i < bays; ++i)
            {
                V header = mid + v * ((i + .5f) * pitch - length * .5f);
                // Split the header at its two collars. The two bearing
                // ends sit in the wall plate, clear of the board edges.
                void Piece(float a, float b, int color, int mat)
                {
                    V edge = v * (BeamWidth * .5f);
                    V l = header + u * a, r = header + u * b;
                    // The cheeks continue into the rebate. Only the
                    // underside between the bearing lips is exposed.
                    V toe = header + u * Rules.Clamp(b, -half, half);
                    Panel(l - edge, toe - edge, toe + edge, l + edge, -Y, color, mat);
                    foreach (int sign in Sides)
                    {
                        V p = l + edge * sign, q = r + edge * sign;
                        Panel(p, q, q + Y * beam, p + Y * beam, v * sign, color, mat, Tint(color, .75f));
                    }
                }
                float inner = half - .29f, outer = inner + .102f;
                Piece(-inner, inner, wet, Wood);
                foreach (int side in Sides)
                {
                    Piece(inner * side, outer * side, 0x48584f, Metal);
                    Piece(outer * side, (roof.Half.Z - BeamSeat) * side, wet, Wood);
                }
            }
            float cover = depth - beam;
            V bed = mid + Y * beam;
            // A common fascia binds the plank ends. Carry just the outer
            // shell of the weathering course over the boards. Its underside
            // and the individual end grain are buried in the assembly.
            V End(int side) => v * (side * EaveReach(center, through * side, roof.Half.X, roof.Bottom));
            V edge = u * half, back = End(-1), face = End(1), cap = Y * cover;
            V from = back + v * .12f, to = face - v * .12f;
            Panel(bed - edge + back + cap, bed + edge + back + cap, bed + edge + face + cap,
                  bed - edge + face + cap, Y, 0x615542);
            foreach (int side in Sides)
            {
                V top = bed + (side < 0 ? back : face) + cap;
                V end = top - cap - v * (side * FasciaSplay);
                V lip = bed + (side < 0 ? from : to);
                if (Abs(V.Dot(top - mid, v)) <= half + .001f)
                {
                    // A shortened fascia ends on the bearing line. Close
                    // the two small reveals left by the splay at its foot.
                    foreach (int sign in Sides)
                    {
                        V t = top + edge * sign;
                        Tri(t, t - cap, end + edge * sign, -u * sign, Tint(wet, .8f));
                    }
                }
                Panel(end - edge, end + edge, top + edge, top - edge, v * side, wet, Wood, planks);
                Panel(end - edge, end + edge, lip + edge, lip - edge, -Y, wet, Wood, Tint(wet, .78f));
            }
            // Four boards to a two-metre bay. The two sides of a cut meet
            // at the same recessed joint all the way between the fascias.
            int boards = (int)Max(1, Round(span * 2));
            float width = span / boards;
            for (int j = 0; j < boards; ++j)
            {
                V start = bed + u * (j * width - half);
                V end = bed + u * ((j + 1) * width - half);
                float tone = Abs(2 * j + 1 - boards) / (float)boards;
                V a = j == 0 ? start : start + u * .014f;
                V b = j + 1 == boards ? end : end - u * .014f;
                int cut = Mix(planks, wet, tone);
                Panel(a + from, b + from, b + to, a + to, -Y, cut, Wood, Tint(cut, .88f));
                if (j + 1 == boards) break;
                V recess = end + cap * .58f, next = end + u * .014f;
                Panel(b + from, b + to, recess + to, recess + from,
                      -Y, wet, Wood, Tint(wet, .51f));
                Panel(next + from, next + to, recess + to, recess + from,
                      -Y, wet, Wood, Tint(wet, .51f));
                Tri(b + from, next + from, recess + from, v, wet, Wood);
                Tri(b + to, next + to, recess + to, -v, wet, Wood);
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
    }
}

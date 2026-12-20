using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        Point WorkAxis(Point direction) =>
            (island.Frame.North.Right * direction.X + island.Frame.North * direction.Z).Unit;

        // Use the original site only for its material, design and lost height.
        // The surviving solids alone carry weight. In particular, an ancient
        // roof with no surviving plate cannot cast a shadow into the gallery.
        void SurvivingWorks(IslandAtlas atlas)
        {
            if (atlas.Ruins == null) return;
            var roofs = new HashSet<int>();
            int wall = 0;
            foreach (var s in atlas.Ruins.Sites)
            {
                switch (s.Kind)
                {
                    case Feature.Ruin:
                    case Feature.Rubble:
                        WallRemnant(atlas, s, wall++);
                        break;
                    case Feature.Roof:
                        roofs.Add(s.Parent);
                        GalleryRoof(new HistoricalSlab(s, island.Frame), WorkAxis(s.Direction), atlas.Ruins[s.Cell]);
                        break;
                    case Feature.FallenTree:
                        FallenTimber(s, atlas.Plants.Sites[s.Parent - 1]);
                        break;
                    case Feature.Road:
                    case Feature.Causeway:
                    case Feature.Stair:
                        WornWay(atlas, s);
                        break;
                }
            }
            bool mechanisms = false;
            for (int i = 0; i < atlas.Ancients.Sites.Count; ++i)
            {
                var s = atlas.Ancients.Sites[i];
                switch (s.Kind)
                {
                    case Feature.Mechanism:
                        mechanisms = true;
                        break;
                    case Feature.Shrine:
                    case Feature.Watchtower:
                        Monument(new HistoricalSlab(s, island.Frame), s, atlas);
                        break;
                    case Feature.Bridge:
                        TimberSpan(new HistoricalSlab(s, island.Frame), atlas.Ruins[s.Cell]);
                        break;
                    case Feature.Cistern:
                    case Feature.Canal:
                    case Feature.Terrace:
                        PavedCourt(atlas, s);
                        break;
                    case Feature.Roof:
                        if (!roofs.Contains(i + 1)) BrokenRoof(atlas, s);
                        break;
                }
            }
            if (mechanisms) Bearings(island.Works);
            stoneGrid = null;
        }

        static int QuarryStone(Lithology rock) => rock switch
        {
            Lithology.Granite => 0x989598,
            Lithology.Basalt => 0x69757b,
            Lithology.Limestone => 0xc2b28d,
            Lithology.Shale => 0x7e898c,
            Lithology.Sandstone => 0xb18c67,
            Lithology.Tuff => 0x938976,
            _ => 0x9e9075
        };

        // A continuous family of gently dipping quarry beds, in geographic
        // metres. Changing the landing frame must not rotate the mineral bands.
        static float Vein(Point p, float y, float hardness)
        {
            float bed = (y + p.X * .147f - p.Z * .083f) / (.64f + .57f * hardness);
            return 2 * Abs(bed - Floor(bed) - .5f);
        }

        void WallRemnant(IslandAtlas atlas, SiteRecord ruin, int index)
        {
            Block block = finishedWalls[index];
            var original = atlas.Ancients.Sites[ruin.Parent - 1];
            bool fallen = ruin.Kind == Feature.Rubble;
            int rock = QuarryStone((Lithology)original.Subtype);
            float lost = Rules.Clamp(1 - ruin.Height / original.Height, 0, 1);
            var wear = atlas.Ruins[ruin.Cell];
            float fracture = wear.Fracture / 255f;
            const float yearsOfWeather = 3200;
            float exposure = 1 - ruin.Year / yearsOfWeather;
            float decay = Min(1, .42f * fracture + .49f * lost + .26f * wear.Roots / 255f + .19f * exposure);
            float length = Max(block.Half.X, block.Half.Z), width = Min(block.Half.X, block.Half.Z);
            Point along = block.Half.X > block.Half.Z ? new Point(1, 0) : new Point(0, 1);
            Point across = along.Right;
            float foot = ruin.Y;
            // Sampling just the corners can leave daylight beneath a wall
            // crossing a gully. Follow both faces and their buried returns.
            int cuts = (int)Ceiling(length * 2);
            for (int k = 0; k <= cuts; ++k)
            {
                Point p = block.Center + along * (length * (2f * k / cuts - 1));
                foot = Min(foot, Min(StoneBed(p + across * width), StoneBed(p - across * width)));
            }
            foot -= .35f;
            if (fallen)
            {
                if (along.Dot(WorkAxis(ruin.Direction)) < 0) along = -along;
                Slump(block, along, length, width, foot, rock, wear, original);
                return;
            }
            float lip = Min((block.Top - foot) * .22f, .43f + .56f * decay);
            int lifts = (int)Round((block.Top - island.Walls[index].Top) / Stonework.Thickness);
            // Replace the aperture end of each actual jamb by a recessed
            // guide. No arch or cross member occupies the shutter's sweep.
            int jamb = DoorGuides(atlas, block, along, length, width, foot,
                block.Top - lip, rock, decay);
            foreach (int side in Sides)
            {
                DressWall(atlas, index, across * side, along, width, length, foot, lip,
                          lifts, rock, decay, ruin.Why, jamb);
                if (side != jamb)
                    DressWall(atlas, index, along * side, across, length, width, foot, lip,
                              lifts, rock, decay, ruin.Why, 0);
            }
            WallHead(atlas, block, along, length - Mortar, width - Mortar, lip, rock, decay);
        }

        void DressWall(IslandAtlas atlas, int index, Point normal, Point right, float extent, float half,
                       float foot, float lip, int lifts, int rock, float decay, Cause cause, int jamb)
        {
            Block block = finishedWalls[index];
            float start = Mortar - half, end = half - Mortar;
            TrimFace(index, normal, right, extent, ref start, ref end);
            if (jamb < 0) start += JambWidth;
            if (jamb > 0) end -= JambWidth;
            float span = end - start;
            if (span <= .02f) return;
            Point mid = block.Center + normal * (extent - Mortar);
            V u = At(right, 0), n = At(normal, 0);
            float top = block.Top - lip, bed = top - lifts * Stonework.Thickness;
            int root = SurveyGrid.Index(island.Frame.ToGeographic(block.Center));
            float hardness = atlas.Land[root].Resistance / 255f;
            float height = bed - foot;
            // Shallow lifts at the foot, then quarry blocks and finally any
            // additional through-stones carried by the two bonded returns.
            float near = Min(height, 3.56f);
            int fine = (int)Max(2, Round(near / (.79f + .22f * hardness)));
            int coarse = (int)Max(0, Round((height - near) / (1.78f * bond)));
            int rows = fine + coarse;
            if (coarse == 0) near = height;
            float low = foot;
            for (int j = 0; j < rows + lifts; ++j)
            {
                float high = j < fine ? foot + near * (j + 1) / fine :
                    j < rows ? foot + near + (height - near) * (j + 1 - fine) / coarse :
                    bed + Stonework.Thickness * (j + 1 - rows);
                if (j + 1 < fine)
                    high += .37f * (Vein(island.Frame.ToGeographic(block.Center), high, hardness) - .5f);
                if (j + 1 == rows + lifts) high = top;
                float length = j < fine ? 1.85f + .51f * hardness : 3.13f;
                int count = (int)Max(1, Round(span / (length * bond)));
                bool offset = (j & 1) == 1 && count > 1;
                float pitch = span / count, x = start;
                for (int k = 0; k < count + (offset ? 1 : 0); ++k)
                {
                    float cut = start + pitch * (k + (offset ? .5f : 1));
                    float next = k == count - (offset ? 0 : 1) ? end :
                        cut + pitch * .34f * (Vein(island.Frame.ToGeographic(mid + right * cut), low, hardness) - .5f);
                    Point p = mid + right * ((x + next) * .5f) + normal * Mortar;
                    var ground = island.Sample(p);
                    Point source = island.Frame.ToGeographic(p);
                    int cell = SurveyGrid.Index(source);
                    var state = atlas.Ruins[cell];
                    float vein = Vein(source, high, hardness);
                    float split = Min(1, decay * (.42f + .73f * vein) +
                        (cause == Cause.Roots ? .37f : .17f) * state.Roots / 255f);
                    float wet = state.Damp / 255f, shade = state.Shade / 255f;
                    float wick = Max(ground.Y, ground.Water) + .17f + wet * (.56f + split);
                    float head = Rules.Ease((high - block.Top + 3) / 3);
                    int stone = Mix(rock, 0xca9765, .27f * vein * (1 - hardness));
                    stone = Tint(stone, (.79f + .39f * vein) * (1 - .16f * shade));
                    int stain = Mix(0x754c36, 0x344e42, wet);
                    if (cause == Cause.Seepage) wick += wet * .56f;
                    int heel = Mix(stone, stain, .76f * Rules.Ease((wick - low + .5f) * .87f) + .21f * wet * split);
                    int face = Mix(stone, stain, .71f * Rules.Ease((wick - high + .5f) * .87f) + .39f * wet * head);
                    V a = At(mid, low) + u * x;
                    if (low < ground.Y + 2.53f && high > ground.Y - .42f)
                        DressedStone(a, u, n, next - x, high - low, face, heel, split, vein);
                    else
                        HighStone(a, u, n, next - x, high - low, face, heel, split);
                    x = next;
                }
                low = high;
            }
        }

        // The entire bevel is inside the measured block. A lost upper corner
        // exposes a separate fracture plane and the wash beneath the joint.
        void DressedStone(V a, V u, V n, float width, float rise, int face, int heel, float split, float grain)
        {
            if (grain < .5f) { a += u * width; u = -u; }
            V b = a + u * width, c = b + Y * rise, d = a + Y * rise;
            float edge = Min(.16f * Min(width, rise), .023f + .071f * split);
            V outcrop = n * (Mortar * (.97f - .28f * split));
            V p = a + outcrop + (u + Y * (.64f + grain)) * edge;
            V q = b + outcrop + (Y - u * (1.5f - grain)) * edge;
            V r = c + outcrop - (u + Y * (.46f + grain)) * edge;
            V s = d + outcrop * (1 - split * .51f) + (u * (.57f + grain) - Y) * edge;
            int joint = Tint(heel, .5f);
            Panel(a, b, q, p, n, joint, Matte, heel);
            Panel(b, c, r, q, n, joint, Matte, Tint(face, .85f));
            if (split < .48f)
            {
                Panel(p, q, r, s, n, heel, Matte, face);
                Panel(d, a, p, s, n, joint, Matte, heel);
                Panel(c, d, s, r, n, joint, Matte, Tint(face, 1.13f));
                return;
            }
            V left = V.Lerp(s, p, .09f + .31f * split);
            V back = V.Lerp(s, r, .04f + .18f * split);
            int wash = Mix(face, heel, .64f);
            V wick = V.Lerp(p, q, .025f + .048f * split);
            Panel(wick, q, r, back, n, heel, Matte, face);
            Panel(p, wick, back, left, n, Tint(heel, .78f), Matte, Tint(wash, .86f));
            Panel(d, a, p, left, n, joint, Matte, heel);
            Panel(c, d, back, r, n, joint, Matte, Tint(face, 1.1f));
            Tri(d, left, back, n, joint, Matte, Tint(wash, 1.12f));
        }

        // Above reach the cut contracts to two fillets sharing a mitre.
        void HighStone(V a, V u, V n, float width, float rise, int face, int heel, float split)
        {
            V b = a + u * width, c = b + Y * rise, d = a + Y * rise;
            float seam = Min(.14f * Min(width, rise), .062f + .122f * split);
            V corner = c - (u + Y) * seam + n * (Mortar * (.83f - .44f * split));
            Panel(a, b, corner, d, n, Tint(heel, .85f), Matte, face);
            Tri(b, c, corner, n, Tint(heel, .41f), Matte, face);
            Tri(c, d, corner, n, Tint(face, .49f), Matte, face);
        }

        // The cross-bay fall has a solid measured footprint. Adjacent
        // fragments meet on an oblique broken lattice inside that volume.
        // The mantle narrows upward. One lodged spine reaches the full top.
        void Slump(Block wall, Point along, float half, float width, float foot, int rock, RuinCell state,
                   SiteRecord parent)
        {
            float height = wall.Top - foot;
            V u = At(along, 0), n = At(along.Right, 0);
            int runs = 2 * (int)Max(1, Round(half / 1.16f)), layers = (int)Max(3, Round(height / .74f));
            float pitch = half * 2 / runs, lift = height / layers;
            V Tip(int i, int j, int side)
            {
                float x = pitch * i - half, t = j / (float)layers;
                // Trace an overturned joint back up the parent. Broken
                // beds shear further apart towards the far end of the fall.
                float travel = (x + half) / (2 * half);
                Point at = parent.At + parent.Direction * Min(parent.Radius, lift * j + width * side);
                float source = parent.Y + parent.Height + x - half;
                float grain = Vein(at, source + lift * ((.41f + .28f * travel) * j + .21f * side), .35f);
                float cross = Vein(at, source * .37f - lift * ((.35f + .18f * travel) * j + .64f * grain), .71f);
                bool fixedEnd = i == 0 || i == runs || j == layers && i == runs / 2;
                float offset = fixedEnd ? 0 : pitch * (grain - .5f) * (.43f + .31f * travel);
                float slip = j == 0 ? 0 : j == layers ? -.19f - .48f * cross : (cross - .5f) * .55f;
                float reach = width * (.693f - .21f * t * t - .22f * grain);
                return At(wall.Center, foot + lift * (j + slip)) + u * (x + offset) + n * (side * reach);
            }
            int earth = Mix(0x5b4234, 0x344332, state.Damp / 255f);
            // High shear splits the stone along its shorter diagonal.
            // Each fragment retains one broad bedding plane. The rough
            // planes of the two halves meet inside a dark, recessed joint.
            void Fragment(V a, V b, V c, V outwards, V thrust, float loss, int face)
            {
                float heel = .044f + .16f * loss;
                V p = V.Lerp(a, (b + c) * .5f, heel) + thrust * (.48f + .48f * loss);
                V q = V.Lerp(b, (a + c) * .5f, .26f - heel) + thrust * .89f;
                V r = V.Lerp(c, (b + a) * .5f, .09f + .15f * loss) + thrust * (.91f - .42f * loss);
                int joint = Tint(face, .43f);
                Panel(a, b, q, p, outwards, joint, Matte, face);
                Panel(b, c, r, q, outwards, joint, Matte, Tint(face, .79f));
                Panel(c, a, p, r, outwards, joint, Matte, Tint(face, 1.09f));
                Tri(p, q, r, outwards, face, Matte, Tint(face, .71f));
            }
            foreach (int side in Sides)
            for (int j = 0; j < layers; j++)
            {
                float fraction = (j + .5f) / layers;
                for (int i = 0; i < runs; i++)
                {
                    V a = Tip(i, j, side), b = Tip(i + 1, j, side);
                    V c = Tip(i + 1, j + 1, side), d = Tip(i, j + 1, side);
                    float slip = Rules.Clamp((b.Y - a.Y) / lift + .5f, .15f, .83f);
                    V cut = n * side;
                    V projection = cut * (width * (.117f + .14f * fraction + .12f * slip));
                    float breakage = Vein(parent.At, parent.Y + i * pitch * .29f +
                        j * lift * (.78f + .41f * slip) + side * .14f, .51f);
                    int face = Mix(earth, Tint(rock, .49f + .63f * slip + .53f * breakage),
                                   .54f + .45f * fraction);
                    float shear = Abs(d.Y - a.Y - (c.Y - b.Y)) / lift;
                    if (shear + breakage * .39f > .61f)
                    {
                        if ((b - d).LengthSquared() < (a - c).LengthSquared())
                            (a, b, c, d) = (b, c, d, a);
                        Fragment(a, b, c, cut, projection, slip, face);
                        Fragment(c, d, a, cut, projection, 1 - slip, Mix(face, rock, breakage));
                        continue;
                    }
                    V p = V.Lerp(a, b, .035f + slip * .19f) + (d - a) * .08f + projection;
                    V q = V.Lerp(b, c, .24f * slip) + (a - b) * .073f + projection * .81f;
                    V r = V.Lerp(c, d, .21f - slip * .17f) + (b - c) * .11f + projection * .72f;
                    V s = V.Lerp(d, a, .27f - slip * .24f) + (c - d) * .08f + projection;
                    int joint = Tint(face, .43f);
                    // A fracture changes direction across the exposed core.
                    // A separate spall shelters the darker, settling fines.
                    Tri(a, b, q, cut, joint, Matte, face);
                    Tri(a, p, q, cut, face, Matte, Tint(face, .69f));
                    Tri(b, c, r, cut, joint, Matte, face);
                    Tri(r, q, b, cut, face, Matte, joint);
                    Tri(c, d, s, cut, joint, Matte, face);
                    Tri(s, r, c, cut, Tint(face, 1.18f), Matte, face);
                    Tri(d, a, p, cut, joint, Matte, face);
                    Tri(p, s, d, cut, face, Matte, joint);
                    Tri(q, r, s, cut, face, Matte, Tint(face, .88f));
                    Tri(s, p, q, cut, Tint(face, .91f), Matte, face);
                }
                int end = side < 0 ? 0 : runs;
                V back = Tip(end, j, -1), front = Tip(end, j, 1);
                V next = Tip(end, j + 1, -1), tip = Tip(end, j + 1, 1);
                Tri(back, front, tip, u * side, earth, Matte, rock);
                Tri(tip, next, back, u * side, rock, Matte, earth);
            }
            for (int i = 0; i <= runs; i++)
            {
                V a = Tip(i, layers, -1), b = Tip(i, layers, 1);
                V ridge = (a + b) * .5f;
                ridge.Y = i == runs / 2 ? wall.Top : ridge.Y + lift * .18f;
                if (i == 0 || i == runs) Tri(a, b, ridge, i == 0 ? -u : u, earth, Matte, rock);
                if (i == runs) break;
                V c = Tip(i + 1, layers, -1), d = Tip(i + 1, layers, 1);
                V peak = (c + d) * .5f;
                peak.Y = i + 1 == runs / 2 ? wall.Top : peak.Y + lift * .18f;
                Panel(a, c, peak, ridge, Y, Tint(rock, .71f), Matte, rock);
                Panel(b, d, peak, ridge, Y, rock, Matte, Tint(rock, 1.16f));
            }
        }

        // The drip edges retreat with material loss. One continuous ridge
        // through the section still reaches the measured parapet height.
        void WallHead(IslandAtlas atlas, Block wall, Point along, float half, float width, float lip,
                      int rock, float decay)
        {
            V u = At(along, 0), v = At(along.Right, 0), center = At(wall.Center, wall.Top - lip);
            int count = 2 * (int)Max(1, Round(half / (1.84f - .68f * decay)));
            V foot = default, back = default, crest = default, front = default;
            for (int j = 0; j <= count; ++j)
            {
                float x = half * (2f * j / count - 1);
                Point at = island.Frame.ToGeographic(wall.Center + along * x);
                var state = atlas.Ruins[SurveyGrid.Index(at)];
                float grain = Vein(at, wall.Top, 1 - decay);
                float loss = decay * (.19f + .45f * grain + .25f * state.Fracture / 255f);
                float edge = width * (.988f - .36f * loss);
                float drop = j == count / 2 ? 0 : lip * loss * (.41f + .57f * grain);
                V baseAt = center + u * x;
                V ridge = baseAt + Y * (lip - drop) + v * (width * .26f * (grain - .5f));
                V a = baseAt - v * edge + Y * (lip - drop) * (.84f - .39f * grain * decay);
                V b = baseAt + v * edge + Y * (lip - drop) * (.81f - .36f * (1 - grain) * decay);
                int cap = Mix(Tint(rock, 1.13f), 0x5c6444, state.Damp / 255f * (.27f + .49f * loss));
                int bed = Tint(cap, .54f);
                if (j == 0 || j == count)
                {
                    V outwards = j == 0 ? -u : u;
                    Panel(baseAt - v * width, baseAt + v * width, b, a, outwards, bed, Matte, cap);
                    Tri(a, b, ridge, outwards, cap, Matte, Tint(rock, 1.21f));
                }
                if (j > 0)
                {
                    Panel(foot - v * width, baseAt - v * width, a, back, -v, bed, Matte, cap);
                    Panel(foot + v * width, baseAt + v * width, b, front, v, bed, Matte, cap);
                    Panel(back, a, ridge, crest, Y, cap, Matte, Tint(cap, 1.13f));
                    Panel(front, b, ridge, crest, Y, cap, Matte, Tint(cap, 1.13f));
                }
                foot = baseAt; back = a; front = b; crest = ridge;
            }
        }
    }
}

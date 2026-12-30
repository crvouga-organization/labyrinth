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
        IEnumerable<Chunk> SurvivingWorks(IslandAtlas atlas)
        {
            if (atlas.Ruins == null) yield break;
            var roofs = new HashSet<int>();
            foreach (var rest in BondedWalls(atlas)) yield return rest;
            PaveLanding(atlas, island.EntranceLanding());
            var fall = Overturn(atlas);
            foreach (var s in atlas.Ruins.Sites)
            {
                switch (s.Kind)
                {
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
                        ExposedWay(atlas, s, fall);
                        break;
                    default: continue;
                }
                yield return null;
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
                    case Feature.Watchtower when IslandRelief.For(island).Watch is GateWatch watch:
                        SignalTower(watch, s, atlas);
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
                        if (!roofs.Contains(i + 1)) PlateDebris(atlas, s);
                        break;
                    default: continue;
                }
                yield return null;
            }
            if (mechanisms) Bearings(island.Works);
            stoneGrid = null;
        }

        // The ruins epoch resolves at most one cross-bay overturn.
        // Its site and the old paving are in the same geographic frame.
        static SiteRecord Overturn(IslandAtlas atlas)
        {
            foreach (var s in atlas.Ruins.Sites)
                if (s.Kind == Feature.Rubble) return s;
            return default;
        }

        // The chipped edge need not run parallel to either the road
        // or the wall. Test the actual trapezoid before accepting it.
        bool ClearShoulder(V a, V b, V c, V d)
        {
            if (!courses.TryGetValue((Bay(a.X), Bay(a.Z)), out var list)) return true;
            V low = V.Min(V.Min(a, b), V.Min(c, d)), high = V.Max(V.Max(a, b), V.Max(c, d));
            foreach (int index in list)
            {
                Block wall = finishedWalls[index];
                Point p = wall.Center, h = wall.Half;
                if (high.X < p.X - h.X || low.X > p.X + h.X ||
                    high.Z < p.Z - h.Z || low.Z > p.Z + h.Z) continue;
                bool Outside(V start, V end, V inside)
                {
                    Point axis = new Point(end.Z - start.Z, start.X - end.X);
                    Point from = new Point(start.X, start.Z);
                    if ((new Point(inside.X, inside.Z) - from).Dot(axis) < 0) axis = -axis;
                    float support = h.X * Abs(axis.X) + h.Z * Abs(axis.Z);
                    return (p - from).Dot(axis) < -support;
                }
                if (!Outside(a, b, c) && !Outside(b, c, d) && !Outside(c, d, a) && !Outside(d, a, b))
                    return false;
            }
            return true;
        }

        void ExposedWay(IslandAtlas atlas, SiteRecord bed, SiteRecord fall)
        {
            Point offset = fall.At - bed.At;
            float cut = offset.Dot(bed.Direction);
            if (fall.Kind != Feature.Rubble || Abs(bed.Direction.Dot(fall.Direction)) > .001f ||
                Abs(offset.Dot(fall.Direction)) >= fall.Radius || Abs(cut) > bed.Radius + WallRadius)
            {
                WornWay(atlas, bed);
                return;
            }
            // The old paving is still recorded beneath the fallen mass.
            // Expose just its two surviving lengths, up to the deposit.
            foreach (int side in Sides)
            {
                float from = Max(-bed.Radius, side * cut + WallRadius);
                if (bed.Radius - from < .1f) continue;
                var visible = bed;
                visible.At += bed.Direction * (side * (bed.Radius + from) * .5f);
                visible.Radius = (bed.Radius - from) * .5f;
                WornWay(atlas, visible);
            }
        }

        void PlateDebris(IslandAtlas atlas, SiteRecord plate)
        {
            // BrokenRoof centres each bank 1.21 m inside its plate.
            // Allow the full 0.69 m of debris at a failed bearing and
            // keep a centimetre clear of the thickest surviving return.
            plate.Radius -= Max(0, WallRadius + .69f + .01f - 1.21f);
            BrokenRoof(atlas, plate);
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

        // Cut each fracture cell by the closer half-plane of two joints.
        // The metric leans down the fall. A change of slope changes the
        // direction of a split, not the prism that brought it to rest.
        static int SplitFall(Point[] contour, int count, Point[] clipped, Point p, Point q, float slip)
        {
            Point middle = (p + q) * .5f, delta = q - p;
            float across = delta.X + delta.Z * slip;
            Point axis = new Point(across, across * slip + .67f * delta.Z);
            int size = 0;
            Point a = contour[count - 1];
            float d = (a - middle).Dot(axis);
            for (int i = 0; i < count; ++i)
            {
                Point b = contour[i];
                float e = (b - middle).Dot(axis);
                if ((d < 0) != (e < 0)) clipped[size++] = a + (b - a) * (d / (d - e));
                if (e < 0) clipped[size++] = b;
                a = b; d = e;
            }
            return size;
        }

        // One overturn spans the bay. Follow the missing height up the old
        // wall, starting at the failed corner and travelling towards the
        // crest. Its outer beds take the longer fall and break more finely.
        void Slump(Block wall, Point along, float half, float foot, int rock,
                   IslandAtlas atlas, SiteRecord fall, SiteRecord parent)
        {
            float lost = parent.Height;
            foreach (var s in atlas.Ruins.Sites)
                if (s.Kind == Feature.Ruin && s.Parent == fall.Parent) lost -= s.Height;
            var state = atlas.Ruins[fall.Cell];
            float hard = atlas.Land[parent.Source].Resistance / 255f;
            Point start = fall.At - fall.Direction * (Stonework.Bay / 2);
            Point back = parent.Direction * ((parent.At - start).Dot(parent.Direction) > 0 ? 1 : -1);
            float drop = StoneBed(wall.Center - along * half) - StoneBed(wall.Center + along * half);
            float slip = Rules.Clamp(.29f + .72f * drop / (2 * half), .17f, .7f);
            float height = wall.Top - foot - .35f, end = half - .105f;
            // The lodged fragments stand against the near support and
            // trail away towards the foot of the opposite abutment.
            float Rise(float x) => height - Abs(x / end) * (x < 0 ? .17f + .18f * hard : .41f + .51f * slip);
            bool Rim(Point p) => Abs(p.Z - Rise(p.X)) < .00001f;
            bool End(Point p) => Abs(p.X) >= half - .105f * p.Z / Rise(p.X > 0 ? end : -end) - .00001f;
            float Travel(float x) => .5f + .5f * x / half;
            float Grain(Point p, float depth = 0) => Vein(start + back * p.Z,
                parent.Y + parent.Height - lost * (1 - Travel(p.X)) + depth, hard);
            int columns = (int)Max(4, Round(half * 2 / (1.1f + .68f * hard)));
            var centers = new List<Point>();
            for (int i = 0; i < columns; ++i)
            {
                float t = (i + .5f) / columns;
                float x = half * (2 * t * (1.3f - .3f * t) - 1);
                int rows = (int)Max(2, Round(height * (.52f + .53f * t + .14f * (1 - hard))));
                for (int j = 0; j < rows; ++j)
                {
                    float y = height * (j + .5f) / rows;
                    float split = Grain(new Point(x, y), y * (.58f + .35f * t));
                    float lift = Grain(new Point(x, y), .8f * split - y * .54f);
                    float course = x + (split - .5f) * 1.31f * half / columns;
                    course = Rules.Clamp(course, -end + .08f, end - .08f);
                    centers.Add(new Point(course, Rise(course) * (j + .5f + (lift - .5f) * .79f) / rows));
                }
            }

            V u = At(along, 0), n = At(along.Right, 0), origin = At(wall.Center, foot);
            V Corner(Point p, float depth) => origin + u * p.X + Y * p.Z + n * depth;
            V Joint(Point p, int side) => Corner(p, side * (.44f - .21f * p.Z / height - .12f * Grain(p)));
            int earth = Mix(0x654935, 0x344332, state.Damp / 255f);
            // The cross-section rakes back from both abutments. Cap only
            // exterior edges. The lodged centre reaches the fitted height.
            void Close(Point a, Point b)
            {
                if (Rim(a) && Rim(b))
                {
                    V Crest(Point p) => Corner(p, 0) + Y * (p.X == 0 ? .35f : .042f + .28f * Grain(p));
                    V p = Crest(a), q = Crest(b);
                    foreach (int side in Sides)
                        Facet(Joint(a, side), Joint(b, side), q, p, Y, earth, rock);
                    if (Abs(a.X) == end) Tri(Joint(a, -1), Joint(a, 1), p, u * a.X, earth, Matte, rock);
                    if (Abs(b.X) == end) Tri(Joint(b, -1), Joint(b, 1), q, u * b.X, earth, Matte, rock);
                }
                else if (a.X * b.X > 0 && End(a) && End(b))
                    Facet(Joint(a, -1), Joint(a, 1), Joint(b, 1), Joint(b, -1), u * a.X, earth, rock);
            }

            var contour = new Point[centers.Count + 5];
            var clipped = new Point[contour.Length];
            var tips = new List<Point> { new Point(0, height), new Point(end, Rise(end)), new Point(-end, Rise(-end)) };
            foreach (var center in centers)
            {
                contour[0] = new Point(-half, 0); contour[1] = new Point(half, 0);
                contour[2] = new Point(end, Rise(end)); contour[3] = new Point(0, height);
                contour[4] = new Point(-end, Rise(-end));
                int count = 5;
                foreach (var other in centers)
                {
                    if (center.Equals(other)) continue;
                    count = SplitFall(contour, count, clipped, center, other, slip);
                    (contour, clipped) = (clipped, contour);
                }
                // Adjacent clips arrive at a corner in different orders.
                // Reuse the same physical joint for both faces and the rim.
                for (int i = 0; i < count; ++i)
                {
                    int k = 0;
                    while (k < tips.Count && (tips[k] - contour[i]).Squared > 1e-8f) ++k;
                    if (k == tips.Count) tips.Add(contour[i]);
                    else contour[i] = tips[k];
                }
                float damage = Travel(center.X), fraction = center.Z / height;
                foreach (int side in Sides)
                {
                    float grain = Grain(center, .28f * side);
                    int cut = Tint(rock, .52f + .83f * grain);
                    int tone = Mix(earth, cut, Min(1, .31f + 1.03f * fraction));
                    float reach = .59f - .132f * fraction + .18f * (grain - .5f);
                    V FaceAt(Point p)
                    {
                        float chip = Grain(p, side * .42f);
                        Point d = (p - center) * (.975f - (.22f + .39f * damage) * chip);
                        float depth = reach + d.X * (grain - .48f) * .32f - d.Z * (.17f - .19f * grain);
                        return Corner(center + d, side * Rules.Clamp(depth, .32f, WallRadius));
                    }
                    V face = n * side;
                    V middle = FaceAt(center);
                    for (int i = 0; i < count; ++i)
                    {
                        Point a = contour[i], b = contour[(i + 1) % count];
                        if (a.Equals(b)) continue;
                        V p = FaceAt(a), q = FaceAt(b);
                        Facet(Joint(a, side), Joint(b, side), q, p, face, Tint(tone, .46f), tone);
                        Tri(p, q, middle, face, tone, Matte, Tint(tone, 1.07f));
                        if (side == 1) Close(a, b);
                    }
                }
            }
        }
    }
}

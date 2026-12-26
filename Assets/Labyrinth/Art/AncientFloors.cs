using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        GroundGrid? stoneGrid;

        float StoneBed(Point p) =>
            stoneGrid.HasValue && stoneGrid.Value.Bearing(p, out V a, out _) ? a.Y : Level(p);

        V OnBed(Point p, float height = 0) => At(p, StoneBed(p) + height);

        bool Seated(V a, V b, V c) => !stoneGrid.HasValue || stoneGrid.Value.Bears(a, b, c);

        // Refine at changes of support. Keep the measured stream bed
        // beneath a fallen tree, including both transfers onto its banks.
        partial void FitAncientBeds(System.Action<Point, Point> bed)
        {
            var atlas = ((ILayeredIsland)island).Atlas;
            if (atlas.Ruins == null) return;
            foreach (var s in atlas.Ancients.Sites)
            {
                if (s.Kind == Feature.Canal)
                    bed(island.Frame.ToWorld(s.At), new Point(5, 5));
                if (s.Kind is not (Feature.Shrine or Feature.Watchtower or Feature.Bridge)) continue;
                var slab = new HistoricalSlab(s, island.Frame);
                if (slab.Pier) bed(slab.Center, slab.Bounds);
                else
                {
                    foreach (int end in Sides)
                        bed(slab.Center + slab.Along * (end * slab.Half.X), new Point(slab.Half.Z, slab.Half.Z));
                }
            }
            foreach (var s in atlas.Ruins.Sites)
            {
                if (s.Kind is not (Feature.FallenTree or Feature.Road)) continue;
                Point p = island.Frame.ToWorld(s.At), along = WorkAxis(s.Direction);
                int reach = (int)Ceiling(s.Radius);
                float shoulder = s.Kind == Feature.Road ? 1.12f : s.Height;
                for (int i = -reach; i <= reach; ++i)
                    bed(p + along * i, new Point(shoulder, shoulder));
            }
        }

        // Dressed heads of tread stones. The bank supplies the climb. At
        // a junction the old cuts end in the common, compacted landing.
        void WornWay(IslandAtlas atlas, SiteRecord s)
        {
            var original = atlas.Ancients.Sites[s.Parent - 1];
            float depth = s.Height / original.Height;
            bool stair = s.Kind == Feature.Stair, lane = s.Kind == Feature.Road;
            Point center = island.Frame.ToWorld(s.At), d = WorkAxis(s.Direction);
            float run = 2 * s.Radius;
            float pitch = stair ? Rules.Clamp(.15f * 200 / s.Subtype, .43f, .85f) : lane ? .86f : 1.25f;
            var landing = island.EntranceLanding();
            int cuts = (int)Max(1, Round(run / pitch));
            pitch = run / cuts;
            float half = lane ? 1.6f : 2.25f;
            for (int i = 0; i < cuts; ++i)
            {
                Point p = center + d * (pitch * (i + .5f) - s.Radius);
                if (WorkDistance(p) < pitch + .6f) continue;
                if (landing.Road == s.Parent && landing.Paved(p)) continue;
                Point source = island.Frame.ToGeographic(p);
                int here = SurveyGrid.Index(source);
                var r = atlas.Ruins[here];
                float use = (r.Road + atlas.Ancients[here].Traffic) / 510f;
                float polish = Rules.Clamp(.36f * depth + .87f * use, 0, 1);
                int rock = QuarryStone(atlas.Land[here].Rock);
                int stain = Mix(0x866e4b, 0x4a5142, r.Damp / 255f);
                int worn = Mix(stain, rock, .54f + .46f * polish);
                float loss = (r.Fracture + r.Roots) / 510f;
                float shoulder = Min(1, Min(i + .5f, cuts - i - .5f) * pitch / half);
                float broad = half * (.52f + .36f * polish) * shoulder;
                float rise = Min(stair ? .034f : .022f, s.Height * .36f);
                float width = pitch * (.405f + .076f * depth);
                Point lo = p - d * width, hi = p + d * width;
                V a = OnBed(lo, rise), b = OnBed(hi, stair ? .006f : rise * .84f);
                int wings = 0;
                V toe = Y * (.074f + rise);
                foreach (int side in Sides)
                {
                    Point sideAt = p + d.Right * (broad * side);
                    var margin = atlas.Ruins[SurveyGrid.Index(island.Frame.ToGeographic(sideAt))];
                    float nick = .38f * loss + margin.Roots / 700f;
                    float chip = Vein(island.Frame.ToGeographic(sideAt), b.Y, depth) * nick;
                    Point edge = d.Right * (broad * side * (1 - nick));
                    // Loss of the bed breaks the outer cantilever first.
                    // The remaining packed grit can survive without a slab.
                    V c, e;
                    bool rests;
                    do
                    {
                        c = OnBed(hi + edge * (1 - chip * .66f), .006f);
                        e = OnBed(lo + edge, .006f);
                        rests = Seated(a, b, c) && Seated(c, e, a) && ClearShoulder(a, b, c, e);
                        edge *= .62f;
                    }
                    while (!rests && edge.Squared > .065f);
                    if (!rests) continue;
                    wings += side;
                    int polishTone = Tint(worn, .95f + .19f * Vein(source, b.Y, depth));
                    // Keep the joint and both chipped ends seated, including
                    // where the dressed course meets an oblique grade break.
                    Tri(a, b, c, Y, polishTone, Matte, stain);
                    Tri(c, e, a, Y, stain, Matte, polishTone);
                    RegisterFlag(a, b, c);
                    RegisterFlag(c, e, a);
                    V outwards = At(d.Right * side, 0);
                    Panel(c - toe, e - toe, e, c, outwards, Tint(stain, .48f), Matte, stain);
                    Panel(e - toe, a - toe, a, e, -At(d, 0), Tint(stain, .46f), Matte, worn);
                    Panel(c - toe, b - toe, b, c, At(d, 0), Tint(stain, .46f), Matte, stain);
                }
                if (wings != 0)
                    Panel(a - toe, b - toe, b, a, At(d.Right * -wings, 0), Tint(stain, .48f), Matte, worn);
            }
        }

        void PavedCourt(IslandAtlas atlas, SiteRecord s)
        {
            Point c = island.Frame.ToWorld(s.At), d = WorkAxis(s.Direction);
            var state = atlas.Ruins[s.Cell];
            int stone = QuarryStone(atlas.Land[s.Cell].Rock);
            int wet = Mix(stone, 0x364d42, state.Damp / 255f * .74f);
            bool apron = s.Kind == Feature.Terrace && s.Why == Cause.Water;
            if (s.Kind == Feature.Terrace && !apron)
            {
                // Short courses at the two shoulders retain the abandoned
                // cut. Leave walking room around a screened offering stone.
                float width = s.Radius * .67f;
                foreach (int side in Sides)
                {
                    Point edge = c + d.Right * (side * width);
                    for (int j = -2; j <= 2; ++j)
                    {
                        Point p = edge + d * j;
                        if (WallDistance(p) < .79f || WorkDistance(p) < .85f) continue;
                        Flag(p, d, .46f, .36f, wet, stone, .022f);
                    }
                }
                return;
            }

            // The rain apron pitches to an open feed, then drops down the
            // four sides of the storage tank. Keep the actual water stage
            // visible over the invert, including the submerged bottom.
            int along = s.Kind == Feature.Canal ? 2 : 4;
            int across = apron ? 6 : s.Kind == Feature.Canal ? 2 : 4;
            for (int i = -along; i < along; ++i)
            for (int j = -across; j < across; ++j)
            {
                Point p = c + d * (.5f * i + .25f) + d.Right * (.5f * j + .25f);
                float wash = 1 - Rules.Ease(Abs(j + .5f) / across);
                bool lip = s.Kind == Feature.Cistern && Max(Abs(i + .5f), Abs(j + .5f)) > 3;
                int tone = lip ? Tint(stone, 1.13f) : Mix(stone, wet, .34f + .57f * wash);
                p = new Point(Round(p.X * 4) * .25f, Round(p.Z * 4) * .25f);
                float grain = Vein(island.Frame.ToGeographic(p), StoneBed(p), state.Fracture / 255f);
                bool channel = s.Kind == Feature.Canal && Abs(j + .5f) < 1;
                var soil = island.Sample(p);
                // Darkening is relative to this actual cut and waterline.
                // The narrow exposed salt band follows a different level on
                // a dry survey or after the settled basin is silted in.
                float above = soil.Y - soil.Water;
                float mineral = Rules.Ease(1 - Abs(above - .051f) * 8);
                if (s.Kind == Feature.Cistern)
                {
                    int crust = Mix(stone, 0xf6d897, .73f);
                    tone = Mix(tone, wet, .68f * Rules.Ease(-above * 3));
                    tone = Mix(tone, crust, mineral * .53f);
                }
                int face = channel ? wet : Tint(tone, .835f + grain * .29f);
                BedTile(p, Tint(wet, .53f), face, lip ? .022f : channel ? .004f : .009f);
            }
        }

        // A regular half-metre seat needs only one diagonal. Erosion around
        // a water cut can split either triangle below the dressed face.
        void BedTile(Point center, int joint, int face, float rise, Point header = default)
        {
            int first = indices.Count;
            const float half = Foundations.Cell * .5f;
            float x = half * (1 + Abs(header.X)), z = half * (1 + Abs(header.Z));
            V a = OnBed(center + new Point(-x, -z), .003f);
            V b = OnBed(center + new Point(-x, z), .003f);
            V c = OnBed(center + new Point(x, z), .003f);
            V d = OnBed(center + new Point(x, -z), .003f);
            V mid = (b + d) * .5f, lift = Y * rise;
            if (stoneGrid is GroundGrid grid &&
                (!grid.Bears(a + lift, b + lift, d + lift) || !grid.Bears(d + lift, b + lift, c + lift)))
            {
                // At a bend, split a long header along its joint before
                // deciding whether either half needs a cut seat.
                if (header.Squared > 0)
                {
                    BedTile(center - header * half, joint, face, rise);
                    BedTile(center + header * half, joint, face, rise);
                    return;
                }
                grid.CutLining(this, center, half * .93f, .003f + rise, joint, face);
                RegisterPaving(first);
                return;
            }
            float bevel = header.Squared > 0 ? .048f : .07f;
            V p = V.Lerp(a, mid, bevel) + lift, q = V.Lerp(b, mid, bevel) + lift;
            V r = V.Lerp(c, mid, bevel) + lift, s = V.Lerp(d, mid, bevel) + lift;
            Tri(p, q, s, Y, face);
            Tri(s, q, r, Y, face);
            Panel(a, b, q, p, Y, joint, Matte, face);
            Panel(b, c, r, q, Y, joint, Matte, face);
            Panel(c, d, s, r, Y, joint, Matte, face);
            Panel(d, a, p, s, Y, joint, Matte, face);
            RegisterPaving(first);
        }

        void Flag(Point center, Point direction, float half, float side, int shadow, int top, float rise)
        {
            Point u = direction * half, v = direction.Right * side;
            V p = OnBed(center, rise);
            V a = OnBed(center - u - v, -.004f), b = OnBed(center + u - v, -.004f);
            V c = OnBed(center + u + v, -.004f), d = OnBed(center - u + v, -.004f);
            if (!Seated(a, b, p) || !Seated(b, c, p) || !Seated(c, d, p) || !Seated(d, a, p)) return;
            int first = indices.Count;
            Tri(a, b, p, Y, shadow, Matte, top);
            Tri(b, c, p, Y, shadow, Matte, top);
            Tri(c, d, p, Y, shadow, Matte, top);
            Tri(d, a, p, Y, shadow, Matte, top);
            RegisterPaving(first);
        }

        // Passing feet sweep a roof fall towards the two old plates. Keep
        // the shallow residue on the floor, away from the handling beds.
        void BrokenRoof(IslandAtlas atlas, SiteRecord roof)
        {
            Point p = island.Frame.ToWorld(roof.At), d = WorkAxis(roof.Direction);
            int cuts = (int)Max(1, Round(roof.Radius * 1.3f));
            float pitch = roof.Radius * 1.54f / cuts;
            foreach (int side in Sides)
            for (int k = 0; k < cuts; ++k)
            {
                Point edge = p + d.Right * (side * (roof.Radius - 1.21f)) +
                             d * (pitch * (k + .5f - cuts * .5f));
                int cell = SurveyGrid.Index(island.Frame.ToGeographic(edge));
                var r = atlas.Ruins[cell];
                if (r.Debris == 0 || WorkDistance(edge) < 1) continue;
                float mass = r.Debris / 255f;
                int rock = QuarryStone(atlas.Land[cell].Rock);
                Flag(edge, d, pitch * .48f, .16f + mass * .53f, Mix(rock, 0x453d2b, .69f),
                     Tint(rock, 1 - .32f * r.Damp / 255f), .013f + .029f * mass);
            }
        }

        void FallenTimber(SiteRecord log, SiteRecord parent)
        {
            if (LogCrossing.Lodged(log))
            {
                LodgedTimber(new LogCrossing(log, island.Frame, parent), parent, log.Parent);
                return;
            }
            // Older charts have their own surveyed rise and bark fit.
            Point along = WorkAxis(log.Direction), center = island.Frame.ToWorld(log.At);
            float length = log.Radius * 2;
            int cuts = 2 * (int)Ceiling(log.Radius / .74f);
            int bark = FieldGuide.Plant(parent.Subtype).Form == GrowthForm.Conifer ? 0x50372a : 0x594939;
            int sap = Mix(bark, 0xd9b06a, .73f);
            // The occupied surface already carries the load. The split
            // bole loses girth towards the far bank. Project all eight strips
            // of bark against the terrain, including both bank transfers.
            V Rib(float reach, int rib)
            {
                Point at = center + along * (reach - log.Radius);
                float radius = log.Height * .5f * (1 - .22f * reach / parent.Height);
                float x = rib * .25f;
                Point skin = at + along.Right * (x * radius);
                float bed = StoneBed(skin);
                float crest = reach == log.Radius ? log.Y + log.Height : StoneBed(at);
                float profile = .024f - .054f * x * x * x * x;
                if (reach == 0 || reach == length) profile -= .045f * (1 + x);
                return At(skin, Min(crest, bed) + profile);
            }

            void Course(float start, float end, int depth)
            {
                // Refine only where the curved surface crosses a break
                // in grade. Subdivide the full section to keep seams shut.
                if (stoneGrid.HasValue && depth < 4)
                for (int i = -4; i < 4; ++i)
                {
                    V a = Rib(start, i), b = Rib(end, i), c = Rib(end, i + 1), d = Rib(start, i + 1);
                    if (stoneGrid.Value.Bears(a, b, c, 1) && stoneGrid.Value.Bears(a, c, d, 1)) continue;
                    float cut = (start + end) * .5f;
                    Course(start, cut, depth + 1);
                    Course(cut, end, depth + 1);
                    return;
                }
                float worn = Rules.Ease(Min(start, length - end) / log.Height);
                float t = (start + end) / (length * 2);
                for (int i = -4; i < 4; ++i)
                {
                    V a = Rib(start, i), b = Rib(end, i), c = Rib(end, i + 1), d = Rib(start, i + 1);
                    int split = i < 0 ? -i : i + 1;
                    int wood = split == 1 ? Mix(sap, bark, .28f * worn) :
                               split == 2 ? Tint(bark, 1.22f) : split == 3 ? Tint(bark, .69f) : bark;
                    // Wider patches of split wood remain towards the stump.
                    // The torn bark tapers in long ridges towards the crown.
                    float tear = Rules.Ease(1 - Abs(i - 1.23f + 3.7f * t));
                    float weather = .91f + .14f * Cos(start * (1.2f + .16f * i) / log.Height);
                    wood = Tint(Mix(wood, sap, .61f * tear * (1 - t)), weather);
                    int dark = Tint(wood, .68f);
                    Tri(a, b, c, Y, i < 0 ? dark : wood, Wood, i < 0 ? wood : dark);
                    Tri(c, d, a, Y, i < 0 ? wood : dark, Wood, i < 0 ? dark : wood);
                }
            }
            for (int k = 0; k < cuts; ++k)
                Course(length * (k / (float)cuts), length * ((k + 1) / (float)cuts), 0);
        }
    }
}

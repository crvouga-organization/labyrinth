using static System.MathF;

namespace Labyrinth.Contracts
{
    // Wildlife uses the same bearing as the fitted branch or open flower.
    // XZ are geographic metres, Y is an absolute height above datum. Only
    // the lower end of a plant follows a small change in fitted grade.
    public static partial class PlantSupport
    {
        // An upright shoot in a level, sheltered site can have no preferred
        // heading. Its primary fork then faces geographic north.
        public static Point Outward(in SiteRecord plant) =>
            plant.Direction.Squared > .0001f ? plant.Direction.Unit : new Point(0,1);

        // Upper surface of the primary fork, and radius of the limb there.
        public static void Perch(in SiteRecord tree, out Point at, out float y, out float radius)
        {
            at = tree.At + Outward(tree) * Min(.34f * tree.Radius, .12f * tree.Height);
            y = tree.Y + .66f * tree.Height;
            radius = Min(.12f * tree.Radius, .013f * tree.Height);
        }

        // Nominal bark radius at the butt, before the first taper.
        public static float TrunkRadius(in SiteRecord tree) =>
            tree.Height*(tree.Subtype switch
            {
                1 or 9 or 10 => .026f, 2 or 6 => .038f, 4 or 11 or 12 => .042f,
                13 or 14 or 15 => .019f, _ => .033f
            });

        // Nominal reach of the fan. Wind, shoot inclination and the
        // alternating roots can add .16, .21 and .13 of that reach.
        public static float RootSpan(in SiteRecord tree)
        {
            var form = FieldGuide.Plant(tree.Subtype).Form;
            if (form == GrowthForm.Palm) return 0;
            float span = form == GrowthForm.Mangrove ? .161f : tree.Subtype == 7 ? .138f : .121f;
            return Min(tree.Radius*.61f,tree.Height*span);
        }

        // The toe flares sideways by up to .012 of tree height. Stilt
        // roots also need the girth of the raised elbow. A palm has
        // no fan but its central stem can lean over the fitted foot.
        public static float RootReach(in SiteRecord tree)
        {
            float span = RootSpan(tree);
            if (span == 0) return Min(.42f*tree.Radius,.14f*tree.Height);
            float toe = FieldGuide.Plant(tree.Subtype).Form == GrowthForm.Mangrove ? .022f : .012f;
            return 1.5f*span+toe*tree.Height;
        }

        // An animal tall enough to meet a lower tier must also clear
        // the secondary boughs. Its own width is added by the caller.
        public static float RootReach(in SiteRecord tree, float clearance)
        {
            float roots = RootReach(tree);
            // Ground-hugging conifers carry their last whorl almost to
            // the root. The others leave room below the first lateral.
            float low = tree.Subtype == 11 || tree.Subtype == 12 ? .04f : .19f;
            return clearance < low*tree.Height ? roots : Max(roots,.78f*tree.Radius);
        }

        // Horizontal envelope of the leaning bole and its leader.
        // Above is in metres from the mounted root. Excludes laterals.
        public static float TrunkReach(in SiteRecord tree, float above)
        {
            if (above > tree.Height) return 0;
            return above < .63f*tree.Height ? Min(.205f*tree.Height,.42f*tree.Radius)
                                            : .54f*tree.Radius;
        }

        // Radius over the lower bole from the foot up to the animal's
        // shoulder. A buried butt on a slope can already lean at grade.
        // Reserve individual flares separately via RootFan.
        public static float LowerTrunkReach(in SiteRecord tree, float height) =>
            Min(TrunkReach(tree,0),1.24f*TrunkRadius(tree)+.17f+.25f*Max(0,height));

        // Retain only the fraction left after clearing and traffic.
        public static byte Remaining(byte cover, in TownCell town) =>
            (byte)((cover*(255-town.Clearing)*(255-town.Traffic)+32512)/65025);

        // A bee and the stem builder share one measured flower per open
        // herb patch. The rest of the colony can branch around it. Root
        // this head at the actual height sample so short pedicels do not
        // acquire the elevation of a neighbouring bank. Epiphytes and
        // water plants have their own vertical supports.
        public static bool Flower(IslandAtlas atlas, int cell, out SiteRecord blossom, Epoch epoch = Epoch.Town)
        {
            blossom = default;
            if ((uint)cell >= SurveyGrid.Count || atlas?.Land == null) return false;
            bool first = epoch == Epoch.Plants;
            var map = first ? atlas.Plants : atlas.Regrowth;
            if (map == null) return false;
            var p = map[cell];
            if (p.Herb == 0 || p.Herb > FieldGuide.PlantCount || p.Nectar == 0) return false;
            var type = FieldGuide.Plant(p.Herb);
            if ((type.Form != GrowthForm.Flower && type.Form != GrowthForm.Herb) ||
                type.Support == Rooting.Tree || type.Nectar == 0) return false;
            byte cover = epoch == Epoch.Town && atlas.Town != null ? Remaining(p.Cover,atlas.Town[cell]) : p.Cover;
            if (cover == 0) return false;
            var land = atlas.Land[cell];
            var moisture = first || atlas.Ruins == null ? land.Moisture : System.Math.Max(land.Moisture,atlas.Ruins[cell].Damp);
            float vigour = .51f+.29f*(cover/255f)+.20f*(moisture/255f);
            Point at = SurveyGrid.At(cell);
            Point bearing = (uint)p.Source < SurveyGrid.Count ? (at-SurveyGrid.At(p.Source)).Unit : default;
            blossom = new SiteRecord
            {
                At = at, Y = land.Height, Direction = bearing, Height = type.Height*vigour,
                Radius = type.Spread*vigour, Kind = Feature.Flower, Subtype = p.Herb,
                Source = cell, From = first ? Epoch.Plants : Epoch.Ruins,
                Why = p.Source == cell ? Cause.Competition : Cause.Dispersal
            };
            return true;
        }

        // A survey records growth before fitting. Mounted foundations,
        // water and wear can subsequently bury or remove a pollination
        // contact. Test the rest point and the whole head, not just a cell.
        public const float BudClearance = .018f, BedMargin = .13f, LaneMargin = 1.47f;

        public static bool Exposed(IIsland island, in SiteRecord flower)
        {
            var surface = island.Sample(island.Frame.ToWorld(flower.At));
            if (surface.Wear > .32f || !FieldGuide.Plant(flower.Subtype).Depth.Allows(surface.Depth))
                return false;
            Bloom(flower,out Point tip,out float y);
            var beneath = island.Sample(island.Frame.ToWorld(tip));
            return y >= Max(Max(surface.Y,surface.Water),Max(beneath.Y,beneath.Water))+BudClearance;
        }

        public static bool AtDoor(IIsland island, Point at, float reach)
        {
            var plots = island.Plots;
            for (int i = 0; i < plots.Count; i++)
            {
                var plot = plots[i];
                if (plot.Walls.Contains(at,reach) || plot.Door.Distance(at) < .92f+reach) return true;
            }
            return false;
        }

        // Wildlife can consult the same physical supports without loading
        // the rendering mesh. Art additionally clips to the fitted triangle.
        public static bool VisibleFlower(IIsland island, IslandAtlas atlas, int cell, out SiteRecord head)
        {
            head = default;
            if (island == null || !Flower(atlas,cell,out var flower)) return false;
            SiteRecord tree = default;
            if (atlas.Regrowth[cell].Tree != 0)
            {
                // The atlas can retain a tree cleared during settlement.
                // PlantCut has this same lookup indexed by sample.
                var sites = atlas.Regrowth.Sites;
                for (int i = 0; i < sites.Count; ++i)
                {
                    var site = sites[i];
                    if (site.Kind != Feature.Tree || site.Cell != cell) continue;
                    Point trunk = island.Frame.ToWorld(site.At);
                    var trees = island.Trees;
                    for (int j = 0; j < trees.Count; ++j)
                    {
                        if (!trees[j].At.Equals(trunk)) continue;
                        tree = site;
                        break;
                    }
                    break;
                }
            }
            if (!SeatFlower(island,tree,ref flower) || !FlowerRoom(island,flower)) return false;
            head = flower;
            return true;
        }

        static bool FlowerRoom(IIsland island, in SiteRecord flower)
        {
            if (!Exposed(island,flower)) return false;
            Point root = island.Frame.ToWorld(flower.At);
            float reach = flower.Radius+BedMargin;
            if (!Open(island,new Harbor(island.Port.Landing),root,reach,island.Sample(root).Wear)) return false;
            var route = island.Road;
            for (int i = 1; i < route.Count; i++)
            {
                Point line = route[i]-route[i-1], offset = root-route[i-1];
                float t = Rules.Clamp(offset.Dot(line)/Max(.00001f,line.Squared),0,1);
                if ((offset-line*t).Length < reach+LaneMargin) return false;
            }
            var walls = island.FittedWalls();
            for (int i = 0; i < walls.Count; i++)
            {
                var wall = walls[i];
                Point delta = root-wall.Center;
                float x = Max(0,Abs(delta.X)-wall.Half.X), z = Max(0,Abs(delta.Z)-wall.Half.Z);
                if (x*x+z*z < reach*reach) return false;
            }
            return true;
        }

        // The underpass is a habitat in its own right. Measure the
        // standing flower and its open head against the beam, including
        // the short length of pedicel entering the bed.
        static bool UnderBeam(IIsland island, in SiteRecord flower, out Point across)
        {
            across = default;
            Point at = island.Frame.ToWorld(flower.At);
            var blocks = IslandRelief.For(island).Masonry;
            float high = flower.Y+flower.Height+Min(.16f,flower.Radius*.61f);
            for (int i = 0; i < blocks.Count; ++i)
            {
                var block = blocks[i];
                if (block.Kind != Feature.Bridge || high < block.Bottom ||
                    !block.Contains(at,flower.Radius) ||
                    Min(flower.Y,island.Sample(at).Y)-.04f > block.Top) continue;
                across = block.Along.Right;
                return true;
            }
            return false;
        }

        // Both the route and the stem builder use the same shoulder.
        // Keep the surveyed donor, vigour and cell, including where an
        // installed tree and the deck compete for that opening.
        public static bool SeatFlower(IIsland island, in SiteRecord tree, ref SiteRecord flower)
        {
            // The survey is older than the yards. Where one was cut out of
            // the slope its flowers stand on the floor of it. Ground laid
            // over a flower still buries it.
            flower.Y = Min(flower.Y,island.Sample(island.Frame.ToWorld(flower.At)).Y);
            bool rooted = tree.Kind == Feature.Tree;
            if (rooted) flower = BesideTree(island,tree,flower);
            if (!UnderBeam(island,flower,out var across)) return true;
            if (!FlowerRoom(island,flower)) return false;

            var fan = rooted ? new RootFan(island,tree) : default;
            int cell = flower.Cell;
            Point at = island.Frame.ToWorld(flower.At);
            Point centre = island.Frame.ToWorld(SurveyGrid.At(cell));
            float best = float.PositiveInfinity;
            SiteRecord winner = flower;
            for (int i = -8; i <= 8; ++i)
            for (int j = -8; j <= 8; ++j)
            {
                Point p = centre+(across*i+across.Right*j)*.245f;
                float distance = (p-at).Squared;
                if (distance >= best) continue;
                var next = flower;
                next.At = island.Frame.ToGeographic(p);
                if (next.Cell != cell) continue;
                next.Y = island.Sample(p).Y;
                if (UnderBeam(island,next,out _) ||
                    rooted && !RootGap(fan,tree,next.Radius,next.Height,p,next.Y) ||
                    !FlowerRoom(island,next)) continue;
                best = distance;
                winner = next;
            }
            flower = winner;
            return !float.IsPositiveInfinity(best);
        }

        static bool RootGap(RootFan fan, SiteRecord bole, float reach, float height, Point p, float y)
        {
            float bark = LowerTrunkReach(bole,y+height-bole.Y);
            if ((fan.Origin-p).Length < bark+reach) return false;
            for (int i = 0; i < fan.Count; ++i)
            {
                var arm = fan[i];
                if (Over(fan.Origin,arm.Bend,arm.HeelRadius) || Over(arm.Bend,arm.Toe,arm.Radius) ||
                    arm.HasSpur && Over(arm.Bend,arm.Spur,arm.Radius)) return false;
            }
            return true;

            bool Over(Point a, Point b, float width)
            {
                Point axis = b-a;
                float t = Rules.Clamp((p-a).Dot(axis)/Max(.000001f,axis.Squared),0,1);
                return (a+axis*t-p).Squared < (width+reach)*(width+reach);
            }
        }

        // Soil in a woody cell is shared with the root fan. A flower
        // can grow in the nearest clear pocket between buttresses.
        // Keep the donor, moisture, spread and owning quadrat. A buried
        // or cleared flower cannot escape that history by moving.
        public static SiteRecord BesideTree(IIsland island, in SiteRecord tree, in SiteRecord source)
        {
            int cell = source.Cell;
            var fan = new RootFan(island,tree);
            float reach = source.Radius;
            var bole = tree;
            float height = source.Height;
            Point at = island.Frame.ToWorld(source.At);
            if ((at-fan.Origin).Length > Max(TrunkReach(tree,height),RootReach(tree))+reach ||
                RootGap(fan,bole,reach,height,at,source.Y) || !FlowerRoom(island,source)) return source;
            Point outward = (at-fan.Origin).Unit;
            if (outward.Squared < .99f) outward = island.Frame.North;
            SiteRecord winner = source;
            float best = float.PositiveInfinity;
            for (int ring = 1; ring <= 5; ++ring)
            {
                float run = .39f*ring;
                if (run*run >= best) break;
                for (int j = -ring; j < ring; ++j)
                {
                    Point v = outward*run+outward.Right*(.39f*j);
                    Try(at+v); Try(at-v); Try(at+v.Right); Try(at-v.Right);
                }
            }
            return winner;

            void Try(Point p)
            {
                float distance = (p-at).Squared;
                if (distance >= best) return;
                Point geo = island.Frame.ToGeographic(p);
                if (SurveyGrid.Index(geo) != cell) return;
                var next = winner;
                next.At = geo;
                next.Y = island.Sample(p).Y;
                if (!RootGap(fan,bole,reach,height,p,next.Y) || !FlowerRoom(island,next)) return;
                best = distance;
                winner = next;
            }
        }

        // The centre of the head at rest, before a live gust flexes the tips.
        public static void Bloom(in SiteRecord blossom, out Point at, out float y)
        {
            at = blossom.At + Outward(blossom) * Min(.22f * blossom.Radius, .14f * blossom.Height);
            y = blossom.Y + blossom.Height;
        }
    }
}

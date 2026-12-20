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
            if (island == null || !Flower(atlas,cell,out var flower) || !Exposed(island,flower)) return false;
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
            head = flower;
            return true;
        }

        // The centre of the head at rest, before a live gust flexes the tips.
        public static void Bloom(in SiteRecord blossom, out Point at, out float y)
        {
            at = blossom.At + Outward(blossom) * Min(.22f * blossom.Radius, .14f * blossom.Height);
            y = blossom.Y + blossom.Height;
        }
    }
}

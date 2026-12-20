using static System.MathF;

namespace Labyrinth.Contracts
{
    // Wildlife uses the same bearing as the fitted branch or open flower.
    // XZ are geographic metres, Y is an absolute height above datum. Only
    // the lower end of a plant follows a small change in fitted grade.
    public static class PlantSupport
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

        // The centre of the head at rest, before a live gust flexes the tips.
        public static void Bloom(in SiteRecord blossom, out Point at, out float y)
        {
            at = blossom.At + Outward(blossom) * Min(.22f * blossom.Radius, .14f * blossom.Height);
            y = blossom.Y + blossom.Height;
        }
    }
}

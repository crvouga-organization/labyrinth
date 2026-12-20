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

        // The centre of the head at rest, before a live gust flexes the tips.
        public static void Bloom(in SiteRecord blossom, out Point at, out float y)
        {
            at = blossom.At + Outward(blossom) * Min(.22f * blossom.Radius, .14f * blossom.Height);
            y = blossom.Y + blossom.Height;
        }
    }
}

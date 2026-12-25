using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    public sealed partial class RunPlan
    {
        Woods woods;

        // The trees of this run. Whatever the run set down has room around it.
        // The first edition knew only the surveyed stems and keeps to them.
        public Woods Woods => woods ??= Edition < 2 ? Woods.Old(island) : Woods.Cleared(island, this, Card.Cold);
    }

    // What a person bumps into.
    public readonly struct Bole
    {
        public readonly Point At;
        public readonly float Height, Radius;
        public Bole(Point at, float height, float radius) { At = at; Height = height; Radius = radius; }

        // Without woods, the surveyed stems at the girth older runs gave them.
        public static IEnumerable<Bole> Of(IIsland island, Woods woods)
        {
            if (woods == null)
                foreach (var stem in island.Trees) yield return new Bole(stem.At, stem.Height, Rules.Clamp(stem.Height * .028f, .08f, .55f));
            else
                foreach (var t in woods.Trunks) yield return new Bole(t.At, t.Height, t.Radius);
        }
    }
}

using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    public sealed partial class RunPlan
    {
        Woods woods;

        // The trees of this run. Whatever the run set down has room around it.
        // The first edition knew only the surveyed stems and keeps to them.
        public Woods Woods => woods ??= Edition < 2 ? Woods.Old(island) : Woods.For(island).Without(Crowds);

        bool Crowds(Trunk t)
        {
            if (t.Surveyed) return false;
            foreach (var s in spots)
                if (Near(t, s.At, s.Solid + 1.7f) || Near(t, s.At + s.Facing * (s.Solid + 1.6f), 1.6f)) return true;
            // Whoever rules the heart has long worn its own ground bare.
            foreach (var den in lairs) if (Near(t, den.At, Foes.Boss(den.Kind) ? 8.5f : 2.6f)) return true;
            foreach (var trail in trails)
                for (int i = 1; i < trail.Length; i++)
                {
                    Point a = trail[i - 1], d = trail[i] - a;
                    float u = d.Squared < 1e-6f ? 0 : Rules.Clamp((t.At - a).Dot(d) / d.Squared, 0, 1);
                    if (Near(t, a + d * u, 1.5f)) return true;
                }
            return false;
        }

        static bool Near(in Trunk t, Point p, float room) => (t.At - p).Squared < (room + t.Radius) * (room + t.Radius);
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

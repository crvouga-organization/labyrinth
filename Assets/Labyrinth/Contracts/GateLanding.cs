using System.Collections.Generic;
using static System.MathF;

namespace Labyrinth.Contracts
{
    // The old road terminates at the great shutter. Its last whole
    // stones were laid across the road, clear of both rubbing shoes.
    public readonly struct GateLanding
    {
        public readonly Portal Gate;
        public readonly int Road;              // one-based ancient source
        public readonly float Depth;           // surviving course, metres
        public readonly int Rows, Half;
        readonly float reached, passed;
        public const float Pitch = Foundations.Cell;
        public float Near => Ceiling(PlantSupport.ShutterBed / Pitch) * Pitch;
        public float Far => Near + Rows * Pitch;

        GateLanding(Portal gate, SiteRecord road, IslandAtlas atlas, int throat)
        {
            Gate = gate;
            Road = road.Parent;
            Depth = road.Height;
            // The carts stop outside. Through the door, follow the
            // surviving use of the older work toward its first court.
            var ancient = atlas.Ancients.Sites[road.Parent - 1];
            float kept = Rules.Clamp(Depth / ancient.Height, 0, 1);
            passed = Max(atlas.Ruins[throat].Road / 255f, kept * (atlas.Ancients[throat].Traffic / 255f));
            reached = Max(passed, atlas.Town[throat].Traffic / 255f);
            Rows = (int)Floor(gate.HalfWidth / Pitch);
            Half = Rows - 1;                   // a gutter at each shoulder
        }

        public Point Centre(int row, int column) =>
            Gate.Center - Gate.Outward * (Near + Pitch * (row + .5f)) +
            Gate.Outward.Right * (Pitch * (column + .5f));

        // Include the narrow mortared joints. A sole spans both edges.
        public bool Paved(Point at)
        {
            if (Road == 0) return false;
            Point offset = at - Gate.Center;
            float along = -offset.Dot(Gate.Outward);
            return along >= Near && along <= Far && Abs(offset.Dot(Gate.Outward.Right)) <= Half * Pitch;
        }

        // Pressure at a boot. The contact fades across the shoulders
        // and meets the ordinary road and court on their own ground.
        public float Tread(Point p)
        {
            Point off = p - Gate.Center;
            if (Road == 0 || off.Squared > Stonework.Bay * Stonework.Bay) return 0;
            float d = off.Dot(Gate.Outward);
            if (d < -Far || d > Stonework.Bay * .5f) return 0;
            float across = Abs(off.Dot(Gate.Outward.Right));
            float lane = Rules.Ease((Gate.HalfWidth - across) / (Half * Pitch));
            float worn = d < 0 ? reached * Rules.Ease((d + Far) / Pitch) :
                passed * Rules.Ease((Stonework.Bay * .5f - d) / Gate.HalfWidth);
            return lane * worn;
        }

        internal static GateLanding Fit(IIsland island, IReadOnlyList<Block> walls)
        {
            if (!(island is ILayeredIsland { Atlas: { Ruins: { } ruins } atlas })) return default;
            var g = island.Works.Entrance;
            if (g.HalfWidth < 2 * Pitch) return default;
            foreach (var road in ruins.Sites)
            {
                if (road.Kind != Feature.Road || road.Height <= 0) continue;
                Point delta = island.Frame.ToWorld(road.At) - g.Center;
                if (Abs(delta.Dot(g.Outward) + road.Radius) > .001f ||
                    Abs(delta.Dot(g.Outward.Right)) > .001f) continue;
                Point end = island.Frame.ToWorld(road.At + road.Direction * road.Radius);
                Point start = island.Frame.ToWorld(road.At - road.Direction * road.Radius);
                if (Min(g.Center.Distance(end), g.Center.Distance(start)) > .001f) continue;
                var bed = new GateLanding(g, road, atlas, SurveyGrid.Index(island.Frame.ToGeographic(g.Center)));
                if (2 * road.Radius < bed.Far) continue;
                Point p = g.Center - g.Outward * ((bed.Near + bed.Far) * .5f);
                Point span = g.Outward * ((bed.Far - bed.Near) * .5f) + g.Outward.Right * (bed.Half * Pitch);
                for (int i = 0; i < walls.Count; ++i)
                {
                    var wall = walls[i];
                    if (Abs(wall.Center.X - p.X) < Abs(span.X) + wall.Half.X &&
                        Abs(wall.Center.Z - p.Z) < Abs(span.Z) + wall.Half.Z) return default;
                }
                return bed;
            }
            return default;
        }
    }
}

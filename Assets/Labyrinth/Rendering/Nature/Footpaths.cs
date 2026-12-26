using Labyrinth.Contracts;
using Labyrinth.Art;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // A walkable route need never have carried regular traffic.
    // Infer past use only where the surveyed approach
    // actually meets a doorway, stall or the working edge of a place.
    // This is historical wear, never a count of this party's steps.
    internal sealed class Footpaths
    {
        readonly CoverSurvey.FootTracks tracks = new CoverSurvey.FootTracks();

        internal Footpaths(RunPlan plan)
        {
            for (int i = 0; i < plan.Walks.Count; i++)
            {
                var way = plan.Walks[i];
                if (i == plan.SalvageTrail || way == null || way.Length < 2) continue;
                Point end = way[way.Length - 1];
                bool home = plan.Hut != null && plan.Hut.Foot.Distance(end) < .02f;
                float pressure = home ? .82f : Service(plan, end);
                if (pressure <= 0) continue;
                // Radius includes half a metre of feather on a half-metre
                // lattice. A busy doorway admits passing feet on either side.
                float radius = .48f + .26f * pressure;
                for (int j = 1; j < way.Length; j++)
                    tracks.Add(way[j-1], way[j]-way[j-1], radius, pressure);
                if (home)
                {
                    var hut = plan.Hut;
                    Point toe = hut.At(0, hut.Along(hut.Steps) + WoodlandHut.Tread / 2);
                    tracks.Add(end, toe - end, radius, pressure);
                }
            }
        }

        internal static float Service(RunPlan plan, Point end)
        {
            if (plan.Creel != null && plan.Creel.Bank.Equals(end)) return .40f;
            // Resolve the installation before its loose contents. A worker
            // or lost parcel can stand closer to the path than the kiln.
            float visit = 0;
            for (int i = 0; i < plan.Spots.Count; i++)
            {
                var s = plan.Spots[i];
                if (s.Ring != Ring.None) continue;
                float d = s.At.Distance(end);
                if (d > Max(3, s.Solid + .75f)) continue;
                // Only an arrival in front of the installation can
                // wear its apron. Keep a nearby passing route separate.
                if ((s.At + s.Facing * d).Distance(end) > .02f) continue;
                if (s.Kind == SpotKind.Place && Abs(d - (s.Solid + .7f)) <= .02f)
                    return plan.Place(i) switch
                    {
                        PlaceKind.Kiln or PlaceKind.Smokehouse => .48f,
                        PlaceKind.Well or PlaceKind.Trap => .40f,
                        PlaceKind.Hives or PlaceKind.Boathouse or PlaceKind.Cell => .25f,
                        PlaceKind.Orchard or PlaceKind.Tower or PlaceKind.Beacon => .16f,
                        PlaceKind.Stones or PlaceKind.Barrow or PlaceKind.Gibbet => .10f,
                        _ => 0
                    };
                if (s.Kind == SpotKind.Person && !s.InShop && s.Solid >= 1)
                    visit = Max(visit, .76f);
                if (Abs(d - 2) > .02f) continue;
                visit = Max(visit, s.Kind switch
                {
                    SpotKind.Shrine => .32f,
                    SpotKind.Hearth => .25f,
                    SpotKind.Cairn => .12f,
                    _ => 0
                });
            }
            return visit;
        }

        internal float At(IIsland island, Point p, in Surface ground, float lane)
        {
            if (lane <= RoadBed.WheelEdge || ground.Depth > 0) return 0;
            // Soft treads spread over wet soil. Dense regrowth closes a
            // neglected track sooner than the way to an occupied house.
            float wet = Rules.Ease((ground.Moisture - .42f) * 2);
            float use = tracks.At(p, .02f + .14f * (1 - wet));
            if (use <= 0) return 0;
            float growth = ground.Fertility * ground.Cover;
            if (island.Port.Abandoned && use < .6f) use *= .56f;
            // The compacted earth of a footpath is weaker than a cartway.
            // Let the same tenacious clumps that hold the sod together
            // cross the track first, especially on its drier shoulders.
            var patch = new LandMottle(p);
            float bind = .30f * (patch.Mid - .5f) + .20f * (patch.Fine - .5f);
            // A foot landing at the edge of the wheel already covers
            // part of the shoulder. Broaden the print in soft ground.
            float join = Rules.Ease((lane - RoadBed.WheelEdge) / (.13f - .04f * wet));
            return join * use * (1 - .42f * growth * (1 - use)) * (.63f + .08f * wet - bind);
        }
    }
}

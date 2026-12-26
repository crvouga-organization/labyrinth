using System;
using Labyrinth.Art;
using Labyrinth.Audio;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using Labyrinth.Player;
using static System.MathF;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // A boot beyond the wheels needs the same pressure read by both
        // shaders. In particular a firm path must never turn into a rut.
        static void CheckTrailByte(ShaderSums shader)
        {
            for (int i = 0; i <= 255; i++)
            {
                float lane = Min(RoadBed.Span, i / 100f);
                float wear = Max(0, i - CoverMap.Verge) / (255 - CoverMap.Verge);
                float route = CoverMap.Route(lane, wear) / 255f;
                float axle = shader.Of("RoadLane", route);
                Require(Abs(shader.Of("FootWear", route) - wear) < .0001f &&
                        Abs(Min(3, axle) * RunPlan.AxleHalf - lane) < .0001f &&
                        (wear == 0 || shader.Of("Wheel", axle, .5f, .5f) == 0),
                        "the footpath and cartway overlapped in the cover byte");

                // At a junction the wheel reads its true distance even
                // while the boot on the next half-metre lowers the blades.
                float high = CoverMap.Stature(i / 255f, lane, 0) / 255f;
                float low = CoverMap.Stature(0, lane, .5f) / 255f;
                float edge = CoverMap.Route(lane, .5f) / 255f;
                float at = shader.Of("RoadLane", edge);
                float worn = shader.Of("Boot", low, at);
                Require(Abs(shader.Of("Shoots", high) - i / 255f) <= .00242f &&
                        shader.Of("Boot", high, at) < .0001f && shader.Of("Shoots",low) < .0001f &&
                        (lane >= RoadBed.Span || Abs(at * RunPlan.AxleHalf - lane) < .0001f) &&
                        (lane > RoadBed.WheelEdge || worn < .0001f) && (lane < .88f || Abs(worn - .5f) < .0001f),
                        "a tall stand or a worn shoulder displaced a wheel");
            }
        }

        static void CheckFootpaths(IIsland island, RunPlan plan, CoverSurvey survey,
                                   Func<Point, float, int, bool, SoundContact> tap)
        {
            if (plan == null || plan.Trails.Count == 0) return;
            var space = CoverSurvey.GroundSpace.For(island, plan);
            var paths = space.Paths;
            var road = RoadBed.For(island);
            int forks = 0;
            int wet = 0, open = 0, worn = 0, heard = 0, unmarked = 0;
            foreach (var route in plan.Trails)
            {
                Point end = route[route.Length - 1];
                bool concealed = false;
                foreach (var den in plan.Lairs)
                    if (den.Bay < 0 && den.Kind == FoeKind.Hound && Abs(den.At.Distance(end) - 2) < .02f)
                        concealed = true;
                foreach (var spot in plan.Spots)
                    if (spot.Kind == SpotKind.HollowTree && Abs(spot.At.Distance(end) - 2.5f) < .02f)
                        concealed = true;
                if (!concealed) continue;
                // Another path may cross a den's approach, but a concealed
                // find must never supply its own human traffic.
                Require(Footpaths.Service(plan,end) == 0, "a hidden approach issued a trail of boot marks");
                unmarked++;
            }
            foreach (var route in plan.Walks)
            for (int j = 1; j < route.Length; j++)
            {
                var from = route[j-1];
                Point d = route[j] - from;
                for (float u = .25f; u < d.Length; u += .5f)
                {
                    Point p = from + d.Unit * u;
                    var s = island.Sample(p);
                    var spot = survey.At(p);
                    if (s.Depth > 0 || spot.Lane <= RoadBed.WheelEdge)
                    {
                        Require(spot.Footpath == 0, "a footpath ran over water or wheel marks");
                        if (s.Depth > 0) wet++;
                        continue;
                    }
                    open++;
                    if (spot.Footpath <= 0)
                    {
                        if (spot.Room == 0 && space.Room(p) == 0)
                            Require(space.Underfoot(p, s, spot.Lane) == 0,
                                    "an occupied footprint acquired an invisible trail");
                        continue;
                    }
                    if (spot.Lane < RoadBed.Span)
                    {
                        road.Lane(p, out float bend);
                        Require(spot.Footpath > road.Pressure(p, s, spot.Lane, bend) &&
                                paths.At(island, p, s, RoadBed.WheelEdge) == 0,
                                "a footpath overwrote a stronger contact");
                        forks++;
                    }
                    worn++;
                    float wear = paths.At(island, p, s, spot.Lane);
                    // Flood only this piece of soil. Do not change the
                    // approach, fitted ground, contacts or caller's state.
                    var water = new Surface(s.Y, s.Y + .14f, s.Moisture, s.Fertility, s.Flood, s.Cover, s.Wear, s.Flow);
                    Require(space.Underfoot(p, s, spot.Lane) == wear && spot.Footpath == wear && spot.Wear >= wear && spot.Room > 0 &&
                            paths.At(island, p, water, spot.Lane) == 0 &&
                            paths.At(island, p, s, spot.Lane) == wear && island.Sample(p).Y == s.Y,
                            "flooding failed to cover a footpath or changed the dry control");
                    if (worn == 1)
                    {
                        // The second observer can keep blades out of a
                        // loose stone without altering the first map or
                        // teaching the boot about a camera's scatter list.
                        var other = new CoverSurvey(island, plan);
                        other.Mark(p, .25f);
                        Require(other.At(p).Room == 0 && survey.At(p).Footpath == wear &&
                                space.Underfoot(p, s, spot.Lane) == wear,
                                "one observer's loose stone changed another's route");
                    }
                    var hit = tap(p, s.Y, -1, false);
                    if (hit.Surface != Footing.Grass && hit.Surface != Footing.Earth) continue;
                    float rock = GroundFacts.Underfoot(island,p,s.Y);
                    var mottle = new LandMottle(p);
                    float turf = mottle.Turf(spot, 0, rock);
                    var before = spot;
                    road.Lane(p, out float corner);
                    before.Wear = road.Pressure(p, s, spot.Lane, corner);
                    bool cart = spot.Lane < RoadBed.Span && s.Wear > 0;
                    bool stripped = mottle.Turf(before, 0, rock) > RoadCover.KeepGrass && turf <= RoadCover.KeepGrass &&
                                    CoverMap.Touch(wear) > 0;
                    float? patch = RoadCover.Underfoot(island, plan, p, s, rock);
                    float? expected = cart || stripped ? (float?)turf : null;
                    Require(patch == expected && hit.Surface == OutdoorSteps.Natural(s, rock, null, expected),
                            "a boot missed the soil under the worn trail");
                    heard++;
                }
            }
            // Construction and fallen timber have real load-bearing
            // surfaces. The land beneath them cannot acquire a trail.
            int supports = 0;
            void Timber(Point at, float y)
            {
                Require(survey.At(at).Footpath == 0 && tap(at, y, -1, false).Surface == Footing.Timber,
                        "the dirt path replaced a load-bearing plank");
                supports++;
            }
            var bridge = island.Port.Bridge;
            if (bridge.Contains(bridge.Center)) Timber(bridge.Center, bridge.Top);
            foreach (var crossing in IslandRelief.For(island).Timber)
                if (crossing.Supports(crossing.Center, out float top) && top > island.Sample(crossing.Center).Y)
                    Timber(crossing.Center, top);
            // Every real hut has a dry landing, even if a neighbouring
            // board or roadway already accounts for its immediate tread.
            if (plan.Hut is WoodlandHut hut)
            {
                Require(tap(hut.Center,hut.Deck,-1,false).Surface == Footing.Timber &&
                        survey.At(hut.Center).Footpath == 0, "the path ran on over the floorboards");
                for (int i = 1; i <= hut.Steps; i++)
                {
                    var stair = hut.At(0, hut.Along(i));
                    Require(tap(stair,hut.Level(i),-1,false).Surface == Footing.Stone &&
                            survey.At(stair).Footpath == 0, "the approach buried a stone step");
                }
                var p = hut.Foot;
                var s = island.Sample(p);
                if (s.Depth == 0 && !Farmstead.Cultivated(island.Farm, p, .3f))
                {
                    // Isolate the doorstep from a possible overlapping cartway.
                    // Even dry sod at the door exceeds the threshold for
                    // volunteer growth in the ground cover.
                    float step = paths.At(island, p, s, RoadBed.Span);
                    Require(step > .28f && CoverMap.Route(RoadBed.Span, step) > CoverMap.Verge &&
                            paths.At(island, p, s, RoadBed.WheelEdge) == 0,
                            "a dry doorstep was lost or crossed the wheel track");
                }
            }
            Console.WriteLine($"Footpaths {island.Seed} {worn}/{open} dry spots outside the wheels carry wear, {forks} on the verge, {unmarked} concealed approaches, {heard} natural boot contacts, {wet} under water, {supports} timber supports");
        }
    }
}

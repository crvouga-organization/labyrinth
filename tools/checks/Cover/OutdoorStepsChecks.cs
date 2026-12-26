using Labyrinth.Art;
using Labyrinth.Audio;
using Labyrinth.Contracts;
using Labyrinth.Player;
using Labyrinth.Rendering;
using static System.MathF;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckOutdoorSteps(IIsland island, RunPlan plan)
        {
            var steps = new OutdoorSteps(island, plan);
            var works = island.Works;
            float span = Foundations.RunnerLength(works.Pan.Distance(works.Ballast));
            var bearings = new BearingSound(works, island.Sample(works.Plate).Y,
                island.Sample(works.Latch).Y + District.LeverPivot, District.Sleepers(span));
            SoundContact Tap(Point at, float y, int source = 0, bool water = false) =>
                steps.Strike(at, y, 0, .67f, 149, water, source, .71f, bearings);

            Point pier = island.Port.Harbor.Toe + new Point(0, 1);
            var deck = Tap(pier, Harbor.Deck);
            Require(deck.Surface == Footing.Timber && deck.Moisture == .71f &&
                    Tap(pier, Harbor.Sea, water: true).Surface == Footing.Water,
                    "the boards and the channel underneath sounded alike");

            Surface Turf(float traffic) => new Surface(3, 0, .35f, .7f, 0, .81f, traffic, default);
            var lane = Turf(.98f);
            Require(OutdoorSteps.Natural(lane, 0, Footing.Stone) == Footing.Earth &&
                    OutdoorSteps.Natural(lane, 1, Footing.Earth) == Footing.Stone &&
                    OutdoorSteps.Natural(Turf(0), 0, Footing.Earth) == Footing.Grass,
                    "traffic invented stone, hid its support or failed to wear away the grass");
            Require(OutdoorSteps.Natural(lane, .54f, Footing.Stone) == Footing.Stone &&
                    OutdoorSteps.Natural(lane, .54f, Footing.Earth) == Footing.Earth,
                    "an uncertain edge changed the last solid footfall");

            var track = RoadBed.For(island);
            Point midway = island.Road[island.Road.Count / 2];
            float Wheel(in Surface soil) => track.Pressure(midway, soil, RunPlan.AxleHalf, 0);
            float crown = track.Pressure(midway, lane, 0, 0);
            var quiet = Turf(.32f);
            Require(Wheel(Turf(0)) == 0 && Wheel(lane) > Wheel(quiet) &&
                    crown < Wheel(lane) && track.Pressure(midway, quiet, 0, 0) < crown &&
                    track.Pressure(midway, lane, 0, 1) > crown &&
                    track.Pressure(midway, quiet, RoadBed.Shoulder, 0) == Rules.Ease(quiet.Wear * 1.07f),
                    "closing a way left the same wheel marks, flattened its crown or stripped the distant bank");
            Require(Wheel(new Surface(3, 0, .95f, .7f, 0, .81f, quiet.Wear, default)) > Wheel(quiet),
                    "sodden soil held no deeper wheel print than dry soil");

            // A resident and a sailor can share ID zero on consecutive
            // ticks. Only the sailor's step may update that seat's memory.
            var people = new[] { new Sailor { Online = true, Position = new Point(7,-20), Y = 2 } };
            var local = new ActorPose(0, ActorKind.Resident, new PropPose(default, 0), default, default);
            var scene = new PlaySnapshot { Island = island, Crew = people, Actors = new[] { local } };
            void Paw(Point at, float y, SoundContact expected)
            {
                var pad = new HoundStep(at, y, .28f, 5);
                var sounded = steps.Strike(scene, pad, .71f, bearings);
                Require(sounded.Surface == expected.Surface && sounded.Moisture == expected.Moisture &&
                    sounded.Energy == pad.Pressure && sounded.At.Equals(at) && sounded.Y == y,
                    $"A hound at {at} lost the sound of {expected.Surface}");
            }
            Paw(pier, Harbor.Deck, deck);
            PlayContact Sole(Point p, float y) => new PlayContact(0, 21, ContactKind.Foot, 0, p, y, .61f);
            Require(ContactSource.Seat(scene, Sole(default, 0)) == -1 &&
                    ContactSource.Seat(scene, Sole(people[0].Position, 2)) == 0,
                    "a resident's step reached the matching seat");
            scene.Seat = 1;
            Require(ContactSource.Seat(scene, Sole(people[0].Position, 2)) == 0,
                    "a listener changed the source of a footfall");
            people[0].Position = default;
            Require(ContactSource.Seat(scene, Sole(default, 0)) == -1 &&
                    ContactSource.Seat(scene, Sole(default, 2)) == 0,
                    "a person above the room could change the sound of a foot below");

            people[0].Online = false;
            Require(ContactSource.Seat(scene, Sole(default, 2)) == -1, "a missing sailor still planted a foot");

            // Both directions, including an exposed first step without
            // the preceding sill or the remembered sound of a different seat.
            var fresh = new OutdoorSteps(island, plan);
            foreach (var plot in island.Plots)
            {
                if (!Interior.Shell(island, plot, out var room)) continue;
                if (room.Loft.Built)
                {
                    var seat = new DiningPlace(room, 0);
                    var who = ResidentAppearance.Local(island.Seed, 0);
                    var actor = new ActorPose(0, ActorKind.Resident, new PropPose(seat.At, room.Floor),
                        default, default, pose: DayLife.Drinking, appearance: who);
                    scene.Actors = new[] { actor };
                    people[0].Online = true;
                    people[0].Position = seat.Seat;
                    people[0].Y = room.Floor;
                    PlayContact Voice(float height) => new PlayContact(1, 24, ContactKind.Voice, 0,
                        seat.Seat, room.Floor + height, .51f);
                    Require(ContactSource.Actor(scene, actor, Voice(TableSetting.Voice(seat, who.Height))) &&
                            !ContactSource.Actor(scene, actor, Voice(1.5f)), "a bench guest and sailor traded voices");
                }
                Point boards = room.Door - room.Outward * .46f;
                Point edge = room.Threshold.Center;
                Point soil = room.Door + room.Outward * .71f;
                float y = island.Sample(soil).Y;
                var indoor = Tap(boards, room.Floor);
                var sill = Tap(edge, room.Sill);
                var outside = Tap(soil, y);
                var only = fresh.Strike(soil, y, 0, .67f, 149, false, -1, .71f, bearings);
                Paw(edge, room.Sill, sill);
                Paw(soil, y, only);
                Require(indoor.Surface == Footing.Timber && sill.Surface == Footing.Stone &&
                        indoor.Moisture == 0 && sill.Moisture == 0 &&
                        outside.Surface == only.Surface && outside.At.Equals(soil) &&
                        outside.Id == 149 && outside.Y == y && outside.Energy == only.Energy,
                        $"step crossing {plot.Use} at {edge} changed support, pressure or strike");
                Require(Tap(edge, room.Sill).Surface == sill.Surface &&
                        Tap(boards, room.Floor).Surface == indoor.Surface,
                        "the old material persisted after crossing a doorway");
            }

            // Every half metre of the country's own centreline. Compare
            // the fast sole lookup with the actual bed used to grow cover.
            if (island is ILayeredIsland { Atlas: { Land: { } } } chart)
            {
                var road = island.Road;
                var survey = new CoverSurvey(island, plan);
                CheckFootpaths(island, plan, survey, Tap);
                int matched = 0;
                float[] treads = { 0, -RunPlan.AxleHalf, RunPlan.AxleHalf };
                for (int i = 1; i < road.Count; i++)
                {
                    Point a = road[i-1], d = road[i] - a;
                    for (float t = 0; t < d.Length; t += .5f)
                    {
                        Point p = a + d.Unit * t;
                        float y = island.Sample(p).Y, up = GroundFacts.Gradient(island,p).Y;
                        var bed = new GroundFacts(chart,p,y,up,plan.Woods);
                        float expected = bed.Rock(island.Seed,p,1-up) * (1-bed.Sand/255f);
                        Require(Abs(expected - GroundFacts.Underfoot(island,p,y)) < .000001f,
                                "footfall and visible bank used different depths of soil or sand");
                        if (t == 0 || t + 1 >= d.Length || t % 2 != 0) continue;
                        foreach (float offset in treads)
                        {
                            Point q = p + d.Unit.Right * offset;
                            var ground = island.Sample(q);
                            if (ground.Depth > 0 || ground.Wear <= 0) continue;
                            var hit = Tap(q, ground.Y, -1);
                            if (hit.Surface != Footing.Grass && hit.Surface != Footing.Earth) continue;
                            float rock = GroundFacts.Underfoot(island, q, ground.Y);
                            var spot = survey.At(q);
                            float turf = new LandMottle(q).Turf(spot, 0, rock);
                            Require(RoadCover.Underfoot(island, plan, q, ground, rock) == turf &&
                                    hit.Surface == (turf > .57f ? Footing.Grass : Footing.Earth) &&
                                    hit.At.Equals(q) && hit.Y == ground.Y && hit.Moisture == Rules.Clamp(ground.Moisture, 0, 1),
                                    $"seed {island.Seed} tread {q} carried {turf:F3} turf and {ground.Moisture:F3} dampness, " +
                                    $"but a boot struck {hit.Surface} at height {hit.Y:F3}, dampness {hit.Moisture:F3}");
                            matched++;
                        }
                    }
                }
                Require(matched > 0, "no natural surface was crossed on the cart road");
            }
            for (int i = 0; i < plan.Maze.Bays.Count; i++)
            {
                var area = plan.AreaOf(i);
                if (area == AreaKind.None) continue;
                var p = plan.Maze.Bays[i].At;
                bool paved = plan.Edition >= 2 && Fittings.Laid(plan,i,p);
                Require(MazeDrawing.Paved(plan,p) == (paved ? area : AreaKind.None),
                        $"step in {area} at {p} invented or lost its slab");
            }
        }
    }
}

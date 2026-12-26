using System;
using Labyrinth.Art;
using Labyrinth.Audio;
using Labyrinth.Checks.Journey;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Simulation;
using Labyrinth.World;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        static void CheckPierHouses(SurveyedIsland island, Ground ground, MotionFrame frame,
                                    SurveyContacts contacts, ContactReport report)
        {
            // Face east over a level bed. A southerly flow now runs across
            // the pier. Reversing it must exchange the lee and weather sides.
            var frameEast = new Geography(default, new Point(1, 0));
            Wharf Fit(float wind, float shelter, out Harbor bare, short bed = -1080)
            {
                var terrain = new Terrain(island.Seed, 1, default, new Point(0, wind));
                Array.Fill(terrain.Cells, new Earth { Bed = bed, Stage = -618 });
                var site = new Offer(frameEast, default, default, default, 1, 1, .35f,
                                     shelter, .5f, 3, Harbor.WorkingBays, davits: true);
                bare = site.Harbor;
                return WorkingShore.Fit(terrain, site);
            }
            var lee = Fit(1, .65f, out var open);
            var reverse = Fit(-1, .65f, out var other);
            var exposed = Fit(1, 0, out var storm);
            var shoal = Fit(1, .65f, out var shallow, -682);
            Require(lee.FishSide == 1 && reverse.FishSide == -1 && lee.Store && reverse.Store &&
                    open.Ship.Equals(other.Ship) && open.Berth.Equals(storm.Berth) &&
                    shoal.FishSide == lee.FishSide && !shoal.Store && shallow.Ship.Equals(open.Ship) &&
                    exposed.FishSide == lee.FishSide && !exposed.Store,
                    "Unloading did not follow crosswind, shelter, depth and unchanged berth");

            var harbor = island.Port.Harbor;
            for (int i = 0; i < harbor.Wharf.Count; i++)
            {
                var house = harbor.Wharf.House(harbor, i);
                Point from = house.At(-Harbor.PierHalfWidth), to = house.At(3.60f);
                Point axis = (to - from).Unit, closed = new Point(0, 2.11f);
                float eye = Harbor.Deck + 1.6f;
                float Screening(Point q) => new SoundContact(Cue.Foot, to + q, eye)
                    .Screened(island, new AcousticScene(from + q, eye, 0)).Obstruction;
                Require(harbor.OnPier(to) && ground.Height(to) == Harbor.Deck &&
                        ground.Clear(from, to, Mechanics.SailorRadius) && ground.Clear(to, from, Mechanics.SailorRadius) &&
                        !ground.Clear(from + closed, to + closed, Mechanics.SailorRadius) &&
                        ground.Visible(from, eye, to, eye) && !ground.Visible(from + closed, eye, to + closed, eye) &&
                        contacts.Clear(from, eye, to, eye) && !contacts.Clear(from + closed, eye, to + closed, eye) &&
                        contacts.Clear(to, eye, house.At(6.6f), eye) &&
                        !contacts.Clear(to, eye - .9f, house.At(6.6f), eye - .9f),
                        $"Inconsistent doorway, shutter or bench at {house.Door} on {island.Seed}");
                Require(Screening(closed) > Screening(default) &&
                        AcousticScene.Observe(island, to, eye, 0, default, 1, false).Shelter == 1 &&
                        AcousticScene.Observe(island, from, eye, 0, default, 1, false).Shelter == 0,
                        "Rain and sound did not follow the stage walls");

                // Look through the first open bay on the store side of
                // the table. Air and sound cross it, a body cannot.
                float along = PierHouse.Half;
                float bent = PierHouse.Station(1);
                float gap = (PierHouse.Station(1) + PierHouse.Station(2)) * .5f;
                var inside = house.At(gap, along - .71f);
                var outside = house.At(gap, along + .71f);
                float low = Harbor.Deck + PierHouse.RailHeight - .21f;
                bool air = harbor.Davits && house.Fish;
                Require(house.Airing == air &&
                        contacts.Clear(inside, eye, outside, eye) == air &&
                        ground.Visible(inside, eye, outside, eye) == air &&
                        !contacts.Clear(inside, low, outside, low) &&
                        !ground.Clear(inside, outside, Mechanics.SailorRadius) &&
                        !contacts.Clear(house.At(bent, along - .71f), eye, house.At(bent, along + .71f), eye),
                        $"Open bay, sill or support at {house.Door} on {island.Seed}");
                if (air)
                {
                    var over = new SoundContact(Cue.Foot, outside, eye)
                        .Screened(island, new AcousticScene(inside, eye, 0)).Obstruction;
                    var under = new SoundContact(Cue.Foot, outside, low)
                        .Screened(island, new AcousticScene(inside, low, 0)).Obstruction;
                    Require(over < under, $"Closing the sight line did not occlude the fish stage on {island.Seed}");
                }

                if (house.TakingIn)
                {
                    Require(Coast.FreightClear(island.Land, island.Site, house),
                            $"Grounding on the warehouse approach on {island.Seed}");
                    Point lip = house.At(PierHouse.HatchCentre, -along);
                    Point before = lip - new Point(0, 1.91f), after = lip + new Point(0, 2.30f);
                    float shelf = Harbor.Deck + PierHouse.Roller - .19f;
                    float jib = Harbor.Deck + PierHouse.Hoist;
                    Require(contacts.Clear(before, eye, after, eye, Harbor.CargoRadius) &&
                            ground.Visible(before, eye, after, eye) &&
                            !ground.Clear(before, after, Mechanics.SailorRadius) &&
                            !contacts.Clear(before, shelf, after, shelf) &&
                            !contacts.Clear(before, jib, after, jib),
                            $"Bad taking-in door, sill or jib on {island.Seed}");
                    Point rig = house.Part(17).Box.Center;
                    // Below a metre the acoustic estimator keeps near
                    // contacts dry. Listen from across the lighter.
                    Point side = new Point(.74f, 0);
                    float hook = Harbor.Deck + 2.52f;
                    float Sound(float height) => new SoundContact(Cue.Sheave, rig + side, height)
                        .Screened(island, new AcousticScene(rig - side, height, 0)).Obstruction;
                    Require(contacts.Clear(rig - side, eye, rig + side, eye) &&
                            !contacts.Clear(rig - side, hook, rig + side, hook) && Sound(hook) > Sound(eye),
                            $"Hoist projects beyond the stage without blocking sight and sound on {island.Seed}");
                    var shop = new Workshop(island);
                    shop.PierStage(house);
                    var shell = shop.Take();
                    // A centre truss used to span the opening even when
                    // every simulation ray and the load sweep were clear.
                    for (int k = 0; k < shell.Indices.Length; k += 3)
                    {
                        int disjoint = 63;
                        for (int j = 0; j < 3; ++j)
                        {
                            var v = shell.Vertices[shell.Indices[k+j]];
                            const float r = Harbor.CargoRadius;
                            disjoint &= (v.X < lip.X-r ? 1 : v.X > lip.X+r ? 2 : 0) |
                                       (v.Y < eye-r ? 4 : v.Y > eye+r ? 8 : 0) |
                                       (v.Z < lip.Z-r ? 16 : v.Z > lip.Z+r ? 32 : 0);
                        }
                        Require(disjoint != 0, $"Rendered obstruction in the taking-in door on {island.Seed}, triangle {k/3}");
                    }
                }

                var body = new Body(from, Harbor.Deck);
                for (int leg = 0; leg < 2; leg++)
                {
                    // Drive 5.15 m in each direction. Sweep the cargo ahead of
                    // the same body at grip height, including the jamb crossing.
                    Point dir = leg == 0 ? axis : -axis;
                    for (int tick = 0; tick < 103; tick++)
                    {
                        var old = body.Position;
                        frame.Bodies[0] = new BodyDrive(body, Mechanics.SailorKg, Mechanics.SailorRadius,
                                Mechanics.SailorHeight, dir * 1.5f, body.Vertical);
                        report.Begin();
                        contacts.Solve(frame, report);
                        body = report.Read(BodyId.Seat0, frame.Bodies[0]);
                        const float hand = Harbor.Deck + Harbor.GripHeight;
                        Require(body.On(Support.Pier) && contacts.Clear(old + dir * .55f, hand,
                                body.Position + dir * .55f, hand, Harbor.CargoRadius),
                                $"Lost decking or caught a load going through {house.Door} on {island.Seed}");
                    }
                    Require(body.Position.Distance(leg == 0 ? to : from) < .012f,
                            $"Turned away from pier stage {house.Door} at {body.Position} on {island.Seed}");
                }
            }
        }
    }
}

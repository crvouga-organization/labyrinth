using System;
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
            Wharf Fit(float wind, float shelter, out Harbor bare)
            {
                var terrain = new Terrain(island.Seed, 1, default, new Point(0, wind));
                Array.Fill(terrain.Cells, new Earth { Bed = -1080, Stage = -618 });
                var site = new Offer(frameEast, default, default, default, 1, 1, .35f,
                                     shelter, .5f, 3, Harbor.WorkingBays);
                bare = site.Harbor;
                return WorkingShore.Fit(terrain, site);
            }
            var lee = Fit(1, .65f, out var open);
            var reverse = Fit(-1, .65f, out var other);
            var exposed = Fit(1, 0, out var storm);
            Require(lee.FishSide == 1 && reverse.FishSide == -1 && lee.Store && reverse.Store &&
                    open.Ship.Equals(other.Ship) && open.Berth.Equals(storm.Berth) &&
                    exposed.FishSide == lee.FishSide && !exposed.Store,
                    "Unloading did not follow crosswind, shelter and unchanged berth");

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

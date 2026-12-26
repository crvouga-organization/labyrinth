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
        static void CheckShoreFittings(SurveyedIsland island)
        {
            var port = island.Port;
            var tower = QuayFitting.Light(island);
            var cask = QuayFitting.Cask(port.Landing);
            var x = new Point(1, 0);
            var z = new Point(0, 1);
            Point c = port.Landing - new Point(1.16f, 2.56f);
            Require(cask.Center.Distance(c) < .0002f && cask.Radius > .36f &&
                    cask.Radius + 1.16f < Harbor.PierHalfWidth && tower.Center.Equals(port.Beacon) &&
                    MathF.Abs(tower.Datum - island.Sample(port.Beacon).Y) < .001f,
                    "Quay fitting lost its seat");
            Point moved = QuayFitting.Cask(port.Landing + x).Center;
            Require(moved.Distance(cask.Center + x) < .0002f && QuayFitting.Light(island).Center.Equals(port.Beacon),
                    "Landing did not carry its stores independently of the light");
            var ground = new Ground(island, !port.Abandoned);
            // A legacy porter can be inside the pad when this chart mounts.
            // Trapped boots must be able to start moving in millimetre steps.
            var overlap = cask.Center - z * .51f;
            var step = z * .0026f;
            var free = cask.Center - z * .84f;
            Require(ground.Blocked(overlap, overlap - step, .31f) &&
                    !ground.Clear(overlap, overlap, .31f) &&
                    !ground.Clear(overlap, overlap + step, .31f) &&
                    !ground.Clear(overlap, cask.Center + z * .86f, .31f) &&
                    !ground.Clear(free, overlap, .31f) &&
                    ground.Clear(overlap, overlap - step, .31f) && ground.Clear(overlap, free, .31f),
                    "A quay retrofit stranded an old porter or admitted a new one");
            var berth = port.Harbor.Boat(Harbor.Journey);
            var frame = new MotionFrame { Boat = berth, BoatTo = berth };
            for (int i = 0; i < (int)DoorId.Count; i++)
                frame.Guides[i] = Mechanics.Drive((DoorId)i, island.Works, default, true, false, false);
            using var contacts = new SurveyContacts();
            contacts.Bind(island, frame);
            var report = new ContactReport();
            CheckPierHouses(island, ground, frame, contacts, report);
            const float pad = Mechanics.SailorRadius;

            // Measured directly from the roadstead. At 1.8 m/s an
            // unimpeded drive passes the centre halfway through the run.
            void Cross(QuayFitting fitting, Point axis, int steps, float hand)
            {
                var a = fitting.Center - axis * (steps * 1.8f * Rules.Seconds);
                var b = fitting.Center + (fitting.Center - a);
                float y = fitting.Datum + hand;
                Require(!ground.Clear(a, b, pad) && !contacts.Clear(a, y, b, y, .02f),
                        $"Missing shore obstacle on {island.Seed} at {fitting.Center}");
                var body = new Body(a, ground.Height(a));
                for (int tick = 0; tick < 2 * steps; ++tick)
                {
                    frame.Bodies[0] = new BodyDrive(body, Mechanics.SailorKg, pad, Mechanics.SailorHeight,
                                                    axis * 1.8f, body.Vertical);
                    report.Begin();
                    contacts.Solve(frame, report);
                    var next = report.Read(BodyId.Seat0, frame.Bodies[0]);
                    Require(!fitting.Blocks(next.Position, next.Y, next.Position, next.Y, pad - .001f,
                                            Mechanics.SailorHeight),
                            $"Walked through quay fitting on {island.Seed} at {next.Position}");
                    if (next.Position.Equals(body.Position)) return;
                    body = next;
                }
                Require(false, $"Unobstructed shore crossing on {island.Seed} at {fitting.Center}");
            }
            Cross(tower, x, 48, 1.25f);
            Cross(tower, -x, 48, 1.25f);
            Cross(tower, z, 48, 1.25f);
            Cross(tower, -z, 48, 1.25f);
            Cross(cask, z, 22, .45f);
            Cross(cask, -z, 22, .45f);

            // Record both directions of the previously unobstructed walk
            // 14 cm inside each lantern post. A bare pile would stop a foot
            // here as well, so test the spar and glass separately at height.
            for (int side = -1; side <= 1; side += 2)
            {
                // Measure independently from the two ends. The landward
                // lamp stays a bay from shore as the sea lamp moves out.
                Point post = port.Landing + x * (side * 1.57f) -
                             z * (side < 0 ? port.Harbor.PierLength - 5.84f : 3.06f);
                Point lane = post - x * (.14f * side);
                Point lamp = post - x * (.55f * side);
                float eye = Harbor.Deck + 1.6f, glass = Harbor.Deck + 2.61f;
                Point fore = post - z, aft = post + z;
                Require(!ground.Clear(lane - z, lane + z, pad) &&
                        !contacts.Clear(fore, eye, aft, eye) && !ground.Visible(fore, eye, aft, eye) &&
                        !contacts.Clear(lamp - z, glass, lamp + z, glass) &&
                        contacts.Clear(lamp - z, eye, lamp + z, eye) &&
                        ground.Visible(lamp - z, eye, lamp + z, eye) &&
                        ground.Clear(lamp - z, lamp + z, pad),
                        $"Bad headroom or missing lamp on {island.Seed} at {post}");
                float Screen(Point p) => new SoundContact(Cue.Foot, p + z, eye).Screened(
                    island, new AcousticScene(p - z, eye, 0)).Obstruction;
                Require(Screen(post) > Screen(lamp), "Spar did not screen a high sound");

                void Drive(Point line, Point axis, bool stop)
                {
                    var body = new Body(line - axis * 1.8f, Harbor.Deck);
                    for (int i = 0; i < 60; ++i)
                    {
                        frame.Bodies[0] = new BodyDrive(body, Mechanics.SailorKg, pad, Mechanics.SailorHeight,
                                                        axis * 1.8f, body.Vertical);
                        report.Begin();
                        contacts.Solve(frame, report);
                        body = report.Read(BodyId.Seat0, frame.Bodies[0]);
                        Require(body.On(Support.Pier) && body.Position.Distance(post) >= pad + .177f,
                                $"Pier foot lost support or crossed timber on {island.Seed} at {body.Position}");
                    }
                    float end = (body.Position - line).Dot(axis);
                    Require(stop ? end < -.46f && end > -.54f : MathF.Abs(end - 1.8f) < .005f,
                            $"Unexpected end of pier walk at {post} on {island.Seed}, offset {end}");
                }
                foreach (int sign in new[] { -1, 1 })
                {
                    Drive(lane, z * sign, true);
                    Drive(new Point(port.Landing.X, lane.Z), z * sign, false);
                }

                // An old save can stand exactly on the post's axis. Only
                // the occupied post waits until the body has stepped out.
                frame.Bodies[0] = new BodyDrive(new Body(lane, Harbor.Deck), Mechanics.SailorKg,
                                                pad, Mechanics.SailorHeight, default, 0);
                contacts.Bind(island, frame);
                Require(contacts.Clear(fore, eye, aft, eye) && !contacts.Clear(lamp - z, glass, lamp + z, glass),
                        "Saved sailor deferred a clear fixture or was trapped in a spar");
                frame.Bodies[0] = default;
                report.Begin();
                contacts.Solve(frame, report);
                Require(!contacts.Clear(fore, eye, aft, eye), "Pier timber did not return after clearance");
            }

            Point before = c - z, after = c + z;
            float high = Harbor.Deck + .92f, low = Harbor.Deck + .4f;
            Require(contacts.Clear(before, high, after, high, .02f) &&
                    !contacts.Clear(before, low, after, high, .02f) &&
                    !cask.Blocks(before + x, low, after + x, low, .5f, 1.2f) &&
                    !tower.Blocks(port.Beacon - x * 3, tower.Datum + 21, port.Beacon + x * 3, tower.Datum + 21, 0, 0),
                    "Height or width of the quay screen is wrong");
            float Obstruction(float y) => new SoundContact(Cue.Foot, after, y).Screened(
                island, new AcousticScene(before, y, 0)).Obstruction;
            Require(Obstruction(low) > Obstruction(high), "Cask did not screen a low sound");

            // The old checkpoint may have a load lodged on a previously
            // vacant patch of deck. The tower still blocks during recovery.
            frame.Bodies[0] = default;
            int cargo = (int)BodyId.Tideglass;
            frame.Bodies[cargo] = new BodyDrive(new Body(c, Harbor.Deck), Harbor.CargoKg, Harbor.CargoRadius,
                                                2 * Harbor.CargoHalfHeight, default, 0, true);
            contacts.Bind(island, frame);
            Point left = port.Beacon - x, right = port.Beacon + x;
            Require(contacts.Clear(before, low, after, low) &&
                    !contacts.Clear(left, tower.Datum + 1, right, tower.Datum + 1),
                    "Restoring cargo deferred the wrong shore fixture");
            frame.Bodies[cargo] = default;
            report.Begin();
            contacts.Solve(frame, report);
            Require(!contacts.Clear(before, low, after, low), "Quay fixture stayed open after cargo cleared");
            // An old sailor standing over the rounded shoulder must be
            // free to leave, even if only the flat pad of the portable
            // solver still overlaps the raised hoop.
            var old = new Body(c + z * .64f, Harbor.Deck + .77f);
            frame.Bodies[0] = new BodyDrive(old, Mechanics.SailorKg, pad, Mechanics.SailorHeight, z * 1.8f, 0);
            contacts.Bind(island, frame);
            Require(contacts.Clear(before, low, after, low), "Closed the cask on saved feet");
            for (int i = 0; i < 5; i++)
            {
                report.Begin();
                contacts.Solve(frame, report);
                old = report.Read(BodyId.Seat0, frame.Bodies[0]);
                frame.Bodies[0] = new BodyDrive(old, Mechanics.SailorKg, pad, Mechanics.SailorHeight,
                                               z * 1.8f, old.Vertical);
            }
            Require(old.Position.Distance(c) > .90f && !contacts.Clear(before, low, after, low),
                    "Saved sailor did not walk out and leave the hoop solid");
            frame.Bodies[0] = default;
            float lid = Harbor.Deck + QuayFitting.CaskHeight;
            frame.Bodies[cargo] = new BodyDrive(new Body(c, lid + .006f), Harbor.CargoKg, Harbor.CargoRadius,
                                                2 * Harbor.CargoHalfHeight, default, -1.4f);
            report.Begin();
            contacts.Solve(frame, report);
            var carried = report.Read(BodyId.Tideglass, frame.Bodies[cargo]);
            Require(carried.On(Support.Other) && MathF.Abs(carried.Y - lid) < .0001f,
                    "Dropped Tideglass passed through the head of the cask");
        }
    }
}

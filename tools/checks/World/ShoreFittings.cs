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
            var berth = port.Harbor.Berth;
            var frame = new MotionFrame { Boat = berth, BoatTo = berth };
            for (int i = 0; i < (int)DoorId.Count; i++)
                frame.Guides[i] = Mechanics.Drive((DoorId)i, island.Works, default, true, false, false);
            using var contacts = new SurveyContacts();
            contacts.Bind(island, frame);
            var report = new ContactReport();
            CheckPierHouses(island, ground, frame, contacts, report);
            const float pad = Mechanics.SailorRadius;
            // Compare equal-length rays from the same listener through
            // the west opening and through the north face of the store.
            Point room = tower.Center, outside = room - x * 2.88f, north = room + z * 2.88f;
            float eyeLevel = tower.Datum + 1.6f;
            float StoreScreen(Point source) => new SoundContact(Cue.Call, source, eyeLevel).Screened(
                island, new AcousticScene(room, eyeLevel, 0)).Obstruction;
            Require(ground.Clear(outside, room, pad) && contacts.Clear(outside, eyeLevel, room, eyeLevel) &&
                    !contacts.Clear(north, eyeLevel, room, eyeLevel) && StoreScreen(outside) < StoreScreen(north) &&
                    !contacts.Clear(room, eyeLevel, room, tower.Datum + 3.2f),
                    $"Light store lost its door, ceiling or sound screen on {island.Seed}");
            var keeper = new Body(outside, ground.Height(outside));
            foreach (int direction in new[] { 1, -1 })
            {
                for (int tick = 0; tick < 48; tick++)
                {
                    frame.Bodies[0] = new BodyDrive(keeper, Mechanics.SailorKg, pad, Mechanics.SailorHeight,
                                                   x * (direction * 1.8f), keeper.Vertical);
                    report.Begin();
                    contacts.Solve(frame, report);
                    var next = report.Read(BodyId.Seat0, frame.Bodies[0]);
                    Require(MathF.Abs(next.Position.Distance(keeper.Position) - .06f) < .001f &&
                            !tower.Blocks(next.Position, next.Y, next.Position, next.Y, pad, Mechanics.SailorHeight),
                            $"Light store blocked on {island.Seed} at {keeper.Position} tick {tick}, direction {direction}");
                    keeper = next;
                }
                // Remount with the sailor inside. A clear room must not
                // defer installation of the wall behind the keeper.
                frame.Bodies[0] = new BodyDrive(keeper, Mechanics.SailorKg, pad, Mechanics.SailorHeight, default, 0);
                contacts.Bind(island, frame);
                Require(!contacts.Clear(north, eyeLevel, room, eyeLevel), "Remount erased the light store");
            }
            Require(keeper.Position.Distance(outside) < .002f, "Lost the way out of the light");
            Require(tower.Winding || !port.Harbor.Davits, $"Light foundations lost on {island.Seed}");
            if (tower.Winding) TowerWalk(island, tower, frame, contacts, report);

            // A pre-contact chart could put a sailor right in the masonry.
            // Let them walk out, then check that the wall screens sight again.
            Point oldWall = room + z * LightStation.SillRadius;
            keeper = new Body(oldWall, ground.Height(oldWall));
            frame.Bodies[0] = new BodyDrive(keeper, Mechanics.SailorKg, pad, Mechanics.SailorHeight, z * 1.8f, 0);
            contacts.Bind(island, frame);
            Require(contacts.Clear(north, eyeLevel, room, eyeLevel), "Sealed a prior sailor inside the light wall");
            for (int tick = 0; tick < 18; tick++)
            {
                report.Begin();
                contacts.Solve(frame, report);
                keeper = report.Read(BodyId.Seat0, frame.Bodies[0]);
                frame.Bodies[0] = new BodyDrive(keeper, Mechanics.SailorKg, pad, Mechanics.SailorHeight,
                                               z * 1.8f, keeper.Vertical);
            }
            Require(keeper.Position.Distance(oldWall) > 1 && !contacts.Clear(north, eyeLevel, room, eyeLevel),
                    $"Light wall failed to return after clearance on {island.Seed}");
            frame.Bodies[0] = default;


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

            // A crossing worker can edge the porter close to the hoops.
            // Only a glancing drive can keep going at carrying height.
            Point Press(Point start, Point step, float bottom)
            {
                frame.Bodies[cargo] = new BodyDrive(new Body(start, bottom), Harbor.CargoKg, Harbor.CargoRadius,
                    2 * Harbor.CargoHalfHeight, step * Rules.Hz, Mechanics.Gravity * Rules.Seconds);
                report.Begin();
                contacts.Solve(frame, report);
                Point end = report.Read(BodyId.Tideglass, frame.Bodies[cargo]).Position;
                Require(!cask.Blocks(start, bottom, end, bottom, Harbor.CargoRadius, 2 * Harbor.CargoHalfHeight)
                        && start.Distance(end) <= step.Length + .0002f, "Load cut across or sped past the hoops");
                return end;
            }
            float contact = cask.Radius + Harbor.CargoRadius, carry = Harbor.Deck + Harbor.GripHeight;
            foreach (var along in new[] { z, -z })
            {
                Point stroke = along * .10f;
                Point direct = cask.Center - along * (contact + .025f);
                Point oblique = cask.Center + x * (contact - .02f) - along * .19f;
                Point slide = Press(oblique, stroke, carry) - oblique;
                Require(slide.Dot(along) > .075f && slide.Dot(x) > .01f &&
                        Press(direct, stroke, carry).Distance(cask.Center) < contact + .002f &&
                        Press(direct, stroke, lid + .02f).Distance(direct + stroke) < .0002f,
                        $"Tideglass snagged, passed through or stopped above a cask on {island.Seed}");
            }
        }
    }
}

using System;
using System.Linq;
using Labyrinth.Art;
using Labyrinth.Audio;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Simulation;
using Labyrinth.World;
using static Labyrinth.Checks.Program;
using static System.MathF;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        static partial void CheckDrive(SurveyedIsland island)
        {
            var town = (ISettlement)island;
            MillDrive d = town.Drive;
            var mill = town.Plots.Single(p => p.Use == Trade.Mill);
            var room = mill.Walls;
            var shaft = MillShaft.For(town);
            float side = Sign(room.Center.X - d.Center.X);
            float wall = room.Center.X - side * room.Half.X;
            float start = d.Center.X + side * (d.HalfSpan + .265f);
            Require(shaft.Connected && shaft.Bearing && Abs(shaft.Wall.X - wall) < .0001f &&
                    Abs(shaft.Start.X - start) < .0001f && shaft.Wall.Z == d.Center.Z &&
                    shaft.Axle == d.Axle && Abs(shaft.Tip.X - (wall + side * .811f)) < .0001f,
                    $"Drive misses the mill wall or its seat on {town.Seed}");

            // Move only the building. The old end is now in the exposed
            // timber. The wheel's journal, paddle entry and angle stay put.
            var shift = shaft.Axis * .75f;
            var moved = new Block(room.Center + shift, room.Half, room.Top);
            var longer = MillShaft.Find(d, new[] { new Plot(moved, mill.Door + shift, Trade.Mill) },
                                        sill: shaft.Floor - .028f);
            var probe = shaft.Wall + shaft.Axis * .41f;
            Require(longer.Start.Equals(shaft.Start) && longer.Bearing &&
                    longer.Tip.Distance(shaft.Tip + shift) < .0001f &&
                    !shaft.Obstructs(probe, probe, 0) && longer.Obstructs(probe, probe, 0),
                    "Moving the mill failed to extend the working shaft");

            var mount = District.Wheel(island);
            var wheel = new WheelSound();
            double entry = (1 - d.Start) * d.Pitch / Abs(d.RadiansPerSecond);
            bool Strike(ulong tick, double seconds, out SoundContact hit) =>
                wheel.Observe(tick, mount.Center, mount.Axle, mount.Axis, mount.Radius, mount.Immersion,
                              mount.Paddles, mount.Angle(seconds), mount.Entry, out hit);
            Require(mount.Entry == d.Entry && mount.Angle(entry) == d.Angle(entry) &&
                    !Strike(1, entry - Rules.Seconds * .5, out _) &&
                    Strike(2, entry + Rules.Seconds * .5, out var sound) &&
                    Abs(sound.Y - island.Sample(sound.At).Water) <= .002f,
                    "Wheel splash detached from the turning paddle");

            var art = new Workshop(island);
            art.Mill(mount);
            var moving = art.Take(3).Vertices;
            float Along(Vertex v) => side * (v.X - wall);
            float Radius(Vertex v) => Sqrt((v.Z - d.Center.Z) * (v.Z - d.Center.Z) +
                                          (v.Y - d.Axle) * (v.Y - d.Axle));
            Require(Abs(moving.Max(Along) - .811f) < .0001f &&
                    moving.Any(v => Abs(v.X - start) < .0001f && Abs(Radius(v) - .143f) < .0001f) &&
                    moving.All(v => Along(v) <= side * (start - wall) + .0001f || Radius(v) <= .1431f),
                    "A rotating face left the timber or the first journal");
            art.Bearings(mount);
            var fixedParts = art.Take().Vertices;
            foreach (int sign in new[] { -1, 1 })
            {
                float x = d.Center.X + sign * (d.HalfSpan + .158f);
                Require(fixedParts.Any(v => Abs(Abs(v.X - x) - .087f) < .0001f &&
                                             Abs(Radius(v) - .236f) < .0001f) &&
                        fixedParts.Any(v => Abs(v.X - x) < .08f && Abs(v.Z - d.Center.Z) < .11f &&
                                            v.Y < island.Sample(new Point(x, d.Center.Z)).Y),
                        "Missing flanking bearing or submerged footing");
            }
            var inside = fixedParts.Where(v => Along(v) > .20f).ToArray();
            Require(fixedParts.Any(v => Abs(Along(v) + .102f) < .0001f && Abs(Radius(v) - .241f) < .0001f) &&
                    inside.All(v => shaft.Pedestal.Box.Contains(new Point(v.X, v.Z), .0001f) &&
                                    v.Y <= shaft.Pedestal.Box.Top + .0001f) &&
                    Abs(inside.Min(v => v.Y) - shaft.Floor) < .0001f &&
                    inside.Any(v => Abs(Along(v) - .753f) < .0001f && Abs(Radius(v) - .212f) < .0001f),
                    "The shaft lacks a wall sleeve or a grounded final bearing");

            var parts = MillShaft.Contacts(town).ToArray();
            var ground = new Ground(town, false);
            foreach (var part in parts)
            {
                var p = part.Box.Center;
                Require(ground.Blocked(p, p, .30f), "Resident can enter the drive");
                for (int i = 1; i < town.Road.Count; i++)
                    Require(!part.Crosses(town.Road[i - 1], d.Axle, town.Road[i], d.Axle, Travel.Load - .001f, 0),
                            $"Freight crosses the mill on {town.Seed} at {i}");
            }
            CheckSpindle(town, ground, shaft);
            DistrictChecks.CheckGrist(town, art, shaft, ground);
            Console.WriteLine($"Drive {town.Seed} run={Abs(start - wall):F3}m seat={d.Axle - shaft.Floor:F3}m " +
                              $"bank={side} moving={moving.Length} fixed={fixedParts.Length}");
        }

        static void CheckSpindle(ISettlement town, Ground ground, MillShaft shaft)
        {
            var part = shaft.Timber;
            Point c = part.Box.Center, z = new Point(0, 1);
            float y = shaft.Axle;
            var wheel = MillShaft.Contacts(town).First();
            var d = town.Drive;
            for (int i = -1; i <= 1; i += 2)
            for (int j = -1; j <= 1; ++j)
            {
                Point at = d.Center + new Point(i * (d.HalfSpan + .158f), j * (d.Radius * .54f));
                Require(wheel.Box.Contains(at) && wheel.Bottom <= town.Sample(at).Y,
                        "A bearing post reaches below the contact volume");
            }
            foreach (Point seam in new[] { shaft.Start, shaft.Wall - shaft.Axis * .102f })
                Require(part.Crosses(seam - z, y, seam + z, y, 0, 0) &&
                        !ground.Visible(seam - z, y, seam + z, y), "Sight through a mill joint");
            // Give the two steps equal dry footing, even on a bank where
            // this spindle hangs over water. Only a walk may leave a save.
            var dry = new Surface(y - .6f, y - 1, 0, 0, 0, 0, 0, default);
            Ground.Stance Step(Point p) => new Ground.Stance(ground, p, dry);
            Point outwards = c + z * .01f;
            Require(ground.Blocked(c, c, .31f) && ground.Blocked(c, outwards, .31f) &&
                    ground.Clear(Step(c), Step(outwards), .31f) &&
                    !ground.Clear(Step(outwards), Step(c - z * .05f), .31f) &&
                    !ground.Clear(c - z, c + z, .31f) &&
                    !ground.Visible(c - z * .2f, y, c + z * .2f, y) &&
                    !part.Crosses(c, y - .15f, c + z, y - .15f, 0, 0) &&
                    part.Crosses(c - z, y - 1, c + z, y + 1, 0, 0),
                    "A walker, a low ray and a sloping ray missed the height of the shaft");
            // Use a short ray to isolate this fitting from distant walls.
            float Heard(Point at, float level, Cue cue = Cue.Foot) =>
                new SoundContact(cue, at + z * .6f, level).Screened(town,
                    new AcousticScene(at - z * .6f, level, 0)).Obstruction;
            float screened = Heard(c, y), rotor = Heard(d.Center, y);
            // Halfway into the one-millimetre joint both boxes are solid.
            float joint = Heard(shaft.Wall - shaft.Axis * .1015f, y);
            Require(screened > .1f && screened < joint && joint < rotor &&
                    Heard(c, y + .15f) == 0 && Heard(c, y - .15f) == 0 &&
                    Heard(d.Center, y, Cue.Wheel) == 0 && joint == Heard(shaft.Wall - shaft.Axis * .05f, y),
                    $"A mill joint doubled the screen, hid a splash or muffled a clear ray on {town.Seed}");

            Point berth = town.Port.Harbor.Berth;
            var frame = new MotionFrame { Boat = berth, BoatTo = berth };
            for (int i = 0; i < (int)DoorId.Count; i++)
                frame.Guides[i] = Mechanics.Drive((DoorId)i, town.Works, default, false, false, false);
            void Cargo(Point at) => frame.Bodies[(int)BodyId.Tideglass] = new BodyDrive(
                new Body(at, y), Harbor.CargoKg, Harbor.CargoRadius, 2 * Harbor.CargoHalfHeight, default, 0);
            void Sailor(Point at, Point pace = default) => frame.Bodies[0] = new BodyDrive(
                new Body(at, y), Mechanics.SailorKg, Mechanics.SailorRadius, Mechanics.SailorHeight, pace, 0);

            // A square portable pad reaches the corners a cylinder can miss.
            // Repeat on both banks and both sides of each fitted journal.
            for (int dx = -1; dx <= 1; dx += 2)
            for (int dz = -1; dz <= 1; dz += 2)
            {
                Cargo(c + new Point(dx * (part.Box.Half.X + .25f), dz * (.143f + .25f)));
                Require(!frame.Occupied(c, part.Box.Half, part.Bottom, part.Box.Top) &&
                        frame.Occupied(c, part.Box.Half, part.Bottom, part.Box.Top, squarePad: true),
                        "Round and square load pads lost their corner geometry");
            }
            using var physics = new Journey.SurveyContacts();
            var report = new ContactReport();
            void Solve() { report.Begin(); physics.Solve(frame, report); }
            bool Passage() => physics.Clear(c - z * .17f, y, c + z * .17f, y);
            Sailor(c, z);
            Cargo(c + z);
            physics.Bind(town, frame);
            Solve();
            Require(Passage() && report.Read(BodyId.Seat0, frame.Bodies[0]).Position.Z > c.Z,
                    "A new axle trapped a returning sailor");
            Sailor(c + z);
            Cargo(c);
            Solve();
            Require(Passage(), "The returning load closed inside an axle");
            physics.Bind(town, frame);
            Require(Passage(), "A reload changed the occupied passage");
            Cargo(c - z);
            Point start = c + z * (.143f + Mechanics.SailorRadius + .01f);
            Sailor(start, z * -2);
            Solve();
            Require(!Passage() && physics.Clear(c, y + .20f, c, y + .20f) &&
                    report.Read(BodyId.Seat0, frame.Bodies[0]).Position.Equals(start),
                    "Portable contacts missed the restored axle or extended above it");
        }
    }
}

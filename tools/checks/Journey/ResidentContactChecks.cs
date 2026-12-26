using System;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Simulation;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Tests.Journey
{
    internal sealed partial class JourneyDriver
    {
        sealed class PassingPair : IVoyagePedestrians
        {
            internal readonly Resident[] Pair = new Resident[2];
            internal int Count, Worker;
            internal BodyId Source;
            internal Point Pressure;
            internal float Gap;
            public ReadOnlySpan<Resident> Residents => Pair;
            public void Approach(int id, BodyId source, Point pressure, float separation)
            {
                Count++;
                Worker = id;
                Source = source;
                Pressure = pressure;
                Gap = separation;
            }
        }

        // At the tender a step along one shoulder turns towards the
        // other. Both can lie on the solved chord. Only one stops it.
        static void CheckPassingPair(Resident person, BodyId source, float radius, float height)
        {
            float gap = StreetPassage.Radius(person) + radius + .008f;
            var pair = new PassingPair();
            person.Motion.Y = Harbor.Deck;
            person.Motion.Position = new Point(gap, 0);
            person.Id = 1;
            pair.Pair[1] = person;
            person.Motion.Position = new Point(0, gap + .034f);
            person.Id = 0;
            pair.Pair[0] = person;
            Body Stride(Point step, int holder = -1)
            {
                var drive = new BodyDrive(new Body(default, Harbor.Deck), 65, radius, height, new Point(0, 4), 0);
                return Expedition.CheckResidents(pair, source, drive, new Body(step, Harbor.Deck), holder);
            }
            var bent = new Point(.066f, .075f);
            var moved = Stride(bent);
            Require(moved.Position.X > .008f && moved.Position.X < .009f && pair.Count == 1 &&
                    pair.Worker == 1 && pair.Source == source && MathF.Abs(pair.Gap - gap) < .0001f &&
                    pair.Pressure.Distance((bent - moved.Position) * Rules.Hz) < .0001f,
                    "a redirected step failed to reach the nearer worker alone");
            var pass = new Point(0, .035f);
            Require(Stride(pass).Position.Equals(pass) && Stride(-bent).Position.Equals(-bent) &&
                    Stride(new Point(.010f, 0)).Position.X < .009f && pair.Count == 1,
                    "a clear step, retreat or slight brush asked a worker to give way");
            if (source == BodyId.Tideglass)
                Require(Stride(bent, 1).Position.Z > .042f && pair.Count == 2 && pair.Worker == 0,
                        "the carried glass pressed against its own holder");
        }

        // The slide that keeps a visitor off a worker must be a pure function
        // of the two footprints. Leaving an old overlap is always allowed.
        static void CheckResidentSweep(IIsland site)
        {
            var town = new Village(site);
            // A port with no one at home still has a trading boat, so use a
            // 1.7 m person when nobody was mounted.
            bool staffed = town.Residents.Length > 0;
            float tall = staffed ? StreetPassage.Radius(town.Residents[0]) : .30f * 1.7f;
            Require(tall > .40f && tall < .60f, $"resident footprint {tall:F3} m is not a human shoulder width");
            float width = tall + Mechanics.SailorRadius;
            Point Slide(Point start, Point step, bool walking = true) =>
                GuardianContacts.Slide(start, step * Rules.Hz, width, walking) * Rules.Seconds;

            Point away = new Point(1, 0), along = away.Right;
            Point from = away * (width - .004f) - along * .11f;
            Point chord = along * .22f;
            Point moved = Slide(from, chord);
            Require(moved.Dot(along) > .2f && (from + moved * .5f).Length >= width - .002f,
                    "lost the turn or cut the corner of a resident");
            Require(Slide(from + away * .02f, chord).Distance(chord) < .0001f, "stopped a clear passing step");
            Point buried = away * .17f;
            Require(Slide(buried, default).Squared == 0 && Slide(buried, -away * .09f).Length < .0001f &&
                    Slide(buried, away * .09f).Dot(away) > .089f, "inverted recovery from an old overlap");

            // One observation per person per step. The stronger press stays.
            var seat = new Point(.3f, 0);
            if (staffed)
            {
                // At the mouth of the pier two workers can turn together.
                // The incoming boot already presses the second worker even
                // while the sailor's centre is a further 27 cm back.
                var worker = town.Residents[0];
                CheckPassingPair(worker, BodyId.Seat0, Mechanics.SailorRadius, Mechanics.SailorHeight);
                CheckPassingPair(worker, BodyId.Tideglass, Harbor.CargoRadius, 2 * Harbor.CargoHalfHeight);
                worker.Motion.Position = site.Port.Landing - new Point(0, 4);
                worker.Motion.Y = Harbor.Deck;
                Point visitor = worker.Position + along * (width + .27f);
                Point step = -along * (4 * Rules.Seconds);
                Point pressure = step - Slide(visitor - worker.Position, step);
                float gap = visitor.Distance(worker.Position);
                float eye = worker.Y + 1.45f;
                Require(pressure.Length > .01f && town.StillApproaching(worker, visitor, eye, pressure, gap) &&
                    !town.StillApproaching(worker, visitor + along * .04f, eye, pressure, gap) &&
                    !town.StillApproaching(worker, visitor, eye, -pressure, gap),
                    "missed an approaching foot or kept yielding to a retreat");
                town.Approach(0, 0, seat, 1.1f);
                town.Approach(0, 1, seat * .5f, .9f);
            }
            foreach (var bad in new Action[]
            {
                () => town.Approach(-1, 0, seat, 1.1f), () => town.Approach(town.Residents.Length, 0, seat, 1.1f),
                () => town.Approach(0, -2, seat, 1.1f), () => town.Approach(0, Rules.Crew, seat, 1.1f),
                () => town.Approach(0, 0, new Point(float.NaN, 0), 1.2f),
                () => town.Approach(0, 0, seat, -1), () => town.Approach(0, 0, seat, float.NaN)
            })
            {
                bool threw = false;
                try { bad(); } catch (ArgumentOutOfRangeException) { threw = true; }
                Require(threw, "accepted an invalid approach observation");
            }
        }
    }
}

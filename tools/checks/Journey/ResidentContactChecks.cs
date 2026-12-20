using System;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Simulation;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Tests.Journey
{
    internal sealed partial class JourneyDriver
    {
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
                town.Approach(0, 0, seat);
                town.Approach(0, 1, seat * .5f);
            }
            foreach (var bad in new Action[]
            {
                () => town.Approach(-1, 0, seat), () => town.Approach(town.Residents.Length, 0, seat),
                () => town.Approach(0, -2, seat), () => town.Approach(0, Rules.Crew, seat),
                () => town.Approach(0, 0, new Point(float.NaN, 0))
            })
            {
                bool threw = false;
                try { bad(); } catch (ArgumentOutOfRangeException) { threw = true; }
                Require(threw, "accepted an invalid approach observation");
            }
        }
    }
}

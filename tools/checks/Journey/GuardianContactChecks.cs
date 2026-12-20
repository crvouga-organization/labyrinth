using Labyrinth.Contracts;
using Labyrinth.Simulation;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Tests.Journey
{
    internal sealed partial class JourneyDriver
    {
        static void CheckGuardianSweep(GuardianHome home)
        {
            Point normal = home.Forward, along = normal.Right;
            foreach (bool cargo in new[] { false, true })
            {
                float y = home.Y + (cargo ? Harbor.GripHeight : 0);
                float radius = GuardianContacts.Radius(home, cargo, y);
                Point Slide(Point start, Point step) =>
                    GuardianContacts.Slide(start, step * Rules.Hz, radius, !cargo) * Rules.Seconds;

                // Both endpoints of a turning load can fit despite the
                // middle of its path cutting through the shoulder.
                Point from = normal * (radius - .005f) - along * .11f, chord = along * .22f;
                Point moved = Slide(from, chord);
                Require(from.Length > radius && (from + chord).Length > radius &&
                        (from + moved * .5f).Length >= radius && moved.Dot(along) > .2f,
                        "Lost the turn or cut the corner of the body");
                Point clear = from + normal * .01f;
                Require(Slide(clear, chord).Distance(chord) < .0001f, "Stopped a clear passing load");

                // An old occupied save remains byte-for-byte at rest.
                // Even beside a wall, either tangent can lead out.
                Point buried = normal * .17f;
                Require(Slide(buried, default).Squared == 0 &&
                        Slide(buried, -normal * .09f).Length < .0001f &&
                        Slide(buried, normal * .09f).Dot(normal) > .089f, "Inverted recovery from overlap");
                foreach (int side in new[] { -1, 1 })
                {
                    Point at = buried, step = along * (.10f * side);
                    for (int i = 0; i < 12; ++i) at += Slide(at, step);
                    Require(at.Length > radius && (at - buried).Dot(normal) < .001f,
                            "Pinned between a wall and a guardian");
                }
            }
        }
    }
}

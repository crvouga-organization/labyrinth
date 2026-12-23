using System;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    // Loose rocks, for legs and for claws. Like the furniture of a run they
    // trim the wish to walk before the contacts are solved.
    public sealed partial class Expedition
    {
        readonly StoneBody[] beside = new StoneBody[12];

        Point AroundStones(Body body, Point velocity, float girth, bool walking)
        {
            if (velocity.Squared < 1e-6f) return velocity;
            int n = Stones.For(Island, plan).Around(body.Position, body.Y, girth + 1.2f, beside);
            for (int i = 0; i < n; i++)
                velocity = GuardianContacts.Slide(body.Position - beside[i].At, velocity, beside[i].Radius + girth, walking);
            return velocity;
        }

        // A beast may leave a rock it woke in, but never enter one.
        bool Boulder(Point from, Point to, float feet, float girth)
        {
            var stones = Stones.For(Island, plan);
            return stones.Blocked(to, feet, girth) && !stones.Blocked(from, feet, girth);
        }
    }
}

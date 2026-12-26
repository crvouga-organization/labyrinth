using System;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    // Model the same open hatch, decks and intervals of solid timber on
    // both authorities. A sailor restoring into a new fitting can step out
    // before it becomes solid. Never remove the floor beneath a sleeper.
    public static class ShipContacts
    {
        // An earlier visit may have ended where the new thwarts or spar
        // now stand. Keep checking in the moving frame of the passenger.
        public static void BindLaunch(MotionFrame start, DeferredSolids deferred, Action<int> install, bool portable = false)
        {
            if (start.Launch.Davits) return;
            deferred.InstallWhenClear(start,
                f => f.Occupied(f.Boat + LaunchLayout.Mast, LaunchLayout.MastRadius, Harbor.Deck,
                                Harbor.Deck + LaunchLayout.MastHeight, flatEnds: portable),
                () => install(0));
            for (int side = -1; side <= 1; side += 2)
            {
                int hand = side;
                deferred.InstallWhenClear(start,
                    f => f.Occupied(f.Boat + LaunchLayout.Bench(hand), LaunchLayout.BenchHalf,
                                    Harbor.Deck, Harbor.Deck + LaunchLayout.SeatHeight, squarePad: portable),
                    () => install(hand));
            }
        }

        public static void Bind(Harbor harbor, MotionFrame start, DeferredSolids deferred,
                                Action<ShipLayout.Piece> install, bool portable = false)
        {
            foreach (var part in ShipLayout.Aboard(harbor))
            {
                if (part.Kind == ShipLayout.Part.Deck || part.Kind == ShipLayout.Part.Sole)
                {
                    install(part);
                    continue;
                }
                Point center = harbor.Ship + part.Center;
                deferred.InstallWhenClear(start,
                    f => f.Occupied(center, part.Half, Harbor.Deck + part.Bottom,
                                    Harbor.Deck + part.Top, squarePad: portable),
                    () => install(part));
            }
        }
    }
}

using System;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    // Model the same open hatch, decks and intervals of solid timber on
    // both authorities. A sailor restoring into a new fitting can step out
    // before it becomes solid. Never remove the floor beneath a sleeper.
    public static class ShipContacts
    {
        public static void Bind(Harbor harbor, MotionFrame start, DeferredSolids deferred,
                                Action<ShipLayout.Piece> install, bool portable = false)
        {
            foreach (var part in ShipLayout.Pieces)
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

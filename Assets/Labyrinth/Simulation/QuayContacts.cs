using System;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    // Each fixture is installed as one piece. A returning carrier can
    // clear old open space without disabling other fittings or the deck.
    public static class QuayContacts
    {
        public static void Bind(IIsland island, MotionFrame start, DeferredSolids deferred,
                                Action<QuayFitting> install, bool flatEnds = false)
        {
            void Register(QuayFitting part)
            {
                bool Occupied(MotionFrame f)
                {
                    for (int i = 0; i < part.Count; ++i)
                    {
                        var s = part.Section(i);
                        if (f.Occupied(part.SectionCenter(i), s.Radius, s.Bottom, s.Top, flatEnds)) return true;
                    }
                    return false;
                }
                deferred.InstallWhenClear(start, Occupied, () => install(part));
            }

            Register(QuayFitting.Light(island));
            Register(QuayFitting.Cask(island.Port.Landing));
            for (int i = 0; i < island.Port.Harbor.PierParts; ++i) Register(QuayFitting.Timber(island, i));
        }
    }
}

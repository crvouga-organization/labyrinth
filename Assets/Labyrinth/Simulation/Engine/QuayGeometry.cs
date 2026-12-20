using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    internal sealed partial class VoyagePhysicsSystem
    {
        void InstallQuay(MotionFrame start)
        {
            QuayContacts.Bind(island, start, deferred, part =>
            {
                for (int i = 0; i < part.Count; ++i)
                {
                    var s = part.Section(i);
                    Static(Cylinder(s.Radius, s.Top - s.Bottom, Masonry),
                           At(part.Center, .5f * (s.Top + s.Bottom)), Support.Other);
                }
            });
        }
    }
}

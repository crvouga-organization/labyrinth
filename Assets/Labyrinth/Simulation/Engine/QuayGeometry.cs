using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    internal sealed partial class VoyagePhysicsSystem
    {
        void InstallQuay(MotionFrame start)
        {
            var harbor = island.Port.Harbor;
            for (int i = 0; i < harbor.Wharf.Count; i++)
            {
                var stage = harbor.Wharf.House(harbor, i).Floor;
                Slab(stage.Center, stage.Half, stage.Top, .17f, Support.Pier, Deck);
            }
            foreach (var (box, bottom) in Wharf.Parts(harbor))
                Slab(box.Center, box.Half, box.Top, box.Top - bottom, Support.Other);
            QuayContacts.Bind(island, start, deferred, part =>
            {
                if (part.Winding) TowerGeometry(part);
                for (int i = 0; i < part.Count; ++i)
                {
                    var s = part.Section(i);
                    Static(Cylinder(s.Radius, s.Top - s.Bottom, Masonry),
                           At(part.SectionCenter(i), .5f * (s.Top + s.Bottom)), Support.Other);
                }
            });
        }
    }
}

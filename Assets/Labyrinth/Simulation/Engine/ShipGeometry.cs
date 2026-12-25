using Labyrinth.Contracts;
using Unity.Mathematics;
using Unity.Physics;
using Ship = Labyrinth.Contracts.ShipLayout;

namespace Labyrinth.Simulation
{
    internal sealed partial class VoyagePhysicsSystem
    {
        void InstallShip(Harbor harbor, MotionFrame start)
        {
            ShipContacts.Bind(harbor, start, deferred, part =>
            {
                bool deck = part.Kind == Ship.Part.Deck || part.Kind == Ship.Part.Sole;
                Slab(harbor.Ship + part.Center, part.Half, Harbor.Deck + part.Top, part.Top - part.Bottom,
                     deck ? Support.Ship : Support.Other, deck ? Deck : Masonry);
            });

            // One bearing along the stair nosings avoids a separate impact
            // on every riser. Rotate the thickness beneath the walking face.
            const float thickness = Ship.DeckThickness;
            var stair = new BoxGeometry
            {
                Size = new float3(Ship.Outer - Ship.Inner, thickness, math.sqrt(Ship.Run * Ship.Run + Ship.Drop * Ship.Drop)),
                Orientation = quaternion.RotateX(-math.atan(Ship.Grade)),
                BevelRadius = 0
            };
            Point center = harbor.Ship + new Point(Ship.Mid, (Ship.Head + Ship.Toe) * .5f);
            float3 top = At(center, Harbor.Deck - Ship.Drop * .5f);
            Static(BoxCollider.Create(stair, Filter(Deck), SurfaceMaterial(.75f)),
                   top - math.rotate(stair.Orientation, new float3(0, thickness * .5f, 0)), Support.Ship);
            Static(Cylinder(Mechanics.CradleRadius, Harbor.Lip, Deck),
                   At(harbor.Cradle, Harbor.Deck + Harbor.Lip * .5f), Support.Cradle);
        }
    }
}

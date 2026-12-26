using Labyrinth.Contracts;
using Unity.Mathematics;
using Unity.Physics;
using Ship = Labyrinth.Contracts.ShipLayout;
using Ferry = Labyrinth.Contracts.LaunchLayout;

namespace Labyrinth.Simulation
{
    internal sealed partial class VoyagePhysicsSystem
    {
        void InstallTender()
        {
            for (int i = 0; i < Tender.Boards.Count; ++i)
            {
                var part = Tender.Boards[i];
                float height = part.Top-part.Bottom;
                FixtureBody(Box(new float3(part.Half.X*2,height,part.Half.Z*2),Deck),
                    At(part.Center,(part.Top+part.Bottom)*.5f), false,
                    part.Kind == Ship.Part.Deck ? Support.Boat : Support.Other);
            }
            const float run = Tender.Head - Tender.Toe;
            var stair = new BoxGeometry
            {
                Size = new float3(2*Tender.Landing,Tender.Stringer,math.sqrt(run*run + Tender.Drop*Tender.Drop)),
                Orientation = quaternion.RotateX(-math.atan(Tender.Ramp)), BevelRadius = 0
            };
            float3 top = new float3(0,Tender.Drop*.5f,(Tender.Head+Tender.Toe)*.5f);
            FixtureBody(BoxCollider.Create(stair, Filter(Deck), SurfaceMaterial(.75f)),
                top - math.rotate(stair.Orientation,new float3(0,Tender.Stringer*.5f,0)),false,Support.Boat);
        }

        void InstallLaunch()
        {
            if (island.Port.Harbor.Davits) { InstallTender(); return; }
            const float beam = Harbor.BoatHalfWidth;
            // A continuous, thin walking platform reaches the actual
            // transfer points. The immersed hull stops at its transoms.
            FixtureBody(Box(new float3(2 * beam, Ferry.PlatformDepth, 2 * Harbor.BoatHalfLength), Deck),
                new float3(0, -.5f * Ferry.PlatformDepth, 0), false, Support.Boat);
            FixtureBody(Box(new float3(2 * beam, Ferry.HullDepth - Ferry.PlatformDepth, 2 * Ferry.HalfHull), Deck),
                new float3(0, -.5f * (Ferry.HullDepth + Ferry.PlatformDepth), 0), false);
            FixtureBody(Box(new float3(2 * Ferry.Eaves, .095f, Ferry.Fore - Ferry.Aft), Deck),
                new float3(0, Ship.Ceiling + .0475f, (Ferry.Fore + Ferry.Aft) * .5f), false);
            for (int side = -1; side <= 1; side += 2)
                FixtureBody(Box(new float3(.11f, .36f, 2 * Harbor.BoatHalfLength - .5f), Deck),
                    new float3(side * (beam - .055f), .18f, 0), false);
        }

        void InstallShip(Harbor harbor, MotionFrame start)
        {
            ShipContacts.BindLaunch(start, deferred, side =>
            {
                if (side == 0)
                {
                    FixtureBody(Cylinder(Ferry.MastRadius, Ferry.MastHeight, Deck),
                        At(Ferry.Mast, Ferry.MastHeight * .5f), false);
                    return;
                }
                Point size = Ferry.BenchHalf * 2;
                FixtureBody(Box(new float3(size.X, Ferry.SeatHeight, size.Z), Deck),
                    At(Ferry.Bench(side), Ferry.SeatHeight * .5f), false, Support.Boat);
            });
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

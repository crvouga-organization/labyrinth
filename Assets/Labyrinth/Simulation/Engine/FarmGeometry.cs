using Labyrinth.Contracts;
using Unity.Mathematics;
using Unity.Physics;

namespace Labyrinth.Simulation
{
    internal sealed partial class VoyagePhysicsSystem
    {
        void InstallFarm(MotionFrame start) =>
            _ = new FarmContacts(island, start, deferred, InstallShelter, InstallFoot, gate =>
                Slab(gate.Center, FieldMargin.Half, gate.Top, gate.Top - gate.Bottom,
                     Support.Other, Masonry, gate.Row.Yaw));

        void InstallFoot(Farmstead.Foot foot) =>
            Static(Cylinder(foot.Radius, foot.Top - foot.Bottom, Masonry),
                   At(foot.At, (foot.Bottom + foot.Top) * .5f), Support.Other);

        void InstallShelter(Farmstead fold)
        {
            for (int i = 0; i < 4; i++) InstallFoot(fold[i]);

            // Keep both gable ends open. The contact sheet turns about
            // local Z with the rafters, then into the saved pasture bearing.
            float mid = Farmstead.Eave * .5f;
            for (int side = -1; side <= 1; side += 2)
            {
                var center = fold.Center + fold.Forward.Right * (side * mid);
                var roof = new BoxGeometry
                {
                    Size = new float3(Farmstead.Eave * Farmstead.Rake, Farmstead.Skin, 2 * Farmstead.Gable),
                    Orientation = math.mul(quaternion.RotateY(fold.Forward.Yaw),
                                           quaternion.RotateZ(-side * Farmstead.Angle)),
                    BevelRadius = 0
                };
                Static(BoxCollider.Create(roof, Filter(Masonry), SurfaceMaterial(GroundFriction)),
                       At(center, fold.Plane(mid)), Support.Other);
            }
        }
    }
}

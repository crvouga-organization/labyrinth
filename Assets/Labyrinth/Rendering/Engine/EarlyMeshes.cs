using Labyrinth.Art;
using Labyrinth.Contracts;
using UnityEngine;

namespace Labyrinth.Rendering
{
    // Sends the land and the maze to the graphics card while they are cut, one
    // piece at a time. Only for a loading that runs on the thread of the
    // engine, which is the only one a browser has.
    public sealed class EarlyMeshes : ICarrier
    {
        FaceOrder ordered;
        EarlyMeshes() { }

        public static DistrictModels Cut(IIsland island, IngredientLibrary library) => new DistrictModels(island, library, new EarlyMeshes());

        object ICarrier.Carry(Shape shape) => DistrictMeshes.Send("Still", shape, ref ordered);
        void ICarrier.Drop(object carried) { if (carried is DistrictMeshes.Batch batch && batch.Mesh) Object.Destroy(batch.Mesh); }
    }
}

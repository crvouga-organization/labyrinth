using Labyrinth.Art;
using Labyrinth.Motion;

namespace Labyrinth.Baking
{
    internal static class Outfits
    {
        internal static IngredientFamily Crew()
        {
            // A slot's identity selects both proportions and wardrobe. Clothing
            // stays in the very same joint-local frame as the live pose solver.
            var crew = new IngredientModel[4];
            for (int i = 0; i < crew.Length; i++)
            {
                ulong id = (ulong)i;
                var body = BodyShape.For(id);
                var pieces = new Tailor(body, Wardrobe.For(id));
                var vertices = new Vertex[pieces.Vertices.Count];
                var joints = new byte[vertices.Length];
                for (int j = 0; j < vertices.Length; j++)
                {
                    var v = pieces.Vertices[j];
                    vertices[j] = new Vertex(v.At, v.Normal, (int)v.Dye, v.Kind);
                    joints[j] = (byte)v.Joint;
                }
                var mesh = new Chunk(0, vertices, pieces.Indices.ToArray());
                crew[i] = new IngredientModel("crew-" + i, id, mesh, joints, (byte)Bone.Count, body.Height);
            }
            return new IngredientFamily(crew);
        }
    }
}

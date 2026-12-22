using System.Numerics;

namespace Labyrinth.Art
{
    // One coded slice of the surface or foliage arrays. SurfaceStream decodes
    // both pictures to every mip.
    public sealed class IngredientSurface
    {
        public readonly string Name;
        // Metres across one repeat. Zero for a page of cutouts, whose cells
        // have their own size in Leaves.
        public readonly float Metres;
        // Mean linear colour of the whole slice.
        public readonly Vector3 Mean;
        public readonly byte[] Colour, Relief;
        public bool Cutout => Metres == 0;

        internal IngredientSurface(string name, float metres, Vector3 mean, byte[] colour, byte[] relief)
        {
            Name = name; Metres = metres; Mean = mean; Colour = colour; Relief = relief;
        }
    }
}

using System;

namespace Labyrinth.Player
{
    // The CPU batch keeps room for every visitor. Unity's WebGL backend
    // can stream both entire vertex buffers even on a short pose update.
    // Grow with the visible shoal, then give the space back once a smaller
    // set has stayed in sight. The survey and the picker keep their limits.
    internal struct WildBuffers
    {
        public int Vertices { get; private set; }
        public int Indices { get; private set; }
        int quiet;

        // The first page fits a pair of ordinary visitors. Grow on demand,
        // including for an unusually dense set of triangles. No shrinking
        // near a boundary and no reallocating for an empty view.
        public bool Fit(int vertices, int indices, int maxVertices, int maxIndices)
        {
            if (vertices == 0) return false;
            if (vertices <= Vertices && indices <= Indices)
            {
                if (Vertices <= 512 || vertices * 4 > Vertices || indices * 4 > Indices)
                {
                    quiet = 0;
                    return false;
                }
                if (++quiet < 180) return false;
            }
            quiet = 0;
            int capacity = 512;
            while (capacity < vertices || capacity * 6 < indices) capacity *= 2;
            Vertices = Math.Min(maxVertices, capacity);
            Indices = Math.Min(maxIndices, capacity * 6);
            return true;
        }
    }
}

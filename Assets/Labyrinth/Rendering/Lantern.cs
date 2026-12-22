using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Art;

namespace Labyrinth.Rendering
{
    // A contiguous run of luminous facets in a district chunk. Measure the
    // volume in the chunk's own frame, so a launch lantern travels with it.
    internal struct Lantern
    {
        Vector3 low, high;
        public bool Lit { get; private set; }
        public Vector3 Center => (low + high) * 0.5f;
        public float Radius => (high - low).Length() * 0.5f;
        public float Range => MathF.Min(15, 3.25f + Radius * 5.2f);
        public float Strength => MathF.Min(11, 0.73f + 3.8f * Radius);

        public bool Accepts(Vector3 point) => !Lit || Vector3.DistanceSquared(Center, point) < 3.75f * 3.75f;
        public void Extend(Vector3 point)
        {
            low = Lit ? Vector3.Min(low, point) : point;
            high = Lit ? Vector3.Max(high, point) : point;
            Lit = true;
        }

        // Glass corners that follow each other are one lamp, until they part.
        public static IEnumerable<Lantern> In(Vertex[] corners)
        {
            Lantern lamp = default;
            for (int i = 0; i <= corners.Length; i++)
            {
                bool glass = i < corners.Length && corners[i].Material == 5;
                Vector3 at = glass ? new Vector3(corners[i].X, corners[i].Y, corners[i].Z) : default;
                if (lamp.Lit && (!glass || !lamp.Accepts(at)))
                {
                    if (lamp.Radius >= .04f) yield return lamp;
                    lamp = default;
                }
                if (glass) lamp.Extend(at);
            }
        }
    }
}

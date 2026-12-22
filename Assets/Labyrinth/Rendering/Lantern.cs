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

    // Unity keeps 32 lamps for a picture, in an order of its own. A town behind
    // a hill has two hundred and would take the places of the lamp at hand. So
    // choose here: of the lamps whose light touches the picture, those that look
    // largest. The last ones fade, so that none goes out at a step.
    internal sealed class LampPick
    {
        // Fires, the crew's own lanterns and the flames of the maze share the rest.
        public const int Most = 20;
        float[] far = new float[64], order = new float[64];
        // How much of its light each lamp gives, 0 for none.
        public float[] Share { get; private set; } = new float[64];

        public void Choose(IReadOnlyList<(Vector3 At, float Range)> lamps, Vector3 eye, ReadOnlySpan<Vector4> planes)
        {
            int n = lamps.Count, seen = 0;
            if (Share.Length < n) { Share = new float[n]; far = new float[n]; order = new float[n]; }
            for (int i = 0; i < n; i++)
            {
                var (at, range) = lamps[i];
                bool touches = true;
                foreach (var p in planes) touches &= p.X * at.X + p.Y * at.Y + p.Z * at.Z + p.W > -range;
                far[i] = touches ? Vector3.Distance(at, eye) / range : float.PositiveInfinity;
                if (touches) order[seen++] = far[i];
            }
            float last = float.PositiveInfinity;
            if (seen > Most) { Array.Sort(order, 0, seen); last = order[Most]; }
            for (int i = 0; i < n; i++)
                Share[i] = float.IsPositiveInfinity(far[i]) ? 0 : float.IsPositiveInfinity(last) ? 1 : Math.Clamp((last - far[i]) / (.2f * last), 0, 1);
        }
    }
}

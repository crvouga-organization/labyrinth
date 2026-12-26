using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Art;

namespace Labyrinth.Rendering
{
    // The light source and the dancing flame both start at the live
    // bed of coals. Distances in metres, time in local scene seconds.
    internal static class HearthLight
    {
        public const float Height = .8f, Range = 11, Power = 3.4f;
        public const float Green = .62f, Blue = .28f;
        public const float Flame = .10f, Width = .75f, Rise = .95f;

        public static float Flicker(float time) =>
            1 + .1f * (float)Math.Sin(time * 11.3f) + .07f * (float)Math.Sin(time * 17.9f + 1);
    }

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
    // largest. The last ones fade. When a near lamp leaves the picture the others
    // move up, and those in sight take their time over it. One that comes into
    // the picture burns as it should from the start, since nobody saw it before.
    internal sealed class LampPick
    {
        // Fires, the crew's own lanterns and the flames of the maze share the rest.
        public const int Most = 20;
        // So many more while some still go out.
        public const int Over = 4;
        float[] far = Array.Empty<float>(), order = Array.Empty<float>();
        // How much of its light each lamp gives, 0 for none.
        public float[] Share { get; private set; } = Array.Empty<float>();

        public static bool Touches(Vector3 at, float range, ReadOnlySpan<Vector4> planes)
        {
            bool touches = true;
            foreach (var p in planes) touches &= p.X * at.X + p.Y * at.Y + p.Z * at.Z + p.W > -range;
            return touches;
        }

        // "step" is how much a share may change since the last picture.
        public void Choose(IReadOnlyList<(Vector3 At, float Range)> lamps, Vector3 eye, ReadOnlySpan<Vector4> planes, float step = 1)
        {
            int n = lamps.Count, seen = 0;
            if (Share.Length < n) { Share = new float[n]; far = new float[n]; order = new float[n]; Array.Fill(far, float.PositiveInfinity); }
            for (int i = 0; i < n; i++)
            {
                var (at, range) = lamps[i];
                bool touches = Touches(at, range, planes);
                if (float.IsPositiveInfinity(far[i])) Share[i] = -1;
                far[i] = touches ? Vector3.Distance(at, eye) / range : float.PositiveInfinity;
                if (touches) order[seen++] = far[i];
            }
            float last = float.PositiveInfinity, end = last;
            if (seen > Most) { Array.Sort(order, 0, seen); last = order[Most]; }
            if (seen > Most + Over) end = order[Most + Over];
            for (int i = 0; i < n; i++)
            {
                if (float.IsPositiveInfinity(far[i]) || far[i] >= end) { Share[i] = 0; continue; }
                float full = float.IsPositiveInfinity(last) ? 1 : Math.Clamp((last - far[i]) / (.2f * last), 0, 1);
                Share[i] = Share[i] < 0 ? full : Math.Clamp(full, Share[i] - step, Share[i] + step);
            }
        }
    }
}

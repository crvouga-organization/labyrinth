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

    // A picture has room for 32 lamps. A town behind a hill has two hundred and
    // would take the places of the lamp at hand. So choose here: of the lamps whose light touches the picture, those that look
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

        // "step" is how much a share may change since the last picture.
        public void Choose(IReadOnlyList<(Vector3 At, float Range)> lamps, Vector3 eye, ReadOnlySpan<Vector4> planes, float step = 1)
        {
            int n = lamps.Count, seen = 0;
            if (Share.Length < n) { Share = new float[n]; far = new float[n]; order = new float[n]; Array.Fill(far, float.PositiveInfinity); }
            for (int i = 0; i < n; i++)
            {
                var (at, range) = lamps[i];
                bool touches = true;
                foreach (var p in planes) touches &= p.X * at.X + p.Y * at.Y + p.Z * at.Z + p.W > -range;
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

    // Every lamp whose light reaches the picture, in one list that all that is
    // drawn reads. The pipeline would give each piece eight lamps of its own
    // choice, and where two pieces of a road chose differently the light of a
    // lantern ended in a straight line. The game and the offline viewer ask here.
    internal sealed class LampSheet
    {
        // As many as LabyrinthFrame.hlsl reads.
        public const int Most = 32;
        // Two entries a lamp: where it burns and 1 over its reach squared, then its
        // light. They stand in the order in which their light begins as seen from
        // the eye, and each says how many metres off that is: whatever is nearer
        // needs to ask no further. The first one says how many burn instead.
        public Vector4[] Lamps { get; } = new Vector4[2 * Most];
        public int Count { get; private set; }

        // One more than there is room for, to know where the last ones fade.
        readonly float[] far = new float[Most + 1];
        readonly Vector4[] places = new Vector4[Most + 1], lights = new Vector4[Most + 1];
        Vector3 eye;
        int found;

        public void Begin(Vector3 eye) { this.eye = eye; found = 0; }

        // land: the hills, behind which a lamp may light what it likes.
        public void Add(Vector3 at, float range, Vector3 light, ReadOnlySpan<Vector4> planes, Skyline land = null)
        {
            if (!(light.X + light.Y + light.Z > 0) || !(range > 0)) return;
            foreach (var p in planes) if (p.X * at.X + p.Y * at.Y + p.Z * at.Z + p.W <= -range) return;
            float away = Vector3.Distance(at, eye) / range;
            if (found > Most && away >= far[Most]) return;
            if (away > 1 && land != null && land.Hides(at - new Vector3(range), at + new Vector3(range))) return;
            int i = Math.Min(found, Most);
            for (; i > 0 && far[i - 1] > away; i--) { far[i] = far[i - 1]; places[i] = places[i - 1]; lights[i] = lights[i - 1]; }
            far[i] = away; places[i] = new Vector4(at, 1 / (range * range)); lights[i] = new Vector4(light, 0);
            if (found <= Most) found++;
        }

        public void End()
        {
            Count = Math.Min(found, Most);
            float last = found > Most ? far[Most] : float.PositiveInfinity;
            for (int i = 0; i < Count; i++)
            {
                // The one that finds no room has faded out before it goes.
                var light = float.IsPositiveInfinity(last) ? lights[i] : lights[i] * Math.Clamp((last - far[i]) / (.2f * last), 0, 1);
                // A hair nearer than it is, for the rounding of the graphics card.
                var p = places[i];
                light.W = Vector3.Distance(new Vector3(p.X, p.Y, p.Z), eye) - 1 / MathF.Sqrt(p.W) - .01f;
                int k = i;
                for (; k > 0 && Lamps[2 * k - 1].W > light.W; k--) { Lamps[2 * k] = Lamps[2 * k - 2]; Lamps[2 * k + 1] = Lamps[2 * k - 1]; }
                Lamps[2 * k] = p; Lamps[2 * k + 1] = light;
            }
            Lamps[1].W = Count;
        }
    }
}

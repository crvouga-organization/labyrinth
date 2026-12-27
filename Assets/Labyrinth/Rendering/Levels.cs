using System;
using System.Collections.Generic;
using System.Numerics;

namespace Labyrinth.Rendering
{
    // One surface at one level of detail.
    internal sealed class Shape
    {
        public readonly DistrictCorner[] Corners;
        public readonly int[] Faces;
        // The corners where this surface meets its neighbours. They stay.
        public readonly bool[] Seam;
        public Shape(DistrictCorner[] corners, int[] faces, bool[] seam = null) { Corners = corners; Faces = faces; Seam = seam; }

        // One lamp or pane of glass must not make a whole deck shade as if
        // it could be either. Separate complete triangles at upload, after
        // reduction. Keep the original topology, seams and level thresholds.
        // Count indices, not vertices. Any disagreement keeps the entire
        // triangle on the general path, independent of the provoking vertex.
        public int[] GroupFaces(Span<int> counts)
        {
            counts.Clear();
            if (Corners[0].Material == 7)
            {
                counts[0] = Faces.Length;
                return Faces;
            }
            int Pass(int i)
            {
                var pass = Corners[Faces[i]].Coat;
                return pass != Coating.Ordinary && pass == Corners[Faces[i + 1]].Coat &&
                    pass == Corners[Faces[i + 2]].Coat ? (int)pass : 0;
            }
            for (int i = 0; i < Faces.Length; i += 3) counts[Pass(i)] += 3;
            // A few hoops on a barrel don't warrant extra draws in every
            // pass. Even a small number of wall panels can fill the window.
            for (int i = 1; i < counts.Length; ++i)
            {
                if (counts[i] == Faces.Length) return Faces;
                if (counts[i] >= 3 * (i == (int)Coating.Plaster ? 24 : 160)) continue;
                counts[0] += counts[i];
                counts[i] = 0;
            }
            if (counts[0] == Faces.Length) return Faces;
            Span<int> starts = stackalloc int[(int)Coating.Count];
            starts[0] = 0;
            for (int i = 1; i < counts.Length; ++i) starts[i] = starts[i - 1] + counts[i - 1];
            var ordered = new int[Faces.Length];
            for (int i = 0; i < Faces.Length; i += 3)
            {
                int pass = Pass(i);
                if (counts[pass] == 0) pass = 0;
                int at = starts[pass];
                ordered[at] = Faces[i];
                ordered[at + 1] = Faces[i + 1];
                ordered[at + 2] = Faces[i + 2];
                starts[pass] += 3;
            }
            return ordered;
        }
    }

    // Which level a surface shows. The game and the offline viewer ask here.
    internal static class Levels
    {
        // Metres each reduced level may stand from the surface itself.
        public static readonly float[] Errors = { .07f, .24f };
        // That distance may cover this many pixels of the picture.
        const float Pixels = 1.25f;
        // Come back to the nearer level a little earlier than it was left.
        const float Hold = .88f;
        // Wide surfaces are cut into squares, so that each is culled and
        // reduced alone. Four squares with few triangles are one again.
        const float Side = 32;
        const int Full = 2600;
        // A hillside is one material. Join more of its sparse neighbours
        // per draw, keeping the same 32 m leaves in dense, folded ground.
        const int Ground = 6400;
        // Below this many triangles another mesh costs more than it saves.
        const int Worth = 160;

        // The metres at which one metre fills one pixel.
        public static float Focus(float verticalFov, int pixelsHigh) =>
            pixelsHigh / (2 * MathF.Tan(verticalFov * .5f));

        public static float Metres(Vector3 eye, Vector3 low, Vector3 high) =>
            Vector3.Distance(eye, Vector3.Clamp(eye, low, high));

        // Level 0 is the surface itself. metres: from the eye to its box.
        public static int At(float metres, float focus, int now)
        {
            int level = 0;
            for (int i = 1; i <= Errors.Length; i++)
            {
                float from = Errors[i - 1] * focus / Pixels;
                if (metres > (now >= i ? from * Hold : from)) level = i;
            }
            return level;
        }

        // Whether a frame has a moment to spare for making levels, by how long
        // the one before it was on screen. A display shows a frame that is in
        // time for 16.7 ms however little work it was, so only a late one can
        // be told. A machine that is always late still gets there, slowly.
        public static bool Spare(float before, ref int waited)
        {
            const float late = .018f;
            const int most = 8;
            if (before > late && ++waited < most) return false;
            waited = 0;
            return true;
        }

        // The surface and its reductions. A level that would save too little
        // is the one before it again, so a level always means one distance.
        // No faces at all: too small to see from there.
        public static Shape[] Of(Shape surface, Reducer reducer)
        {
            var levels = new Shape[1 + Errors.Length];
            foreach (int _ in Steps(surface, reducer, levels)) { }
            return levels;
        }

        public static IEnumerable<int> Steps(Shape surface, Reducer reducer, Shape[] levels)
        {
            levels[0] = surface;
            for (int i = 1; i < levels.Length; i++)
            {
                var last = levels[i - 1];
                levels[i] = last;
                if (last.Faces.Length < 3 * Worth) continue;
                foreach (int pass in reducer.Steps(last, Errors[i - 1])) yield return pass;
                if (reducer.Result.Faces.Length < last.Faces.Length * .8f) levels[i] = reducer.Result;
            }
        }

        // Cut a wide surface into squares. Pieces that hang together and fit
        // in a square stay whole, so that boards and stones are never cut.
        public static IEnumerable<Shape> Cut(Shape whole, Reducer reducer)
        {
            var corners = whole.Corners;
            var faces = whole.Faces;
            Vector3 low = new Vector3(float.MaxValue), high = new Vector3(float.MinValue);
            foreach (var c in corners) { low = Vector3.Min(low, c.Position); high = Vector3.Max(high, c.Position); }
            float span = MathF.Max(high.X - low.X, high.Z - low.Z);
            int capacity = corners.Length != 0 && corners[0].Material == 7 ? Ground : Full;
            int rank = 0;
            while (rank < 9 && Side * (1 << rank) < span) rank++;
            if (rank == 0 || faces.Length < 3 * capacity) { yield return whole; yield break; }
            var owner = reducer.Squares(whole, low, MathF.Max(Side, span / (1 << rank)), rank);
            var counts = new int[1 << 2 * rank];
            foreach (int square in owner) counts[square] += 3;
            // Neighbouring fours differ only in the last bits.
            for (int four = 4; four <= counts.Length; four *= 4)
                for (int at = 0; at < counts.Length; at += four)
                {
                    int sum = 0;
                    bool one = true;
                    for (int k = 0; k < 4; k++)
                    {
                        int part = at + k * four / 4;
                        sum += Math.Max(0, counts[part]);
                        // A quarter that could not join up keeps its parts.
                        for (int n = part + 1; n < part + four / 4; n++) one &= counts[n] <= 0;
                    }
                if (!one || sum > 3 * capacity) continue;
                    for (int n = at; n < at + four; n++) counts[n] = -at - 1;
                    counts[at] = sum;
                }
            for (int t = 0; t < owner.Length; t++)
                if (counts[owner[t]] < 0) owner[t] = -counts[owner[t]] - 1;
            var seam = reducer.Seams(owner);
            var bins = new int[counts.Length][];
            for (int i = 0; i < bins.Length; i++) { if (counts[i] > 0) bins[i] = new int[counts[i]]; counts[i] = 0; }
            // Faces keep their order. Panels are read from pairs of them.
            for (int t = 0; t < owner.Length; t++)
            {
                var bin = bins[owner[t]];
                for (int k = 0; k < 3; k++) bin[counts[owner[t]]++] = faces[3 * t + k];
            }
            var to = new int[corners.Length];
            foreach (var bin in bins)
                if (bin != null) yield return Pack(corners, bin, to, seam);
        }

        // Only the corners in use, in the order the faces ask for them.
        // to: zeros, and zeros again on return.
        internal static Shape Pack(DistrictCorner[] corners, int[] faces, int[] to, bool[] seam)
        {
            int count = 0;
            foreach (int v in faces) if (to[v] == 0) to[v] = ++count;
            var used = new DistrictCorner[count];
            var stays = seam == null ? null : new bool[count];
            var packed = new int[faces.Length];
            for (int i = 0; i < faces.Length; i++)
            {
                int v = packed[i] = to[faces[i]] - 1;
                used[v] = corners[faces[i]];
                if (stays != null) stays[v] = seam[faces[i]];
            }
            foreach (int v in faces) to[v] = 0;
            return new Shape(used, packed, stays);
        }
    }
}

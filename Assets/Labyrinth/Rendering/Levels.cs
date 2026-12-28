using System;
using System.Collections.Generic;
using System.Numerics;

namespace Labyrinth.Rendering
{
    // Only the active prefix belongs to the current upload.
    internal struct FaceOrder
    {
        public int[] Indices;
        public byte[] Passes;
    }

    // One surface at one level of detail.
    internal sealed class Shape
    {
        // Early uploads can borrow a larger page. Only the first
        // CornerCount entries belong to this surface.
        public readonly DistrictCorner[] Corners;
        public readonly int CornerCount;
        public readonly DistrictExtent Extent;
        public readonly int[] Faces;
        // The corners where this surface meets its neighbours. They stay.
        public readonly bool[] Seam;
        public Shape(DistrictCorner[] corners, int[] faces, bool[] seam = null)
            : this(corners, corners.Length, faces, seam) { }

        public Shape(DistrictCorner[] corners, int count, int[] faces, bool[] seam = null)
        {
            if ((uint)count > (uint)corners.Length) throw new ArgumentOutOfRangeException(nameof(count));
            Corners = corners; CornerCount = count; Faces = faces; Seam = seam;
            // The cut, the choice of level and the upload all need the
            // same box. Measure each new level once before giving it away.
            var bounds = new DistrictExtent();
            for (int i = 0; i < count; ++i) bounds.Include(corners[i].Position);
            Extent = bounds;
        }

        // A building can have its own local frame. The room and its
        // fittings must stay together when placed, even when their
        // finishes are drawn separately.
        public static DistrictCorner[] FitCorners(Fittings part, PigmentRows pigments, DistrictCorner[] page)
        {
            int count = part.Vertices.Count;
            var corners = page != null && page.Length >= count ? page : new DistrictCorner[count];
            for (int i = 0; i < count; ++i) corners[i] = new DistrictCorner(part.Vertices[i], pigments);
            return corners;
        }

        public static Shape Fitted(Fittings part, PigmentRows pigments, DistrictCorner[] page) =>
            new Shape(FitCorners(part, pigments, page), part.Vertices.Count, part.Indices.ToArray());

        public bool Plain
        {
            get
            {
                for (int i = 0; i < CornerCount; ++i)
                    if (!Corners[i].Plain) return false;
                return true;
            }
        }

        // One lamp or pane of glass must not make a whole deck shade as if
        // it could be either. Separate complete triangles at upload, after
        // reduction. Keep the original topology, seams and level thresholds.
        // Count indices, not vertices. Any disagreement keeps the entire
        // triangle on the general path, independent of the provoking vertex.
        public int[] GroupFaces(Span<int> counts)
        {
            FaceOrder scratch = default;
            return GroupFaces(counts, ref scratch);
        }

        // Read exactly Faces.Length entries before grouping the next
        // surface. A single group still uses the source indices directly.
        public int[] GroupFaces(Span<int> counts, ref FaceOrder scratch)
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
            // The second pass only needs a byte per triangle. Avoid
            // looking up the same three materials again when scattering.
            int triangles = Faces.Length / 3;
            if (scratch.Passes == null || scratch.Passes.Length < triangles)
                scratch.Passes = new byte[triangles];
            var passes = scratch.Passes;
            for (int i = 0, face = 0; i < Faces.Length; i += 3, ++face)
            {
                int pass = Pass(i);
                counts[pass] += 3;
                passes[face] = (byte)pass;
            }
            // A few hoops on a barrel don't warrant extra draws in every
            // pass. Even a small number of wall panels can fill the window.
            for (int i = 1; i < counts.Length; ++i)
            {
                if (counts[i] == Faces.Length) return Faces;
                // Rigging can fill the deck view. Keep small coils with their
                // neighbours through all the distant levels of the island.
                int minimum = (Coating)i switch
                {
                    Coating.Plaster => 24,
                    Coating.Cloth => 4096,
                    _ => 160
                };
                if (counts[i] >= 3 * minimum) continue;
                counts[0] += counts[i];
                counts[i] = 0;
            }
            if (counts[0] == Faces.Length) return Faces;
            Span<int> starts = stackalloc int[(int)Coating.Count];
            starts[0] = 0;
            for (int i = 1; i < counts.Length; ++i) starts[i] = starts[i - 1] + counts[i - 1];
            var ordered = scratch.Indices;
            if (ordered == null || ordered.Length < Faces.Length || ordered == Faces)
                ordered = scratch.Indices = new int[Faces.Length];
            for (int i = 0, face = 0; i < Faces.Length; i += 3, ++face)
            {
                int pass = passes[face];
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
        // Cut wide surfaces into squares for culling and reduction.
        // Sparse neighbours can share a draw.
        const float Side = 32;
        const int Full = 3400;
        // A hillside is one material. Join more of its sparse neighbours
        // per draw, keeping the same 32 m leaves in dense, folded ground.
        const int Ground = 8000;
        // Below this many triangles another mesh costs more than it saves.
        const int Worth = 160;

        // The metres at which one metre fills one scene pixel. URP
        // truncates the scaled height before allocating the target.
        public static float Focus(float verticalFov, int pixelsHigh, float scale = 1) =>
            Math.Max(1, (int)(pixelsHigh * scale)) / (2 * MathF.Tan(verticalFov * .5f));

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

        public static IEnumerable<int> Steps(Shape surface, Reducer reducer, Shape[] levels,
                                             DistrictCorner[][] pages = null)
        {
            levels[0] = surface;
            for (int i = 1; i < levels.Length; i++)
            {
                var last = levels[i - 1];
                levels[i] = last;
                if (last.Faces.Length < 3 * Worth) continue;
                // The browser uploads all three levels before the next piece.
                // A rejected level aliases its source and owns no page.
                foreach (int pass in reducer.Steps(last, Errors[i - 1], last.Faces.Length * .8f, pages?[i]))
                    yield return pass;
                levels[i] = reducer.Result;
                if (pages != null && levels[i] != last) pages[i] = levels[i].Corners;
            }
        }

        // Siblings are in Morton order. If all four cannot share a draw,
        // take the cut that joins more pairs along a common edge. Redirect
        // every descendant of a merged square straight to the final owner.
        static void Pair(int[] counts, int first, int step, int limit)
        {
            bool Fits(int a, int b) => counts[a] > 0 && counts[b] > 0 && counts[a] + counts[b] <= limit;
            void Join(int a, int b)
            {
                if (!Fits(a, b)) return;
                counts[a] += counts[b];
                for (int i = b; i < b + step; i++) counts[i] = -a - 1;
            }

            int east = first + step, north = east + step, last = north + step;
            int rows = (Fits(first, east) ? 1 : 0) + (Fits(north, last) ? 1 : 0);
            int columns = (Fits(first, north) ? 1 : 0) + (Fits(east, last) ? 1 : 0);
            if (columns > rows) { Join(first, north); Join(east, last); }
            else if (rows > 0) { Join(first, east); Join(north, last); }
        }

        // Cut a wide surface into squares. Pieces that hang together and fit
        // in a square stay whole, so that boards and stones are never cut.
        public static IEnumerable<Shape> Cut(Shape whole, Reducer reducer, DistrictCorner[][] pages = null)
        {
            foreach (var piece in CutSteps(whole, reducer, pages))
                if (piece != null) yield return piece;
        }

        // Null gives control back to the loading page while a wide
        // island is still being divided, before the first upload.
        public static IEnumerable<Shape> CutSteps(Shape whole, Reducer reducer, DistrictCorner[][] pages)
        {
            var corners = whole.Corners;
            var faces = whole.Faces;
            Vector3 low = whole.Extent.Min, high = whole.Extent.Max;
            float span = MathF.Max(high.X - low.X, high.Z - low.Z);
            int capacity = whole.CornerCount != 0 && corners[0].Material == 7 ? Ground : Full;
            int rank = 0;
            while (rank < Reducer.MaxRank && Side * (1 << rank) < span) rank++;
            if (rank == 0 || faces.Length < 3 * capacity) { yield return whole; yield break; }
            var owner = new int[faces.Length / 3];
            foreach (int _ in reducer.Squares(whole, low, MathF.Max(Side, span / (1 << rank)), rank, owner))
                yield return null;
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
                    if (!one) continue;
                    if (sum > 3 * capacity)
                    {
                        Pair(counts, at, four / 4, 3 * capacity);
                        continue;
                    }
                    for (int n = at; n < at + four; n++) counts[n] = -at - 1;
                    counts[at] = sum;
                }
            for (int t = 0; t < owner.Length; t++)
                if (counts[owner[t]] < 0) owner[t] = -counts[owner[t]] - 1;
            yield return null;
            var seam = new bool[whole.CornerCount];
            foreach (int _ in reducer.Seams(faces, owner, seam)) yield return null;
            var bins = new int[counts.Length][];
            for (int i = 0; i < bins.Length; i++) { if (counts[i] > 0) bins[i] = new int[counts[i]]; counts[i] = 0; }
            // Faces keep their order. Panels are read from pairs of them.
            for (int t = 0; t < owner.Length; t++)
            {
                if (t % 32768 == 0) yield return null;
                int square = owner[t], at = counts[square];
                var bin = bins[square];
                bin[at] = faces[3 * t];
                bin[at + 1] = faces[3 * t + 1];
                bin[at + 2] = faces[3 * t + 2];
                counts[square] = at + 3;
            }
            // A deferred model keeps its own corners. An early upload
            // consumes each piece before this iterator resumes.
            foreach (var bin in bins)
            {
                if (bin == null) continue;
                var piece = reducer.Pack(corners, bin, seam, page: pages?[0]);
                if (pages != null) pages[0] = piece.Corners;
                yield return piece;
            }
        }
    }
}

using System;
using System.Numerics;
using Labyrinth.Contracts;

namespace Labyrinth.Rendering
{
    // Which ways the eye might look out on the sea. High walls close a court
    // off, and water nobody can see need not be drawn. A way counts as closed
    // only where standing walls cover it without a gap, reach above the eye
    // and stand nearer than any water. All else counts as open: gates, trees,
    // hills and low walls hide nothing here.
    internal sealed class WaterSight
    {
        // Metres walls count from, metres walked before the sums are done
        // again, what may have crumbled off a wall's top, and off its ends.
        const float Reach = 60, Stride = .25f, Worn = 1.2f, Chipped = .05f;
        // How far from the eye the faces of a sector may lie outside it.
        const float Spare = .12f;
        const int All = (1 << SeaGrid.Parts) - 1;

        readonly Block[] walls;
        readonly Func<Point, bool> wet;
        readonly float[] from = new float[256], to = new float[256];
        Vector3 stood;
        bool begun;
        int open = All;

        public WaterSight(IIsland island) : this(Standing(island), Wet(Swell.For(island))) { }

        public WaterSight(Block[] walls, Func<Point, bool> wet) { this.walls = walls; this.wet = wet; }

        static Block[] Standing(IIsland island)
        {
            var fitted = island.FittedWalls();
            var all = new Block[fitted.Count];
            for (int i = 0; i < all.Length; i++) all[i] = fitted[i];
            return all;
        }

        // The wash runs up a little way above the sea at rest.
        static Func<Point, bool> Wet(Swell swell) => p => swell.At(p).Depth > -1.5f;

        // One bit for each part of the sea's grid that has to be drawn.
        public int Open(Vector3 eye)
        {
            if (begun && Vector3.DistanceSquared(eye, stood) <= Stride * Stride) return open;
            begun = true;
            stood = eye;
            return open = Survey(eye);
        }

        int Survey(Vector3 eye)
        {
            var at = new Point(eye.X, eye.Z);
            // The answer has to hold until the next survey, a stride away.
            float high = eye.Y + Stride + Worn;
            int count = 0;
            float far = 0;
            foreach (var wall in walls)
            {
                if (wall.Top < high || !wall.Contains(at, Reach) || wall.Contains(at, Stride + .1f)) continue;
                if (count + 2 > from.Length) return All;
                float x = wall.Center.X - at.X, z = wall.Center.Z - at.Z, middle = MathF.Atan2(x, z), low = 4, top = -4, most = 0;
                for (int i = 0; i < 4; i++)
                {
                    float cx = x + ((i & 1) == 0 ? -1 : 1) * (wall.Half.X - Chipped), cz = z + ((i & 2) == 0 ? -1 : 1) * (wall.Half.Z - Chipped);
                    float turn = Turn(MathF.Atan2(cx, cz) - middle), away = MathF.Sqrt(cx * cx + cz * cz);
                    // Seen from a stride to either side the corner lies elsewhere.
                    float shift = MathF.Asin(MathF.Min(1, Stride / away));
                    low = MathF.Min(low, turn + shift);
                    top = MathF.Max(top, turn - shift);
                    most = MathF.Max(most, away);
                }
                if (low >= top) continue;
                far = MathF.Max(far, most);
                low += middle;
                top += middle;
                // Angles run from 0 to a whole turn. Cut what lies across the start.
                if (low < 0) { low += 2 * MathF.PI; top += 2 * MathF.PI; }
                if (top > 2 * MathF.PI) { from[count] = 0; to[count++] = top - 2 * MathF.PI; top = 2 * MathF.PI; }
                from[count] = low;
                to[count++] = top;
            }
            if (count == 0) return All;
            Array.Sort(from, to, 0, count);
            int seen = 0;
            float closed = 0;
            for (int i = 0; i < count; i++)
            {
                if (from[i] > closed) seen |= Between(closed, from[i]);
                closed = MathF.Max(closed, to[i]);
            }
            if (closed < 2 * MathF.PI - 1e-5f) seen |= Between(closed, 2 * MathF.PI);
            if (seen == All) return All;
            // Water this side of the walls.
            float near = MathF.Max(12, far + Stride), step = SurveyGrid.Step;
            for (float z = -near; z <= near + step; z += step) for (float x = -near; x <= near + step; x += step)
                if (wet(new Point(at.X + x, at.Z + z))) return All;
            return seen & ~1;
        }

        static float Turn(float angle) => MathF.IEEERemainder(angle, 2 * MathF.PI);

        // The sectors that water between two bearings may be drawn by.
        static int Between(float a, float b)
        {
            const float sector = 2 * MathF.PI / SeaGrid.Sectors;
            int first = (int)MathF.Floor((a - Spare) / sector), last = (int)MathF.Floor((b + Spare) / sector), bits = 0;
            for (int i = first; i <= last && i < first + SeaGrid.Sectors; i++)
                bits |= 2 << (i % SeaGrid.Sectors + SeaGrid.Sectors) % SeaGrid.Sectors;
            return bits;
        }
    }
}

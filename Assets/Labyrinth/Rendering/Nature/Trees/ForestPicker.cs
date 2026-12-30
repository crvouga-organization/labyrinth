using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using V = System.Numerics.Vector3;
using V4 = System.Numerics.Vector4;

namespace Labyrinth.Rendering
{
    // Which trees to draw this frame and with how much care. Works on squares
    // of 32 metres first, then on single trees. Never allocates once warm.
    internal sealed class ForestPicker
    {
        const int Tile = 32;
        struct Square { public int From, To; public V Low, High; }
        struct Row { public int From, To; public float Low, High; }
        readonly Row[] rows;
        readonly Square[] squares;
        readonly int[] order;
        readonly V4[] where;                 // root and scale
        readonly V4[] turned;                // sine and cosine scaled by crown, unused, draw and butt
        readonly byte[] build;
        readonly float[] tall, wide;
        // Three levels for the eye. Then the nearest shadow map with the middle
        // and the far level, and the next map with the far level. Beyond Mid
        // the plates of the far sheet throw the shadows.
        public const int Lists = 6;
        const float Crisp = 30;              // metres from the eye that a shadow needs the middle level
        static readonly int[] LevelOf = { 0, 1, 2, 1, 2, 2 };
        public static int Map(int list) => list < 3 ? -1 : list < 5 ? 0 : 1;
        // Distant overlapping boughs can cast as a solid mass. In a palm
        // every frond is outlined against the sky, even on the second map.
        public static bool SolidShadow(Timber kind, int level) => level == 2 && kind != Timber.Palm;
        readonly float[] away;
        // Keep the comparison itself. Adapting an IComparer on every Sort
        // allocates a delegate per visible form and level on the CPU.
        readonly Comparison<int> nearest;
        int ByDistance(int a, int b) => away[a] != away[b] ? away[a].CompareTo(away[b]) : a - b;
        readonly List<int>[,] lists;
        public float[] Placed = new float[8 * 1024];
        public readonly struct Draw
        {
            public readonly int Build, Level, List, From, Count;
            public Draw(int build, int level, int list, int from, int count) { Build = build; Level = level; List = list; From = from; Count = count; }
        }
        public readonly List<Draw> Draws = new List<Draw>();
        public int Trees { get; private set; }

        public ForestPicker(Forest forest)
        {
            var woods = forest.Woods;
            int n = woods.Count;
            where = new V4[n]; turned = new V4[n]; build = new byte[n]; tall = new float[n]; wide = new float[n];
            order = new int[n]; away = new float[n]; nearest = ByDistance;
            var keys = new long[n];
            for (int i = 0; i < n; i++)
            {
                var t = woods[i]; var b = forest.Of(t);
                var fit = forest.Fitted(i, b);
                float a = t.Turn * (6.2831853f / 255);
                where[i] = new V4(t.At.X, forest.Heights[i], t.At.Z, fit.Size);
                turned[i] = new V4(MathF.Sin(a) * fit.Across, MathF.Cos(a) * fit.Across, 0, fit.Draw);
                build[i] = (byte)b.Index; tall[i] = b.Tall * fit.Size; wide[i] = b.Wide * fit.Size * fit.Across + .4f;
                order[i] = i;
                keys[i] = ((long)(MathF.Floor(t.At.Z / Tile) + 4096) << 40) + ((long)(MathF.Floor(t.At.X / Tile) + 4096) << 20);
            }
            Array.Sort(keys, order);
            var all = new List<Square>();
            var bands = new List<Row>();
            var row = new Row { Low = float.MaxValue, High = float.MinValue };
            for (int i = 0; i < n;)
            {
                int j = i; V low = new V(1e9f), high = new V(-1e9f);
                for (; j < n && keys[j] == keys[i]; j++)
                {
                    int t = order[j]; V p = new V(where[t].X, where[t].Y, where[t].Z);
                    low = V.Min(low, p - new V(wide[t], 1, wide[t])); high = V.Max(high, p + new V(wide[t], tall[t], wide[t]));
                }
                all.Add(new Square { From = i, To = j, Low = low, High = high });
                row.Low = MathF.Min(row.Low, low.Z);
                row.High = MathF.Max(row.High, high.Z);
                if (j == n || (keys[j] >> 40) != (keys[i] >> 40))
                {
                    row.To = all.Count;
                    bands.Add(row);
                    row = new Row { From = all.Count, Low = float.MaxValue, High = float.MinValue };
                }
                i = j;
            }
            rows = bands.ToArray();
            squares = all.ToArray();
            lists = new List<int>[Lists, TreeSpecies.Count];
            for (int l = 0; l < Lists; l++) for (int b = 0; b < TreeSpecies.Count; b++) lists[l, b] = new List<int>(64);
        }

        // Clip planes of a view, pointing inwards. Row vectors, as System.Numerics has them.
        public static void Planes(in System.Numerics.Matrix4x4 m, Span<V4> planes)
        {
            V4 x = new V4(m.M11, m.M21, m.M31, m.M41), y = new V4(m.M12, m.M22, m.M32, m.M42), w = new V4(m.M14, m.M24, m.M34, m.M44);
            planes[0] = w + x; planes[1] = w - x; planes[2] = w + y; planes[3] = w - y;
            for (int i = 0; i < 4; i++) planes[i] /= MathF.Sqrt(planes[i].X * planes[i].X + planes[i].Y * planes[i].Y + planes[i].Z * planes[i].Z);
        }

        // Sweep the four sides of the view towards the light. A side facing
        // the light still bounds the sweep. Where two sides face opposite
        // ways, their common edge sweeps out a new side parallel to the rays.
        // At most six sides: n facing and n * (4 - n) pairs.
        internal static int ShadowSides(ReadOnlySpan<V4> view, V toward, Span<V4> sides)
        {
            var ray = new V4(toward, 0);
            int count = 0;
            foreach (V4 p in view)
            {
                float a = V4.Dot(p, ray);
                if (a < 0) continue;
                sides[count++] = p;
                if (a == 0) continue;
                foreach (V4 q in view)
                {
                    float b = V4.Dot(q, ray);
                    if (b >= 0) continue;
                    V4 edge = q * a - p * b;
                    float length = MathF.Sqrt(edge.X * edge.X + edge.Y * edge.Y + edge.Z * edge.Z);
                    if (length > 1e-5f) sides[count++] = edge / length;
                }
            }
            return count;
        }

        // The part of a view between two depths, as the smallest ball around it,
        // which is how the engine fits a shadow map.
        public static float Ball(V eye, V ahead, float slope, float near, float far, out V centre)
        {
            // slope: tangent of the angle between the axis and a corner of the view.
            float t = slope * slope, at = MathF.Min(far, (near + far) * .5f * (1 + t));
            centre = eye + ahead * at;
            return MathF.Sqrt((far - at) * (far - at) + far * far * t);
        }

        // All that can throw a shadow into a ball: a square shaft to the light.
        public static void Shaft(V centre, float radius, V toward, Span<V4> planes)
        {
            V right = V.Normalize(V.Cross(MathF.Abs(toward.Y) > .9f ? V.UnitZ : V.UnitY, toward)), up = V.Cross(toward, right);
            planes[0] = new V4(right, radius - V.Dot(right, centre)); planes[1] = new V4(-right, radius + V.Dot(right, centre));
            planes[2] = new V4(up, radius - V.Dot(up, centre)); planes[3] = new V4(-up, radius + V.Dot(up, centre));
        }

        // The corner furthest into each half-space. Shared with blades
        // and loose plants so the six planes cross the engine boundary
        // once per camera, even when thousands of plants are in range.
        internal static bool Meets(ReadOnlySpan<V4> planes, V low, V high)
        {
            foreach (V4 p in planes)
                if ((p.X > 0 ? high.X : low.X) * p.X + (p.Y > 0 ? high.Y : low.Y) * p.Y + (p.Z > 0 ? high.Z : low.Z) * p.Z + p.W < 0) return false;
            return true;
        }

        // Three metres for loose tips, bias and the shadow filter. A moving
        // crown adds its wind allowance. Buildings can start casting a little
        // early to avoid changing renderer state at every small camera sway.
        internal static bool Shades(ReadOnlySpan<V4> sides, V low, V high, float extra)
        {
            var room = new V(3 + extra);
            return Meets(sides, low - room, high + room);
        }

        // The squares are ordered by root, but their crowns can cross the
        // row boundaries. Keep an unbroken run between the outermost rows
        // in reach, even when two neighbours overlap or a row is empty.
        ReadOnlySpan<Square> Strip(float z, float reach)
        {
            int first = 0, last = rows.Length - 1;
            while (first <= last && z - rows[first].High > reach) first++;
            while (last >= first && rows[last].Low - z > reach) last--;
            if (last < first) return default;
            int start = rows[first].From;
            return squares.AsSpan(start, rows[last].To - start);
        }

        public void Begin()
        {
            foreach (var l in lists) l.Clear();
            Draws.Clear(); Trees = 0;
        }

        public void See(V eye, ReadOnlySpan<V4> planes)
        {
            foreach (var s in Strip(eye.Z, Forest.Far))
            {
                V near = V.Clamp(eye, s.Low, s.High);
                if ((near - eye).LengthSquared() > Forest.Far * Forest.Far || !Meets(planes, s.Low, s.High)) continue;
                for (int k = s.From; k < s.To; k++)
                {
                    int i = order[k];
                    V root = new V(where[i].X, where[i].Y, where[i].Z);
                    float away = this.away[i] = V.Distance(root, eye);
                    if (away >= Forest.Far || !Meets(planes, root - new V(wide[i], 1, wide[i]), root + new V(wide[i], tall[i], wide[i]))) continue;
                    if (away < Forest.Close) lists[0, build[i]].Add(i);
                    if (away < Forest.Mid && away > Forest.Close * (1 - Forest.Blend)) lists[1, build[i]].Add(i);
                    if (away > Forest.Mid * (1 - Forest.Blend)) lists[2, build[i]].Add(i);
                    Trees++;
                }
            }
        }

        // Trees that can shade a ball of the world, which is what one shadow
        // map covers. A tree too far towards a low sun throws its shadow short.
        public void Cast(int map, V centre, float radius, V toward, V eye,
            ReadOnlySpan<V4> sides = default, float speed = 0)
        {
            Shaft(centre, radius, toward, planes);
            // Blown in LabyrinthTrees: the largest horizontal lean is
            // .0045 * height² * .0011 * speed² * length(1.97, .3).
            float bend = .00001f * speed * speed;
            float flat = MathF.Sqrt(toward.X * toward.X + toward.Z * toward.Z), x = toward.X / MathF.Max(1e-4f, flat), z = toward.Z / MathF.Max(1e-4f, flat);
            float steep = toward.Y / MathF.Max(1e-4f, flat), floor = eye.Y - 3;
            foreach (var s in Strip(centre.Z, radius))
                if (s.Low.X < centre.X + radius && s.High.X > centre.X - radius && s.Low.Z < centre.Z + radius && s.High.Z > centre.Z - radius)
                    floor = MathF.Min(floor, s.Low.Y);
            foreach (var s in Strip(eye.Z, Forest.Mid))
            {
                V near = V.Clamp(eye, s.Low, s.High);
                if ((near - eye).LengthSquared() > Forest.Mid * Forest.Mid || !Meets(planes, s.Low, s.High)) continue;
                for (int k = s.From; k < s.To; k++)
                {
                    int i = order[k];
                    V root = new V(where[i].X, where[i].Y, where[i].Z);
                    float gone = V.Distance(root, eye);
                    if (gone >= Forest.Mid) continue;
                    float along = (root.X - centre.X) * x + (root.Z - centre.Z) * z;
                    if (along < -radius - wide[i] || (along - radius - wide[i]) * steep > root.Y + tall[i] - floor) continue;
                    V low = root - new V(wide[i], 1, wide[i]), high = root + new V(wide[i], tall[i], wide[i]);
                    if (!Meets(planes, low, high)) continue;
                    if (Shades(sides, low, high, bend * tall[i] * tall[i]))
                        lists[map == 1 ? 5 : gone < Crisp ? 3 : 4, build[i]].Add(i);
                }
            }
        }
        readonly V4[] planes = new V4[4];

        // One run of placements, a draw for each build and level in use.
        public int End()
        {
            int n = 0;
            for (int l = 0; l < Lists; l++)
                for (int b = 0; b < TreeSpecies.Count; b++)
                {
                    var list = lists[l, b];
                    if (list.Count == 0) continue;
                    // What stands in front hides the rest.
                    if (l < 3) list.Sort(nearest);
                    Draws.Add(new Draw(b, LevelOf[l], l, n, list.Count));
                    if (Placed.Length < 8 * (n + list.Count)) Array.Resize(ref Placed, Math.Max(2 * Placed.Length, 8 * (n + list.Count)));
                    foreach (int i in list)
                    {
                        int at = 8 * n++;
                        Placed[at] = where[i].X; Placed[at + 1] = where[i].Y; Placed[at + 2] = where[i].Z; Placed[at + 3] = where[i].W;
                        Placed[at + 4] = turned[i].X; Placed[at + 5] = turned[i].Y; Placed[at + 6] = l < 3 ? l : -1; Placed[at + 7] = turned[i].W;
                    }
                }
            return n;
        }
    }
}

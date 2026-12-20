using System.Collections.Generic;
using Labyrinth.Contracts;
using V = System.Numerics.Vector3;
using static System.MathF;

namespace Labyrinth.Art
{
    internal struct Binding
    {
        internal V At, Normal, Pivot;
        internal int Joint, Other, Color, Material;
        internal float Weight;
    }

    // Elliptical cross section with independent pigments above and below the flank.
    internal readonly struct Section
    {
        internal readonly int Joint, Other, Back, Belly;
        internal readonly V Center, Side, Up, Pivot;
        internal readonly float Weight;

        internal Section(int joint, V center, V side, V up, int back, int belly = -1,
                         int other = 0, V pivot = default, float weight = 0)
        {
            Joint = joint; Center = center; Side = side; Up = up;
            Back = back; Belly = belly < 0 ? back : belly;
            Other = other; Pivot = pivot; Weight = weight;
        }
    }

    internal sealed class AnimalForm
    {
        // A distant coat can share one normal across the thin edge
        // of an ear or hoof. The triangles and their joints stay put.
        readonly bool smooth;

        internal AnimalForm(bool smooth = false) { this.smooth = smooth; }

        readonly List<Binding> points = new List<Binding>();
        readonly List<int> faces = new List<int>();

        internal int Count => points.Count;
        internal Binding[] Bindings() => points.ToArray();
        internal int[] Indices() => faces.ToArray();

        int Add(Section s, V p, int color, int material)
        {
            points.Add(new Binding
            {
                At = p, Color = color, Material = material, Joint = s.Joint,
                Other = s.Other, Weight = s.Weight, Pivot = s.Pivot
            });
            return points.Count - 1;
        }

        void Contribute(int i, V normal)
        {
            Binding v = points[i];
            v.Normal += normal;
            points[i] = v;
        }

        void Face(int a, int b, int c, bool reverse)
        {
            if (reverse) (b, c) = (c, b);
            V n = V.Cross(points[b].At - points[a].At, points[c].At - points[a].At);
            if (n.LengthSquared() < 1e-22f) return;
            faces.Add(a); faces.Add(b); faces.Add(c);
            n = V.Normalize(n);
            Contribute(a, n); Contribute(b, n); Contribute(c, n);
        }

        // A change in bone weights is not a crease. Keep the smooth pelt
        // shared over the ribs, tails and legs. Split sharp rims only.
        void Crease(int firstFace)
        {
            for (int i = firstFace; i < faces.Count; i += 3)
            {
                Binding a = points[faces[i]], b = points[faces[i + 1]], c = points[faces[i + 2]];
                V normal = V.Normalize(V.Cross(b.At - a.At, c.At - a.At));
                for (int j = i; j < i + 3; j++)
                {
                    Binding v = points[faces[j]];
                    if (V.Dot(normal, v.Normal) > .115f) continue;
                    v.Normal = normal;
                    faces[j] = points.Count;
                    points.Add(v);
                }
            }
        }

        // Consecutive sections share a ring of vertices. Closing the ends with
        // single points keeps the tips of ears, beaks and feathers sharp.
        internal void Loft(int count, int material, V start, V end, params Section[] sections)
        {
            Section first = sections[0], last = sections[sections.Length - 1];
            bool reverse = V.Dot(end - start, V.Cross(first.Side, first.Up)) < 0;
            int root = Add(first, start, first.Belly, material);
            foreach (Section s in sections)
            {
                for (int i = 0; i < count; i++)
                {
                    float angle = 2 * PI * i / count;
                    float h = Sin(angle);
                    V p = s.Center + s.Side * Cos(angle) + s.Up * h;
                    int pigment = h < -.18f ? s.Belly : s.Back;
                    Add(s, p, pigment, material);
                }
            }
            int tip = Add(last, end, last.Back, material);
            Join(root, tip, count, reverse);
        }

        void Join(int root, int tip, int count, bool reverse)
        {
            int firstFace = faces.Count;
            for (int j = 0; j < count; j++)
            {
                int k = (j + 1) % count;
                Face(root, root + 1 + k, root + 1 + j, reverse);
                int row = root + 1;
                while (row + count < tip)
                {
                    int a = row + j, b = row + k;
                    Face(a, b, b + count, reverse);
                    Face(a, b + count, a + count, reverse);
                    row += count;
                }
                Face(row + j, row + k, tip, reverse);
            }
            for (int i = root; i <= tip; i++)
            {
                Binding v = points[i];
                v.Normal = V.Normalize(v.Normal);
                points[i] = v;
            }
            if (!smooth) Crease(firstFace);
        }

        // Exchange a four by two patch of the rib cage for a limb.
        // The twelve perimeter vertices keep the same indices and bone
        // weights on both sides of the join, even with a raised front leg.
        internal void Graft(int center, int stride, int material, V tip, params Section[] rings)
        {
            const int hock = 4;
            int origin = center - 2 * stride - 1;
            bool Inside(int i) => i >= origin && i <= origin + 4 * stride + 2 && (i - origin) % stride <= 2;
            int keep = 0;
            for (int i = 0; i < faces.Count; i += 3)
            {
                if (Inside(faces[i]) && Inside(faces[i + 1]) && Inside(faces[i + 2])) continue;
                if (keep != i)
                {
                    faces[keep] = faces[i];
                    faces[keep + 1] = faces[i + 1];
                    faces[keep + 2] = faces[i + 2];
                }
                keep += 3;
            }
            if (faces.Count - keep != 48) throw new System.InvalidOperationException("Incomplete leg opening");
            faces.RemoveRange(keep, faces.Count - keep);
            int edge = center + 2 * stride, back = center - 2 * stride;
            int[] rim =
            {
                center + 1, center + stride + 1, edge + 1, edge, edge - 1, center + stride - 1,
                center - 1, center - stride - 1, back - 1, back, back + 1, center - stride + 1
            };
            int[] top = (int[])rim.Clone(), bottom = new int[rim.Length];
            int start = points.Count;
            for (int row = 0; row < rings.Length; ++row)
            {
                var s = rings[row];
                for (int i = 0; i < rim.Length; ++i)
                {
                    float angle = 2 * PI * i / rim.Length;
                    V p = s.Center + s.Side * Cos(angle) + s.Up * Sin(angle);
                    V edgePoint = points[rim[i]].At;
                    if (row < 2) p = V.Lerp(edgePoint, p, row == 0 ? .354f : .736f);
                    // Space the leg sections evenly down to the hock. The
                    // outside of the opening rises above the underbelly.
                    if (row < hock)
                        p.Y = edgePoint.Y + (rings[hock].Center.Y - edgePoint.Y) * ((row + 1f) / (hock + 1));
                    // Reuse the three interior vertices for the new skin.
                    int at = Add(s, p, s.Back, material);
                    if (row == 0 && i < 3)
                    {
                        int reuse = center + (i - 1) * stride;
                        points[reuse] = points[at];
                        points.RemoveAt(at);
                        at = reuse;
                    }
                    bottom[i] = at;
                }
                for (int i = 0; i < rim.Length; ++i)
                {
                    int j = (i + 1) % rim.Length;
                    Face(top[i], top[j], bottom[j], false);
                    Face(top[i], bottom[j], bottom[i], false);
                }
                (top, bottom) = (bottom, top);
            }
            var last = rings[rings.Length - 1];
            int end = Add(last, tip, last.Back, material);
            for (int i = 0; i < rim.Length; ++i) Face(top[i], top[(i + 1) % rim.Length], end, false);
            void Smooth(int i)
            {
                var point = points[i];
                point.Normal = V.Normalize(point.Normal);
                points[i] = point;
            }
            for (int i = 0; i < rim.Length; ++i) Smooth(rim[i]);
            for (int i = -1; i <= 1; ++i) Smooth(center + i * stride);
            for (int i = start; i <= end; ++i) Smooth(i);
        }

        internal void Coat(int joint, int material, int rows, int sides, V rump, V chest,
                           int patch, int wool, System.Func<float, float, (V point, int color)> surface)
        {
            Section binding = new Section(joint, V.Zero, V.UnitX, V.UnitY, wool);
            int first = Add(binding, rump, patch, material);
            for (int i = 1; i <= rows; i++)
            for (int j = 0; j < sides; j++)
            {
                var tuft = surface((float)i / (rows + 1), 2 * PI * j / sides);
                Add(binding, tuft.point, tuft.color, material);
            }
            int last = Add(binding, chest, wool, material);
            Join(first, last, sides, false);
        }

        internal void Oval(int joint, V p, V radius, int color, int material = 0, int count = 7)
        {
            V u = V.UnitX * radius.X, v = V.UnitY * radius.Y, w = V.UnitZ * radius.Z;
            Loft(count, material, p - w, p + w,
                new Section(joint, p - w * .67f, u * .736f, v * .736f, color),
                new Section(joint, p, u, v, color),
                new Section(joint, p + w * .67f, u * .736f, v * .736f, color));
        }

        internal void Reed(int joint, V a, V b, float r, float t, int color, int material = 0, int count = 6)
        {
            V axis = V.Normalize(b - a);
            V x = V.Normalize(V.Cross(Abs(axis.Y) > .91f ? V.UnitX : V.UnitY, axis));
            V y = V.Cross(axis, x);
            Loft(count, material, a, b,
                new Section(joint, V.Lerp(a, b, .06f), x * r, y * r, color),
                new Section(joint, V.Lerp(a, b, .94f), x * t, y * t, color));
        }
    }
}

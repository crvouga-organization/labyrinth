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
        readonly List<Binding> points = new List<Binding>();
        readonly List<int> faces = new List<int>();
        readonly List<int> bends = new List<int>();

        internal Binding[] Bindings() => points.ToArray();
        internal int[] Indices() => faces.ToArray();
        internal int[] Bends() => bends.ToArray();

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

        // Break the normal across sharp rims. Only triangles spanning a joint
        // need their geometric normals updated as the joint closes.
        void Crease(int firstFace)
        {
            for (int i = firstFace; i < faces.Count; i += 3)
            {
                Binding a = points[faces[i]], b = points[faces[i + 1]], c = points[faces[i + 2]];
                V normal = V.Normalize(V.Cross(b.At - a.At, c.At - a.At));
                bool bendsHere = a.Weight != b.Weight || b.Weight != c.Weight;
                if (bendsHere) bends.Add(i);
                for (int j = i; j < i + 3; j++)
                {
                    Binding v = points[faces[j]];
                    if (!bendsHere && V.Dot(normal, v.Normal) > .115f) continue;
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
            Crease(firstFace);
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

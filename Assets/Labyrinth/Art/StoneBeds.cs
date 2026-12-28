using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // The soil visible between broken flags is part of the occupied
        // ground mesh. Colour it before the workshop releases that mesh.
        // An intersection takes the stronger trace exactly once.
        partial void SetStoneGrid(GroundGrid grid, ref IEnumerable<Chunk> steps)
        {
            var atlas = ((ILayeredIsland)island).Atlas;
            if (atlas.Ruins == null) return;
            stoneGrid = grid;
            steps = grid.RoadSteps(atlas, island.Frame);
        }

        internal readonly partial struct GroundGrid
        {
            // A water cut can cross a single paving stone. Trim the actual
            // bed triangles to the face, then close only the exposed rim.
            // Interior edges remain continuous across changes in pitch.
            internal void CutLining(Workshop shop, Point center, float half, float rise, int joint, int face)
            {
                float x0 = center.X - half, x1 = center.X + half;
                float z0 = center.Z - half, z1 = center.Z + half;
                int west = Cell(x, x0), east = Cell(x, x1), south = Cell(z, z0), north = Cell(z, z1);
                V lift = Y * rise;
                // A triangle clipped by four half-planes has at most seven corners.
                System.Span<V> p = stackalloc V[7], q = stackalloc V[7];
                for (int row = south; row <= north; ++row)
                for (int col = west; col <= east; ++col)
                {
                    int cell = row * x.Length + col;
                    var faces = Within(cell, x0, x1, z0, z1);
                    while (faces.Next(out int k))
                    {
                        for (int i = 0; i < 3; ++i)
                        {
                            ref readonly var v = ref ground.Vertices[ground.Indices[k + i]];
                            p[i] = new V(v.X, v.Y, v.Z);
                        }
                        int n = Clip(p, q, 3, X, x0);
                        n = Clip(q, p, n, -X, -x1);
                        n = Clip(p, q, n, Z, z0);
                        n = Clip(q, p, n, -Z, -z1);
                        if (n < 3) continue;
                        for (int i = 1; i < n - 1; ++i)
                            shop.Tri(p[0] + lift, p[i] + lift, p[i + 1] + lift, Y, face);
                        for (int i = 0; i < n; ++i)
                        {
                            V a = p[i], b = p[(i + 1) % n];
                            V normal;
                            if (a.X == b.X && (a.X == x0 || a.X == x1)) normal = a.X == x0 ? -X : X;
                            else if (a.Z == b.Z && (a.Z == z0 || a.Z == z1)) normal = a.Z == z0 ? -Z : Z;
                            else continue;
                            shop.Panel(a, b, b + lift, a + lift, normal, joint, Matte, face);
                        }
                    }
                }

                static int Clip(System.Span<V> from, System.Span<V> to, int n, V axis, float plane)
                {
                    if (n < 3) return 0;
                    int count = 0;
                    V a = from[n - 1];
                    float d = V.Dot(a, axis) - plane;
                    for (int i = 0; i < n; ++i)
                    {
                        V b = from[i];
                        float e = V.Dot(b, axis) - plane;
                        if (d < 0 && e > 0 || d > 0 && e < 0)
                        {
                            V edge = a + (b - a) * (d / (d - e));
                            if (axis.X != 0) edge.X = plane * axis.X;
                            else edge.Z = plane * axis.Z;
                            to[count++] = edge;
                        }
                        if (e >= 0) to[count++] = b;
                        a = b;
                        d = e;
                    }
                    return count;
                }
            }

            // A paving stone can bridge a sharp dip even when all its
            // corners touch the soil. In barycentric coordinates of the
            // proposed face, clip each ground edge to that face. Clearance
            // is linear along each clipped edge, so both extrema occur
            // at the ends. The three proposed corners are already seated.
            internal bool Bears(V a, V b, V c, float burial = .018f)
            {
                V ab = b - a, ac = c - a;
                float area = ab.X * ac.Z - ab.Z * ac.X;
                if (Abs(area) < .00001f) return false;
                float x0 = Min(a.X, Min(b.X, c.X)), x1 = Max(a.X, Max(b.X, c.X));
                float z0 = Min(a.Z, Min(b.Z, c.Z)), z1 = Max(a.Z, Max(b.Z, c.Z));
                int west = Cell(x, x0), east = Cell(x, x1), south = Cell(z, z0), north = Cell(z, z1);
                V Local(Vertex p)
                {
                    float dx = p.X - a.X, dz = p.Z - a.Z;
                    float s = (dx * ac.Z - dz * ac.X) / area;
                    float t = (dz * ab.X - dx * ab.Z) / area;
                    return new V(s, t, a.Y + s * ab.Y + t * ac.Y - p.Y);
                }
                static bool Clip(float from, float to, ref float lo, ref float hi)
                {
                    if (from < 0 && to < 0) return false;
                    if (from < 0) lo = Max(lo, from / (from - to));
                    if (to < 0) hi = Min(hi, from / (from - to));
                    return lo <= hi;
                }
                bool Seated(V p, V q)
                {
                    float lo = 0, hi = 1;
                    if (!Clip(p.X, q.X, ref lo, ref hi) || !Clip(p.Y, q.Y, ref lo, ref hi) ||
                        !Clip(1 - p.X - p.Y, 1 - q.X - q.Y, ref lo, ref hi)) return true;
                    float first = p.Z + (q.Z - p.Z) * lo, last = p.Z + (q.Z - p.Z) * hi;
                    return Max(first, last) < .044f && Min(first, last) > -burial;
                }
                for (int j = south; j <= north; ++j)
                for (int i = west; i <= east; ++i)
                {
                    if (i < 1 || i + 2 >= x.Length || j < 1 || j + 2 >= z.Length) return false;
                    int cell = j * x.Length + i;
                    var faces = Within(cell, x0, x1, z0, z1);
                    while (faces.Next(out int k))
                    {
                        ref readonly var l = ref ground.Vertices[ground.Indices[k]];
                        ref readonly var m = ref ground.Vertices[ground.Indices[k + 1]];
                        ref readonly var n = ref ground.Vertices[ground.Indices[k + 2]];
                        if (Max(l.X, Max(m.X, n.X)) < x0 || Min(l.X, Min(m.X, n.X)) > x1 ||
                            Max(l.Z, Max(m.Z, n.Z)) < z0 || Min(l.Z, Min(m.Z, n.Z)) > z1) continue;
                        V p = Local(l), q = Local(m), r = Local(n);
                        if (!Seated(p, q) || !Seated(q, r) || !Seated(r, p)) return false;
                    }
                }
                return true;
            }

            internal IEnumerable<Chunk> RoadSteps(IslandAtlas atlas, Geography frame)
            {
                var weight = new byte[ground.Vertices.Length];
                // The same fitted corner belongs to several triangles, often
                // in neighbouring cells. Project it onto each road just once.
                var seen = new byte[weight.Length];
                int road = 0, visited = 0;
                foreach (var s in atlas.Ruins.Sites)
                {
                    if (s.Kind is not (Feature.Road or Feature.Causeway or Feature.Stair)) continue;
                    if (++road > byte.MaxValue)
                    {
                        System.Array.Clear(seen, 0, seen.Length);
                        road = 1;
                    }
                    Point center = frame.ToWorld(s.At);
                    Point d = (frame.North.Right * s.Direction.X + frame.North * s.Direction.Z).Unit;
                    float width = s.Kind == Feature.Road ? 1.6f : 2.25f;
                    float retention = s.Height / atlas.Ancients.Sites[s.Parent - 1].Height;
                    float rx = Abs(d.X) * s.Radius + width, rz = Abs(d.Z) * s.Radius + width;
                    int west = Cell(x, center.X - rx), east = Cell(x, center.X + rx);
                    int south = Cell(z, center.Z - rz), north = Cell(z, center.Z + rz);
                    for (int j = south; j <= north; ++j)
                    for (int i = west; i <= east; ++i)
                    {
                        if (i < 1 || i + 2 >= x.Length || j < 1 || j + 2 >= z.Length) continue;
                        int cell = j * x.Length + i;
                        int first = cells[cell], end = cells[cell + 1];
                        // A long crossing can cover an entire fitted bank.
                        // Keep all its visits under the same road number.
                        if (first == end) continue;
                        Press(first, end, weight, seen, (byte)road, center, d, s.Radius, width, retention);
                        visited += end - first;
                        if (visited >= 65536)
                        {
                            visited = 0;
                            yield return null;
                        }
                    }
                }
                for (int start = 0; start < weight.Length; start += 32768)
                {
                    yield return null;
                    PaintBed(atlas, frame, weight, start, System.Math.Min(weight.Length,start+32768));
                }
            }

            void Press(int first, int end, byte[] weight, byte[] seen, byte road, Point center,
                       Point d, float radius, float width, float retention)
            {
                for (int k = first; k < end; ++k)
                {
                    int v = ground.Indices[k];
                    if (seen[v] == road) continue;
                    seen[v] = road;
                    ref readonly var corner = ref ground.Vertices[v];
                    Point delta = new Point(corner.X, corner.Z) - center;
                    delta -= d * Rules.Clamp(delta.Dot(d), -radius, radius);
                    float density = Rules.Ease(1.63f * (1 - delta.Length / width));
                    float exposed = density * (.59f + .41f * retention);
                    weight[v] = (byte)Max(weight[v], Byte(255 * exposed));
                }
            }

            void PaintBed(IslandAtlas atlas, Geography frame, byte[] weight, int start, int end)
            {
                for (int i = start; i < end; ++i)
                {
                    if (weight[i] == 0) continue;
                    ref var v = ref ground.Vertices[i];
                    Point p = new Point(v.X, v.Z);
                    int cell = SurveyGrid.Index(frame.ToGeographic(p));
                    RuinCell ruin = atlas.Ruins[cell];
                    int soil = Byte(v.R * 255) << 16 | Byte(v.G * 255) << 8 | Byte(v.B * 255);
                    int track = Mix(0x99734d, 0x525044, ruin.Damp / 255f);
                    int grit = Mix(track, QuarryStone(atlas.Land[cell].Rock), .34f * ruin.Road / 255f);
                    int tint = Mix(soil, grit, weight[i] / 255f);
                    v = new Vertex(At(p, v.Y), new V(v.NX, v.NY, v.NZ), tint, (int)v.Material);
                }
            }
        }
    }
}

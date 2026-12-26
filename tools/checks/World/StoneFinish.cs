using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using Labyrinth.Simulation;
using Labyrinth.World;
using static Labyrinth.Checks.Program;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        static void CheckStoneFinish(SurveyedIsland island, Chunk fixedWork)
        {
            var test = new StoneFinish(island, fixedWork);
            var w = island.Works;
            test.Passage(w.Entrance, GateSize.Outer, Mechanics.EntranceTravel);
            test.Passage(w.Lock, GateSize.Grille, Mechanics.LockTravel);
            test.Passage(w.Shortcut, GateSize.Grille, Mechanics.LockTravel);
            test.Passage(w.Sluice, GateSize.Sluice, Mechanics.SluiceTravel);
            test.Light(w.Sluice);
            foreach (int face in new[] { -1, 1 })
            {
                test.Transfer(w.Lock, w.Pan, face);
                test.Transfer(w.Shortcut, w.Lock.Center, face);
            }
            test.Corners();
            test.Obstructions();
            test.Bearings();
            test.Headers();
            test.Piers();
            test.Fracture();

            // A slight lean once turned whole upper courses into plaster.
            // A strong gradient at a wet sill could select window glass.
            // Run the same projection and finish selection as the mount.
            Finish(fixedWork);
            var atlas = island.Atlas;
            var soaked = atlas.Ruins.Cells.ToArray();
            for (int i = 0; i < soaked.Length; ++i) soaked[i].Damp = byte.MaxValue;
            var trial = new StoneTrial(island, new LayerMap<RuinCell>(soaked, atlas.Ruins.Sites.ToArray()));
            Finish(StoneMesh(trial, out _));

            void Finish(Chunk stone)
            {
                foreach (var part in District.VisibleSections(stone))
                {
                    var finish = DistrictPanels.Fit(part);
                    for (int i = 0; i < finish.Length; ++i)
                    {
                        int kind = finish[i] & 60;
                        if (kind is not (DistrictPanels.Plaster or DistrictPanels.Pane or DistrictPanels.Drum)) continue;
                        var v = part.Vertices[i];
                        throw new InvalidOperationException($"Harbour finish {kind} on {island.Seed} at {v.X}, {v.Y}, {v.Z}");
                    }
                }
            }
        }

        // A transverse wall can cover the centre of a short return. In
        // that case test the exposed strip instead of requiring a buried
        // vertex. A taller wall cannot substitute for the missing cap.
        static bool CheckReturnCrest(SurveyedIsland island, Chunk mesh, Block wall)
        {
            var gate = island.Works.Sluice;
            Point n = gate.Outward, u = n.Right, delta = wall.Center - gate.Center;
            if (delta.Dot(u) < 0) u = -u;
            float half = Abs(wall.Half.Dot(u)), radius = Abs(wall.Half.Dot(n));
            if (half >= Stonework.Bay / 2 || Abs(delta.Dot(n)) > .001f ||
                Abs(radius - Stonework.Thickness / 2) > .001f ||
                Abs(delta.Dot(u) + half - Stonework.Bay / 2 - radius) > .001f ||
                delta.Dot(u) - half <= gate.HalfWidth + .001f) return false;
            Point start = wall.Center - u * half;
            float exposed = half * 2;
            foreach (var other in island.FinishedWalls)
            {
                if (other.Top <= wall.Top + .001f || !other.Contains(wall.Center)) continue;
                Point offset = other.Center - start;
                if (Abs(offset.Dot(n)) + radius > Abs(other.Half.Dot(n)) + .001f ||
                    !other.Contains(wall.Center + u * half, .001f)) continue;
                exposed = Min(exposed, offset.Dot(u) - Abs(other.Half.Dot(u)));
            }
            if (exposed > half) return false;
            Require(exposed > .001f, "Completely buried return at the light");
            var faces = new List<(Point a, Point b, Point c)>();
            Vertex Corner(int i) => mesh.Vertices[mesh.Indices[i]];
            bool Top(Vertex v) => v.NY > .999f && Abs(v.Y - wall.Top) < .001f;
            Point At(Vertex v) => new Point(v.X, v.Z);
            for (int i = 0; i < mesh.Indices.Length; i += 3)
            {
                if (!Top(Corner(i)) || !Top(Corner(i + 1)) || !Top(Corner(i + 2))) continue;
                faces.Add((At(Corner(i)), At(Corner(i + 1)), At(Corner(i + 2))));
            }
            Point center = start + u * (exposed * .5f);
            bool Cap(Point p)
            {
                float Side(Point a, Point b) => (b - a).Right.Dot(p - a);
                return faces.Any(t => Side(t.a, t.b) >= -.00001f &&
                                      Side(t.b, t.c) >= -.00001f && Side(t.c, t.a) >= -.00001f);
            }
            Point left = center + n * (radius * .41f), right = center - n * (radius * .41f);
            Require(Cap(left) && Cap(right), "Missing exposed top of partly buried sluice return");
            int removed = faces.RemoveAll(t =>
            {
                Point at = (t.a + t.b + t.c) * (1f / 3);
                return wall.Contains(at) && (at - start).Dot(u) < exposed;
            });
            Require(removed > 0 && !Cap(left) && !Cap(right), "Absent return crest passed the fit check");
            return true;
        }

        sealed class StoneFinish
        {
            readonly SurveyedIsland island;
            readonly Chunk mesh;
            readonly Dictionary<(int, int), List<int>> sides = new();
            static readonly int[] Both = { -1, 1 };

            const float Span = .56f;
            static int Bin(float x) => (int)Floor(x / 3);
            static Point At(Vertex v) => new Point(v.X, v.Z);
            static V Pos(Vertex v) => new V(v.X, v.Y, v.Z);
            Vertex Get(int k) => mesh.Vertices[mesh.Indices[k]];

            public StoneFinish(SurveyedIsland island, Chunk mesh)
            {
                this.island = island;
                this.mesh = mesh;
                for (int k = 0; k < mesh.Indices.Length; k += 3)
                {
                    V a = Pos(Get(k)), b = Pos(Get(k + 1)), c = Pos(Get(k + 2));
                    V l = V.Min(a, V.Min(b, c)), h = V.Max(a, V.Max(b, c));
                    // Index a short inward ray starting at the contact plane.
                    for (int z = Bin(l.Z - Span); z <= Bin(h.Z + Span); ++z)
                    for (int x = Bin(l.X - Span); x <= Bin(h.X + Span); ++x)
                    {
                        if (!sides.TryGetValue((x, z), out var list)) sides.Add((x, z), list = new List<int>());
                        list.Add(k);
                    }
                }
            }

            // The first surface looking inward must be the only skin.
            // Count a hit on a shared triangle edge just once.
            float Setback(Point p, float y, Point n, out float material, float limit = .4f, bool passage = false)
            {
                float hit = float.NaN;
                material = -1;
                Point u = n.Right;
                if (sides.TryGetValue((Bin(p.X), Bin(p.Z)), out var list))
                foreach (int k in list)
                {
                    var a = Get(k);
                    if (a.NX * n.X + a.NZ * n.Z < .0001f) continue;
                    var b = Get(k + 1);
                    var c = Get(k + 2);
                    Point d = At(b) - At(a), e = At(c) - At(a), q = p - At(a);
                    float dy = b.Y - a.Y, ey = c.Y - a.Y, qy = y - a.Y;
                    float area = d.Dot(u) * ey - e.Dot(u) * dy;
                    if (Abs(area) < .0000001f) continue;
                    float x = (q.Dot(u) * ey - e.Dot(u) * qy) / area;
                    float z = (d.Dot(u) * qy - q.Dot(u) * dy) / area;
                    if (Min(x, z) < -.00001f || x + z > 1.00001f) continue;
                    float depth = (q - d * x - e * z).Dot(n);
                    if (depth < -.001f || depth > limit) continue;
                    if (!float.IsNaN(hit) && Abs(hit - depth) > .001f)
                        throw new InvalidOperationException($"Double face on {island.Seed} at {p}, {y}, {hit} and {depth} m");
                    hit = depth;
                    material = a.Material;
                }
                if (passage)
                {
                    Require(float.IsNaN(hit), $"Blocked opening on {island.Seed} at {p}, {y}, depth {hit} m");
                    return hit;
                }
                if (float.IsNaN(hit)) throw new InvalidOperationException($"Open face on {island.Seed} at {p}, {y}");
                return hit;
            }

            public void Passage(Portal gate, GateSize size, float travel)
            {
                Point normal = gate.Outward, across = normal.Right;
                V half = new V(gate.HalfWidth, (size.Height + travel) / 2, size.HalfDepth) - new V(.0001f);
                V Local(Vertex v)
                {
                    Point p = At(v) - gate.Center;
                    return new V(p.Dot(across), v.Y - gate.Base - half.Y, p.Dot(normal));
                }
                // Prove separation for the entire triangle, including any
                // header whose vertices alone could clear the aperture.
                for (int i = 0; i < mesh.Indices.Length; i += 3)
                {
                    V a = Local(Get(i)), b = Local(Get(i + 1)), c = Local(Get(i + 2));
                    V l = V.Min(a, V.Min(b, c)), h = V.Max(a, V.Max(b, c));
                    if (l.X < half.X && l.Y < half.Y && l.Z < half.Z &&
                        h.X > -half.X && h.Y > -half.Y && h.Z > -half.Z)
                        throw new InvalidOperationException($"Shutter sweep at {gate.Center} crossed by triangle {i/3} on {island.Seed}");
                }
                foreach (int side in Both)
                {
                    Point into = across * side, edge = gate.Center + into * gate.HalfWidth;
                    float head = island.FinishedWalls.Single(b => b.Contains(edge + into * .2f)).Top;
                    // The first half-metre cut must read from the true sill
                    // on both banks, even when their feet are at different levels.
                    foreach (int face in Both)
                    {
                        Point mark = edge + into * .218f + normal * (.61f * face);
                        Require(mesh.Vertices.Any(v => v.Material == 2 && At(v).Distance(mark) < .001f &&
                            Abs(v.Y - gate.Base - .512f) < .001f), $"Missing half-metre graduation at {mark}");
                    }
                    foreach (float y in new[] { gate.Base + .27f, Min(head, gate.Base + travel + size.Height) - .13f })
                    foreach (int face in Both)
                    {
                        int contact = 0;
                        Require(Setback(edge + normal * (face * .011f), y, -into, out _) > .04f, "Lost the recessed bed");
                        for (float z = .023f; z < Min(size.HalfDepth, .48f); z += .019f)
                        {
                            float depth = Setback(edge + normal * (face * z), y, -into, out float material);
                            if (depth < .001f && material == 2) ++contact;
                        }
                        Require(contact >= 2, "Missing sliding contact inside a guide");
                    }
                }
            }

            // Read the two end planes independently of how the workshop
            // assigns a joint. Check both cheeks and every triangle across
            // the remaining width of the light, including the top and toe.
            public void Light(Portal gate)
            {
                const float radius = Stonework.Thickness * .5f;
                foreach (int side in Both)
                {
                    Point u = gate.Outward.Right * side;
                    Point end = gate.Center + u * (Stonework.Bay * .5f - radius - .03f);
                    var near = island.FinishedWalls.Single(w => w.Contains(gate.Center + u * (gate.HalfWidth + .2f)));
                    if (near.Contains(end)) continue;
                    var far = island.FinishedWalls.Single(w => w.Contains(end + gate.Outward * .51f));
                    Point a = near.Center + u * Abs(near.Half.Dot(u));
                    Point b = far.Center - u * Abs(far.Half.Dot(u));
                    float width = (b - a).Dot(u);
                    Require(width > 0, "Missing light at the split sluice");
                    float head = Min(near.Top, far.Top);
                    foreach (float y in new[] { gate.Base + .28f, gate.Base + 1.6f, head - .13f })
                    foreach (float z in new[] { -.637f, -.43f, .43f, .637f })
                    {
                        Point shift = gate.Outward * z;
                        Require(Abs(Setback(a + shift, y, u, out _)) < .001f &&
                                Abs(Setback(b + shift, y, -u, out _)) < .001f, "False reveal in the light");
                    }
                    var screens = island.FinishedWalls.Where(w => Abs(w.Half.Dot(gate.Outward)) < radius - .001f &&
                        (w.Contains(a) || w.Contains(b))).ToArray();
                    float depth = 0, tip = 0, opposite = width;
                    if (screens.Length != 0)
                    {
                        Require(screens.Length == 2, "Missing sluice screen");
                        var first = screens.Single(w => w.Contains(a));
                        var last = screens.Single(w => w.Contains(b));
                        tip = (first.Center - a).Dot(u) + Abs(first.Half.Dot(u));
                        opposite = (last.Center - a).Dot(u) - Abs(last.Half.Dot(u));
                        depth = Abs(first.Half.Dot(gate.Outward));
                        Require(tip > 0 && opposite > tip && width > opposite &&
                                Min(near.Top, far.Top) >= Max(first.Top, last.Top), "Screen has no stone bearing");
                        foreach (float y in new[] { gate.Base + .28f, gate.Base + 1.6f, Min(first.Top, last.Top) - .13f })
                        foreach (float z in new[] { -depth + .005f, 0, depth - .005f })
                        {
                            Point shift = gate.Outward * z;
                            Require(Abs(Setback(a + u * tip + shift, y, u, out _)) < .001f &&
                                    Abs(Setback(a + u * opposite + shift, y, -u, out _)) < .001f,
                                    "Screen missing from the seated light");
                        }
                    }
                    V Local(Vertex v)
                    {
                        Point p = At(v) - a;
                        return new V(p.Dot(u), v.Y - gate.Base, p.Dot(gate.Outward));
                    }
                    for (int k = 0; k < mesh.Indices.Length; k += 3)
                    {
                        V p = Local(Get(k)), q = Local(Get(k + 1)), r = Local(Get(k + 2));
                        V l = V.Min(p, V.Min(q, r)), h = V.Max(p, V.Max(q, r));
                        if (l.X >= width - .0001f || h.X <= .0001f || h.Y <= .05f ||
                            l.Z >= radius || h.Z <= -radius) continue;
                        if (l.X < opposite - .0001f && h.X > tip + .0001f ||
                            l.Z < -depth - .0001f || h.Z > depth + .0001f)
                            throw new InvalidOperationException($"Blocked light at {a} on {island.Seed}");
                    }
                }
            }

            // Look along the normal to each working transfer. A moving
            // spoke can reach every angle. Test the whole clear disc,
            // including edges whose endpoints miss the swept radius.
            public void Transfer(Portal gate, Point toward, int face)
            {
                Point u = gate.Outward.Right;
                if ((toward - gate.Center).Dot(u) < 0) u = -u;
                Point n = gate.Outward * face;
                Point center = gate.Center + u * (gate.HalfWidth + District.TransferInset);
                float axis = gate.Base + District.TransferHeight;
                const float clear = District.TransferRadius + .017f;
                const float reach = Stonework.Thickness / 2;
                Point probe = center + n * reach;
                for (int i = 0; i < 24; ++i)
                {
                    float angle = Tau * i / 24;
                    float Depth(float radius)
                    {
                        Point p = probe + u * (radius * Cos(angle));
                        return reach - Setback(p, axis + radius * Sin(angle), n, out _);
                    }
                    Require(Abs(Depth(District.TransferAxle) - District.TransferBack) < .001f &&
                            Abs(Depth(clear - .001f) - District.TransferBack) < .001f, "Missing transfer plate");
                    Require(Abs(Depth(.364f) - (i % 6 == 0 ? .645f : .629f)) < .001f, "Missing transfer collar");
                }

                V Local(Vertex v)
                {
                    Point p = At(v) - center;
                    return new V(p.Dot(u), v.Y - axis, p.Dot(n));
                }
                float Edge(V a, V b)
                {
                    V e = b - a;
                    float d = e.LengthSquared();
                    return (a + e * (d < 1e-10f ? 0 : Rules.Clamp(-V.Dot(a, e) / d, 0, 1))).Length();
                }
                for (int k = 0; k < mesh.Indices.Length; k += 3)
                {
                    V a = Local(Get(k)), b = Local(Get(k + 1)), c = Local(Get(k + 2));
                    V l = V.Min(a, V.Min(b, c)), h = V.Max(a, V.Max(b, c));
                    if (l.X > clear || h.X < -clear || l.Y > clear || h.Y < -clear ||
                        l.Z > reach + .0001f || h.Z <= District.TransferBack + .0001f) continue;
                    a.Z = b.Z = c.Z = 0;
                    float x = V.Cross(a, b).Z, y = V.Cross(b, c).Z, z = V.Cross(c, a).Z;
                    if (Min(Edge(a, b), Min(Edge(b, c), Edge(c, a))) < clear - .0001f ||
                        Min(x, Min(y, z)) > 0 || Max(x, Max(y, z)) < 0)
                        throw new InvalidOperationException($"Transfer sweep obstructed on {island.Seed} at {center}");
                }
            }

            public void Corners()
            {
                // A step exposes the end of the last upper stone. Trace
                // it from the ledge on both sides of the ridge, including
                // the narrow reach above the spring of the coping.
                var walls = island.FinishedWalls;
                for (int i = 0; i < walls.Count; ++i)
                {
                    var crown = walls.Profile(i);
                    if (!crown.Stepped) continue;
                    Point along = walls[i].Half.X > walls[i].Half.Z ? new Point(1, 0) : new Point(0, 1);
                    Point normal = along * Math.Sign(crown.Retreat);
                    for (int k = 1; k <= crown.Steps; ++k)
                    {
                        var step = crown.Course(k);
                        Point end = step.Center + normal * step.Half.Dot(along);
                        foreach (int side in Both)
                        {
                            Point p = end + normal.Right * (.43f * side);
                            Require(Abs(Setback(p, step.Top - .12f, normal, out _)) < .001f &&
                                    Abs(Setback(p, crown.Course(k - 1).Top + .12f, normal, out _)) < .001f,
                                    $"Missing upright between two courses on {island.Seed} at {end}");
                        }
                    }
                }

                int joins = 0, projected = 0;
                foreach (var b in island.FinishedWalls)
                {
                    float half = Max(b.Half.X, b.Half.Z);
                    if (half < Stonework.Bay / 2) continue;
                    Point along = b.Half.X > b.Half.Z ? new Point(1, 0) : new Point(0, 1);
                    foreach (int side in Both)
                    foreach (int sign in Both)
                    {
                        Point n = along.Right * side, into = along * sign;
                        Point face = b.Center + n * (Stonework.Thickness / 2);
                        Point seam = face + into * (half - Stonework.Thickness);
                        float y = Min(b.Top - .63f, island.Sample(seam).Y + 1.41f);
                        if (island.FinishedWalls.Any(o => o.Contains(seam + n * .04f + into * .03f))) continue;
                        float back = Setback(face + into * .233f, y, n, out _);
                        float near = Setback(seam - into * .013f, y, n, out _);
                        float far = Setback(seam + into * .013f, y, n, out _);
                        Require(Abs(near - far) < .083f, "Disconnected quoin");
                        ++joins;
                        if (back > near + .04f) ++projected;
                    }
                }
                Require(joins > 0 && projected > 0, "No returning wing in relief");
            }

            // Both walks pass around the sides of the offering. A heavy
            // rebate between two full-height returns looked like another
            // gate. Test the entire field at three standing heights.
            public void Obstructions()
            {
                foreach (var s in island.Atlas.Ancients.Sites)
                {
                    if (s.Kind != Feature.Shrine || s.Subtype != 1) continue;
                    Point center = island.Frame.ToWorld(s.At + s.Direction * 3);
                    var screen = island.FinishedWalls.Single(w => w.Contains(center));
                    Point outward = screen.Half.X > screen.Half.Z ? new Point(0, 1) : new Point(1, 0);
                    float half = Max(screen.Half.X, screen.Half.Z);
                    float ground = island.Sample(screen.Center).Y;
                    foreach (int side in Both)
                    {
                        Point n = outward * side;
                        for (int i = -9; i <= 9; ++i)
                        for (int j = 0; j < 3; ++j)
                        {
                            Point p = screen.Center + n * (Stonework.Thickness / 2) + n.Right * (half * .092f * i);
                            float y = Min(ground + .74f + j * .71f, screen.Top - .84f);
                            Require(Setback(p, y, n, out float material) < .17f && material == 0,
                                "Recess or false fitting on the solid screen");
                        }
                    }
                }

                // The cross-bay fall can be fractured but it must remain a
                // single continuous obstruction in both directions.
                foreach (var s in island.Atlas.Ruins.Sites)
                {
                    if (s.Kind != Feature.Rubble) continue;
                    Point center = island.Frame.ToWorld(s.At);
                    Point u = (island.Frame.North.Right * s.Direction.X + island.Frame.North * s.Direction.Z).Unit;
                    foreach (int side in Both)
                    {
                        Point n = u.Right * side;
                        float far = 0, near = Span;
                        for (int i = -20; i <= 20; ++i)
                        {
                            Point p = center + n * (Stonework.Thickness / 2) + u * (s.Radius * .048f * i);
                            float depth = Setback(p, s.Y + 1.47f, n, out _, Span);
                            far = Max(far, depth);
                            near = Min(near, depth);
                        }
                        Require(far - near > .04f, "Unbroken face across the lodged wall");
                    }
                }
            }

            // Each half of the full bed can carry a spring independently.
            // Test the actual triangles along both load lines, without
            // relying on any particular room or on the peak at midspan.
            public void Bearings()
            {
                const float r = Stonework.Thickness / 2;
                const int steps = (int)((Stonework.Bay / 2 - r) / r);
                bool Supported(Point p, float top)
                {
                    if (!sides.TryGetValue((Bin(p.X), Bin(p.Z)), out var list)) return false;
                    foreach (int k in list)
                    {
                        if (Get(k).Material != 0) continue;
                        float y = CapAt(mesh, k, p);
                        if (y <= top + .001f && y >= top - r) return true;
                    }
                    return false;
                }

                var walls = island.FinishedWalls;
                for (int j = 0; j < walls.Count; ++j)
                {
                    var wall = walls[j];
                    if (Max(wall.Half.X, wall.Half.Z) != Stonework.Bay / 2 + r ||
                        Min(wall.Half.X, wall.Half.Z) != r) continue;
                    Point u = wall.Half.X > wall.Half.Z ? new Point(1, 0) : new Point(0, 1);
                    foreach (int sign in Both)
                    for (int i = -steps; i <= steps; ++i)
                    {
                        Point p = wall.Center + u * (i * r) + u.Right * (r / 2 * sign);
                        // A stepped top carries the low bearing all the way to
                        // the end, but the high spring only under the upper run.
                        float top = walls.Profile(j).Head(p);
                        if (!Supported(p, top))
                            throw new InvalidOperationException($"Unsupported spring on {island.Seed} at {p}, {top - r}");
                    }
                }
            }

            public void Headers()
            {
                foreach (var s in island.Atlas.Ruins.Sites)
                {
                    if (s.Kind != Feature.Roof) continue;
                    Point center = island.Frame.ToWorld(s.At);
                    Point axis = (island.Frame.North.Right * s.Direction.X + island.Frame.North * s.Direction.Z).Unit;
                    var first = new HashSet<int>();
                    var second = new HashSet<int>();
                    // Recover the seated cheeks at both ends of each timber.
                    // A shadow or a plate above the timber is insufficient.
                    foreach (ref readonly var v in mesh.Vertices.AsSpan())
                    {
                        if (v.Material != 1 || Abs(v.NX * axis.X + v.NZ * axis.Z) < .99f ||
                            Abs(v.Y - s.Y) > .001f) continue;
                        Point delta = At(v) - center;
                        float x = delta.Dot(axis), z = delta.Dot(axis.Right);
                        if (Abs(x) >= s.Radius || Abs(z) >= s.Radius ||
                            Abs(z) < s.Radius - Stonework.Thickness / 2 + .06f) continue;
                        (z < 0 ? first : second).Add((int)Round(x * 100));
                        Point n = z < 0 ? axis.Right : -axis.Right;
                        Point p = center + axis * x - n * (s.Radius - Stonework.Thickness / 2);
                        float depth = Setback(p, s.Y - .033f, n, out float material);
                        if (!(depth < .02f && material == 0))
                            throw new InvalidOperationException(
                                $"Header without a stone seat on {island.Seed} at {p}, {s.Y}, depth {depth}");
                    }
                    Require(first.Count >= 4 && second.SetEquals(first), "Short or unpaired header");
                    // A blind end meets the fascia. Probe between its
                    // foot and the spring for unfilled sockets there.
                    foreach (int sign in Both)
                    {
                        Point n = axis * sign, end = center - n * s.Radius;
                        if (!island.FinishedWalls.Any(w => w.Center.Distance(end) < .001f && w.Top >= s.Y + s.Height))
                            continue;
                        // A fallen wall can stop the eave too. Its
                        // rubble takes no dressed course or sockets.
                        if (!island.Atlas.Ruins.Sites.Any(r => r.Kind == Feature.Ruin &&
                            island.Frame.ToWorld(r.At).Distance(end) < .001f)) continue;
                        Point p = end + n * (Stonework.Thickness / 2);
                        for (int i = -10; i <= 10; ++i)
                        {
                            Point at = p + n.Right * (s.Radius * i / 12);
                            Require(Setback(at, s.Y + s.Height * .39f, n, out float mat) < .002f && mat == 0,
                                "Missing end wall below the fascia");
                        }
                    }
                }
            }

            public void Piers()
            {
                foreach (var site in island.Atlas.Ancients.Sites)
                {
                    if (site.Kind is not (Feature.Shrine or Feature.Watchtower)) continue;
                    var pier = new HistoricalSlab(site, island.Frame);
                    Point axis = island.Frame.North.Right * site.Direction.X + island.Frame.North * site.Direction.Z;
                    Point n = Abs(axis.X) > Abs(axis.Z) ? new Point(Sign(axis.X), 0) : new Point(0, Sign(axis.Z));
                    Point p = pier.Center + n * pier.Half.X;
                    if (site.Kind == Feature.Watchtower)
                    {
                        // Recover each opening from the triangles themselves.
                        // Probe the reveal from both ends. Outward rays stop
                        // short of the added mouldings around the outside.
                        var watch = island.Relief.Watch;
                        void Reveal(Point normal, float width, float y)
                        {
                            Point left = watch.Center + normal * watch.Half;
                            Point right = watch.Center + normal * GateWatch.Bore;
                            foreach (int sign in Both)
                            {
                                Point inner = normal.Right * ((width - .012f) * sign);
                                Point outer = normal.Right * ((width + .012f) * sign);
                                Setback(left + inner, y, normal, out _, watch.Half - GateWatch.Bore, true);
                                Setback(right + inner, y, -normal, out _, watch.Half - GateWatch.Bore, true);
                                Require(Setback(right + outer, y, -normal, out _, .09f) < .002f,
                                    $"Missing watch reveal on {island.Seed} beside {right}");
                            }
                        }
                        Reveal(watch.Door, GateWatch.Jamb, watch.Floor + GateWatch.Lintel * .51f);
                        foreach (var opening in watch.Openings)
                            Reveal(opening.Normal, GateWatch.Arrow, opening.Foot + GateWatch.Light * .43f);
                    }
                    else
                    {
                        // Sample across the carving and its bed. A plate
                        // coexisting with another wall fails the second hit.
                        float y = (pier.Top + pier.Bottom) * .5f;
                        for (int i = -8; i <= 8; ++i)
                            Setback(p + n.Right * (i * .061f * pier.Half.X), y, n, out _);
                    }
                }
            }

            static float CapAt(Chunk stone, int k, Point p)
            {
                Vertex Corner(int i) => stone.Vertices[stone.Indices[i]];
                var a = Corner(k);
                if (a.NY <= 0) return float.NegativeInfinity;
                var b = Corner(k + 1);
                var c = Corner(k + 2);
                Point ab = At(b) - At(a), ac = At(c) - At(a), d = p - At(a);
                float area = ab.Dot(ac.Right);
                if (Abs(area) < .000001f) return float.NegativeInfinity;
                float u = d.Dot(ac.Right) / area, v = ab.Dot(d.Right) / area;
                if (Min(u, v) < 0 || u + v > 1) return float.NegativeInfinity;
                return a.Y + u * (b.Y - a.Y) + v * (c.Y - a.Y);
            }

            static float Cap(Chunk stone, Point p)
            {
                float high = float.NegativeInfinity;
                for (int k = 0; k < stone.Indices.Length; k += 3)
                    high = Max(high, CapAt(stone, k, p));
                Require(Rules.Finite(high), "Missing stone below the parapet sample");
                return high;
            }

            public void Fracture()
            {
                var ruins = island.Atlas.Ruins;
                var s = ruins.Sites.First(r => r.Kind == Feature.Ruin && r.Radius >= Stonework.Bay / 2);
                var cells = ruins.Cells.ToArray();
                bool breakMore = cells[s.Cell].Fracture < 128;
                cells[s.Cell].Fracture = breakMore ? byte.MaxValue : (byte)0;
                var trial = new StoneTrial(island, new LayerMap<RuinCell>(cells, ruins.Sites.ToArray()));
                var other = StoneMesh(trial, out _);
                Point center = island.Frame.ToWorld(s.At);
                Point u = (island.Frame.North.Right * s.Direction.X + island.Frame.North * s.Direction.Z).Unit;
                Point p = center + u * 1.035f + u.Right * .328f;
                float loss = Cap(mesh, p) - Cap(other, p);
                Require((breakMore ? loss : -loss) > .0001f, "Fracture did not lower the exposed coping");

                // Local cuts can change the number of corners. Compare the
                // actual remote triangle stream across both fits in order.
                bool Remote(Vertex v) => (At(v) - center).Squared > 24 * 24;
                int j = 0, matched = 0;
                foreach (int i in mesh.Indices)
                {
                    var a = mesh.Vertices[i];
                    if (!Remote(a)) continue;
                    while (j < other.Indices.Length && !Remote(other.Vertices[other.Indices[j]])) ++j;
                    Require(j < other.Indices.Length, "Lost distant masonry");
                    var b = other.Vertices[other.Indices[j++]];
                    Require(Pos(a) == Pos(b) && a.NX == b.NX && a.NY == b.NY && a.NZ == b.NZ &&
                        a.R == b.R && a.G == b.G && a.B == b.B && a.Material == b.Material, "Distant fracture response");
                    ++matched;
                }
                while (j < other.Indices.Length && !Remote(other.Vertices[other.Indices[j]])) ++j;
                Require(matched > 0 && j == other.Indices.Length, "Incomplete fracture control");
            }
        }
    }
}

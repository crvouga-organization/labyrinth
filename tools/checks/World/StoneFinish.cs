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
            test.Transfer(w.Lock, w.Pan, -1);
            test.Transfer(w.Shortcut, w.Lock.Center, 1);
            test.Corners();
            test.Obstructions();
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
            float Setback(Point p, float y, Point n, out float material, float limit = .4f)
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
                        Require(Setback(p, s.Y - .033f, n, out float material) < .02f && material == 0,
                            "Header without a stone seat");
                    }
                    Require(first.Count >= 4 && second.SetEquals(first), "Short or unpaired header");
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
                        // The blind slit ends in the same stone as before.
                        // Recover its half-width independently at both sides.
                        float y = pier.Top - .92f;
                        foreach (int sign in Both)
                        {
                            float inside = Setback(p + n.Right * (.275f * sign), y, n, out float mat, Span);
                            float edge = Setback(p + n.Right * (.285f * sign), y, n, out _);
                            Require(mat == 0 && Abs(inside - .492f) < .001f && edge < .24f, "Blocked lookout");
                        }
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

            static float Cap(Chunk stone, Point p)
            {
                float high = float.NegativeInfinity;
                Vertex Corner(int i) => stone.Vertices[stone.Indices[i]];
                for (int k = 0; k < stone.Indices.Length; k += 3)
                {
                    var a = Corner(k);
                    if (a.NY <= 0) continue;
                    var b = Corner(k + 1);
                    var c = Corner(k + 2);
                    Point ab = At(b) - At(a), ac = At(c) - At(a), d = p - At(a);
                    float area = ab.Dot(ac.Right);
                    if (Abs(area) < .000001f) continue;
                    float u = d.Dot(ac.Right) / area, v = ab.Dot(d.Right) / area;
                    if (Min(u, v) < 0 || u + v > 1) continue;
                    high = Max(high, a.Y + u * (b.Y - a.Y) + v * (c.Y - a.Y));
                }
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

using System;
using System.Collections.Generic;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using static Labyrinth.Checks.Program;
using V = System.Numerics.Vector3;

namespace Labyrinth.Checks
{
    internal static partial class DistrictChecks
    {
        internal static void Daymark(PigmentRows dyes)
        {
            var yard = new Yard();
            PileSeat(yard);
            DryingNet(yard);
            Point site = yard.Port.Beacon;
            var p = new V(site.X,yard.Sample(site).Y,site.Z);
            Chunk Build(float moisture)
            {
                var workshop = new Workshop(yard);
                workshop.Lighthouse(p,new Surface(p.Y,Harbor.Sea,moisture,.24f,.17f,.15f,0,default));
                return workshop.Take();
            }

            var dry = Build(0);
            var wet = Build(1);
            CheckMesh(dry);
            CheckMesh(wet);
            foreach (float h in new[] { .09f, .56f, 1.6f, 1.76f })
            foreach (float side in new[] { -.31f, 0, .31f })
            {
                var at = new V(0,h,side);
                Require(!Stone(dry,p,at,at-V.UnitX*3) && Stone(dry,p,at,at+V.UnitX*3),
                        "The painted light store disagrees with its walking passage");
            }
            Require(Stone(dry,p,new V(.17f,1.6f,.09f),new V(.17f,3.4f,.09f)), "Missing service hatch");
            var marks = DistrictPanels.Fit(dry);
            Require(dry.Indices.AsSpan().SequenceEqual(wet.Indices) &&
                    marks.AsSpan().SequenceEqual(DistrictPanels.Fit(wet)), "rising damp moved the tower");
            var seams = new Dictionary<V,(V normal,int phase)>();
            var lights = new Lantern[2];
            bool glass = false;
            int panels = 0, red = 0, damp = 0, runs = 0;
            for (int i = 0; i < dry.Vertices.Length; ++i)
            {
                ref readonly var a = ref dry.Vertices[i];
                ref readonly var b = ref wet.Vertices[i];
                Require(At(a) == At(b) && Normal(a) == Normal(b) && a.Material == b.Material,
                        "moisture changed the gallery or tower geometry");
                var v = new DistrictCorner(a,dyes,0,false,panel:marks[i]);
                bool shell = (v.Detail & 60) == DistrictPanels.Drum;
                if (shell)
                {
                    int corner = v.Detail & 3;
                    if (corner == 0)
                    {
                        ++panels;
                        if (v.R > v.G*1.4f) ++red;
                    }
                    // Opposite sides of a join meet at the same quarter of
                    // the rolled paint. A tiny arris survives in the normal.
                    int phase = ((v.Detail >> 6)+(corner == 1 || corner == 2 ? 1 : 0)) & 3;
                    if (seams.TryGetValue(v.Position,out var join))
                        Require(phase == join.phase && V.Dot(v.Normal,join.normal) > .9999f,
                                "daymark seam in the curvature or rolled pigment");
                    else seams.Add(v.Position,(v.Normal,phase));
                }
                if (a.R != b.R || a.G != b.G || a.B != b.B)
                {
                    Require(shell && a.Y < p.Y+1 && a.R > b.R && a.G > b.G && a.B > b.B,
                            "bank moisture failed to darken only the foot");
                    ++damp;
                }
                if (a.Material != 5) { glass = false; continue; }
                if (!glass) ++runs;
                glass = true;
                Require(runs <= 2 && lights[runs-1].Accepts(v.Position), "split daymark lamp");
                lights[runs-1].Extend(v.Position);
            }
            int n = District.DaymarkFaces;
            Require(n % 4 == 0 && panels == 4*n + LightStation.Walls && red == 2*n &&
                    seams.Count == 5*n + LightStation.Walls + 1 && damp == 2*LightStation.Walls,
                    "open, discoloured or faceted daymark");
            Require(runs == 2 && V.Distance(lights[0].Center,p+V.UnitY*16.8f) < .001f &&
                    lights[0].Range > 13 && lights[1].Range < 5 && lights[1].Center.Y < p.Y + 2.3f,
                    "gallery prism and entry light lost their independent reach");
        }

        // Probe the triangles themselves, independently of the survey
        // cylinders. A leftover base cap or door leaf also fails here.
        static bool Stone(Chunk dry, V p, V a, V b)
        {
            for (int i = 0; i < dry.Indices.Length; i += 3)
            {
                V Corner(int j) => At(dry.Vertices[dry.Indices[i+j]]) - p;
                V x = Corner(0), y = Corner(1), z = Corner(2);
                V axis = V.Cross(y-x,z-x);
                float from = V.Dot(a-x,axis), to = V.Dot(b-x,axis);
                if (from*to >= 0) continue;
                V hit = a+(b-a)*(from/(from-to));
                if (V.Dot(V.Cross(y-x,hit-x),axis) >= 0 && V.Dot(V.Cross(z-y,hit-y),axis) >= 0 &&
                    V.Dot(V.Cross(x-z,hit-z),axis) >= 0) return true;
            }
            return false;
        }

        internal static void WatchRoom(IIsland site, QuayFitting light)
        {
            V origin = new V(light.Center.X, light.Datum, light.Center.Z);
            var workshop = new Workshop(site);
            workshop.Lighthouse(origin, site.Sample(light.Center));
            Chunk tower = workshop.Take();
            CheckMesh(tower);
            Require(tower.Indices.Length <= 3 * 10000, $"Light {site.Seed} over 10k triangles");
            Console.WriteLine($"Tower {site.Seed} mesh {tower.Indices.Length / 3} triangles.");
            bool Hit(V a, V b) => Stone(tower, origin, a, b);
            for (int i = 0; i < LightStation.Steps + LightStation.Landing; ++i)
            {
                Point r = LightStation.Radial(i + .5f) * LightStation.Pace;
                V step = new V(r.X, LightStation.Nosing(i), r.Z);
                Require(Hit(step - V.UnitY * .12f, step + V.UnitY * .03f) &&
                        !Hit(step + V.UnitY * .03f, step + V.UnitY * 1.76f),
                        $"Step {i} has no boarding or no headroom on {site.Seed}");
            }
            var anchorage = (site.Port.Harbor.Ship - light.Center).Unit;
            Point from = LightStation.Radial(LightStation.Steps + 2) * LightStation.Pace;
            V eye = new V(from.X, LightStation.Watch + 1.6f, from.Z);
            V ahead = new V(anchorage.X, 0, anchorage.Z);
            bool window = false;
            for (int i = -4; i <= 4; i++)
            {
                V glass = ahead * 2.6f + V.Cross(V.UnitY, ahead) * (i * .11f);
                V sill = V.UnitY * (LightStation.Watch + 1.54f);
                if (!Hit(sill + ahead * .65f, sill + glass)) window = true;
            }
            Require(window, $"Watch room faces away from the anchorage on {site.Seed}");
            Require(Hit(eye, eye + V.UnitY * 1.5f), "No ceiling below the light");
        }

        static void PileSeat(Yard yard)
        {
            var p = new V(yard.Port.Landing.X+Harbor.PierHalfWidth+.02f,Harbor.Deck,
                          yard.Port.Landing.Z-yard.Port.Harbor.PierLength+.24f);
            Chunk Pile(float bed)
            {
                var art = new Workshop(yard);
                art.Pile(p,bed,.64f,1);
                return art.Take();
            }
            // Move the bed one metre below the same post. The top, collar,
            // line and tar boundary should all stay fixed in world space.
            float bottom = yard.Sample(new Point(p.X,p.Z)).Y;
            var a = Pile(bottom);
            var b = Pile(bottom-1);
            CheckMesh(a);
            CheckMesh(b);
            Require(a.Indices.AsSpan().SequenceEqual(b.Indices) && a.Vertices.Length == b.Vertices.Length,
                    "deeper pile changed the fittings");
            int heels = 0, iron = 0, knots = 0;
            for (int i = 0; i < a.Vertices.Length; i++)
            {
                ref readonly var from = ref a.Vertices[i];
                ref readonly var to = ref b.Vertices[i];
                Require(from.X == to.X && from.Z == to.Z && from.Material == to.Material &&
                        from.R == to.R && from.G == to.G && from.B == to.B,
                        "moving the bed moved a fitting or the tide mark");
                if (from.Y != to.Y)
                {
                    Require(MathF.Abs(from.Y-bottom+.34f) < .0001f && MathF.Abs(from.Y-to.Y-1) < .0001f,
                            "pile heel missed its bed");
                    ++heels;
                }
                if (from.Material == 2 && from.Y > p.Y+.49f) ++iron;
                if (from.Material == 3 && from.Y > p.Y+.31f && from.Y < p.Y+.43f) ++knots;
            }
            Require(heels > 0 && iron > 0 && knots > 0, "incomplete pile head or missing heel");
        }

        static void DryingNet(Yard yard)
        {
            // A span along the quay can also hang from a rack at any
            // bearing. Both the net and its rope rotate with the pins.
            Chunk Build(V axis)
            {
                var art = new Workshop(yard);
                art.Net(-axis,axis,.923f);
                var mesh = art.Take();
                CheckMesh(mesh);
                return mesh;
            }
            var along = Build(V.UnitZ);
            var across = Build(V.UnitX);
            Build(V.Normalize(new V(.74f,0,-.92f)));
            Require(along.Indices.AsSpan().SequenceEqual(across.Indices), "rotated net lost a strand");
            for (int i = 0; i < along.Vertices.Length; ++i)
            {
                ref readonly var a = ref along.Vertices[i];
                ref readonly var b = ref across.Vertices[i];
                Require(V.Distance(new V(a.Z,a.Y,-a.X),At(b)) < .0001f && a.Material == b.Material,
                        "a rope or cork failed to rotate with the rack");
            }
        }
    }
}

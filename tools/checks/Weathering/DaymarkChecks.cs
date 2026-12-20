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
            Require(n % 4 == 0 && panels == 5*n && red == 2*n && seams.Count == 6*n && damp == 2*n,
                    "open, discoloured or faceted daymark");
            Require(runs == 2 && V.Distance(lights[0].Center,p+V.UnitY*16.8f) < .001f &&
                    lights[0].Range > 13 && lights[1].Range < 5 && lights[1].Center.Y < p.Y + 2.3f,
                    "gallery prism and entry light lost their independent reach");
        }
    }
}

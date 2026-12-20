using Labyrinth.Contracts;
using static System.MathF;
using System.Collections.Generic;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // A narrow stream can fall entirely between far survey corners.
        // A wet sample contributes to six triangles of a rotated 4 m map.
        // Carry their support into the terrain before fitting either sheet.
        bool[] Headwaters(float[] x, float[] z, bool[] fine, System.Action<Point,Point> bed)
        {
            if (geology == null) return null;
            var atlas = ((ILayeredIsland)island).Atlas;
            var inland = new bool[fine.Length];
            void Mark(Point p, float r)
            {
                int i0 = System.Math.Max(1,Cell(x,p.X-r)), i1 = System.Math.Min(x.Length-3,Cell(x,p.X+r));
                int j0 = System.Math.Max(1,Cell(z,p.Z-r)), j1 = System.Math.Min(z.Length-3,Cell(z,p.Z+r));
                for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    int cell = j*x.Length+i;
                    inland[cell] = true;
                    if (Max(x[i+1]-x[i],z[j+1]-z[j]) > 2) fine[cell] = true;
                }
            }
            for (int i = 0; i < geology.Cells.Count; i++)
            {
                LandCell s = geology[i];
                if (((s.Form & Landform.Sea) == 0 && s.Depth > 0) || atlas.Ruins?[i].FloodCm > 0)
                    Mark(island.Frame.ToWorld(SurveyGrid.At(i)),SurveyGrid.Step*1.415f);
            }
            void Structure(IReadOnlyList<SiteRecord> sites)
            {
                if (sites == null) return;
                for (int i = 0; i < sites.Count; i++)
                {
                    var s = sites[i];
                    if (s.Kind is not (Feature.Flood or Feature.Canal or Feature.Cistern)) continue;
                    float pad = s.Radius+2;
                    Point p = island.Frame.ToWorld(s.At);
                    bed(p,new Point(pad,pad));
                    Mark(p,pad+2);
                }
            }
            Structure(atlas.Ancients?.Sites);
            Structure(atlas.Ruins?.Sites);
            Structure(atlas.Town?.Sites);
            return inland;
        }

        // Store only wet triangles, before the bank is trimmed to a timber
        // or cave. Cuts for these features stop on a solid, but water must
        // keep the edge on both sides of the same sounding. Stages already
        // include the occupied works, later floods and settlement changes.
        internal sealed class RiverBed
        {
            internal readonly struct Sounding
            {
                internal readonly V Surface;
                internal readonly float Depth;
                internal Sounding(Vertex foot, float stage)
                {
                    Surface = new V(foot.X,stage,foot.Z);
                    Depth = stage-foot.Y;
                }
            }

            readonly int[] first;
            readonly List<(Sounding a,Sounding b,Sounding c,int next)> faces =
                new List<(Sounding,Sounding,Sounding,int)>();

            internal RiverBed(int count) => first = new int[count];
            internal bool Covers(int cell) => first[cell] > 0;

            internal void Add(int cell, Sounding a, Sounding b, Sounding c)
            {
                if (Max(a.Depth,Max(b.Depth,c.Depth)) <= .001f) return;
                faces.Add((a,b,c,first[cell]));
                first[cell] = faces.Count;
            }

            internal void Pour(int cell, Workshop art, System.Func<Sounding,int> index)
            {
                for (int i = first[cell]; i > 0;)
                {
                    var f = faces[i-1];
                    art.Face(index(f.a),index(f.b),index(f.c));
                    i = f.next;
                }
            }

            internal float Depth(int cell, V foot)
            {
                for (int i = first[cell]; i > 0;)
                {
                    var f = faces[i-1];
                    i = f.next;
                    V a = f.a.Surface, ab = f.b.Surface-a, ac = f.c.Surface-a;
                    V d = foot-a;
                    float s = d.Z*ac.X-d.X*ac.Z, t = d.X*ab.Z-d.Z*ab.X;
                    float area = ab.Z*ac.X-ab.X*ac.Z;
                    if (s < 0 || t < 0 || s+t > area || area <= 0) continue;
                    return Max(0,a.Y+(s*ab.Y+t*ac.Y)/area-foot.Y);
                }
                return 0;
            }
        }
    }
}

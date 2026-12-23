using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        const float Drift = .08f, Still = Drift*Drift, Break = .074f;

        static bool BreaksSurface(IIsland island, JointBlock joint)
        {
            var peak = joint[joint.Sides];
            var site = island.Sample(peak.At);
            return site.Depth > 0 && site.Water < peak.Y && site.Flow.Squared > Still;
        }

        // A moving reach hitting a stone that pierces its surface
        // supports a local break. Pigment blue starts at 69. Use
        // 0 to 63 only where impact is measurable. Green retains the
        // original shoal brightness and the signed sounding stays intact.
        internal static int WaterContact(JointBlock joint, Point p, float stage, Point flow, int tint)
        {
            var peak = joint[joint.Sides];
            float rise = peak.Y-stage;
            if (rise <= 0 || flow.Squared <= Still) return tint;
            float gap = joint.Clearance(p,stage);
            if (gap >= Break) return tint;
            Point incident = peak.At-p;
            float pressure = incident.Squared < 1e-5f ? 1 : .65f+.35f*flow.Unit.Dot(incident.Unit);
            float strike = Rules.Ease((flow.Length-Drift)/.62f)*Rules.Ease(rise/.12f);
            float crest = pressure*strike*(1-Rules.Ease(gap/Break));
            int code = (int)Min(64,Round(64*crest));
            return code == 0 ? tint : (tint & 0xffff00)|(64-code);
        }

        internal readonly partial struct GroundGrid
        {
            // Where a current breaks on a stone. A vertex can belong to
            // several faces or lie beside two rocks. Keep the nearer one.
            internal Dictionary<Point,JointBlock> RockContacts(IIsland island, IReadOnlyList<RockProfile> rocks)
            {
                if (rocks.Count == 0) return null;
                Dictionary<Point,JointBlock> wet = null;
                var seen = new HashSet<int>();
                Vertex[] mesh = ground.Vertices;
                for (int r = 0; r < rocks.Count; r++)
                {
                    var rock = rocks[r];
                    JointBlock joint = rock.Joints;
                    if (joint == null || !BreaksSurface(island,joint)) continue;
                    seen.Clear();
                    Point center = rock.Center;
                    float span = rock.Radius+.48f;
                    int west = Math.Max(1,Cell(x,center.X-span)), east = Math.Min(x.Length-3,Cell(x,center.X+span));
                    int south = Math.Max(1,Cell(z,center.Z-span)), north = Math.Min(z.Length-3,Cell(z,center.Z+span));
                    for (int j = south; j <= north; j++)
                    for (int i = west; i <= east; i++)
                    {
                        int cell = j*x.Length+i;
                        for (int k = cells[cell]; k < cells[cell+1]; k++)
                        {
                            int index = ground.Indices[k];
                            ref readonly var v = ref mesh[index];
                            Point p = new Point(v.X,v.Z);
                            if ((p-center).Squared > span*span || !seen.Add(index) ||
                                joint.Clearance(p,v.Y) >= Break) continue;
                            wet ??= new Dictionary<Point,JointBlock>();
                            if (!wet.TryGetValue(p,out var other) ||
                                joint.Clearance(p,v.Y) < other.Clearance(p,v.Y))
                                wet[p] = joint;
                        }
                    }
                }
                return wet;
            }
        }
    }
}

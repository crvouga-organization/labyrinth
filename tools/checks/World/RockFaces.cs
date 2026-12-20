using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.World;
using static Labyrinth.Checks.Program;
using static Labyrinth.Contracts.SurveyGrid;
using static System.MathF;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        // A long rim with a break in slope across it, perfectly
        // continuous along strike. Weakening a single piece of the
        // underlying bed should give one local exposure on that rim.
        static void CheckDiagonalRim()
        {
            var land = new Terrain(0,1,default,default);
            var cells = new LandCell[Count];
            int centre = Count/2;
            for (int z = -6; z <= 6; z++)
            for (int x = -6; x <= 6; x++)
            {
                int along = x+z;
                int i = centre + z*Side + x;
                short level = (short)(4200 + 225*along + 410*Min(0,along));
                land.Cells[i] = new Earth { Bed = level, Rock = level, Resistance = 199 };
                cells[i] = new LandCell
                {
                    BedCm = level, Rock = Lithology.Granite, Resistance = 199, Grade = 1800,
                    Form = along == 0 && Abs(x) <= 4 ? Landform.Cliff : default,
                    Downstream = i - 1 - Side, Catchment = 1
                };
            }
            SiteRecord[] Fit() => RockSites.Fit(land,cells,default);
            Require(Fit().Length == 0,"A continuous rim sprouted separate teeth");
            int foot = centre - 1 - Side;
            float before = land.Sample(At(foot)).Y;
            land.Cells[foot].Resistance = cells[foot].Resistance = 24;
            var changed = Fit();
            Require(changed.Length == 1 && changed[0].Kind == Feature.Outcrop &&
                    changed[0].Source == centre && OwnsRoot(changed[0],new LayerMap<LandCell>(cells,changed)) &&
                    land.Sample(At(foot)).Y == before && cells[centre].Resistance == 199,
                    "Loss of support did not release the matching part of the rim");
        }

        static int CheckBearings(SurveyedIsland island, Dictionary<int,RockProfile> beds)
        {
            int seams = 0;
            var separate = new List<RockProfile>();
            foreach (var pair in beds)
            {
                int i = pair.Key;
                RockProfile slab = pair.Value;
                bool tied = false;
                for (int k = 0; k < slab.Sides; k++)
                {
                    Point p = slab.Edge(k);
                    Point d = island.Frame.ToGeographic(p) - At(i);
                    if (Max(Abs(d.X),Abs(d.Z)) < Step*.5f-.001f) continue;
                    int j = i + (Abs(d.X) > Abs(d.Z) ? Sign(d.X) : Sign(d.Z)*Side);
                    if (!beds.TryGetValue(j,out var neighbour)) continue;
                    int corner = -1;
                    for (int n = 0; n < neighbour.Sides; n++)
                        if (p.Distance(neighbour.Edge(n)) < .0002f) corner = n;
                    Require(corner >= 0 && Abs(slab.Joints[k].Y-neighbour.Joints[corner].Y) < .0003f,
                            $"Broken bed on {island.Seed} between {i} and {j}");
                    tied = true;
                    seams++;
                }
                if (!tied) separate.Add(slab);
            }
            CheckProjections(island.Seed,separate);
            Require(seams % 4 == 0,"Unpaired end of a bed");
            return seams/4;
        }

        // Challenge isolated projections at all orientations. A genuine
        // continuing contact has two common break points with its neighbour.
        static void CheckProjections(ulong seed, List<RockProfile> blocks)
        {
            foreach (var a in blocks)
            foreach (var b in blocks)
            {
                bool Similar(RockProfile block) =>
                    Abs(block.Radius-a.Radius) < .055f && Abs(block.Height-a.Height) < .20f;
                if (!Similar(b)) continue;
                Point span = b.Center-a.Center;
                float length = span.Length;
                if (length < 11.5f || length > 48) continue;
                Point line = span.Unit;
                int between = 0;
                foreach (var r in blocks)
                {
                    Point offset = r.Center-a.Center;
                    float along = offset.Dot(line);
                    if (along < 1 || along > length-1 || Abs(offset.Dot(line.Right)) > .015f) continue;
                    if (Similar(r)) between++;
                }
                Require(between < 2,$"Repeated detached profiles on {seed} across {length:F2} m at {a.Center}");
            }
        }

        // Refit the same dry lip after changing just one transverse
        // sounding. The chamber must move while the surveyed route,
        // central sill, extent and parent bearing all stay fixed.
        static void CheckBankChange(SurveyedIsland island, SiteRecord site, Cavern original)
        {
            var land = island.Atlas.Land;
            var cells = land.Cells.ToArray();
            Point normal = site.Direction.Right;
            float slope = JointBlock.Descent(land,site.Cell).Dot(normal);
            int step = Abs(normal.X) > Abs(normal.Z) ? Sign(normal.X) : Side * Sign(normal.Z);
            int i = site.Cell+step;
            short before = cells[i].BedCm;
            cells[i].BedCm = checked((short)(before + (slope < 0 ? -360 : 360)));
            var changed = new Cavern(site,island.Frame,new LayerMap<LandCell>(cells),true,true);
            float delta = 0;
            for (int k = 0; k < 7; k++)
            {
                float z = k*original.Depth/7;
                Point p = original.Mouth+original.Inward*z;
                foreach (int sign in new[] { -1, 1 })
                {
                    Point shoulder = p+original.Inward.Right*(sign*.64f*original.Radius);
                    delta += Abs(original.Reach(z,sign>0)-changed.Reach(z,sign>0));
                    if (k > 0) delta += Abs(original.Roof(shoulder)-changed.Roof(shoulder));
                }
            }
            Require(delta > .01f && land[i].BedCm == before && changed.Floor == original.Floor &&
                    changed.Mouth.Equals(original.Mouth) && changed.Rear.Equals(original.Rear) &&
                    changed.Radius == original.Radius && changed.Height == original.Height,
                    $"Transverse grade failed to move the shoulders at {site.Cell} on {island.Seed}");
        }

        sealed class Vault : ICaveMesh
        {
            readonly Cavern cave;
            float arch, floor, bed, largest;

            internal Vault(SurveyedIsland island, Cavern section)
            {
                cave = section;
                var east = new Point(.5f,0);
                var north = new Point(0,.5f);
                float y(Point p) => island.Sample(p).Y;
                Point centre = (cave.Rear + cave.Mouth - cave.Inward*cave.Apron)*.5f;
                for (int x = -12; x < 12; x++)
                for (int z = -12; z < 12; z++)
                {
                    Point a = centre + east*x + north*z, b = a+north, c = b+east, d = a+east;
                    cave.Cut(a,y(a),b,y(b),d,y(d),this);
                    cave.Cut(d,y(d),b,y(b),c,y(c),this);
                }
                Require(arch > .25f && Abs(arch-floor) < .001f && Abs(bed-144) < .02f && largest < .002f,
                        $"Void mismatch on {island.Seed} at {cave.Mouth}, floor {floor}, arch {arch}, " +
                        $"bed {bed}, worst section error {largest}");
            }

            public void Face(CaveFace kind, CavePoint a, CavePoint b, CavePoint c)
            {
                Point u = b.At-a.At, v = c.At-a.At;
                float area = .5f*u.Right.Dot(v);
                if (kind == CaveFace.Wall) return;
                if (kind is CaveFace.Bank or CaveFace.Approach) { bed += area; return; }
                bool ceiling = kind == CaveFace.Ceiling;
                Require(ceiling ? area < 0 : area > 0,"Inverted cave cut");
                if (ceiling) arch -= area;
                else floor += area;
                Point at = a.At + (u+v)*(1/3f);
                if (cave.Along(at) < .001f) return;
                float y = ceiling ? cave.Roof(at) : cave.FloorAt(at);
                largest = Max(largest, Abs(y-(a.Y+b.Y+c.Y)/3));
            }
        }
    }
}

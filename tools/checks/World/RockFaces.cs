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

        // Hold the start and the arresting grade at both toes.
        // Raise only a middle sounding on one descent. The fall must
        // remember its route without moving the neighbouring release.
        static void CheckRunout()
        {
            var land = new Terrain(0,1,default,default);
            var cells = new LandCell[Count];
            int source = Count/2;
            const int gap = 6;
            short[] levels = { 3770, 3720, 3650, 3140, 2860, 2670, 2580, 2490 };
            for (int z = -2; z < levels.Length-2; z++)
            for (int x = -3; x <= gap+3; x++)
            {
                int i = source + z*Side + x;
                short level = levels[z+2];
                bool lip = z == 0 && (x == 0 || x == gap);
                land.Cells[i] = new Earth
                {
                    Bed = level, Rock = (short)(level+(lip ? 98 : 0)), Resistance = 176
                };
                cells[i] = new LandCell
                {
                    BedCm = level, Rock = Lithology.Sandstone, Resistance = 176,
                    Form = lip ? Landform.Cliff : default, Grade = 1275,
                    Downstream = i+Side, Catchment = 1
                };
            }
            SiteRecord[] Fit() => RockSites.Fit(land,(LandCell[])cells.Clone(),default)
                                     .Where(s => s.Why == Cause.Rockfall).ToArray();
            var before = Fit();
            // Widen one scar without disturbing the slope, central loss,
            // receiving shelf or the scar on the other side of the ridge.
            land.Cells[source-1].Rock += 98;
            land.Cells[source+1].Rock += 98;
            var sheet = Fit();
            land.Cells[source-1].Rock -= 98;
            land.Cells[source+1].Rock -= 98;
            Require(before.Length == 2 && sheet.Length == 2 &&
                    sheet[0].Radius > before[0].Radius && sheet[0].Cell == before[0].Cell &&
                    before[1].Equals(sheet[1]), "A wider scar did not supply a larger block to its own toe");
            // Two seats eight metres apart can share the same
            // sandstone sheet. Break the bed between them without
            // changing either descent or the distant release.
            cells[source+2].Form = Landform.Cliff;
            land.Cells[source+2].Rock += 98;
            var joined = Fit();
            cells[source+1].Rock = Lithology.Shale;
            var split = Fit();
            Require(joined.Length == 3 && split.Length == 3 &&
                    joined[1].Radius < split[1].Radius && joined[1].Cell == split[1].Cell &&
                    joined[0].Equals(split[0]) && joined[2].Equals(before[1]) && split[2].Equals(before[1]),
                    "A break in the bed failed to isolate the neighbouring fall");
            cells[source+1].Rock = Lithology.Sandstone;
            land.Cells[source+2].Rock -= 98;
            cells[source+2].Form = default;
            int mid = source+Side;
            // Loose cover on the first reach lets the bearing slip.
            // Keep the release, bed heights and final toe unchanged.
            cells[mid].SoilCm = 30;
            var slip = Fit();
            cells[mid].SoilCm = 0;
            Require(slip.Length == 2 && slip[0].Cell == before[0].Cell &&
                    slip[0].At.Distance(before[0].At) > .05f && slip[1].Equals(before[1]),
                    "Loose cover did not change the runout on its own descent");
            cells[mid].BedCm += 82;
            land.Cells[mid].Bed += 82;
            var after = Fit();
            int toe = source+3*Side;
            Require(before.Length == 2 && after.Length == 2 &&
                    before[0].Source == source && after[0].Source == source &&
                    before[0].Cell == toe && after[0].Cell == toe &&
                    after[0].At.Distance(before[0].At) > .05f &&
                    before[1].Source == source+gap && before[1].Equals(after[1]),
                    "Changing a middle reach did not redirect its own fall");

            // Tip two tall plates onto the transverse grade. Nearly
            // straight creases challenge both the order of the horizon
            // edges and the accuracy of the fitted collision planes.
            cells[mid].BedCm -= 82;
            for (int z = -2; z < levels.Length-2; z++)
            for (int x = -3; x <= 3; x++)
                cells[source+x+z*Side].BedCm -= (short)(43*x);
            var bank = new LayerMap<LandCell>(cells);
            CheckCrease(.74f,25,48);
            CheckCrease(1.044f,5,196);
            void CheckCrease(float radius, int turn, float offset)
            {
                float angle = turn*PI/128;
                var fall = new SiteRecord
                {
                    Kind = Feature.Boulder, Why = Cause.Rockfall, Source = source,
                    Direction = new Point(Sin(angle),Cos(angle)), At = At(toe),
                    Y = cells[toe].BedCm/100f, Radius = radius, Height = 1.51f*radius
                };
                var frame = new Geography(new Point(-offset,offset*.37f),new Point(.6f,.8f));
                var r = new RockProfile(fall,frame,bank);
                var j = r.Joints;
                var crest = j[j.Sides];
                Point approach = crest.At-r.Axis*(3*radius);
                float above = crest.Y+.05f, below = crest.Y-.05f;
                Require(!j.Blocks(approach,crest.At,.03f,above) &&
                        j.Blocks(approach,crest.At,.03f,above,below-above) &&
                        j.Blocks(crest.At,approach,.03f,below,above-below) &&
                        !j.Blocks(crest.At,approach,.03f,above,above-below),
                        "A sloping bearing missed a rock or struck a buried crest");
                Point side = (j[0].At+j[1].At)*.5f;
                Point outward = (j[0].At-j[1].At).Right.Unit;
                Point heel = side+outward*.4f, tip = side+outward*.02f;
                float ground = fall.Y-2;
                Require(j.Blocks(heel,tip,.1f,ground) &&
                        !j.Blocks(heel,tip,.1f,ground,0,-.1f) &&
                        !j.Blocks(tip,heel,0,ground,0,.1f),
                        "A tapered tip failed to clear a face past its heel");
                for (int i = 0; i < 3*j.RoofFaces; i += 3)
                {
                    var a = j[j.Index(i)];
                    var b = j[j.Index(i+1)];
                    var c = j[j.Index(i+2)];
                    Require((b.At-a.At).Right.Dot(c.At-a.At) > 0 &&
                            Abs(r.Roof(a.At)-a.Y) < .0005f && Abs(r.Roof(b.At)-b.Y) < .0005f &&
                            Abs(r.Roof(c.At)-c.Y) < .0005f,"A straight crease broke the falling plate");
                }
            }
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

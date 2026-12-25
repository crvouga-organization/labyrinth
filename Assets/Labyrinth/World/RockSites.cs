using System;
using System.Collections.Generic;
using System.Threading;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;
using static System.MathF;
using static Labyrinth.World.Terrain;

namespace Labyrinth.World
{
    // The source identifies the material before detachment, including for a
    // fragment that now rests on different rock. Each footprint stays within
    // its half-cell and the underground end of a recess takes a second cell.
    internal sealed class RockSites
    {
        readonly Terrain land;
        readonly LandCell[] map;
        readonly List<SiteRecord> faces = new List<SiteRecord>();
        readonly HashSet<int> exposed = new HashSet<int>();
        readonly bool[] occupied = new bool[Length];
        readonly List<SiteRecord> sites = new List<SiteRecord>();
        readonly List<(SiteRecord Lip, float Discharge)> outlets = new List<(SiteRecord, float)>();
        readonly List<(SiteRecord Block, Point Axis, float Spread, float Energy)> falls =
            new List<(SiteRecord, Point, float, float)>();
        int caverns;

        RockSites(Terrain land, LandCell[] map)
        {
            this.land = land;
            this.map = map;
        }

        internal static SiteRecord[] Fit(Terrain land, LandCell[] map, CancellationToken token)
        {
            var rocks = new RockSites(land, map);
            for (int i = 0; i < Length; i++)
            {
                if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
                if ((map[i].Form & Landform.Cliff) != 0) rocks.Dissolve(i);
            }
            rocks.Capture();
            rocks.caverns = rocks.sites.Count;
            for (int i = 0; i < Length; i++)
            {
                if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
                if ((map[i].Form & Landform.Channel) != 0) rocks.Stream(i);
                if ((map[i].Form & Landform.Cliff) == 0 || rocks.occupied[i]) continue;
                rocks.Shed(i);
                rocks.Expose(i);
            }
            rocks.Join();
            rocks.Talus();
            return rocks.sites.ToArray();
        }

        bool Record(int source, Point at, Point direction, float radius, float height, Feature kind, Cause why)
        {
            int i = SurveyGrid.Index(at);
            if (occupied[i] || (kind != Feature.Outcrop && at.Distance(At(i)) + radius >= 0.5f * Step))
                throw new InvalidOperationException("Overlapping geological roots");
            // Protect a rock pillar between neighbouring throats, including
            // the flared approach outside each lip.
            int tunnels = kind == Feature.Cavern ? sites.Count : caverns;
            for (int j = 0; j < tunnels; j++)
            {
                SiteRecord other = sites[j];
                Point back = At(other.Source), entry = other.At + other.Direction * (1.3f * other.Radius);
                float span = radius + other.Radius + 0.7f;
                if (Segment(at, entry, back) < span) return false;
                if (kind != Feature.Cavern) continue;
                Point lip = at + direction * (1.3f * radius);
                if (Segment(At(source), entry, back) < span || Segment(lip, entry, back) < span ||
                    Segment(entry, lip, At(source)) < span || Segment(back, lip, At(source)) < span)
                    return false;
            }
            occupied[i] = true;
            sites.Add(new SiteRecord
            {
                At = at, Y = land.Sample(at, true).Y, Direction = direction, Radius = radius, Height = height,
                Kind = kind, Subtype = (byte)map[source].Rock, Why = why, From = Epoch.Land, Source = source
            });
            return true;
        }

        // A centred derivative keeps the measured transverse slope even
        // when the drainage graph can send water down only one edge.
        Point Descent(int i) => new Point(map[i-1].Height - map[i+1].Height,
                                           map[i-Size].Height - map[i+Size].Height) * (.5f / Step);

        // Fit dry outlets before choosing among them. The lip follows the
        // flank toward lower ground. Radius and height respond separately
        // to contributing area, available head and strength of the cap.
        void Dissolve(int source)
        {
            ref LandCell roof = ref map[source];
            if (roof.Rock != Lithology.Limestone || roof.Resistance < 100 || roof.Catchment < 4) return;
            int lip = roof.Downstream;
            ref LandCell foot = ref map[lip];
            if (foot.Depth > 0 || foot.Catchment == 0 ||
                (foot.Form & (Landform.Cliff | Landform.Beach)) != 0 ||
                roof.BedCm - foot.BedCm < 300) return;
            Point fall = (At(lip) - At(source)).Unit;
            float head = roof.Height - foot.Height;
            float supply = MathF.Sqrt(roof.Catchment);
            float radius = MathF.Min(1.64f, .74f + .1f * supply + .063f * head);
            float shear = Descent(lip).Dot(fall.Right);
            float scour = Saturate((head - 3) * .26f + supply * .074f);
            Point drift = fall * (.15f + .55f * scour) + fall.Right * (2.1f * shear);
            Point at = At(lip) + drift * MathF.Min(1, (Step / 2 - radius - .04f) / drift.Length);
            Point outward = (at - At(source)).Unit;
            Surface sill = land.Sample(at, true);
            float apron = MathF.Min(at.Distance(At(source)) * .5f, radius * 1.3f);
            // Reject a wet approach or a drop with no dry footing outside
            // the cut. Test a swept centre strip in both directions.
            for (int side = -1; side <= 1; side++)
            {
                Point start = at + outward.Right * (.34f * side);
                for (int step = 0; step <= 4; step++)
                {
                    float run = (apron + .4f) * (.25f * step);
                    Surface floor = land.Sample(start + outward * run, true);
                    if (floor.Depth > 0 || MathF.Abs(floor.Y - sill.Y) > .35f + run * .43f) return;
                }
            }
            float clearance = 1.81f + head * .122f + supply * .092f + roof.Resistance * .0008f;
            float cover = .55f + radius * .30f;
            for (int depth = -1; depth <= 1; depth++)
            for (int side = -3; side <= 3; side++)
            {
                Point p = At(source) + outward * depth + outward.Right * (side * (radius + .36f) / 3);
                Surface rock = land.Sample(p, true);
                if (rock.Depth > 0) return;
                clearance = MathF.Min(clearance, rock.Y - sill.Y - cover);
            }
            if (clearance < 1.9f) return;
            float gradient = (roof.Height - sill.Y) / at.Distance(At(source));
            var outlet = new SiteRecord
            {
                At = at, Direction = outward, Source = source, Radius = radius, Height = clearance
            };
            outlets.Add((outlet, supply * gradient * radius * clearance));
        }

        // Larger openings capture the supply from adjoining fissures.
        // Compare unmodified candidates so removing one roof has a bounded
        // area of influence. Capture extends over the depth of each joint
        // and its two shoulders. A wider bore draws from a larger face.
        void Capture()
        {
            foreach (var (lip, discharge) in outlets)
            {
                float depth = lip.At.Distance(At(lip.Source));
                bool captured = false;
                foreach (var other in outlets)
                {
                    SiteRecord next = other.Lip;
                    if (other.Discharge < discharge || other.Discharge == discharge && next.Source >= lip.Source)
                        continue;
                    float reach = depth + next.At.Distance(At(next.Source)) + 3 * (lip.Radius + next.Radius);
                    if (lip.At.Distance(next.At) >= reach) continue;
                    captured = true;
                    break;
                }
                if (captured || !Record(lip.Source, lip.At, lip.Direction, lip.Radius, lip.Height,
                                        Feature.Cavern, Cause.Dissolution)) continue;
                occupied[lip.Source] = true;
                map[lip.Cell].Form |= Landform.Cave;
            }
        }

        void Stream(int i)
        {
            ref LandCell reach = ref map[i];
            int source = -1;
            foreach (int step in Drainage.Edges)
            {
                int n = i + step;
                if (map[n].Downstream != i) continue;
                if (source < 0 || map[n].Catchment > map[source].Catchment) source = n;
            }
            if (source < 0) return;
            ref LandCell up = ref map[source];
            Point incoming = (At(i) - At(source)).Unit;
            if (up.Depth == 0)
            {
                // A permeable bed issues at a headwater cut. A pool overflow
                // or a tributary confluence is not a groundwater emergence.
                if (up.BedCm <= reach.WaterCm || up.Catchment < 64 ||
                    !(up.Rock == Lithology.Limestone || up.Rock == Lithology.Sandstone ||
                      up.Rock == Lithology.Basalt)) return;
                foreach (int step in Drainage.Edges)
                    if (map[i+step].Downstream == i && map[i+step].Depth > 0) return;
                if (Record(source, At(i), incoming, MathF.Min(0.84f, reach.Depth), reach.Depth,
                           Feature.Spring, Cause.Seepage)) reach.Form |= Landform.Spring;
                return;
            }
            if ((up.Form & Landform.Channel) == 0 || up.Resistance < 125) return;
            int nout = reach.Downstream;
            float before = (up.WaterCm - reach.WaterCm) / At(source).Distance(At(i));
            float after = (reach.WaterCm - map[nout].WaterCm) / At(i).Distance(At(nout));
            if (before < 12 || after * MathF.Sqrt(reach.Catchment) >= 0.42f * before * MathF.Sqrt(up.Catchment))
                return;
            // As the channel flattens, transport loses competence. The inside
            // of a bend receives the coarse fraction of the upstream bed.
            Point flow = (At(nout) - At(i)).Unit;
            // Contributing area stands for the flood discharge that
            // transported this fragment. The permanent stage still
            // determines whether its crown now stands above the water.
            float radius = MathF.Min(.54f, .14f + (before-after)*.014f + MathF.Sqrt(up.Catchment)*.004f);
            float loss = Saturate((before - after) / before);
            float cross = Rules.Clamp(Descent(i).Dot(flow.Right), -1, 1);
            Point bar = At(i) + flow * (loss * radius) -
                        flow.Right * (.47f * incoming.Dot(flow.Right) + .48f * cross);
            if (Supported(bar, radius, true))
                Record(source, bar, incoming, radius, radius * (.93f + .36f * loss),
                       Feature.Boulder, Cause.Deposition);
        }

        const float Arrest = .36f;

        void Shed(int source)
        {
            ref LandCell face = ref map[source];
            int wear = land.Cells[source].Rock - face.BedCm;
            if (wear < 18 || face.Resistance < 85 || face.SoilCm > 16) return;
            int stop = face.Downstream;
            float fall = face.Height - map[stop].Height;
            if (fall < 0.75f * At(source).Distance(At(stop))) return;
            // Trace the steepest connected descent until friction arrests the
            // block. Exclude submerged toes and blocks still in transit.
            for (int steps = 0; steps < 4; steps++)
            {
                ref LandCell toe = ref map[stop];
                if (toe.Depth > 0 || toe.Catchment == 0) return;
                int n = toe.Downstream;
                float slope = (toe.Height - map[n].Height) / At(stop).Distance(At(n));
                if (slope > Arrest) { stop = n; continue; }
                if (occupied[stop] || (toe.Form & Landform.Cliff) != 0) return;
                float distance = At(source).Distance(At(stop));
                if (face.Height - toe.Height < distance * 0.49f) return;
                // At most a quarter of the volume stripped off the 16 m²
                // source footprint survives in one coherent clast.
                // Average the stripped section under the scar. A hard
                // remnant beside a narrow groove cannot supply the same
                // mass as a whole sheet stripped to the centre depth.
                Point lip = At(source);
                Point flank = Descent(source).Unit.Right * (Step * .5f);
                float skin = .01f * wear;
                float left = Min(skin, Max(0, land.RockAt(lip - flank).Loss));
                float right = Min(skin, Max(0, land.RockAt(lip + flank).Loss));
                float volume = .25f * (left + 2*skin + right) * Step * Step * face.Resistance / (4 * 255);
                float radius = MathF.Min(1.22f, MathF.Pow(volume * 0.235f, 1f / 3));
                Point at = Rest(source, stop, slope, ref radius, out float height, out Point axis);
                if (!Seat(stop, ref at, radius)) return;
                float drop = face.Height - toe.Height;
                float spread = radius + drop * (.09f + .055f * (1 - face.Resistance / 255f));
                var block = new SiteRecord
                {
                    At = at, Direction = (at - At(source)).Unit, Source = source, Radius = radius, Height = height
                };
                falls.Add((block, axis, spread, drop * radius * radius * height));
                return;
            }
        }

        // Integrate the left and right halves of the exposed scar
        // as two tapered prisms. The centroid follows the larger loss
        // along strike while the surviving skin limits thickness.
        Point Release(int source, float radius, Point slope, out float ratio)
        {
            LandCell face = map[source];
            float skin = .01f*(land.Cells[source].Rock-face.BedCm);
            Point flank = slope.Unit.Right*(Step*.5f);
            float left = Max(0,land.RockAt(At(source)-flank).Loss);
            float right = Max(0,land.RockAt(At(source)+flank).Loss);
            float section = left+2*skin+right;
            float joint = face.Rock == Lithology.Shale ? .38f :
                          face.Rock is Lithology.Sandstone or Lithology.Tuff ? .47f : .63f;
            joint += .21f*face.Resistance/255;
            ratio = Min(joint,skin/(Sqrt(1+slope.Squared)*2*radius));
            return flank*(2*(right-left)/(3*section));
        }

        // Approximate a rolling clast by its long and short half axes.
        // Measure energy per unit weight as metres of fall above the
        // arresting grade. Each change of bearing loses the component
        // normal to the next bed. Keep the transverse grade between
        // soundings even where the drainage graph takes a straight line.
        Point Rest(int source, int stop, float slope, ref float radius, out float height, out Point axis)
        {
            Point release = Descent(source);
            Point offset = Release(source,radius,release,out float ratio);
            Point path = (At(stop)-At(source)).Unit, normal = path.Right;
            float energy = 0, across = 0, grade = 0, setback = 0;
            float rolled = -offset.Dot(path)/Sqrt(1+release.Squared);
            Point last = default;
            for (int i = source; i != stop;)
            {
                int n = map[i].Downstream;
                Point edge = At(n)-At(i);
                float run = edge.Length;
                float fall = map[i].Height-map[n].Height;
                float pitch = fall/run;
                if (i != source)
                {
                    float tangent = Max(0,last.Dot(edge.Unit)+grade*pitch);
                    energy *= tangent*tangent/((1+grade*grade)*(1+pitch*pitch));
                    // Intersect the incoming and outgoing grades.
                    // Only the normal component arrests the fall.
                    // Weight the offset by the sine of the change in
                    // angle. The grade difference cancels, so a smooth
                    // transition cannot move a block by an entire cell.
                    if (n == stop && grade > pitch)
                        setback = run*(grade-pitch)/Sqrt((1+grade*grade)*(1+slope*slope));
                }
                float approach = setback > 0 ? grade : pitch;
                float grip = 1-.42f*Saturate(map[n].SoilCm*.01f/radius);
                float rebound = (ratio + map[n].Resistance/255f)*.5f;
                energy += Max(0,fall-setback*slope-Arrest*(run-setback));
                energy *= rebound*rebound*grip;
                across += (Descent(i)+Descent(n)).Dot(normal)*(.19f*(run-setback));
                // The free flight over a steep drop makes no turns
                // against the bed. Use the horizontal advance projected
                // onto the slope for the part in rolling contact.
                // Loose cover shears under the bearing. Treat the
                // fraction of rebound lost to yielding soil as sliding
                // distance that does not turn the block.
                rolled += (run-setback)*grip/Sqrt(1+approach*approach);
                last = edge.Unit;
                grade = pitch;
                i = n;
            }

            float burial = Saturate(map[stop].SoilCm*.01f/radius);
            float toe = energy / (1.1f-.3f*ratio+.48f*burial-slope);
            rolled += toe*Sqrt(1+slope*slope);
            // A quarter turn moves the centre from one bearing to
            // the next. At rest the vertical through the centre must
            // still fall inside the foot. Otherwise tip the last edge.
            float thin = radius*ratio;
            float stride = radius+thin;
            int turns = (int)(rolled/stride);
            bool upright = (turns & 1) != 0;
            float bearing = upright ? thin : radius;
            float arm = upright ? radius : thin;
            if (rolled-turns*stride > bearing-arm*slope)
            {
                turns++;
                upright = !upright;
            }
            // A steep toe tips a thin edge over the next bearing.
            if (upright && ratio < Max(slope,Descent(stop).Length))
            {
                turns++;
                upright = false;
            }
            // At rest the last supporting edge places the centre.
            // Convert the remaining part of the turn back to plan.
            float travel = toe-setback + (turns*stride-rolled)/Sqrt(1+slope*slope);
            height = (upright ? radius : thin)*(1.61f-.58f*burial);
            // The long face points along the run or back at the
            // source after a half turn. On edge the remaining
            // horizontal span lies across the last part of the fall.
            Point towards = last+Descent(stop);
            towards = towards.Squared > .0001f ? towards.Unit : path;
            axis = upright ? towards.Right : towards;
            if ((turns & 2) != 0) axis = -axis;
            if (upright) radius *= Sqrt(ratio);
            Point drift = last*travel + normal*across + offset;
            // The fall line identifies the receiving cell. Limit
            // the offset continuously by the available space.
            float room = .5f*Step-radius-.045f;
            return At(stop)+drift*(room/Sqrt(room*room+drift.Squared));
        }

        // A block touching a bank too steep to hold it can slip
        // farther downhill until all four edges find support. Never
        // cross water or another footprint on the way to a seat.
        bool Seat(int stop, ref Point at, float radius)
        {
            if (Supported(at, radius, false)) return true;
            Point downhill = Descent(stop).Unit;
            Surface start = land.Sample(at,true);
            if (start.Depth > 0) return false;
            float stride = radius*.5f;
            for (int step = 1; step <= 4; step++)
            {
                Point contact = at + downhill*(step*stride);
                if (contact.Distance(At(stop))+radius > Step*.5f-.045f) return false;
                Surface shelf = land.Sample(contact,true);
                if (shelf.Depth > 0 || shelf.Y >= start.Y) return false;
                if (!Supported(contact,radius,false)) { start = shelf; continue; }
                at = contact;
                return true;
            }
            return false;
        }

        // A diagonal scarp can cross several cells between viable
        // seats. Allow a sheet to span up to its smaller exposed drop
        // along strike, provided the same steep bed continues between
        // the releases. Sample at half a sounding to catch a saddle.
        bool SameFace(SiteRecord a, SiteRecord b, Point gap)
        {
            LandCell first = map[a.Source], last = map[b.Source];
            if (first.Rock != last.Rock) return false;
            float reach = Min(first.Height-map[a.Cell].Height, last.Height-map[b.Cell].Height);
            if (gap.Squared > reach*reach) return false;
            Point face = (Descent(a.Source)+Descent(b.Source)).Unit;
            if (Abs(face.Dot(gap.Unit)) > .5f) return false;
            int count = (int)Ceiling(gap.Length/(Step*.5f));
            for (int k = 1; k < count; k++)
            {
                int i = SurveyGrid.Index(At(a.Source)+gap*((float)k/count));
                if (map[i].Rock != first.Rock || Descent(i).Dot(face) < Arrest) return false;
            }
            return true;
        }

        // A continuous slip can cover several adjacent soundings.
        // Compare trajectories before release. Within a coherent sheet
        // the strongest local fall keeps its core. Confined neighbours
        // grind to fines. At a free edge a chip can escape sideways.
        void Talus()
        {
            foreach (var (block, axis, spread, energy) in falls)
            {
                SiteRecord obstacle = default;
                float impact = energy;
                bool left = false, right = false, struck = false;
                foreach (var other in falls)
                {
                    SiteRecord b = other.Block;
                    if (block.Source == b.Source) continue;
                    bool stronger = other.Energy > energy ||
                                    other.Energy == energy && b.Source < block.Source;
                    if (block.Cell == b.Cell)
                    {
                        if (!stronger) continue;
                        impact = float.PositiveInfinity;
                        break;
                    }
                    Point gap = At(b.Source) - At(block.Source);
                    bool adjacent = gap.Squared <= Step * Step * 2;
                    float parallel = block.Direction.Dot(b.Direction);
                    if (parallel < .74f || !adjacent && !SameFace(block, b, gap)) continue;
                    Point apart = b.At - block.At;
                    float flank = gap.Dot(block.Direction.Right);
                    float span = adjacent ? Step * 1.5f : gap.Length + Step*.5f;
                    bool joined = parallel > .91f && gap.Dot(apart) > 0 &&
                                  apart.Length < span && MathF.Abs(flank) > .4f * Step;
                    if (joined)
                    {
                        left |= flank < 0;
                        right |= flank > 0;
                    }
                    else if (apart.Length >= spread + other.Spread) continue;
                    if (!stronger || struck && other.Energy <= impact) continue;
                    struck = true;
                    impact = other.Energy;
                    obstacle = b;
                }
                float ratio = energy / impact;
                if (ratio < .24f || struck && left && right) continue;
                Point at = block.At, bearing = axis;
                float radius = block.Radius, height = block.Height;
                if (struck)
                {
                    float retained = .36f + .32f * ratio;
                    Point drift = (at - obstacle.At).Unit * (radius * (1.51f - retained));
                    if (drift.Squared > .0001f) bearing = drift.Unit;
                    radius *= retained;
                    // A side fracture can cut through a thin plate
                    // without thinning it again. Limit the standing
                    // chip to the diameter of its remaining footprint.
                    height = Min(height,2*radius);
                    Point offset = at - At(block.Cell) + drift;
                    at = At(block.Cell) + offset * MathF.Min(1, (Step / 2 - radius - .045f) / offset.Length);
                    if (!Supported(at, radius, false)) continue;
                }
                if (Record(block.Source, at, bearing, radius, height,
                           Feature.Boulder, Cause.Rockfall)) map[block.Cell].Form |= Landform.Talus;
            }
        }

        bool Supported(Point at, float radius, bool water)
        {
            Surface center = land.Sample(at, true);
            if ((center.Depth > 0) != water) return false;
            for (int k = 0; k < Bearings.Length; k += 4)
            {
                Surface edge = land.Sample(at + Bearings[k] * radius, true);
                if ((edge.Depth > 0) != water || MathF.Abs(edge.Y - center.Y) > radius * 0.58f) return false;
            }
            return true;
        }

        // Compare the shoulders above and below this scarp. Weight rises
        // along the whole fall line rather than following one drainage edge.
        // A weaker or more deeply eroded neighbour leaves a resistant shelf.
        void Expose(int i)
        {
            ref LandCell bed = ref map[i];
            if (bed.Resistance < 138 || bed.SoilCm > 9) return;
            Point slope = Descent(i), face = slope.Unit;
            if (face.Squared < .1f) return;
            Point strike = face.Right;
            float rise = 0, fall = 0, top = 0, foot = 0, weight = 0, wear = 0;
            float drag = 0;
            foreach (int step in Adjacent)
            {
                int j = i + step;
                ref LandCell other = ref map[j];
                Point edge = At(j) - At(i);
                float run = edge.Length;
                float along = edge.Dot(strike) / run, down = edge.Dot(face) / run;
                float grade = (bed.Height - other.Height) / run;
                float relief = (bed.Resistance - other.Resistance) * .01f;
                float cut = (land.Cells[j].Rock - other.BedCm) * .01f;
                float side = along * along * MathF.Abs(along);
                float w = down * down * MathF.Abs(down);
                drag += side * along * (relief - .83f * grade + .39f * cut);
                if (down < 0)
                {
                    rise -= w * grade;
                    top += w * relief;
                }
                else
                {
                    weight += w;
                    fall += w * grade;
                    foot += w * relief;
                    wear += w * cut;
                }
            }
            float scar = (land.Cells[i].Rock - bed.BedCm) * .01f;
            float convex = (fall - rise) / weight;
            float stripped = MathF.Max(0, wear / weight - scar);
            float contrast = MathF.Max(.42f * top, foot) / weight;
            float strength = (bed.Resistance / 255f - .42f) * 2.1f;

            // Second differences, metres per grid interval squared.
            // Project the local curvature along strike. A planar cliff
            // alone supplies no extra ledge, however steep. A resistant
            // contact, convex spur or twisting fold can stand in relief.
            float xx = 2 * bed.Height - map[i-1].Height - map[i+1].Height;
            float zz = 2 * bed.Height - map[i-Size].Height - map[i+Size].Height;
            float ne = bed.Height - .5f*(map[i+Size+1].Height + map[i-Size-1].Height);
            float nw = bed.Height - .5f*(map[i+Size-1].Height + map[i-Size+1].Height);
            float xz = (ne-nw)*.5f;
            Point turn = new Point(xx*strike.X + xz*strike.Z, xz*strike.X + zz*strike.Z);
            float rake = turn.Dot(face);
            // A scarp may be much sharper than a parabolic section.
            // Match the diagonal measurements as well as both cardinals.
            // Otherwise the change of pitch across a diagonal rim also
            // registers as a spur at every sounding along its length.
            float oblique = 2 * strike.X * strike.Z;
            float bend = turn.Dot(strike) + .5f*oblique*oblique*(ne+nw-xx-zz);
            float spur = MathF.Max(0, bend) + .34f * MathF.Abs(rake);
            // A ridge sloping away on both sides has little free
            // face in a single direction. Its summit is already present
            // in the ground. Measure how much of the slope continues
            // through the sounding before crediting a second projection.
            float flank = Saturate(slope.Length / bed.Slope);
            float release = Saturate(.26f*spur + .96f*MathF.Max(0,convex) + .63f*stripped);
            float reliefM = contrast * (.14f + .12f * bed.Slope + .78f * release) +
                            flank * flank * ((.34f + .19f * strength) * spur + .38f * convex) +
                            .17f * stripped - .06f * MathF.Sqrt(bed.Catchment);
            if (reliefM < .65f) return;

            // The exposed edge retreats toward the uphill contact where
            // cover is stripped. Unequal retreat at either end kinks the
            // joint and moves the attached core along strike.
            float retreat = .38f * scar + .62f * convex + .52f * (top - foot) / weight - .46f * spur;
            Point offset = face * (.25f - retreat) - strike * (.65f * drag + .37f * rake);
            Point at = At(i) + offset * (1.1f / (1 + offset.Length));
            if (land.Sample(at, true).Depth > 0) return;
            Point axis = (strike - face * (.36f * rake + .32f * drag)).Unit;
            float cover = MathF.Max(0, -scar) + .01f * bed.SoilCm;
            float height = .18f + 1.56f * (reliefM - .58f) / (reliefM + .29f) - cover;
            if (height < .19f) return;
            exposed.Add(i);
            faces.Add(new SiteRecord
            {
                Source = i, At = at, Direction = axis, Height = height,
                Why = scar > 0 ? Cause.Erosion : Cause.Uplift
            });
        }

        // Stay close enough to a continuing bed to share a joint.
        // Two opposite neighbours brace the core between them.
        void Join()
        {
            int first = sites.Count;
            foreach (var face in faces)
            {
                int i = face.Source;
                bool Abuts(int j) => exposed.Contains(j) && map[j].Rock == map[i].Rock;
                float Brace(float shift, int step)
                {
                    bool low = Abuts(i-step), high = Abuts(i+step);
                    if (low && high) return .14f * shift;
                    if (low || high) return .35f * shift + (low ? -.39f : .39f);
                    return shift;
                }
                float trend = 0, weight = 1;
                foreach (int step in Adjacent)
                {
                    int j = i + step;
                    if (!Abuts(j)) continue;
                    float hold = MathF.Max(0, Descent(j).Unit.Dot(Descent(i).Unit));
                    float rise = map[j].Height - map[i].Height;
                    trend += rise * hold;
                    weight += hold;
                }
                trend /= weight;
                float relief = MathF.Max(.085f, .64f * face.Height + .15f * trend);
                Point offset = face.At - At(i) + face.Direction.Right * (.27f * trend);
                offset *= MathF.Min(1, 1.15f / offset.Length);
                Point at = At(i) + new Point(Brace(offset.X, 1), Brace(offset.Z, Size));
                if (land.Sample(at, true).Depth > 0) at = face.At;
                Record(i, at, face.Direction, JointBlock.SectionReach, relief, Feature.Outcrop, face.Why);
            }
            var beds = new LayerMap<LandCell>(map, sites.ToArray());
            for (int j = first; j < sites.Count; j++)
                sites[j] = JointBlock.MeasureBed(sites[j], beds);
        }
    }
}

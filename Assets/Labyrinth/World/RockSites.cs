using System;
using System.Collections.Generic;
using System.Threading;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;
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
        readonly bool[] occupied = new bool[Length];
        readonly List<SiteRecord> sites = new List<SiteRecord>();
        int caverns;

        RockSites(Terrain land, LandCell[] map) { this.land = land; this.map = map; }

        internal static SiteRecord[] Fit(Terrain land, LandCell[] map, CancellationToken token)
        {
            var rocks = new RockSites(land, map);
            for (int i = 0; i < Length; i++)
            {
                if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
                if ((map[i].Form & Landform.Cliff) != 0) rocks.Dissolve(i);
            }
            rocks.caverns = rocks.sites.Count;
            for (int i = 0; i < Length; i++)
            {
                if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
                if ((map[i].Form & Landform.Channel) != 0) rocks.Stream(i);
                if ((map[i].Form & Landform.Cliff) == 0 || rocks.occupied[i]) continue;
                rocks.Shed(i);
                rocks.Expose(i);
            }
            return rocks.sites.ToArray();
        }

        bool Record(int source, Point at, Point direction, float radius, float height, Feature kind, Cause why)
        {
            int i = SurveyGrid.Index(at);
            if (occupied[i] || at.Distance(At(i)) + radius >= 0.5f * Step)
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

        // Use only an actual downhill water path through a soluble face.
        // The lip is the floor datum. The roof section is one facet inland.
        void Dissolve(int source)
        {
            ref LandCell roof = ref map[source];
            if (occupied[source] || roof.Rock != Lithology.Limestone || roof.Resistance < 100 ||
                roof.Catchment < 4) return;
            int lip = roof.Downstream;
            ref LandCell foot = ref map[lip];
            if (occupied[lip] || foot.Depth > 0 || foot.Catchment == 0 ||
                (foot.Form & (Landform.Cliff | Landform.Beach)) != 0 ||
                roof.BedCm - foot.BedCm < 300) return;
            Point at = At(lip), outward = (at - At(source)).Unit;
            Surface floor = land.Sample(at + outward * 1.5f, true);
            if (floor.Depth > 0 || MathF.Abs(floor.Y - foot.Height) > 0.68f) return;
            float radius = MathF.Min(1.65f, 0.76f + 0.07f * MathF.Sqrt(roof.Catchment));
            float clearance = 2.65f;
            // Require cover over the whole throat and a margin on both sides.
            float cover = 0.55f + radius * 0.30f;
            for (int depth = -1; depth <= 1; depth++)
            for (int side = -1; side <= 1; side++)
            {
                Point p = At(source) + outward * depth + outward.Right * (side * (radius + 0.36f));
                Surface rock = land.Sample(p, true);
                if (rock.Depth > 0) return;
                clearance = MathF.Min(clearance, rock.Y - foot.Height - cover);
            }
            if (clearance < 1.85f) return;
            if (!Record(source, at, outward, radius, clearance, Feature.Cavern, Cause.Dissolution)) return;
            occupied[source] = true;
            foot.Form |= Landform.Cave;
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
            float radius = MathF.Min(0.49f, 0.22f + (before - after) * 0.005f);
            Point bar = At(i) + flow.Right * (-0.47f * incoming.Dot(flow.Right));
            if (Supported(bar, radius, true))
                Record(source, bar, incoming, radius, radius * 1.28f, Feature.Boulder, Cause.Deposition);
        }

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
                if (slope > 0.36f) { stop = n; continue; }
                if (occupied[stop] || (toe.Form & Landform.Cliff) != 0) return;
                float distance = At(source).Distance(At(stop));
                if (face.Height - toe.Height < distance * 0.49f) return;
                // At most a quarter of the volume stripped off the 16 m²
                // source footprint survives in one coherent clast.
                float volume = wear * 0.16f * face.Resistance / (4 * 255);
                float radius = MathF.Min(1.22f, MathF.Pow(volume * 0.235f, 1f / 3));
                Point at = At(stop) + (At(n) - At(stop)).Unit * (slope * 1.55f);
                if (!Supported(at, radius, false)) return;
                if (Record(source, at, (at - At(source)).Unit, radius, 1.56f * radius,
                           Feature.Boulder, Cause.Rockfall)) toe.Form |= Landform.Talus;
                return;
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

        void Expose(int i)
        {
            ref LandCell bed = ref map[i];
            if (bed.Resistance < 138 || bed.SoilCm > 9) return;
            // A connected ledge gets a projecting block at a prominence of
            // exposed relief. Adjacent samples of the same face stay terrain.
            int prominence = bed.Resistance * bed.Grade;
            foreach (int step in Adjacent)
            {
                int n = i + step;
                if ((map[n].Form & Landform.Cliff) == 0) continue;
                int other = map[n].Resistance * map[n].Grade;
                if (other > prominence || (other == prominence && n < i)) return;
            }
            Point face = (At(bed.Downstream) - At(i)).Unit;
            float radius = MathF.Min(1.78f, 0.62f + 0.004f * bed.Resistance);
            float height = MathF.Min(2.8f, 0.82f * bed.Slope + 0.28f);
            Record(i, At(i), face.Right, radius, height, Feature.Outcrop,
                   land.Cells[i].Rock > bed.BedCm ? Cause.Erosion : Cause.Uplift);
        }
    }
}

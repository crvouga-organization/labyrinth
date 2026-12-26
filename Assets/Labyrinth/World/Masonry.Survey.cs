using System;
using System.Collections.Generic;
using System.Threading;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;
using static Labyrinth.World.SiteRejected;

namespace Labyrinth.World
{
    internal sealed partial class Masonry
    {
        readonly BeforeTime survey;
        readonly int[] earthwork, bids;
        readonly float[] cut;

        internal Masonry(BeforeTime survey)
        {
            this.survey = survey;
            plan = survey.Plan;
            earthwork = new int[Count];
            bids = new int[Count];
            cut = new float[Count];
        }

        internal void RaiseDistrict(CancellationToken token)
        {
            Foundations();
            Haul();
            MeasureExposure();
            token.ThrowIfCancellationRequested();
            Passages();
            Doors(out Edge entry, out Edge gate, out Edge shortcut, out Edge sluice);
            Terrace();
            Finish(entry, gate, shortcut, sluice, Hand(gate), Hand(sluice));
            survey.FitBeds();
            Courts(entry, gate, shortcut, sluice);
        }

        // A bounded survey window keeps the carrying proof and fitted blocks
        // on the chart. Inside it a bay must pass the full 12 m footprint.
        void Foundations()
        {
            for (int i = 0; i < Count; i++)
            {
                Point p = At(i);
                if (MathF.Abs(p.X) > 84 || MathF.Abs(p.Z) > 84 || !Foundation(p)) continue;
                zone[i] = Lower;
                float mean = 0;
                foreach (Point d in Axes) mean += plan.Natural(p + d * 4).Y;
                // A level bed in whole 20 cm lifts, close to the local balance
                // of excavation and fill. The accessible ramps are fitted later.
                floor[i] = Quantize((mean + 4 * plan.Natural(p).Y) / 8, 5);
                float clearing = 0, track = 0;
                for (int x = -4; x <= 4; x += 4)
                for (int z = -4; z <= 4; z += 4)
                {
                    Point q = p + new Point(x, z);
                    cut[i] += MathF.Abs(plan.Natural(q).Y - floor[i]) / 9;
                    clearing += survey.Clearance(q) / 9;
                    track += survey.Trail(q) / 9;
                }
                var bank = survey.Ground(p);
                // Bids in equivalent centimetres of level haul. Deep soil
                // and weak foundations need more work, old trails less.
                earthwork[i] = Round(100 * (survey.Dressing(p) + 4 * cut[i] + 3 * clearing + 4 * (1 - BeforeTime.Bearing(bank)) +
                                            bank.Flood / 51f + 2 * (1 - track)));
            }

            // Site the paired catchment and storage courts where a 2 x 2
            // group sits inside dry shoulders. Prefer a protected hollow
            // with contributing ground and enough head to drain a collector.
            int best = int.MaxValue, basin = -1;
            for (int i = 0; i < Count; i++)
            {
                Point center = At(i) + new Point(Pitch / 2, Pitch / 2);
                if (center.Squared > 36 * 36) continue;
                int cost = Round(center.Length * 30);
                bool dry = true;
                for (int x = -1; x <= 2; x++)
                for (int z = -1; z <= 2; z++)
                {
                    int n = i + x + z * Side;
                    if (zone[n] == 0) dry = false;
                    if (x < 0 || x > 1 || z < 0 || z > 1) continue;
                    var ground = survey.Ground(At(n));
                    cost += earthwork[n] + ground.Wind - Math.Min(250, 6 * ground.Catchment);
                    foreach (int delta in Step)
                        cost -= Round(70 * Rules.Clamp(floor[n + delta] - floor[n], -1, 1));
                }
                if (dry && cost < best) { best = cost; basin = i; }
            }
            Unless(basin >= 0, "No dry catchment court and shoulders");
            zone[basin] = zone[basin + 1] = zone[basin + Side] = zone[basin + Side + 1] = Cistern;
        }

        int HaulCost(int a, int b)
        {
            float rise = MathF.Abs(floor[a] - floor[b]);
            return Pitch * 100 + (earthwork[a] + earthwork[b]) / 2 + Round(100 * (rise + 0.75f * rise * rise));
        }

        void Haul()
        {
            // Settle bays by the cost of getting dressed stone from the core
            // across dry, connected ground. A steep spur can lose to a distant
            // bench. Count net usable area after walls and turning clearances.
            int[] order = new int[Count];
            Array.Fill(bids, int.MaxValue);
            var open = new Frontier(Count);
            for (int i = 0; i < Count; i++)
                if (zone[i] == Cistern) open.Offer(i, bids[i] = 0);
            int available = 0;
            while (open.Count != 0)
            {
                int i = open.Take();
                if (zone[i] != Cistern) order[available++] = i;
                foreach (int step in Step)
                {
                    int n = i + step;
                    if (zone[n] != Lower) continue;
                    int bid = bids[i] + HaulCost(i, n);
                    if (bid < bids[n]) open.Offer(n, bids[n] = bid);
                }
            }
            const int usable = (Pitch - 3) * (Pitch - 3);
            const int minimum = (Proof.MinimumFloor + usable - 1) / usable;
            // Keep a quarter of the minimum floor available for laydown if
            // it costs at most a 100 m level haul. Reserve at least 26 bays
            // to turn loads outside the lock, up to a 200 m level haul.
            Unless(available >= minimum + 26, "Insufficient district haulage capacity");
            int inner = minimum;
            while (inner < available - 26 && inner < minimum + (minimum + 3) / 4 &&
                   bids[order[inner]] <= 10000) inner++;
            Array.Clear(zone, 0, zone.Length);
            for (int i = 0; i < Count; i++) if (bids[i] == 0) zone[i] = Cistern;
            for (int j = 0; j < available; j++)
            {
                int i = order[j];
                if (j >= inner + 40 && bids[i] > 20000) break;
                zone[i] = j < inner ? Upper : Lower;
            }
            KeepConnected(Upper, minimum);
            KeepConnected(Lower, 21);
        }

        // Cut the cheapest openings first. A second opening must remove a
        // long maintenance detour and be cheap enough to dress as a crossway.
        void Passages()
        {
            var cuts = new List<(int Cost, int Id)>();
            for (int i = 0; i < Count; i++)
            {
                if (zone[i] == 0) continue;
                for (int d = 0; d < 2; d++)
                {
                    var e = new Edge(i, d);
                    if (zone[i] != zone[e.To]) continue;
                    float sill = plan.Natural(e.Center).Y;
                    float step = MathF.Abs(sill - (floor[i] + floor[e.To]) / 2);
                    int cost = HaulCost(i, e.To) + Round(300 * step - 250 * survey.Trail(e.Center));
                    cuts.Add((cost, e.Id));
                }
            }
            cuts.Sort();
            var distance = new int[Count];
            var queue = new int[Count];
            foreach (var cutEdge in cuts)
            {
                var e = new Edge(cutEdge.Id / 4, cutEdge.Id % 4);
                int detour = Distance(e.From, distance, queue, e.To)[e.To];
                if (zone[e.From] == Cistern || detour < 0 ||
                    (detour >= 5 && detour * Pitch * 100 > 3 * cutEdge.Cost)) Open(e);
            }
        }

        bool Occupied(Point p)
        {
            int x = Round(p.X / Pitch) + Side / 2, z = Round(p.Z / Pitch) + Side / 2;
            return (uint)x < Side && (uint)z < Side && zone[z * Side + x] != 0;
        }

        // Measure the fall inland from the original inlet, averaging
        // every founded transect. The two-by-two cistern guarantees
        // at least two northbound runs. One metre of braking per 8 m
        // station costs as much as bringing the sled round the contour.
        float ReverseGrade()
        {
            float drop = 0, run = 0;
            for (int i = 0; i < Count - Side; i++)
            {
                if (zone[i] == 0 || zone[i + Side] == 0) continue;
                drop += floor[i] - floor[i + Side];
                run += Pitch;
            }
            return Rules.Clamp(drop / run, 0, 1f / 8);
        }

        int Apron(Edge e, float descent)
        {
            float cost = 0;
            for (int m = 2; m <= 30; m += 2)
            {
                Point p = e.Center - e.Normal * m;
                if (Occupied(p)) return int.MaxValue;
                var ground = plan.Natural(p);
                float climb = MathF.Abs(ground.Y - plan.Natural(p + e.Normal * 2).Y);
                if (ground.Depth > 0 || climb > 0.90f ||
                    plan.Natural(p - e.Normal.Right * 2).Depth > 0 ||
                    plan.Natural(p + e.Normal.Right * 2).Depth > 0) return int.MaxValue;
                cost += 4 * climb * climb + ground.Flood + survey.Clearance(p) - survey.Trail(p);
            }
            // Include the haul from the gate to storage in equivalent
            // 8 m stations. A low gate behind a ridge also costs a climb
            // above the sill and restraint on the descent. The common
            // seaward datum cancels when comparing apron ends.
            Point toe = e.Center - e.Normal * 30;
            float delivery = toe.Z * descent + bids[e.To] * 0.01f / 8;
            return Round(100 * (cost + floor[e.To] * 0.6f + delivery));
        }

        int Hand(Edge door)
        {
            float Work(int sign)
            {
                float sum = 0;
                for (int m = 4; m <= 11; m++)
                {
                    Point p = door.Center - door.Normal * m + door.Normal.Right * (sign * 2.5f);
                    sum += MathF.Abs(plan.Natural(p).Y - floor[door.From]) +
                           1 - BeforeTime.Bearing(survey.Ground(p));
                }
                return sum;
            }
            return Work(1) < Work(-1) ? 1 : -1;
        }

        void Doors(out Edge entry, out Edge gate, out Edge shortcut, out Edge sluice)
        {
            entry = gate = shortcut = sluice = default;
            var cuts = new List<Edge>();
            int approach = int.MaxValue, inner = int.MaxValue;
            float descent = ReverseGrade();
            for (int i = 0; i < Count; i++)
            for (int d = 0; d < 4; d++)
            {
                var e = new Edge(i, d);
                if (zone[i] == Lower && zone[e.To] == Upper) cuts.Add(e);
                if (zone[i] == Upper && zone[e.To] == Cistern)
                {
                    int cost = HaulCost(i, e.To) + earthwork[i];
                    if (cost < inner) { inner = cost; sluice = e; }
                }
                if (zone[i] != 0 || (uint)e.To >= Count || zone[e.To] != Lower) continue;
                int bid = Apron(e, descent);
                if (bid < approach) { entry = e; approach = bid; }
            }
            Unless(approach < int.MaxValue && inner < int.MaxValue, "No dry 30 m approach or inner lock");
            var lower = Distance(entry.To);
            var upper = Distance(sluice.From);
            int best = int.MaxValue;
            foreach (var a in cuts)
            {
                int behind = a.From - Step[a.Dir];
                if (zone[behind] != Lower || lower[a.From] < 4 || upper[a.To] < 4 ||
                    a.Center.Distance(sluice.Center) < 24) continue;
                int full = Math.Min(lower[a.From], lower[behind] + 1) + upper[a.To];
                foreach (var b in cuts)
                {
                    int direct = lower[b.From] + upper[b.To];
                    if (full - direct < Maze.MinimumSaving || a.Center.Distance(b.Center) < 24 ||
                        b.Center.Distance(sluice.Center) < 18) continue;
                    // A useful second passage beats the slow service way.
                    // Beyond twelve bays saved, prefer cheaper foundations.
                    int cost = HaulCost(a.From, a.To) + HaulCost(b.From, b.To) + earthwork[behind] +
                               direct * 210 + 300 * Math.Max(0, 12 - full + direct);
                    if (cost >= best) continue;
                    best = cost; gate = a; shortcut = b;
                }
            }
            Unless(best < int.MaxValue, "No economical pressure sill and independent return");
        }

        float BuiltHeight(Edge e, Point p, float left, float right)
        {
            int braces = Returns(e, left, right);
            int depth = Math.Min(shelter[e.From], shelter[e.To]);
            var ground = survey.Ground(p);
            float bearing = 4.25f + 2.5f * BeforeTime.Bearing(ground);
            float retained = RetainedHeight(depth, braces, floor[e.From], floor[e.To]);
            float top = bearing + retained + BondedCap(depth, braces, ground.Resistance);
            return MathF.Max(right - left < Pitch ? 6 : 4.25f, top);
        }
    }
}

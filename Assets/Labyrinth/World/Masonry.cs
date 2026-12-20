using System;
using System.Collections.Generic;
using System.Threading;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    // The graph is a construction tool. Only stone, apertures, working floors
    // and actual objects survive in the chart, never a player solution.
    internal sealed partial class Masonry
    {
        const int Side = 19, Count = Side * Side, Pitch = Stonework.Bay;
        const int ShelteredDepth = 3 * Pitch;
        const float Thickness = Stonework.Thickness;
        const byte Lower = 1, Upper = 2, Cistern = 3;
        static readonly int[] Step = { 1, Side, -1, -Side };
        readonly Plan plan;
        readonly Point approachFrom;
        readonly ulong seed;
        readonly byte[] zone = new byte[Count];
        readonly int[] links = new int[Count];
        readonly float[] floor = new float[Count];
        readonly int[] shelter = new int[Count];

        // The issued chart recipe keeps its original sequence and draws.
        // The epoch builder uses the measured bids in Masonry.Survey.
        Masonry(Plan plan, Point approachFrom)
        {
            this.plan = plan;
            this.approachFrom = approachFrom;
            seed = Rules.Stream(plan.Land.Seed, 601);
        }

        internal static void Build(Plan plan, CancellationToken token, Point? approach = null)
        {
            var works = new Masonry(plan, approach ?? plan.Port.Exit);
            works.Survey();
            token.ThrowIfCancellationRequested();
            works.Cut();
        }

        static Point At(int i) => new Point(i % Side - Side / 2, i / Side - Side / 2) * Pitch;
        readonly struct Edge
        {
            internal readonly int From, Dir;
            internal int To => From + Step[Dir];
            internal Point Normal => Axes[Dir];
            internal Point Center => At(From) + Normal * (Pitch / 2);
            internal int Id => From * 4 + Dir;
            internal Edge(int from, int dir) { From = from; Dir = dir; }
            internal bool Same(Edge e) => (From == e.From && To == e.To) || (From == e.To && To == e.From);
        }

        void Survey()
        {
            int cistern = 0;
            float bend = Signed(seed, 1) * 14;
            int sx = Signed(seed, 2) < 0 ? -1 : 1, sz = Signed(seed, 3) < 0 ? -1 : 1;
            var cost = new int[Count];
            int available = 0;
            float contour = 87 + Signed(seed, 4) * 8;
            for (int i = 0; i < Count; i++)
            {
                Point p = At(i);
                if (MathF.Abs(p.X) > 84 || MathF.Abs(p.Z) > 84 || !Foundation(p)) continue;
                floor[i] = plan.Natural(p).Y;
                Point q = new Point(p.X + bend * p.Z / 64, p.Z);
                float effort = q.Length + MathF.Abs(floor[i] - plan.Natural(default).Y) * 0.55f;
                if (effort > contour + 14 * Noise(seed + 1, p, 39)) continue;
                if ((p.X == 0 || p.X == sx * Pitch) && (p.Z == 0 || p.Z == sz * Pitch))
                {
                    zone[i] = Cistern;
                    cistern++;
                }
                else
                {
                    available++;
                    cost[i] = Round(100 * (effort - Noise(seed + 2, p, 43) * 10));
                    zone[i] = Lower;
                }
            }
            SiteRejected.Unless(cistern == 4, "No dry inner cistern court");
            // Grow a connected district by measured dry capacity. Allow for
            // stone thickness and turning space on two sides of a bay, then
            // retain a margin for branches, grades and tree trunks. The
            // finished collision footprint is checked separately in Proof.
            int usable = (Pitch - 3) * (Pitch - 3);
            int minimum = (Proof.MinimumFloor + usable - 1) / usable;
            int target = Math.Min(available - 26, minimum + 6 + (int)(Rules.Stream(seed, 12) % 7));
            SiteRejected.Unless(target >= minimum, "Not enough dry bays for two independent courts");
            var frontier = new Frontier(Count);
            void GrowFrom(int cell)
            {
                foreach (int delta in Step)
                {
                    int n = cell + delta;
                    if (zone[n] == Lower) frontier.Offer(n, cost[n]);
                }
            }
            for (int i = 0; i < Count; i++) if (zone[i] == Cistern) GrowFrom(i);
            for (int j = 0; j < target && frontier.Count != 0; j++)
            {
                int i = frontier.Take();
                zone[i] = Upper;
                GrowFrom(i);
            }
            KeepConnected(Upper, minimum);
            KeepConnected(Lower, 21);
            MeasureExposure();
        }

        // Salt and wind work inward from every broken edge, including ravines
        // in the middle of the masonry. Measure the protected depth in metres.
        void MeasureExposure()
        {
            int tail = 0;
            var wave = new int[Count];
            for (int i = 0; i < Count; i++)
                if (zone[i] == 0) wave[tail++] = i;
            for (int k = 0; k < tail; k++)
            foreach (int delta in Step)
            {
                int n = wave[k] + delta;
                if ((uint)n >= Count || zone[n] == 0 || shelter[n] != 0) continue;
                shelter[n] = shelter[wave[k]] + Pitch;
                wave[tail++] = n;
            }
        }

        bool Foundation(Point p)
        {
            if (!plan.Region.Contains(plan.Site.Frame.ToGeographic(p))) return false;
            float dry = survey == null ? Harbor.Deck : Harbor.Sea + 0.80f;
            for (int x = -6; x <= 6; x += 3)
            for (int z = -6; z <= 6; z += 3)
            {
                Point at = p + new Point(x, z);
                Surface s = plan.Natural(at);
                if (s.Depth > 0 || s.Y < dry ||
                    (x > -6 && MathF.Abs(s.Y - plan.Natural(at - East * 3).Y) > 1.44f) ||
                    (z > -6 && MathF.Abs(s.Y - plan.Natural(at - North * 3).Y) > 1.44f)) return false;
            }
            return true;
        }

        void KeepConnected(byte target, int minimum)
        {
            int[] queue = new int[Count], component = new int[Count];
            int largest = 0, keep = 0;
            for (int i = 0; i < Count; i++)
            {
                if (zone[i] != target || component[i] != 0) continue;
                int tail = 1;
                component[i] = queue[0] = i;
                for (int j = 0; j < tail; j++)
                foreach (int step in Step)
                {
                    int n = queue[j] + step;
                    if (zone[n] != target || component[n] != 0) continue;
                    component[n] = i;
                    queue[tail++] = n;
                }
                if (tail > largest) { largest = tail; keep = i; }
            }
            SiteRejected.Unless(largest >= minimum, "Insufficient connected course around the cistern");
            for (int i = 0; i < Count; i++)
                if (zone[i] == target && component[i] != keep) zone[i] = 0;
        }

        void Open(Edge edge)
        {
            links[edge.From] |= 1 << edge.Dir;
            links[edge.To] |= 1 << ((edge.Dir + 2) % 4);
        }

        void Carve()
        {
            // Kruskal forest, one component per pressure side. Prefer shallow
            // cuts but keep loops, courts and detours around the local ridges.
            var choices = new List<(int Weight, int Id)>();
            var parent = new int[Count];
            int Root(int n)
            {
                while (parent[n] != n)
                {
                    parent[n] = parent[parent[n]];
                    n = parent[n];
                }
                return n;
            }
            for (int i = 0; i < Count; i++)
            {
                parent[i] = i;
                if (zone[i] == 0) continue;
                for (int d = 0; d < 2; d++)
                {
                    var edge = new Edge(i, d);
                    if (zone[i] != zone[edge.To]) continue;
                    float rise = MathF.Abs(floor[i] - floor[edge.To]);
                    int cost = Round(100 * rise + Rules.Unit(seed + 3, (ulong)edge.Id) * 590);
                    choices.Add((cost, edge.Id));
                }
            }
            choices.Sort();
            foreach (var choice in choices)
            {
                var e = new Edge(choice.Id / 4, choice.Id % 4);
                int a = Root(e.From), b = Root(e.To);
                if (zone[e.From] == Cistern || a != b || Rules.Unit(seed + 4, (ulong)e.Id) < 0.27f)
                {
                    Open(e);
                    parent[a] = b;
                }
            }
        }

        int[] Distance(int start, int[] distance = null, int[] queue = null, int stop = -1)
        {
            distance ??= new int[Count];
            queue ??= new int[Count];
            Array.Fill(distance, -1);
            int tail = 1;
            distance[start] = 0;
            queue[0] = start;
            for (int j = 0; j < tail; j++)
            for (int d = 0; d < 4; d++)
            {
                int i = queue[j], n = i + Step[d];
                if ((links[i] & (1 << d)) == 0 || distance[n] != -1) continue;
                distance[n] = distance[i] + 1;
                if (n == stop) return distance;
                queue[tail++] = n;
            }
            return distance;
        }

        void Cut()
        {
            Carve();
            var cuts = new List<Edge>();
            Edge entry = default, sluice = default;
            int entranceCost = int.MaxValue, sluiceCost = int.MaxValue;
            for (int i = 0; i < Count; i++)
            for (int d = 0; d < 4; d++)
            {
                var e = new Edge(i, d);
                if (zone[i] == Lower && zone[e.To] == Upper) cuts.Add(e);
                if (zone[i] == Upper && zone[e.To] == Cistern)
                {
                    int cost = Round(100 * MathF.Abs(floor[i] - floor[e.To]) +
                                     310 * Rules.Unit(seed + 5, (ulong)e.Id));
                    if (cost < sluiceCost) { sluice = e; sluiceCost = cost; }
                }
                if (zone[i] != 0 || (uint)e.To >= Count || zone[e.To] != Lower) continue;
                Point approach = e.Center - approachFrom;
                if (approach.Unit.Dot(e.Normal) < 0.35f ||
                    zone[i - Step[d]] != 0 || plan.Natural(At(i)).Depth > 0) continue;
                int bid = Round(10 * (approach.Length + floor[e.To] + 9 * Signed(seed + 6, e.Id)));
                if (bid < entranceCost) { entry = e; entranceCost = bid; }
            }
            SiteRejected.Unless(entranceCost < int.MaxValue && sluiceCost < int.MaxValue,
                                "No approach to both courtyards");
            var lower = Distance(entry.To);
            var upper = Distance(sluice.From);
            Edge gate = default, shortcut = default;
            int best = int.MinValue;
            foreach (var a in cuts)
            {
                int behind = a.From - Step[a.Dir];
                if (zone[behind] != Lower || lower[a.From] < 4) continue;
                int full = lower[a.From] + upper[a.To];
                foreach (var b in cuts)
                {
                    int saved = full - lower[b.From] - upper[b.To];
                    if (saved < 5 || (a.Center - b.Center).Squared < 24 * 24 ||
                        b.Center.Distance(sluice.Center) < 16 || a.Center.Distance(sluice.Center) < 16) continue;
                    int merit = 12 * saved - 3 * upper[b.To] - 5 * lower[b.From] +
                                Round(14 * Signed(seed + 7, a.Id));
                    if (merit <= best) continue;
                    best = merit; gate = a; shortcut = b;
                }
            }
            SiteRejected.Unless(best > int.MinValue, "No separated pressure sill and faster opening");
            Finish(entry, gate, shortcut, sluice, Signed(seed, 8) > 0 ? 1 : -1, Signed(seed, 9) > 0 ? 1 : -1);
        }

        // Both paths fit the actual swept dimensions, aperture blocks and
        // moveable equipment once. No graph or solution enters the chart.
        void Finish(Edge entry, Edge gate, Edge shortcut, Edge sluice, int side, int arm)
        {
            // Pushing room behind the ballast is part of its physical court.
            Open(new Edge(gate.From, (gate.Dir + 2) % 4));
            Fit(entry, false);
            Fit(gate, true);
            Fit(sluice, true);
            Fit(shortcut, false);
            if (survey != null)
            {
                for (int i = 0; i < Count; i++)
                    if (zone[i] != 0) floor[i] = plan.Sample(At(i)).Y;
                GradeCrossings(entry, gate, shortcut, sluice);
            }
            Portal PortalAt(Edge e) => new Portal(e.Center, e.Normal, plan.Sample(e.Center).Y);
            var door = PortalAt(gate);
            var inner = PortalAt(sluice);
            Point pan = door.Along(-4.8f) + door.Outward.Right * (2.6f * side);
            Point plate = inner.Along(-5) + inner.Outward.Right * (2.25f * arm);
            Point chest = default;
            float farthest = survey == null ? chest.Distance(inner.Center) : -1;
            for (int i = 0; i < Count; i++)
                if (zone[i] == Cistern && At(i).Distance(inner.Center) > farthest)
                {
                    chest = At(i);
                    farthest = chest.Distance(inner.Center);
                }
            plan.Works = new Works(PortalAt(entry), door, PortalAt(shortcut), pan, pan - door.Outward * 6,
                inner, plate, plate - inner.Outward * 4.2f, inner.Along(-9.8f) - inner.Outward.Right * (arm * 2),
                inner.Along(-6.4f) + inner.Outward.Right * (arm * 4.1f),
                inner.Along(-3) - inner.Outward.Right * (arm * 3.6f), inner.Along(1.7f) + inner.Outward.Right * 1.2f,
                chest);
            const float end = (Pitch + Thickness) * 0.5f;
            for (int i = 0; i < Count; i++)
            {
                if (zone[i] == 0) continue;
                for (int d = 0; d < 4; d++)
                {
                    var edge = new Edge(i, d);
                    if ((zone[edge.To] != 0 && edge.To < i) || (links[i] & (1 << d)) != 0) continue;
                    bool opening = edge.Same(entry) || edge.Same(gate) || edge.Same(shortcut) || edge.Same(sluice);
                    if (!opening) Wall(edge, -end, end);
                    else { Wall(edge, -end, -2); Wall(edge, 2, end); }
                }
            }
        }

        void Fit(Edge e, bool load)
        {
            Point center = e.Center - e.Normal * (load ? 5 : 0);
            float y = plan.Natural(center).Y;
            var half = load ? (e.Normal.X == 0 ? new Point(5, 7.5f) : new Point(7.5f, 5)) : new Point(3, 3);
            plan.Level(center, half, y, load ? 9 : 5);
        }

        void Wall(Edge e, float left, float right)
        {
            Point across = e.Normal.Right;
            Point middle = e.Center + across * ((left + right) * 0.5f);
            float half = (right - left) * 0.5f;
            float rise = MathF.Max(plan.Sample(middle).Y, MathF.Max(
                plan.Sample(middle - across * half).Y, plan.Sample(middle + across * half).Y));
            float height = survey == null ? SurvivingHeight(e, middle, left, right)
                                          : BuiltHeight(e, middle, left, right);
            var size = across.X == 0 ? new Point(Thickness / 2, half) : new Point(half, Thickness / 2);
            plan.Walls.Add(new Block(middle, size, Quantize(rise + height, 100)));
        }

        int Returns(Edge e, float left, float right)
        {
            bool Return(int quarterTurn)
            {
                int adjacent = 1 << ((e.Dir + quarterTurn) % 4);
                return (links[e.From] & adjacent) == 0 ||
                       (zone[e.To] != 0 && (links[e.To] & adjacent) == 0);
            }
            // A return braces that end of a straight run. Jambs lose the
            // cross-brace at their opening, but retain the lintel bearing.
            return (left < -6 && Return(1) ? 1 : 0) + (right > 6 && Return(3) ? 1 : 0);
        }

        float SurvivingHeight(Edge e, Point middle, float left, float right)
        {
            int braces = Returns(e, left, right);
            int depth = Math.Min(shelter[e.From], shelter[e.To]);
            var frame = plan.Site.Frame;
            var earth = plan.Land.Cells[Terrain.Index(frame.ToGeographic(middle))];
            Point wind = frame.North.Right * plan.Land.Wind.X + frame.North * plan.Land.Wind.Z;
            float weather = (0.5f + 0.5f * MathF.Abs(e.Normal.Dot(wind))) * (earth.Exposure / 255f);
            float foundation = 4.6f + 2.2f * (earth.Resistance / 255f) - weather;
            float retained = RetainedHeight(depth, braces, floor[e.From], floor[e.To]);
            retained += BondedCap(depth, braces, earth.Resistance);
            float minimum = right - left < Pitch ? 6 : 4.25f;
            return MathF.Max(minimum, foundation + retained + 0.65f * Signed(seed + 10, e.Id));
        }

        internal static float BondedCap(int depth, int braces, byte resistance)
        {
            // Only a run tied into returns at both ends keeps its top course.
            // Cap stones span the thickness of the wall. Shelter limits wear
            // and local rock resistance determines how much survives.
            if (braces != 2) return 0;
            float shelter = Math.Min(depth, ShelteredDepth) / (float)ShelteredDepth;
            return Thickness * shelter * (resistance / 255f);
        }

        internal static float RetainedHeight(int depth, int braces, float firstFloor, float secondFloor)
        {
            // A broken outer edge has no second bank. Inside, the retaining
            // course takes the full step between the two founded bays. Above
            // it, allow half a bay of stone per sheltered bay, up to three
            // lifts. Each missing return costs a tenth of the upper work.
            if (depth == 0) return 0;
            float step = MathF.Abs(firstFloor - secondFloor);
            float upper = Math.Min(depth, ShelteredDepth) * 0.5f;
            return step + upper * (0.8f + 0.1f * braces);
        }
    }
}

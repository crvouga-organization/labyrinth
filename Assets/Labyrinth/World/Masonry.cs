using System;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    // The graph is a construction tool. Only stone, apertures, working floors
    // and actual objects survive in the chart, never a player solution.
    internal sealed partial class Masonry
    {
        const int Side = 19, Count = Side * Side, Pitch = Stonework.Bay;
        internal const float ThresholdHalf = 3;
        const int ShelteredDepth = 3 * Pitch;
        const float Thickness = Stonework.Thickness;
        const byte Lower = 1, Upper = 2, Cistern = 3;
        static readonly int[] Step = { 1, Side, -1, -Side };
        readonly Plan plan;
        readonly byte[] zone = new byte[Count];
        readonly int[] links = new int[Count];
        readonly float[] floor = new float[Count];
        readonly int[] shelter = new int[Count];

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
            float dry = Harbor.Sea + 0.80f;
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
            for (int i = 0; i < Count; i++)
                if (zone[i] != 0) floor[i] = plan.Sample(At(i)).Y;
            GradeCrossings(entry, gate, shortcut, sluice);
            Portal PortalAt(Edge e) => new Portal(e.Center, e.Normal, plan.Sample(e.Center).Y);
            var door = PortalAt(gate);
            var inner = PortalAt(sluice);
            Point pan = door.Along(-4.8f) + door.Outward.Right * (2.6f * side);
            Point plate = inner.Along(-5) + inner.Outward.Right * (2.25f * arm);
            Point chest = default;
            float farthest = -1;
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
            var half = load ? (e.Normal.X == 0 ? new Point(5, 7.5f) : new Point(7.5f, 5)) : new Point(ThresholdHalf, ThresholdHalf);
            plan.Level(center, half, y, load ? 9 : 5);
        }

        void Wall(Edge e, float left, float right)
        {
            Point across = e.Normal.Right;
            Point middle = e.Center + across * ((left + right) * 0.5f);
            float half = (right - left) * 0.5f;
            float rise = MathF.Max(plan.Sample(middle).Y, MathF.Max(
                plan.Sample(middle - across * half).Y, plan.Sample(middle + across * half).Y));
            float height = BuiltHeight(e, middle, left, right);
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

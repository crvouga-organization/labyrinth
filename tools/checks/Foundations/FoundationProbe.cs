using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using Labyrinth.Contracts;
using Labyrinth.Simulation;
using static System.Math;

namespace Labyrinth.Checks
{
    // Reconstruct the actual two contact triangles from their absolute metre
    // coordinates. Do not call the terrain fitter to predict its own result.
    internal sealed class FoundationProbe
    {
        readonly IIsland island;
        readonly Dictionary<(int, int), double> ground = new Dictionary<(int, int), double>();
        readonly List<Section> sections = new List<Section>();
        readonly MemoryStream controls = new MemoryStream();

        internal sealed class Section
        {
            public string Name { get; set; }
            public int Samples { get; set; }
            public double LowMm { get; set; } = double.PositiveInfinity;
            public double HighMm { get; set; } = double.NegativeInfinity;
            public double AboveTopMm { get; set; }
            public double PeakX { get; set; }
            public double PeakZ { get; set; }
            public double MaxGrade { get; set; }
            public double GradeX { get; set; }
            public double GradeZ { get; set; }
            public double SeamMm { get; set; }
            public List<int> Steep { get; set; } = new List<int>();
        }

        public FoundationProbe(IIsland island) => this.island = island;

        double Vertex(int x, int z)
        {
            if (!ground.TryGetValue((x, z), out double value))
                ground[(x, z)] = value = island.Sample(new Point(x * .5f, z * .5f)).Y;
            return value;
        }

        double Height(double x, double z)
        {
            int i = (int)Floor(2 * x), j = (int)Floor(2 * z);
            double u = 2 * x - i, v = 2 * z - j;
            double nw = Vertex(i, j + 1), se = Vertex(i + 1, j);
            // SW, NW, SE and SE, NW, NE. The shared edge is u + v = 1.
            return u + v <= 1
                ? (1 - u - v) * Vertex(i, j) + v * nw + u * se
                : (u + v - 1) * Vertex(i + 1, j + 1) + (1 - u) * nw + (1 - v) * se;
        }

        // Linear height extrema occur at a footprint corner, an interior
        // lattice vertex or the intersection of an edge with a mesh edge.
        // Include a dense regular skim as a separate check on the interior.
        void Measure(string name, Point centre, Point half, Point forward, float datum, float top)
        {
            var part = new Section { Name = name };
            sections.Add(part);
            Point right = forward.Right;
            void Read(double x, double z)
            {
                double y = Height(x, z);
                Program.Require(double.IsFinite(y), "Invalid contact height");
                double delta = 1000 * (y - datum);
                part.Samples++;
                part.LowMm = Min(part.LowMm, delta);
                if (delta <= part.HighMm) return;
                part.HighMm = delta;
                part.PeakX = x;
                part.PeakZ = z;
                part.AboveTopMm = 1000 * (y - top);
            }
            void Local(double u, double v) =>
                Read(centre.X + right.X * u + forward.X * v, centre.Z + right.Z * u + forward.Z * v);
            for (int j = -20; j <= 20; ++j)
            for (int i = -20; i <= 20; ++i)
                Local(half.X * (i / 20.0), half.Z * (j / 20.0));

            // Each axis and every NW–SE diagonal repeats every half metre
            // in its scalar coordinate. An edge parallel to one family still
            // meets the other two, and all four endpoints were sampled above.
            void Edge(Point axis, double radius, Point normal, double gap)
            {
                double x = centre.X + normal.X * gap, z = centre.Z + normal.Z * gap;
                void Cross(double origin, double speed)
                {
                    if (speed == 0) return;
                    int start = (int)Ceiling(2 * (origin - Abs(speed) * radius));
                    int end = (int)Floor(2 * (origin + Abs(speed) * radius));
                    for (int k = start; k <= end; ++k)
                    {
                        double t = (.5 * k - origin) / speed;
                        Read(x + axis.X * t, z + axis.Z * t);
                    }
                }
                Cross(x, axis.X);
                Cross(z, axis.Z);
                Cross(x + z, (double)axis.X + axis.Z);
            }

            foreach (int side in new[] { -1, 1 })
            {
                Edge(right, half.X, forward, side * half.Z);
                Edge(forward, half.Z, right, side * half.X);
            }
            Point span = new Point(Abs(right.X) * half.X + Abs(forward.X) * half.Z,
                                   Abs(right.Z) * half.X + Abs(forward.Z) * half.Z);
            int west = (int)Floor(2 * (centre.X - span.X)), east = (int)Ceiling(2 * (centre.X + span.X));
            int south = (int)Floor(2 * (centre.Z - span.Z)), north = (int)Ceiling(2 * (centre.Z + span.Z));
            using var w = new BinaryWriter(controls, System.Text.Encoding.UTF8, true);
            w.Write(name); w.Write(centre.X); w.Write(centre.Z); w.Write(datum); w.Write(top);
            w.Write(half.X); w.Write(half.Z); w.Write(forward.X); w.Write(forward.Z);
            // Measure the six-metre transition on the outer box only. The
            // inner clear well is a second height test on the same triangles.
            int halo = name == "interior" ? 0 : 12;
            int face = 0;
            for (int j = south - halo; j <= north + halo; j++)
            for (int i = west - halo; i <= east + halo; i++)
            {
                Point p = new Point(.5f * i, .5f * j), q = p - centre;
                if (Abs(q.Dot(forward)) <= half.Z && Abs(q.Dot(right)) <= half.X) Read(p.X, p.Z);
                if (halo == 0) continue;
                CheckFields(w, p, false);
                CheckFields(w, p + new Point(.125f, .25f), false);
                // Straddle every possible half-metre boundary by 1/4096 m and
                // again at twice that. A slope doubles its rise with the
                // width and a break in the ground does not. Extrapolate to
                // zero width so a steep bank is never read as a step.
                void Seam(Point d)
                {
                    double Rise(Point e) => (double)island.Sample(p + e).Y - island.Sample(p - e).Y;
                    part.SeamMm = Max(part.SeamMm, 1000 * Abs(2 * Rise(d) - Rise(d * 2)));
                }
                Seam(new Point(1f / 4096, 0));
                Seam(new Point(0, 1f / 4096));
                if (i == east + halo || j == north + halo) continue;
                double nw = Vertex(i, j + 1), se = Vertex(i + 1, j);
                void Slope(double height, double offset)
                {
                    double grade = 2 * Sqrt((nw - height) * (nw - height) + (se - height) * (se - height));
                    // UnityContacts accepts a bearing only above 0.85 vertical normal.
                    if (1 / Sqrt(1 + grade * grade) <= 0.85) part.Steep.Add(face);
                    face++;
                    if (grade <= part.MaxGrade) return;
                    part.MaxGrade = grade;
                    part.GradeX = p.X + offset;
                    part.GradeZ = p.Z + offset;
                }
                Slope(Vertex(i, j), 1.0 / 6);
                Slope(Vertex(i + 1, j + 1), 1.0 / 3);
            }
        }

        Surface CheckLevels(Point p)
        {
            Surface s = island.Sample(p);
            float y = ((IIslandLevels)island).Elevation(p, out float water);
            Program.Require(BitConverter.SingleToInt32Bits(y) == BitConverter.SingleToInt32Bits(s.Y) &&
                            BitConverter.SingleToInt32Bits(water) == BitConverter.SingleToInt32Bits(s.Water),
                            "Walk and full survey levels disagree");
            return s;
        }

        void CheckFields(BinaryWriter w, Point p, bool includeY)
        {
            Surface s = CheckLevels(p);
            w.Write(p.X); w.Write(p.Z);
            if (includeY) w.Write(s.Y);
            w.Write(s.Water); w.Write(s.Moisture); w.Write(s.Fertility); w.Write(s.Flood);
            w.Write(s.Cover); w.Write(s.Wear); w.Write(s.Flow.X); w.Write(s.Flow.Z);
        }

        public Section[] Inspect(out string fields)
        {
            // Include both halves of the fine settlement triangles, seams
            // with the coarse field and the seaward boundary.
            for (int z = -50; z <= 50; z += 2)
            for (int x = -58; x <= 58; x += 2)
            {
                Point p = island.Port.Center + new Point(x, z);
                CheckLevels(p);
                CheckLevels(p + new Point(.0625f, .3125f));
                CheckLevels(p + new Point(.3125f, .0625f));
            }
            CheckLevels(new Point(-576, 576));
            CheckLevels(new Point(576.5f, -576.5f));
            Works a = island.Works;
            float floor = island.Sample(a.Chest).Y;
            Point forward = a.Sluice.Outward;
            Program.Require(Abs(forward.Length - 1) < 0.0001f, "Missing coffer orientation");
            Measure("chest", a.Chest, Chest.Half, forward, floor, floor + Chest.Rest);
            Measure("interior", a.Chest, Chest.Half - new Point(Chest.Wall, Chest.Wall),
                    forward, floor, floor + Chest.Rest);
            var north = new Point(0, 1);
            Measure("pan", a.Pan, new Point(Mechanics.PanHalf, Mechanics.PanHalf),
                    north, a.Lock.Base, a.Lock.Base + Mechanics.PanLip);
            float baseY = island.Sample(a.Plate).Y;
            Measure("plate", a.Plate, new Point(Mechanics.PlateHalf, Mechanics.PlateHalf),
                    north, baseY, baseY + Mechanics.PanLip);
            using (var writer = new BinaryWriter(controls, System.Text.Encoding.UTF8, true))
            {
                CheckFields(writer, island.Port.Landing, true);
                CheckFields(writer, island.Port.Wheel, true);
                CheckFields(writer, island.Port.Market, true);
                for (int z = -512; z <= 512; z += 32)
                for (int x = -512; x <= 512; x += 32)
                {
                    Point p = new Point(x, z);
                    if (p.Distance(a.Chest) > 6 && p.Distance(a.Pan) > 6 && p.Distance(a.Plate) > 6)
                        CheckFields(writer, p, true);
                }
            }
            fields = Convert.ToHexStringLower(SHA256.HashData(controls.ToArray()));
            controls.Dispose();
            return sections.ToArray();
        }
    }
}

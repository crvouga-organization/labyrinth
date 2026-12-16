using System;
using System.Collections.Generic;
using System.IO;
using Labyrinth.Contracts;

namespace Labyrinth.Persistence
{
    // A vertex preserves the undisturbed survey separately from the occupied ground.
    // Soil channels are six-bit fractions. Velocities are horizontal millimetres per second.
    public readonly struct SurveyVertex
    {
        public readonly float Natural, Ground;
        public readonly uint Soil;
        public readonly float? Stage;
        public readonly short FlowX, FlowZ;

        public SurveyVertex(float natural, float ground, uint soil, float? stage, short flowX, short flowZ)
        {
            if (!(MathF.Abs(natural) < 1000 && MathF.Abs(ground) < 1000) || soil > 0xffffff ||
                (stage.HasValue ? !(MathF.Abs(stage.Value) < 1000) : flowX != 0 || flowZ != 0))
                throw new InvalidDataException("Invalid terrain vertex.");
            Natural = natural;
            Ground = ground;
            Soil = soil;
            Stage = stage;
            FlowX = flowX;
            FlowZ = flowZ;
        }
    }

    public readonly struct Footway
    {
        public readonly Point A, B;
        public readonly float PressureA, PressureB, RadiusA, RadiusB;

        public Footway(Point a, Point b, float pressureA, float pressureB, float radiusA, float radiusB)
        {
            float length = a.Distance(b);
            if (!(length >= 0.001f && length <= 12 && pressureA > 0 && pressureA <= 1 &&
                  pressureB > 0 && pressureB <= 1 && radiusA > 0 && radiusA <= 3 &&
                  radiusB > 0 && radiusB <= 3 && MathF.Abs(a.X) <= 576 && MathF.Abs(a.Z) <= 576 &&
                  MathF.Abs(b.X) <= 576 && MathF.Abs(b.Z) <= 576))
                throw new InvalidDataException("Invalid footway.");
            A = a;
            B = b;
            PressureA = pressureA;
            PressureB = pressureB;
            RadiusA = radiusA;
            RadiusB = radiusB;
        }

        internal float Wear(Point at)
        {
            Point axis = B - A;
            float t = Rules.Clamp((at - A).Dot(axis) / axis.Squared, 0, 1);
            float sq = (at - (A + axis * t)).Squared;
            float radius = RadiusA + t * (RadiusB - RadiusA);
            if (sq >= radius * radius) return 0;
            float load = PressureA + t * (PressureB - PressureA);
            return load * (1 - Rules.Ease(MathF.Sqrt(sq) / radius));
        }
    }

    public sealed partial class SurveyField
    {
        public const int Side = 577, Vertices = Side * Side;
        public const int TownWidth = 225, TownRows = 193;
        public const int CourtWidth = 113, CourtRows = 93, YardWidth = 57, YardRows = 97;
        internal const int MaxPaths = 8192;
        readonly SurveyVertex[] terrain;
        readonly float[] town, court, yard;
        readonly byte[] townWear;
        readonly Footway[] paths;
        readonly Dictionary<int, List<int>> index = new Dictionary<int, List<int>>();
        readonly Point center, pond;
        readonly float pondY, pondReach;

        // Arrays are transferred by the offline compiler. Only this immutable field may retain them.
        public SurveyField(Point townCenter, Point pondCenter, float pondLevel, float pondReach,
                           SurveyVertex[] terrain, float[] town, byte[] townWear, float[] court,
                           float[] yard, Footway[] paths)
        {
            if (!(MathF.Abs(pondLevel) <= 1000 && pondReach > 0 && pondReach < 200) ||
                !townCenter.Finite || townCenter.X % 0.5f != 0 || townCenter.Z % 0.5f != 0 ||
                !pondCenter.Finite || terrain.Length != Vertices ||
                townWear.Length != TownWidth * TownRows || paths.Length < 1 || paths.Length > MaxPaths)
                throw new InvalidDataException("Invalid terrain dimensions.");
            center = townCenter;
            pond = pondCenter;
            pondY = pondLevel;
            this.pondReach = pondReach;
            this.terrain = terrain;
            this.town = Checked(town, TownWidth * TownRows);
            this.townWear = townWear;
            this.court = Checked(court, CourtWidth * CourtRows);
            this.yard = Checked(yard, YardWidth * YardRows);
            this.paths = paths;
            for (int i = 0; i < paths.Length; ++i)
            {
                var edge = paths[i];
                float pad = MathF.Max(edge.RadiusA, edge.RadiusB);
                int left = Tile(MathF.Min(edge.A.X, edge.B.X) - pad);
                int right = Tile(MathF.Max(edge.A.X, edge.B.X) + pad);
                int bottom = Tile(MathF.Min(edge.A.Z, edge.B.Z) - pad);
                int top = Tile(MathF.Max(edge.A.Z, edge.B.Z) + pad);
                for (int z = bottom; z <= top; ++z)
                    for (int x = left; x <= right; ++x)
                    {
                        int key = z * 256 + x;
                        if (!index.TryGetValue(key, out var list))
                            index.Add(key, list = new List<int>());
                        list.Add(i);
                    }
            }
        }

        static float[] Checked(float[] values, int count)
        {
            if (values.Length != count) throw new InvalidDataException("Wrong heightfield size.");
            foreach (float value in values)
                if (!(MathF.Abs(value) < 1000)) throw new InvalidDataException("Invalid height.");
            return values;
        }

        static int Tile(float x) => (int)MathF.Floor(x / 8);
        public float OriginalVertex(int column, int row)
        {
            if ((uint)column >= Side || (uint)row >= Side) throw new ArgumentOutOfRangeException();
            return terrain[row * Side + column].Natural;
        }

        // The diagonal runs from southwest to northeast. Compute fractions in world
        // space first so a centimetre near the origin survives on the broad island.
        readonly struct Triangle
        {
            public readonly int A, B, C;
            public readonly float U, V, W;

            public Triangle(Point at, Point origin, float step, int width, int height)
            {
                int x = (int)Rules.Clamp(MathF.Floor(at.X / step) - origin.X / step, 0, width - 2);
                int z = (int)Rules.Clamp(MathF.Floor(at.Z / step) - origin.Z / step, 0, height - 2);
                float u = (at.X - (origin.X + x * step)) / step;
                float v = (at.Z - (origin.Z + z * step)) / step;
                A = z * width + x;
                B = A + (u > v ? 1 : width);
                C = A + width + 1;
                U = 1 - MathF.Max(u, v);
                V = MathF.Abs(u - v);
                W = MathF.Min(u, v);
            }

            public float Blend(float a, float b, float c) => a * U + b * V + c * W;
            public float At(float[] h) => Blend(h[A], h[B], h[C]);
            public float Fraction(uint a, uint b, uint c, int shift) =>
                Blend((a >> shift) & 63, (b >> shift) & 63, (c >> shift) & 63) / 63;
        }

        public Surface Sample(Point at) => Sample(at, levelsOnly: false);

        // Walking needs both levels, including the town grid and pond. It
        // never consumes path wear, river velocity or soil fractions.
        internal Surface Sample(Point at, bool levelsOnly)
        {
            if (!at.Finite) throw new ArgumentException("Nonfinite survey sample.");
            if (MathF.Abs(at.X) > 576 || MathF.Abs(at.Z) > 576)
                return new Surface(Harbor.Sea - 4.5f, Harbor.Sea, 0, 0, 0, 0, 0, default);
            var t = new Triangle(at, new Point(-576, -576), 2, Side, Side);
            ref readonly var a = ref terrain[t.A];
            ref readonly var b = ref terrain[t.B];
            ref readonly var c = ref terrain[t.C];
            float wear = 0;
            float y = t.Blend(a.Ground, b.Ground, c.Ground);
            Point d = at - center;
            if (MathF.Abs(d.X) <= 56 && MathF.Abs(d.Z) <= 48)
            {
                var fine = new Triangle(at, center - new Point(56, 48), 0.5f, TownWidth, TownRows);
                y = fine.At(town);
                if (!levelsOnly)
                    wear = fine.Blend(townWear[fine.A], townWear[fine.B], townWear[fine.C]) / 255;
            }
            else if (MathF.Abs(at.X) <= 28 && at.Z >= -38 && at.Z <= 8)
                y = new Triangle(at, new Point(-28, -38), 0.5f, CourtWidth, CourtRows).At(court);
            else if (MathF.Abs(at.X) <= 14 && at.Z >= 8 && at.Z <= 56)
                y = new Triangle(at, new Point(-14, 8), 0.5f, YardWidth, YardRows).At(yard);

            float water = Harbor.Sea;
            Point flow = default;
            if ((t.U == 0 || a.Stage.HasValue) && (t.V == 0 || b.Stage.HasValue) &&
                (t.W == 0 || c.Stage.HasValue))
            {
                float level = t.Blend(a.Stage ?? 0, b.Stage ?? 0, c.Stage ?? 0);
                if (level > t.Blend(a.Natural, b.Natural, c.Natural))
                {
                    water = MathF.Max(water, level);
                    if (!levelsOnly)
                        flow = new Point(t.Blend(a.FlowX, b.FlowX, c.FlowX), t.Blend(a.FlowZ, b.FlowZ, c.FlowZ)) * 0.001f;
                }
            }
            Point corner = new Point(MathF.Floor(at.X / 2), MathF.Floor(at.Z / 2)) * 2;
            if (pondY > y && corner.Distance(pond) <= pondReach) water = MathF.Max(water, pondY);
            if (levelsOnly) return new Surface(y, water, 0, 0, 0, 0, 0, default);
            if (index.TryGetValue(Tile(at.Z) * 256 + Tile(at.X), out var nearby))
                for (int i = 0; i < nearby.Count; ++i) wear = MathF.Max(wear, paths[nearby[i]].Wear(at));
            return new Surface(y, water, t.Fraction(a.Soil, b.Soil, c.Soil, 0),
                t.Fraction(a.Soil, b.Soil, c.Soil, 6), t.Fraction(a.Soil, b.Soil, c.Soil, 12),
                t.Fraction(a.Soil, b.Soil, c.Soil, 18), wear, flow);
        }
    }
}

using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    public enum Habitat : byte { Sea, Strand, Wetland, Scree, Plain, Woodland, Jungle, Pasture, Crops }

    // Natural samples are north-up. Heights and stages are centimetres above
    // the game's datum, velocity units are 2.5 cm/s. A catchment unit is 16 m².
    internal struct Earth
    {
        internal short Rock, Bed, Stage;
        internal ushort Catchment;
        internal byte Resistance, Exposure, Moisture, Fertility, Flood, Cover;
        internal sbyte Vx, Vz;

        internal float Height => Bed * 0.01f;
        internal bool Wet => Stage > Bed;
        internal bool Running => Vx != 0 || Vz != 0;
        internal Point Current => new Point(Vx * 0.025f, Vz * 0.025f);
    }

    internal sealed class Terrain
    {
        internal const int Step = SurveyGrid.Step, Half = SurveyGrid.Half, Size = SurveyGrid.Side, Length = SurveyGrid.Count;
        internal const int Extent = Half * Step;
        internal static readonly short Tide = Cm(Harbor.Sea);
        internal static readonly int[] Adjacent = { 1, Size, -1, -Size, Size+1, Size-1, -Size-1, 1-Size };
        internal readonly Earth[] Cells = new Earth[Length];
        internal LayerMap<LandCell> Survey { get; set; }
        internal readonly ulong Seed;
        internal readonly int Scale;
        internal readonly Climate Climate;
        internal readonly Point Wind;
        internal Terrain(ulong seed, int scale, Climate climate, Point wind)
        {
            Seed = seed;
            Scale = scale;
            Climate = climate;
            Wind = wind;
        }

        internal static Point At(int i) => SurveyGrid.At(i);
        internal static int Index(Point p) =>
            (Round(p.Z / Step) + Half) * Size + Round(p.X / Step) + Half;
        internal static bool Inside(Point p, float pad = 0) =>
            MathF.Abs(p.X) < Extent - pad && MathF.Abs(p.Z) < Extent - pad;

        static readonly Surface Offshore = new Surface(Harbor.Sea - 36, Harbor.Sea, 1, 0, 1, 0, 0, default);

        static int Facet(Point p, out int side, out float u, out float v, out float w)
        {
            float x = p.X / Step, z = p.Z / Step;
            int ix = (int)MathF.Floor(x), iz = (int)MathF.Floor(z);
            Triangle(x - ix, z - iz, Size, out side, out u, out v, out w);
            return (iz + Half) * Size + ix + Half;
        }

        // Read the same north-up triangle as the natural surface. Both
        // stages of erosion are already present in the unoccupied chart.
        internal Bedrock RockAt(Point p)
        {
            if (!Inside(p)) return new Bedrock(0, 1, 0);
            int i = Facet(p, out int side, out float u, out float v, out float w);
            ref readonly Earth a = ref Cells[i];
            ref readonly Earth b = ref Cells[i + side];
            ref readonly Earth c = ref Cells[i + Size + 1];
            return new Bedrock((a.Resistance * u + b.Resistance * v + c.Resistance * w) / 255,
                (a.Exposure * u + b.Exposure * v + c.Exposure * w) / 255,
                ((a.Rock - a.Bed) * u + (b.Rock - b.Bed) * v + (c.Rock - c.Bed) * w) * 0.01f);
        }

        internal Surface Sample(Point p, bool levelsOnly = false)
        {
            if (!Inside(p)) return Offshore;
            int i = Facet(p, out int side, out float u, out float v, out float w);
            ref readonly Earth a = ref Cells[i];
            ref readonly Earth b = ref Cells[i + side];
            ref readonly Earth c = ref Cells[i + Size + 1];
            float y = (a.Bed * u + b.Bed * v + c.Bed * w) * 0.01f;
            float water = (a.Stage * u + b.Stage * v + c.Stage * w) * 0.01f;
            if (levelsOnly) return new Surface(y, water, 0, 0, 0, 0, 0, default);
            return new Surface(y, water,
                (a.Moisture * u + b.Moisture * v + c.Moisture * w) / 255,
                (a.Fertility * u + b.Fertility * v + c.Fertility * w) / 255,
                (a.Flood * u + b.Flood * v + c.Flood * w) / 255,
                (a.Cover * u + b.Cover * v + c.Cover * w) / 255, 0,
                (a.Current * u + b.Current * v + c.Current * w));
        }

        internal Surface Sample(Geography frame, Point p)
        {
            var n = Sample(frame.ToGeographic(p));
            Point flow = frame.North.Right * n.Flow.X + frame.North * n.Flow.Z;
            return new Surface(n.Y, n.Water, n.Moisture, n.Fertility, n.Flood, n.Cover, 0, flow);
        }

        internal Habitat Biome(Surface s)
        {
            if (s.Y <= Harbor.Sea && s.Water < Harbor.Sea + 0.01f) return Habitat.Sea;
            if (s.Depth > 0.01f || s.Flood > 0.56f) return Habitat.Wetland;
            if (s.Y < Harbor.Sea + 1.1f) return Habitat.Strand;
            if (s.Fertility < 0.14f) return Habitat.Scree;
            if (Climate.HeatC - s.Y * 0.008f > 21 && s.Moisture > 0.67f && s.Cover > 0.56f)
                return Habitat.Jungle;
            return s.Cover > 0.5f ? Habitat.Woodland : Habitat.Plain;
        }
    }

    // Sparse one-metre *changes* to the natural survey. Interpolating changes
    // instead of replacing rectangles gives shared borders with untouched land.
    internal struct Change
    {
        internal short Rise, WaterRise; // cm relative to the unoccupied bed and water surface
        internal byte Wear, Clear;
    }

    internal sealed class Occupation
    {
        internal const int Edge = 16, TileArea = Edge * Edge;
        internal readonly Dictionary<int, Change[]> Tiles = new Dictionary<int, Change[]>();

        internal static int Key(int x, int z) => ((z >> 4) + 128) * 256 + (x >> 4) + 128;
        static int Local(int x, int z) => (z & 15) * Edge + (x & 15);

        internal ref Change Edit(int x, int z)
        {
            int key = Key(x, z);
            if (!Tiles.TryGetValue(key, out var tile)) Tiles.Add(key, tile = new Change[TileArea]);
            return ref tile[Local(x, z)];
        }

        Change Get(int x, int z) => Tiles.TryGetValue(Key(x, z), out var t) ? t[Local(x, z)] : default;

        internal Surface Apply(Surface s, Point p, bool levelsOnly = false)
        {
            if (MathF.Abs(p.X) > 1800 || MathF.Abs(p.Z) > 1800) return s;
            int x = (int)MathF.Floor(p.X), z = (int)MathF.Floor(p.Z);
            if (!Tiles.TryGetValue(Key(x, z), out var tile) && (x & 15) != 15 && (z & 15) != 15)
                return s;
            Triangle(p.X - x, p.Z - z, Edge, out int side, out float u, out float v, out float w);
            Change a, b, c;
            if ((x & 15) != 15 && (z & 15) != 15)
            {
                int i = Local(x, z);
                a = tile[i]; b = tile[i + side]; c = tile[i + Edge + 1];
            }
            else
            {
                a = Get(x, z);
                b = side == 1 ? Get(x + 1, z) : Get(x, z + 1);
                c = Get(x + 1, z + 1);
            }
            float y = s.Y + (a.Rise * u + b.Rise * v + c.Rise * w) * 0.01f;
            float water = s.Water + (a.WaterRise * u + b.WaterRise * v + c.WaterRise * w) * 0.01f;
            if (levelsOnly) return new Surface(y, water, 0, 0, 0, 0, 0, default);
            float wear = (a.Wear * u + b.Wear * v + c.Wear * w) / 255;
            float clear = (a.Clear * u + b.Clear * v + c.Clear * w) / 255;
            return new Surface(y, water, s.Moisture, s.Fertility, s.Flood,
                               s.Cover * (1 - clear), wear, s.Flow);
        }
    }
}

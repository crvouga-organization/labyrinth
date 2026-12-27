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

        // A moving reach is sampled on the edges of a north-up grid. Two
        // successive steps can cross the other diagonal by a common wet
        // corner. Connect the measured banks along that reach instead of
        // drawing a new kink in the waterline at every four-metre vertex.
        // The original samples and every flowing edge stay intact.
        LandCell[] banks;
        internal bool ChannelBanks => banks != null;
        internal void FitBanks(LandCell[] cells)
        {
            banks = cells;
            for (int p = 0; p < Length; p++)
            {
                if (!Cells[p].Running) continue;
                int bend = cells[p].Downstream;
                if ((uint)bend >= Length || !Cells[bend].Running) continue;
                int q = cells[bend].Downstream;
                if ((uint)q >= Length || !Cells[q].Running || Math.Abs(q - p) != Size - 1) continue;
                int tile = Math.Min(p, q) - 1;
                if (!Interior(tile)) continue;
                int opposite = tile + Size + 1;
                if (bend != tile && bend != opposite) continue;
                if (!Bank(bend == tile ? opposite : tile)) continue;
                cells[tile].CrossBank = true;
                // Keep the rest of this bank between its two dry shoulders.
                // Do not join two separate pools or cut a flowing diagonal.
                int direction = bend == tile ? 1 : -1;
                FitShoulder(tile + direction);
                FitShoulder(tile + direction * Size);
            }

            // A zero-depth tidal vertex is still an outlet. In particular,
            // never replace a receiver edge leading to the sea.
            bool Bank(int i) => Cells[i].Catchment > 0 && !Cells[i].Wet;
            bool Interior(int i) => (uint)i < Length - Size - 1 && i % Size < Size - 1;
            void FitShoulder(int a)
            {
                if (!Interior(a) || !Bank(a + 1) || !Bank(a + Size)) return;
                int b = a + Size + 1;
                if (Cells[a].Running && Bank(b) || Cells[b].Running && Bank(a)) cells[a].CrossBank = true;
            }
        }

        void Facet(Point p, out int a, out int b, out int c, out float u, out float v, out float w)
        {
            float x = p.X / Step, z = p.Z / Step;
            int ix = (int)MathF.Floor(x), iz = (int)MathF.Floor(z);
            int i = (iz + Half) * Size + ix + Half;
            SurveyGrid.Facet(i, x - ix, z - iz, banks != null && banks[i].CrossBank,
                             out a, out b, out c, out u, out v, out w);
        }

        // Read the same north-up triangle as the natural surface. Both
        // stages of erosion are already present in the unoccupied chart.
        internal Bedrock RockAt(Point p)
        {
            if (!Inside(p)) return new Bedrock(0, 1, 0);
            Facet(p, out int i, out int j, out int k, out float u, out float v, out float w);
            ref readonly Earth a = ref Cells[i];
            ref readonly Earth b = ref Cells[j];
            ref readonly Earth c = ref Cells[k];
            return new Bedrock((a.Resistance * u + b.Resistance * v + c.Resistance * w) / 255,
                (a.Exposure * u + b.Exposure * v + c.Exposure * w) / 255,
                ((a.Rock - a.Bed) * u + (b.Rock - b.Bed) * v + (c.Rock - c.Bed) * w) * 0.01f);
        }

        // Both reads use the same natural triangle, including river banks.
        static float Elevation(in Earth a, in Earth b, in Earth c, float u, float v, float w, out float water)
        {
            float y = (a.Bed * u + b.Bed * v + c.Bed * w) * 0.01f;
            water = (a.Stage * u + b.Stage * v + c.Stage * w) * 0.01f;
            return y;
        }

        internal float Elevation(Point p, out float water)
        {
            if (!Inside(p)) { water = Offshore.Water; return Offshore.Y; }
            Facet(p, out int i, out int j, out int k, out float u, out float v, out float w);
            return Elevation(Cells[i], Cells[j], Cells[k], u, v, w, out water);
        }

        internal Surface Sample(Point p, bool levelsOnly = false)
        {
            if (!Inside(p)) return Offshore;
            Facet(p, out int i, out int j, out int k, out float u, out float v, out float w);
            ref readonly Earth a = ref Cells[i];
            ref readonly Earth b = ref Cells[j];
            ref readonly Earth c = ref Cells[k];
            float y = Elevation(a, b, c, u, v, w, out float water);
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
        // Keep the same keys and enumeration for the compiler and chart.
        // A grade needs the same few rows millions of times. Each occupied
        // row adds 256 references to the original tiles, no copied samples.
        readonly Dictionary<int, Change[]> tiles = new Dictionary<int, Change[]>();
        readonly Change[][][] rows = new Change[256][][];
        internal IReadOnlyDictionary<int, Change[]> Tiles => tiles;

        internal void SetTile(int key, Change[] tile)
        {
            tiles[key] = tile;
            (rows[key >> 8] ??= new Change[256][])[key & 255] = tile;
        }

        // A trial road can be taken up again before the survey is sealed.
        internal void RemoveTile(int key)
        {
            if (tiles.Remove(key)) rows[key >> 8][key & 255] = null;
        }

        internal static int Key(int x, int z) => ((z >> 4) + 128) * 256 + (x >> 4) + 128;
        static int Local(int x, int z) => (z & 15) * Edge + (x & 15);

        internal ref Change Edit(int x, int z)
        {
            int key = Key(x, z);
            if (!tiles.TryGetValue(key, out var tile)) SetTile(key, tile = new Change[TileArea]);
            return ref tile[Local(x, z)];
        }

        // Grade limits both coordinates to the interior of the chart,
        // including the extra samples on the far side of each metre.
        Change[] Tile(int x, int z) => rows[(z >> 4) + 128]?[(x >> 4) + 128];
        Change Get(int x, int z) => Tile(x, z) is Change[] t ? t[Local(x, z)] : default;

        // Keep the two scalar levels until the last ground operation.
        // The courts need millions of heights without wear or cover.
        internal bool Grade(Point p, ref float y, ref float water, bool levelsOnly,
                            out float wear, out float clear)
        {
            wear = clear = 0;
            if (!(MathF.Abs(p.X) <= 1800 && MathF.Abs(p.Z) <= 1800)) return false;
            int x = (int)MathF.Floor(p.X), z = (int)MathF.Floor(p.Z);
            var tile = Tile(x, z);
            if (tile == null && (x & 15) != 15 && (z & 15) != 15)
                return false;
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
            y += (a.Rise * u + b.Rise * v + c.Rise * w) * 0.01f;
            water += (a.WaterRise * u + b.WaterRise * v + c.WaterRise * w) * 0.01f;
            if (levelsOnly) return true;
            wear = (a.Wear * u + b.Wear * v + c.Wear * w) / 255;
            clear = (a.Clear * u + b.Clear * v + c.Clear * w) / 255;
            return true;
        }

        internal Surface Apply(Surface s, Point p, bool levelsOnly = false)
        {
            float y = s.Y, water = s.Water;
            if (!Grade(p, ref y, ref water, levelsOnly, out float wear, out float clear)) return s;
            if (levelsOnly) return new Surface(y, water, 0, 0, 0, 0, 0, default);
            return new Surface(y, water, s.Moisture, s.Fertility, s.Flood,
                               s.Cover * (1 - clear), wear, s.Flow);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Rendering
{
    // Running water keeps its own measure: seconds of travel down the brook
    // and metres across it. A pattern in travel less time drifts with the
    // current for ever without stretching.
    [StructLayout(LayoutKind.Sequential)]
    internal struct BrookCorner
    {
        public const int Size = 36;
        public V Position;
        public float Travel, Across, Deep, Speed;
        // Way along x and z, white water, how much of the brook is left.
        public byte WayX, WayZ, White, Share;
        // Fall of the surface per metre, share of the way to the bank, m/s in
        // the middle, fall of the valley.
        public byte Pitch, Bank, Middle, Valley;
    }

    // The surface of the brooks and of the pools, in pieces small enough to
    // leave out when nobody looks at them.
    internal sealed class WaterBrook
    {
        public sealed class Piece
        {
            public BrookCorner[] Corners;
            public ushort[] Faces;
            public V Low, High;
        }

        const int Columns = 11;
        const float Longest = 24;
        // Closer towards the banks, where the depth changes.
        static readonly float[] Shares = { -1.12f, -.94f, -.76f, -.54f, -.28f, 0, .28f, .54f, .76f, .94f, 1.12f };

        static byte Signed(float v) => (byte)(Rules.Clamp(v, -1, 1) * 127 + 128.5f);
        static byte Part(float v) => (byte)(Rules.Clamp(v, 0, 1) * 255 + .5f);

        static float Ground(IIsland island, Point p) => island is IIslandLevels levels ? levels.Elevation(p, out _) : island.Sample(p).Y;

        // One piece at a time, so a host can spread them over frames.
        public static IEnumerable<Piece> Build(IIsland island)
        {
            foreach (var reach in Brook.For(island).Reaches)
            {
                int from = 0;
                while (from + 1 < reach.Length)
                {
                    int to = from + 1;
                    while (to + 1 < reach.Length && reach[to].Along - reach[from].Along < Longest) to++;
                    yield return Run(island, reach, from, to);
                    from = to;
                }
            }
            foreach (var pool in Pools(island)) yield return pool;
        }

        static Piece Run(IIsland island, Brook.Station[] reach, int from, int to)
        {
            var corners = new List<BrookCorner>((to - from + 1) * Columns);
            float last = -1;
            int rows = 0;
            for (int i = from; i <= to; i++)
            {
                ref readonly var s = ref reach[i];
                // Still water needs few rows.
                bool quiet = i > from && i < to && s.White < .05f && reach[i - 1].White < .05f && s.Along - last < .75f &&
                             Abs(reach[i - 1].Level - s.Level) < .008f && Abs(reach[i + 1].Level - s.Level) < .008f;
                if (quiet) continue;
                last = s.Along;
                rows++;
                ref readonly var above = ref reach[Math.Max(0, i - 1)];
                ref readonly var below = ref reach[Math.Min(reach.Length - 1, i + 1)];
                float pitch = (above.Level - below.Level) / Max(.02f, below.Along - above.Along);
                for (int k = 0; k < Columns; k++)
                {
                    float share = Shares[k], across = share * (share < 0 ? s.Left : s.Right);
                    Point p = s.At + s.Way.Right * across;
                    float inside = Rules.Clamp(1 - share * share, 0, 1);
                    float deep = s.Level - Ground(island, p);
                    // Water stands a little higher where it is quick, and a
                    // brook that ends dives under the water it joins.
                    float y = s.Level + .012f * s.Speed * inside - (1 - s.Share) * .16f;
                    corners.Add(new BrookCorner
                    {
                        Position = new V(p.X, y, p.Z), Travel = s.Travel, Across = across, Deep = deep,
                        Speed = s.Speed * (.35f + .65f * Pow(inside, .6f)), WayX = Signed(s.Way.X), WayZ = Signed(s.Way.Z),
                        White = Part(s.White * (.55f + .45f * inside)), Share = Part(s.Share), Pitch = Part(pitch * .5f),
                        Bank = Part(1 - Abs(share)), Middle = Part(Rules.Clamp(s.Speed, .45f, 3.2f) * .25f), Valley = Part(s.Slope * 2)
                    });
                }
            }
            var faces = new List<ushort>((rows - 1) * (Columns - 1) * 6);
            for (int r = 0; r + 1 < rows; r++)
            for (int k = 0; k + 1 < Columns; k++)
            {
                int a = r * Columns + k, b = a + 1, c = a + Columns, d = c + 1;
                // Leave out what lies under the bank on all sides.
                if (corners[a].Deep < -.12f && corners[b].Deep < -.12f && corners[c].Deep < -.12f && corners[d].Deep < -.12f) continue;
                faces.Add((ushort)a); faces.Add((ushort)c); faces.Add((ushort)b);
                faces.Add((ushort)b); faces.Add((ushort)c); faces.Add((ushort)d);
            }
            return Finish(corners, faces);
        }

        static Piece Finish(List<BrookCorner> corners, List<ushort> faces)
        {
            var piece = new Piece { Corners = corners.ToArray(), Faces = faces.ToArray(), Low = new V(1e9f), High = new V(-1e9f) };
            foreach (var c in piece.Corners)
            {
                piece.Low = V.Min(piece.Low, c.Position);
                piece.High = V.Max(piece.High, c.Position);
            }
            return piece;
        }

        // Lakes and ponds lie still at the level of the survey.
        static IEnumerable<Piece> Pools(IIsland island)
        {
            if (!(island is ILayeredIsland layered) || layered.Atlas?.Land == null) yield break;
            var land = layered.Atlas.Land;
            const int side = SurveyGrid.Side, block = 12;
            bool Still(int cell) => (land[cell].Form & (Landform.Lake | Landform.Pond)) != 0 && land[cell].Depth > 0 && land[cell].WaterCm > Harbor.Sea * 100 + 6;
            for (int bj = 1; bj < side - 1; bj += block)
            for (int bi = 1; bi < side - 1; bi += block)
            {
                var corners = new List<BrookCorner>();
                var faces = new List<ushort>();
                var at = new Dictionary<(int, int), int>();
                for (int j = bj; j < Math.Min(side - 1, bj + block); j++)
                for (int i = bi; i < Math.Min(side - 1, bi + block); i++)
                {
                    // One cell of margin, for the bank to cut.
                    int cell = j * side + i, level = int.MinValue;
                    for (int n = 0; n < 9 && level == int.MinValue; n++)
                    {
                        int other = cell + (n + 4) % 9 % 3 - 1 + ((n + 4) % 9 / 3 - 1) * side;
                        if (Still(other)) level = land[other].WaterCm;
                    }
                    if (level == int.MinValue || (land[cell].Form & Landform.Sea) != 0) continue;
                    int Corner(int x, int z)
                    {
                        if (at.TryGetValue((x, z), out int known)) return known;
                        Point geo = SurveyGrid.At(cell) + new Point(x - 2 * i - 1, z - 2 * j - 1) * (SurveyGrid.Step * .5f);
                        Point p = layered.Frame.ToWorld(geo);
                        float y = level * .01f;
                        corners.Add(new BrookCorner
                        {
                            Position = new V(p.X, y, p.Z), Travel = p.X, Across = p.Z, Deep = y - Ground(island, p), Speed = 0,
                            WayX = 255, WayZ = 128, Share = 255, Bank = 255, Middle = 64
                        });
                        return at[(x, z)] = corners.Count - 1;
                    }
                    for (int v = 0; v < 2; v++)
                    for (int u = 0; u < 2; u++)
                    {
                        int a = Corner(2 * i + u, 2 * j + v), b = Corner(2 * i + u + 1, 2 * j + v), c = Corner(2 * i + u, 2 * j + v + 1), d = Corner(2 * i + u + 1, 2 * j + v + 1);
                        if (corners[a].Deep < 0 && corners[b].Deep < 0 && corners[c].Deep < 0 && corners[d].Deep < 0) continue;
                        faces.Add((ushort)a); faces.Add((ushort)c); faces.Add((ushort)b);
                        faces.Add((ushort)b); faces.Add((ushort)c); faces.Add((ushort)d);
                    }
                }
                if (faces.Count > 0) yield return Finish(corners, faces);
            }
        }
    }
}

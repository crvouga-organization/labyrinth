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

    // A stone in the brook. Wet as far as the water reaches it.
    [StructLayout(LayoutKind.Sequential)]
    internal struct CobbleCorner
    {
        public const int Size = 20;
        public V Position;
        public byte NormalX, NormalY, NormalZ, Tone;
        // Metres over the water + .5, moss, height over the bed, seep gravel (1) or leaf (255).
        public byte Above, Moss, Foot, Spare;
    }

    // The surface of the brooks and of the pools, in pieces small enough to
    // leave out when nobody looks at them.
    internal sealed class WaterBrook
    {
        public sealed class Piece
        {
            public BrookCorner[] Corners;
            public ushort[] Faces;
            public CobbleCorner[] Cobbles = Array.Empty<CobbleCorner>();
            public ushort[] CobbleFaces = Array.Empty<ushort>();
            public V Low, High;
            // Both the camera and the skyline must leave room for heaving water.
            public V DrawLow => Low - .1f * V.UnitY;
            public V DrawHigh => High + .1f * V.UnitY;
        }

        const int Columns = 11;
        const float Longest = 24;
        // Closer towards the banks, where the depth changes.
        static readonly float[] Shares = { -1.12f, -.94f, -.76f, -.54f, -.28f, 0, .28f, .54f, .76f, .94f, 1.12f };

        static byte Signed(float v) => (byte)(Rules.Clamp(v, -1, 1) * 127 + 128.5f);
        static byte Part(float v) => (byte)(Rules.Clamp(v, 0, 1) * 255 + .5f);

        static float Ground(IIsland island, Point p) => island is IIslandLevels levels ? levels.Elevation(p, out _) : island.Sample(p).Y;

        // The survey floods the whole width of a channel. Where a brook runs
        // through it, the ground is as wet as that brook makes it. 128 is dry.
        public static byte Sounding(ILayeredIsland chart, Point p, float y, byte survey)
        {
            var land = chart?.Atlas?.Land;
            if (survey <= 100 || y < Harbor.Sea - .1f || land == null) return survey;
            // Any of the cells around may be the channel.
            Point geo = chart.Frame.ToGeographic(p);
            Landform near = 0;
            for (int k = 0; k < 4; k++)
            {
                int cell = SurveyGrid.Index(geo + new Point((k & 1) - .5f, (k >> 1) - .5f) * SurveyGrid.Step);
                if ((uint)cell < SurveyGrid.Count) near |= land[cell].Form;
            }
            if ((near & Landform.Channel) == 0 || (near & (Landform.Lake | Landform.Pond | Landform.Marsh)) != 0) return survey;
            float over = Brook.For((IIsland)chart).Over(p, y);
            return (byte)Math.Min(survey, Math.Max(0, 128 + (int)MathF.Round(Rules.Clamp(over, -2, 1.9f) * 64)));
        }

        // One piece at a time, so a host can spread them over frames.
        public static IEnumerable<Piece> Build(IIsland island)
        {
            var brook = Brook.For(island);
            int stone = 0;
            for (int r = 0; r < brook.Reaches.Count; r++)
            {
                var reach = brook.Reaches[r];
                var own = new List<Brook.Stone>();
                for (; stone < brook.Stones.Count && brook.Stones[stone].Reach == r; stone++) own.Add(brook.Stones[stone]);
                own.Sort((a, b) => a.Along != b.Along ? a.Along.CompareTo(b.Along) : a.Key.CompareTo(b.Key));
                int from = 0, first = 0;
                while (from + 1 < reach.Length)
                {
                    int to = from + 1;
                    while (to + 1 < reach.Length && reach[to].Along - reach[from].Along < Longest) to++;
                    int last = first;
                    float end = to + 1 == reach.Length ? float.MaxValue : reach[to].Along;
                    while (last < own.Count && own[last].Along < end) last++;
                    var piece = Run(island, reach, from, to, own, first);
                    Cobble(piece, own, first, last);
                    if (from == 0) Seep(piece, island, reach[0]);
                    yield return piece;
                    first = last;
                    from = to;
                }
            }
            foreach (var pool in Pools(island)) yield return pool;
        }

        // Follow the dry tributaries feeding a wet first section. Gravel
        // gathers below their convergence. Only mapped permeable springs
        // expose larger flakes at the lip. Everything fits the occupied bed.
        static void Seep(Piece piece, IIsland island, Brook.Station head)
        {
            if (!(island is ILayeredIsland chart) || chart.Atlas?.Land == null) return;
            var land = chart.Atlas.Land;
            int cell = SurveyGrid.Index(chart.Frame.ToGeographic(head.At));
            if ((uint)cell >= SurveyGrid.Count || (land[cell].Form & Landform.Channel) == 0 ||
                head.Level <= Harbor.Sea + .1f || head.Level <= Ground(island, head.At)) return;
            var walls = island.FittedWalls();
            var vertices = new List<CobbleCorner>();
            var faces = new List<ushort>();
            int limit = Math.Min(1500, ushort.MaxValue - piece.Cobbles.Length);
            bool spring = (land[cell].Form & Landform.Spring) != 0;
            for (int k = 0; k < 9; k++)
            {
                int up = cell + k % 3 - 1 + (k / 3 - 1) * SurveyGrid.Side;
                if ((uint)up >= SurveyGrid.Count || land[up].Downstream != cell) continue;
                if (land[up].Depth > 0) return;
                if (land[up].Height <= head.Level || land[up].Catchment < 8) continue;
                Point delta = chart.Frame.ToWorld(SurveyGrid.At(up)) - head.At;
                float fraction = land[up].Catchment / Max(1, land[cell].Catchment);
                float grade = (land[up].Height - head.Level) / delta.Length;
                float width = Rules.Clamp(head.Half * Sqrt(fraction), .17f, .82f);
                ulong seed = Rules.Stream(island.Seed ^ 0x53454550UL, (ulong)up);
                // A small seasonal hollow supplies less sediment than a
                // persistent spring. Secondary forks share the same budget.
                float supply = Rules.Clamp(land[up].Catchment / 200f, .18f, 1);
                float samples = (spring ? 96 : 72) * fraction * Sqrt(supply);
                for (int j = 0; j < samples && vertices.Count + 20 <= limit; j++)
                {
                    ulong key = Rules.Stream(seed, (ulong)j);
                    float Pick(int n) => Rules.Unit(key, (ulong)n);
                    float t = Pick(1), along = t * t * delta.Length;
                    Point way = delta.Unit;
                    float side = (2 * Pick(2) - 1) * width * (1.8f - t);
                    Point p = head.At + way * along + way.Right * side;
                    // Sort sediment toward the thread, leaving the flanks
                    // for roots. The downhill side also beds the first riffle.
                    if (j % 5 == 0) p = head.At + head.Way * (t * 1.4f) + head.Way.Right * side;
                    var bed = island.Sample(p);
                    float damp = Rules.Clamp(bed.Moisture * (1 - .65f * t * t) + .4f * (1 - t), 0, 1);
                    if (bed.Wear > .06f || damp < .25f || bed.Depth > .16f) continue;
                    var town = chart.Atlas.Town;
                    int owner = SurveyGrid.Index(chart.Frame.ToGeographic(p));
                    if (town != null && (uint)owner < SurveyGrid.Count && town[owner].Cultivation > 0) continue;
                    bool leaf = Abs(side) > width * .65f && bed.Depth < .02f && bed.Cover > .05f && Pick(3) < damp;
                    float rock = island is IRockSurvey survey ? survey.RockAt(p).Resistance : land[up].Resistance / 255f;
                    float ledge = spring && along < 1 && Abs(side) > width * .35f ? Rules.Clamp(grade * 3 + rock * .45f, 0, 1) : 0;
                    float radius = leaf ? .21f : .045f + Pick(4) * (.105f + .32f * ledge);
                    bool clear = p.Distance(island.Port.Wheel) > 4 + radius && !island.Port.Bridge.Contains(p, radius);
                    for (int i = 0; clear && i < walls.Count; i++) clear = !walls[i].Contains(p, radius + .3f);
                    if (!clear) continue;
                    foreach (var plot in island.Plots)
                        if (plot.Door.Distance(p) < 1.2f + radius) { clear = false; break; }
                    if (!clear) continue;
                    int Vertex(Point at, float h, V normal, float tone)
                    {
                        float y = Ground(island, at) + h;
                        vertices.Add(new CobbleCorner {
                            Position = new V(at.X, y, at.Z), NormalX = Signed(normal.X), NormalY = Signed(normal.Y), NormalZ = Signed(normal.Z),
                            Tone = Part(tone), Moss = Part(damp), Foot = Part(h), Spare = leaf ? (byte)255 : (byte)1,
                            Above = Part(.5f + h + .14f * (1 - damp) - bed.Depth)
                        });
                        return piece.Cobbles.Length + vertices.Count - 1;
                    }
                    void Face(int a, int b, int c)
                    {
                        faces.Add((ushort)a); faces.Add((ushort)b); faces.Add((ushort)c);
                    }
                    if (leaf)
                    {
                        // Folded blades rooted in the moist shoulder.
                        for (int b = 0; b < 4; b++)
                        {
                            Point d = Point.Forward(Pick(5 + b) * 6.28f);
                            float height = (.11f + .32f * Pick(10 + b)) * damp;
                            Point mid = p + d * (.23f * height), span = d.Right * (.09f * height);
                            V n = V.Normalize(new V(-d.X, .65f, -d.Z));
                            float tint = Pick(15 + b);
                            int a = Vertex(p, -.025f, n, tint);
                            Vertex(mid - span, height * .58f, n, tint);
                            Vertex(mid, height * .65f, V.UnitY, tint);
                            Vertex(mid + span, height * .58f, n, tint);
                            Vertex(p + d * (.47f * height), height, n, tint);
                            Face(a,a+1,a+2); Face(a,a+2,a+3); Face(a+1,a+4,a+2); Face(a+2,a+4,a+3);
                        }
                        continue;
                    }
                    // A shallow, irregular crown with its perimeter buried.
                    float rise = Min(.17f, radius * (.33f + .36f * Pick(6))), tone = Pick(7);
                    int top = Vertex(p, rise, V.UnitY, tone);
                    for (int b = 0; b < 6; b++)
                    {
                        float turn = (b + .4f * Pick(10 + b)) * MathF.PI / 3;
                        Point d = (way * (.64f * Cos(turn)) + way.Right * Sin(turn)) * (radius * (.8f + .2f * Pick(20 + b)));
                        V n = V.Normalize(new V(d.X, radius * .6f, d.Z));
                        Vertex(p + d * .68f, rise * (.48f + .46f * Pick(30 + b)), n, tone);
                        Vertex(p + d, -.035f, n, tone);
                    }
                    for (int b = 0; b < 6; b++)
                    {
                        int a = top + 1 + b * 2, next = top + 1 + (b + 1) % 6 * 2;
                        Face(top,a,next); Face(a,a+1,next); Face(next,a+1,next+1);
                    }
                }
            }
            if (vertices.Count == 0) return;
            foreach (var v in vertices)
            {
                piece.Low = V.Min(piece.Low, v.Position);
                piece.High = V.Max(piece.High, v.Position);
            }
            vertices.InsertRange(0, piece.Cobbles);
            faces.InsertRange(0, piece.CobbleFaces);
            piece.Cobbles = vertices.ToArray();
            piece.CobbleFaces = faces.ToArray();
        }

        // No sill is straight. It bows with the stones that hold it.
        static float Bow(float across, float along, ulong seed)
        {
            float turn = Rules.Unit(seed, 11) * 6.28f;
            return .34f * Sin(across * 1.05f + turn + .21f * along) + .20f * Sin(across * 2.7f + 2 * turn - .37f * along) + .11f * Sin(across * 6.1f + .8f * along);
        }

        static Piece Run(IIsland island, Brook.Station[] reach, int from, int to, List<Brook.Stone> stones, int first)
        {
            // Water from a few stones above still reaches in here.
            while (first > 0 && stones[first - 1].Along > reach[from].Along - 3) first--;
            var corners = new List<BrookCorner>((to - from + 1) * Columns);
            float last = -1;
            // Follow the wet bed behind the first section to the contact
            // with the hillside. A pool at the head receives the same seam.
            int rows = from == 0 ? 1 : 0;
            if (from == 0)
                for (int k = 0; k < Columns; k++) corners.Add(default);
            for (int i = from; i <= to; i++)
            {
                ref readonly var s = ref reach[i];
                // Still water needs few rows.
                bool quiet = i > from && i < to && s.White < .05f && reach[i - 1].White < .05f && s.Along - last < .75f &&
                             Abs(reach[i - 1].Level - s.Level) < .008f && Abs(reach[i + 1].Level - s.Level) < .008f;
                if (quiet) continue;
                last = s.Along;
                rows++;
                for (int k = 0; k < Columns; k++)
                {
                    float share = Shares[k], across = share * (share < 0 ? s.Left : s.Right);
                    Point p = s.At + s.Way.Right * across;
                    float inside = Rules.Clamp(1 - share * share, 0, 1);
                    // Read the falls a little further up or down the brook.
                    int near = i;
                    float along = s.Along + Bow(across, s.Along, island.Seed) * s.Share * Min(1, Abs(across));
                    while (near > 0 && reach[near].Along > along) near--;
                    while (near + 2 < reach.Length && reach[near + 1].Along <= along) near++;
                    ref readonly var a = ref reach[near];
                    ref readonly var b = ref reach[Math.Min(near + 1, reach.Length - 1)];
                    float t = Rules.Clamp((along - a.Along) / Max(.01f, b.Along - a.Along), 0, 1);
                    float level = a.Level + (b.Level - a.Level) * t, white = a.White + (b.White - a.White) * t;
                    float pitch = (a.Level - b.Level) / Max(.02f, b.Along - a.Along);
                    float ground = Ground(island, p);
                    // Water piles up before a stone and is torn behind it.
                    for (int q = first; q < stones.Count && stones[q].Along < s.Along + 1.2f; q++)
                    {
                        var stone = stones[q];
                        Point d = p - stone.At;
                        float down = d.Dot(s.Way), side = d.Dot(s.Way.Right) / (stone.Radius * 1.15f + .08f);
                        if (down < -.6f || down > 3 || Abs(side) > 2.2f) continue;
                        float proud = Rules.Clamp((stone.Y + stone.Rise - s.Level) / .08f + 1, 0, 1), pull = Min(1.5f, s.Speed);
                        float shape = Exp(-side * side) * proud;
                        white = Max(white, shape * .62f * Rules.Clamp(s.Speed * .8f, 0, 1) * (down < 0 ? Exp(down * 5) : Exp(-down / (.25f + .55f * pull))));
                        level += shape * .035f * pull * pull * (down < 0 ? Exp(down * 4) : -Exp(-down * 3));
                    }
                    // Pin the centre to the physical longitudinal profile.
                    // A bow or standing wave can turn aside, never dam it.
                    level = share == 0 ? s.Level : Brook.Surface(s, share, level, ground);
                    if (Abs(share) < .9f) level = Max(level, Min(s.Level, ground + .06f));
                    // The edge goes into the bank and never stands above it.
                    else if (ground > level - .4f) level = Min(level, ground + (Abs(share) < 1 ? .015f : -.14f));

                    // A brook dives under the water it joins.
                    float y = level - (1 - s.Share) * Min(.16f, Max(0, level - ground - .03f));
                    float deep = y - ground;
                    white *= Rules.Ease(deep / .08f);
                    corners.Add(new BrookCorner
                    {
                        Position = new V(p.X, y, p.Z), Travel = s.Travel, Across = across, Deep = deep,
                        Speed = s.Speed * (.35f + .65f * Pow(inside, .6f)), WayX = Signed(s.Way.X), WayZ = Signed(s.Way.Z),
                        White = Part(white * (.6f + .4f * inside)), Share = Part(s.Share), Pitch = Part(pitch * .5f),
                        Bank = Part(1 - Abs(share)), Middle = Part(Rules.Clamp(s.Speed, .45f, 3.2f) * .25f), Valley = Part(s.Slope * 2)
                    });
                    if (i == 0)
                    {
                        var rim = corners[corners.Count - 1];
                        float distance = 0;
                        // Stay within the upstream half-cell. Stop at the
                        // first dry sounding, including a submerged lip.
                        while (distance < SurveyGrid.Step * .5f)
                        {
                            distance += .125f;
                            Point q = p - s.Way * distance;
                            var bed = island.Sample(q);
                            rim.Position = new V(q.X, y, q.Z);
                            rim.Deep = Min(y, bed.Water) - bed.Y;
                            if (rim.Deep <= 0) break;
                        }
                        rim.Travel -= distance / Max(.45f, s.Speed);
                        rim.Share = rim.White = rim.Pitch = 0;
                        corners[k] = rim;
                    }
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

        // Twelve corners of an icosahedron, each edge halved once.
        static readonly V[] Round = new V[42];
        static readonly byte[] RoundFaces = new byte[240];

        static WaterBrook()
        {
            const float g = 1.618034f;
            var twelve = new[] { new V(-1, g, 0), new V(1, g, 0), new V(-1, -g, 0), new V(1, -g, 0), new V(0, -1, g), new V(0, 1, g),
                                 new V(0, -1, -g), new V(0, 1, -g), new V(g, 0, -1), new V(g, 0, 1), new V(-g, 0, -1), new V(-g, 0, 1) };
            int[] sides = { 0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                            3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1 };
            int n = 0, f = 0;
            foreach (var v in twelve) Round[n++] = V.Normalize(v);
            var half = new Dictionary<int, int>();
            int Middle(int a, int b)
            {
                int key = Math.Min(a, b) * 64 + Math.Max(a, b);
                if (half.TryGetValue(key, out int at)) return at;
                Round[n] = V.Normalize(Round[a] + Round[b]);
                half.Add(key, n);
                return n++;
            }
            for (int i = 0; i < sides.Length; i += 3)
            {
                int a = sides[i], b = sides[i + 1], c = sides[i + 2], d = Middle(a, b), e = Middle(b, c), m = Middle(c, a);
                foreach (int k in new[] { a, d, m, d, b, e, m, e, c, d, e, m }) RoundFaces[f++] = (byte)k;
            }
        }

        static void Cobble(Piece piece, List<Brook.Stone> stones, int from, int to)
        {
            to = Math.Min(to, from + ushort.MaxValue / Round.Length);
            if (to <= from) return;
            var corners = new CobbleCorner[(to - from) * Round.Length];
            var faces = new ushort[(to - from) * RoundFaces.Length];
            var shape = new V[Round.Length];
            var normal = new V[Round.Length];
            int v = 0, f = 0;
            for (int s = from; s < to; s++)
            {
                var stone = stones[s];
                float cos = Cos(stone.Turn), sin = Sin(stone.Turn), sink = stone.Radius * .35f;
                float high = (stone.Rise + sink) * .5f, wide = stone.Radius * (.92f + .3f * Rules.Unit(stone.Key, 21)), deep = stone.Radius * (.72f + .3f * Rules.Unit(stone.Key, 22));
                // Water has rounded it, but a few flat faces are left.
                var cuts = new System.Numerics.Vector4[7];
                for (int k = 0; k < cuts.Length; k++)
                {
                    float turn = Rules.Unit(stone.Key, (ulong)(30 + k)) * 6.283f, lift = Rules.Unit(stone.Key, (ulong)(40 + k)) * 1.7f - .45f;
                    var way = V.Normalize(new V(Cos(turn), lift, Sin(turn)));
                    cuts[k] = new System.Numerics.Vector4(way, .50f + .36f * Rules.Unit(stone.Key, (ulong)(50 + k)));
                }
                float tilt = stone.Turn, lean = stone.Radius * (.5f * Rules.Unit(stone.Key, 25) - .25f);
                for (int i = 0; i < shape.Length; i++)
                {
                    var p = Round[i];
                    foreach (var cut in cuts)
                    {
                        var way = new V(cut.X, cut.Y, cut.Z);
                        float over = V.Dot(p, way) - cut.W;
                        if (over > 0) p -= way * (over * .85f);
                    }
                    p *= 1 + .10f * Sin(p.X * 3.7f + tilt) * Sin(p.Y * 4.1f - tilt * 2) * Sin(p.Z * 3.3f + tilt * 3);
                    shape[i] = new V(p.X * wide + p.Y * lean, p.Y * high, p.Z * deep);
                    normal[i] = default;
                }
                for (int i = 0; i < RoundFaces.Length; i += 3)
                {
                    int a = RoundFaces[i], b = RoundFaces[i + 1], c = RoundFaces[i + 2];
                    var n = V.Cross(shape[b] - shape[a], shape[c] - shape[a]);
                    normal[a] += n; normal[b] += n; normal[c] += n;
                    faces[f++] = (ushort)(v + a); faces[f++] = (ushort)(v + b); faces[f++] = (ushort)(v + c);
                }
                float middle = stone.Y - sink + high;
                byte tone = Part(Rules.Unit(stone.Key, 23)), moss = Part(Rules.Clamp(Rules.Unit(stone.Key, 24) * 1.6f - .7f, 0, 1));
                for (int i = 0; i < shape.Length; i++)
                {
                    var p = new V(shape[i].X * cos + shape[i].Z * sin, shape[i].Y, shape[i].Z * cos - shape[i].X * sin);
                    var n = V.Normalize(new V(normal[i].X * cos + normal[i].Z * sin, normal[i].Y, normal[i].Z * cos - normal[i].X * sin));
                    // Wound to face outwards.
                    if (V.Dot(n, p) < 0) n = -n;
                    p += new V(stone.At.X, middle, stone.At.Z);
                    corners[v++] = new CobbleCorner
                    {
                        Position = p, NormalX = Signed(n.X), NormalY = Signed(n.Y), NormalZ = Signed(n.Z), Tone = tone,
                        Above = Part(p.Y - stone.Level + .5f), Moss = moss, Foot = Part(p.Y - stone.Y)
                    };
                    piece.Low = V.Min(piece.Low, p);
                    piece.High = V.Max(piece.High, p);
                }
            }
            piece.Cobbles = corners;
            piece.CobbleFaces = faces;
        }

        internal static Piece Finish(List<BrookCorner> corners, List<ushort> faces) =>
            Finish(corners.ToArray(), faces.ToArray());

        internal static Piece Finish(BrookCorner[] corners, ushort[] faces)
        {
            var piece = new Piece { Corners = corners, Faces = faces, Low = new V(1e9f), High = new V(-1e9f) };
            foreach (var c in piece.Corners)
            {
                piece.Low = V.Min(piece.Low, c.Position);
                piece.High = V.Max(piece.High, c.Position);
            }
            return piece;
        }

        // Lakes and ponds lie still at the level of the survey.
        // What a run has flooded. Frozen ponds are ice, and no water.
        public static IEnumerable<Piece> Floods(RunPlan plan, IIsland island)
        {
            if (plan == null || plan.Card.Cold) yield break;
            foreach (var pool in plan.Pools) yield return Fittings.Standing(pool, island);
        }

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

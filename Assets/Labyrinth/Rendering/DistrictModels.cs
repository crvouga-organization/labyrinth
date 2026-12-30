using System;
using System.Collections;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Art;
using Labyrinth.Contracts;

namespace Labyrinth.Rendering
{
    // What the shaders read at every corner of a chunk. One rule for the
    // game, its far levels and the offline viewer.
    internal readonly struct ChunkCorners
    {
        readonly Chunk chunk;
        readonly PigmentRows pigments;
        readonly Pennants pennants;
        readonly ILayeredIsland water;
        readonly byte[] panels, cuts;
        readonly byte quarry;
        readonly Vector3[] round;
        readonly BitArray roofed;
        public int Length => chunk.Vertices.Length;

        // The dry pit wheel shares the waterwheel's angle. Only timber
        // between the two outer journals can pick up river spray.
        internal static bool InSpray(ILayeredIsland island, float x)
        {
            if (!(island is ISettlement site) || site.Drive.Radius <= 0) return true;
            var drive = site.Drive;
            return MathF.Abs(x - drive.Center.X) <= drive.HalfSpan + MillShaft.Projection + .0001f;
        }

        public ChunkCorners(Chunk chunk, PigmentRows pigments, in Pennants pennants, ILayeredIsland water)
        {
            if (chunk.LeafFlex.Length != 0 && chunk.LeafFlex.Length != chunk.Vertices.Length)
                throw new ArgumentException("Incomplete leaf attachments", nameof(chunk));
            this.chunk = chunk; this.pigments = pigments; this.pennants = pennants; this.water = water;
            panels = DistrictPanels.Fit(chunk);
            cuts = Finishes.Cuts(chunk, panels);
            quarry = Finishes.Quarry(chunk.Quarry);
            round = Round(chunk);
            roofed = UnderRoof(chunk, water);
        }

        // Only fixed solid batches can belong to the houses. The occupied
        // room and the weather test share the same surveyed floor and eaves.
        static BitArray UnderRoof(Chunk chunk, ILayeredIsland land)
        {
            if (!(land is ISettlement town) || chunk.Group != 0 || !chunk.CastsShadow ||
                chunk.Bark || chunk.Waterline.Length != 0 || chunk.LeafCorners.Length != 0) return null;
            // Discard distant lots before fitting any of their rooms.
            var bounds = new DistrictExtent();
            foreach (ref readonly var corner in chunk.Vertices.AsSpan())
                bounds.Include(new Vector3(corner.X,corner.Y,corner.Z));
            HouseShelter[] rooms = null;
            int count = 0;
            foreach (var plot in town.Plots)
            {
                var wall = plot.Walls;
                if (wall.Center.X+wall.Half.X < bounds.Min.X || wall.Center.X-wall.Half.X > bounds.Max.X ||
                    wall.Center.Z+wall.Half.Z < bounds.Min.Z || wall.Center.Z-wall.Half.Z > bounds.Max.Z ||
                    !Interior.Shell(town,plot,out var room)) continue;
                rooms ??= new HouseShelter[town.Plots.Count];
                rooms[count++] = new HouseShelter(town,plot,room);
            }
            if (count == 0) return null;

            // A face receives weather as a unit. Its outer corners can
            // run into a wall on both sides of the room. The two halves
            // of a panel must give the same answer on either diagonal.
            BitArray dry = null;
            var v = chunk.Vertices;
            var f = chunk.Indices;
            Vector3 At(int i) => new Vector3(v[i].X,v[i].Y,v[i].Z);
            for (int i = 0; i < f.Length; i += 3)
            {
                int a = f[i], b = f[i+1], c = f[i+2];
                int d = i+5 < f.Length && f[i+3] == a && f[i+4] == c ? f[i+5] : -1;
                if (d >= 0) i += 3;
                if (Finishes.Family((int)v[a].Material) >= 4 || v[a].Material == Finishes.StillWater) continue;
                Vector3 centre = d >= 0 ? (At(a)+At(c))*.5f : (At(a)+At(b)+At(c))/3;
                for (int j = 0; j < count; ++j)
                {
                    if (!rooms[j].Covers(centre)) continue;
                    dry ??= new BitArray(v.Length);
                    dry[a] = dry[b] = dry[c] = true;
                    if (d >= 0) dry[d] = true;
                    break;
                }
            }
            return dry;
        }

        // A cord is laid with five flat sides. Its corners face away from its
        // middle, so that it looks round, and so that the shader can widen it
        // where it is thinner than a dot without opening a seam.
        static Vector3[] Round(Chunk chunk)
        {
            const float ahead = .809017f, aside = .587785f; // a tenth of a turn
            var v = chunk.Vertices;
            var f = chunk.Indices;
            Vector3[] round = null;
            for (int i = 0; i + 5 < f.Length; i += 3)
            {
                int a = f[i], b = f[i + 1], c = f[i + 2], d = f[i + 5];
                if (v[a].Material != Finishes.RopeClad || f[i + 3] != a || f[i + 4] != c) continue;
                round ??= new Vector3[v.Length];
                var n = new Vector3(v[a].NX, v[a].NY, v[a].NZ);
                var w = aside * Vector3.Normalize(new Vector3(v[b].X - v[a].X, v[b].Y - v[a].Y, v[b].Z - v[a].Z));
                round[a] = round[d] = ahead * n - w;
                round[b] = round[c] = ahead * n + w;
                i += 3;
            }
            return round;
        }

        public DistrictCorner this[int i]
        {
            get
            {
                ref readonly var source = ref chunk.Vertices[i];
                bool wetWheel = chunk.Group == 3 && InSpray(water, source.X);
                // Ground-level wood is a buttress, branch or nest lining.
                // Keep the bark scan even though these pieces cast no shadow.
                var corner = new DistrictCorner(source, pigments, chunk.LeafFlex.Length == 0 ? (byte)0 : chunk.LeafFlex[i], wetWheel,
                    chunk.LeafCorners.Length == 0 ? (byte)0 : chunk.LeafCorners[i], chunk.Bark || chunk.PlantDetail, !chunk.CastsShadow,
                    panels.Length == 0 ? (byte)0 : panels[i], source.Material == 3 ? pennants.Flex(source, chunk.Group) : (byte)0,
                    water, cuts.Length == 0 ? (byte)0 : cuts[i], quarry,
                    chunk.LeafCorners.Length == 0 ? (byte)0 : LeafCards.Of(chunk.LeafCorners[i], !chunk.CastsShadow, i >> 2),
                    roofed != null && roofed[i]);
                return round == null || round[i] == default ? corner : new DistrictCorner(round[i], corner);
            }
        }
    }

    // Where a finished surface goes before the island stands. A browser sends
    // it to the graphics card, so that it never lies in memory with the rest.
    // Carry must finish reading the corners before returning.
    internal interface ICarrier
    {
        object Carry(Shape shape);
        void Drop(object carried);
    }

    // One still surface, ready to upload, and its far levels once made.
    internal sealed class Model
    {
        public readonly Shape[] Levels = new Shape[1 + Rendering.Levels.Errors.Length];
        public readonly Vector3 Low, High;
        public readonly bool Plain, Earth;
        // The same levels once somebody carried them off. No shapes are left then.
        public object[] Carried { get; private set; }
        public Model(Shape whole)
        {
            Levels[0] = whole;
            Earth = whole.Corners[0].Material == 7;
            Low = whole.Extent.Min; High = whole.Extent.Max;
            Plain = whole.Plain;
        }

        // A piece without them shows its whole self, so this can wait until
        // the island is on screen. Each step is a fraction of a millisecond.
        public IEnumerable<int> Steps(Reducer reducer, DistrictCorner[][] pages = null) =>
            Rendering.Levels.Steps(Levels[0], reducer, Levels, pages);

        // Two levels that are one shape are one thing, and a level without
        // faces is none.
        public void Carry(ICarrier carrier)
        {
            var carried = Carried = new object[Levels.Length];
            for (int k = 0; k < carried.Length; k++)
                carried[k] = k > 0 && Levels[k] == Levels[k - 1] ? carried[k - 1] :
                    k > 0 && Levels[k].Faces.Length == 0 ? null : carrier.Carry(Levels[k]);
            Array.Clear(Levels, 0, Levels.Length);
        }

        // What saves most comes first, and hands its memory back first.
        public static int Larger(Model a, Model b) => b.Levels[0].Faces.Length.CompareTo(a.Levels[0].Faces.Length);
    }

    // Cuts everything still and built into pieces while an island loads. A
    // worker does it in one go. A browser rests between the steps.
    public sealed class DistrictModels : IDisposable
    {
        readonly Dictionary<object, Model[]> made = new Dictionary<object, Model[]>();
        readonly PigmentRows pigments;
        readonly Pennants pennants;
        readonly ILayeredIsland water;
        readonly Reducer reducer = new Reducer();
        readonly ICarrier carrier;
        DistrictCorner[] page;
        readonly DistrictCorner[][] pages;

        public DistrictModels(IIsland island, IngredientLibrary library) : this(island, library, null) { }

        // With a carrier the far levels are made at once, and nothing of a
        // piece stays in memory.
        internal DistrictModels(IIsland island, IngredientLibrary library, ICarrier carrier)
        {
            this.carrier = carrier;
            if (carrier != null) pages = new DistrictCorner[1 + Levels.Errors.Length][];
            pigments = new PigmentRows(new DistrictTiles(library));
            pennants = new Pennants(island.Port.Harbor);
            water = island as ILayeredIsland;
        }

        // Boats and wheels move, plants have a rule of their own, and the
        // trunks of the old trees go with them.
        static bool Still(Chunk chunk) => chunk.Group == 0 && chunk.LeafCorners.Length == 0 &&
            !chunk.Bark && !chunk.PlantDetail;

        // Only a completed early upload gives its page back. A retained
        // model owns its corners until its far levels have been made.
        DistrictCorner[] TakeCorners(int count)
        {
            var next = page;
            page = null;
            return next != null && next.Length >= count ? next : new DistrictCorner[count];
        }

        void ReturnCorners(DistrictCorner[] corners)
        {
            if (carrier != null && (page == null || page.Length < corners.Length)) page = corners;
        }

        public IEnumerable<object> Steps(Chunk chunk)
        {
            if (!Still(chunk) || made.ContainsKey(chunk)) yield break;
            var source = new ChunkCorners(chunk, pigments, pennants, water);
            int count = source.Length;
            var corners = TakeCorners(count);
            for (int i = 0; i < count; i++)
            {
                corners[i] = source[i];
                if ((i & 4095) == 4095) yield return null;
            }
            foreach (var _ in Steps(chunk, new Shape(corners, count, chunk.Indices))) yield return null;
            ReturnCorners(corners);
        }

        // What is cut lies in memory twice. Let go of all that nobody asks for
        // again: the ground is still read for its heights, and what throws no
        // shadow for the shelter under it. After this one view can be built from
        // them, and no second.
        public void LetGo(IEnumerable<Chunk> chunks)
        {
            foreach (var chunk in chunks)
                if (chunk.CastsShadow && chunk.Waterline.Length == 0 && chunk.Vertices[0].Material != 7 && made.ContainsKey(chunk))
                    chunk.LetGo();
        }

        // The courts of a maze stand still too, all but what the run moves. Each
        // is let go of as it is cut, or they would all lie in memory twice.
        public IEnumerable<object> Steps(MazeDrawing maze)
        {
            foreach (var bed in maze.Beds)
                foreach (var _ in Steps(bed, null)) yield return null;
        }

        internal IEnumerable<object> Steps(Fittings.Bed bed, Fittings.Bed buffers)
        {
            foreach (var part in new[] { bed.Core, bed.Fine })
            {
                if (part.Indices.Count == 0 || made.ContainsKey(part)) continue;
                int count = part.Vertices.Count;
                var corners = Shape.FitCorners(part, pigments, TakeCorners(count));
                yield return null;
                foreach (var _ in Steps(part, new Shape(corners, count, part.Indices.ToArray()))) yield return null;
                ReturnCorners(corners);
                if (buffers == null) part.LetGo();
                else part.LendTo(part == bed.Core ? buffers.Core : buffers.Fine);
            }
        }

        IEnumerable<object> Steps(object source, Shape whole)
        {
            // Complete the upload before asking Cut for the next piece.
            // Each level can then reuse its own corners even on a wide island.
            var pieces = new List<Model>();
            try
            {
                foreach (var shape in Levels.CutSteps(whole, reducer, pages))
                {
                    if (shape == null) { yield return null; continue; }
                    var piece = new Model(shape);
                    pieces.Add(piece);
                    yield return null;
                    if (carrier == null) continue;
                    foreach (int _ in piece.Steps(reducer, pages)) yield return null;
                    piece.Carry(carrier);
                    yield return null;
                }
                made.Add(source, pieces.ToArray());
                pieces = null;
            }
            finally
            {
                // Cancellation can leave some pieces on the card before
                // the completed group has passed to the district.
                if (pieces != null) Drop(pieces);
            }
        }

        public DistrictModels Finish(IEnumerable<Chunk> chunks, MazeDrawing maze)
        {
            foreach (var chunk in chunks) foreach (var _ in Steps(chunk)) { }
            if (maze != null) foreach (var _ in Steps(maze)) { }
            return this;
        }

        // Hands the pieces over and forgets them, so that each one's memory
        // is free again once the graphics card has it.
        internal bool Holds(object source) => made.ContainsKey(source);
        // Once an island stands this is none, or something is missing from it.
        public int Left => made.Count;
        internal Model[] Take(object source) => made.Remove(source, out var pieces) ? pieces : null;

        void Drop(IReadOnlyList<Model> pieces)
        {
            for (int i = 0; i < pieces.Count; ++i)
            {
                var carried = pieces[i].Carried;
                if (carried == null) continue;
                for (int k = 0; k < carried.Length; k++)
                    if (carried[k] != null && (k == 0 || carried[k] != carried[k - 1])) carrier.Drop(carried[k]);
            }
        }

        // What was carried off for an island that nobody came for.
        public void Dispose()
        {
            foreach (var pieces in made.Values) Drop(pieces);
            made.Clear();
            if (pages != null) Array.Clear(pages, 0, pages.Length);
            page = null;
        }
    }
}

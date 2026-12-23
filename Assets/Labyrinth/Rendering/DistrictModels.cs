using System;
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
        public int Length => chunk.Vertices.Length;

        public ChunkCorners(Chunk chunk, PigmentRows pigments, in Pennants pennants, ILayeredIsland water)
        {
            if (chunk.LeafFlex.Length != 0 && chunk.LeafFlex.Length != chunk.Vertices.Length)
                throw new ArgumentException("Incomplete leaf attachments", nameof(chunk));
            this.chunk = chunk; this.pigments = pigments; this.pennants = pennants; this.water = water;
            panels = DistrictPanels.Fit(chunk);
            cuts = Finishes.Cuts(chunk, panels);
            quarry = Finishes.Quarry(chunk.Quarry);
            round = Round(chunk);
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
                var corner = new DistrictCorner(source, pigments, chunk.LeafFlex.Length == 0 ? (byte)0 : chunk.LeafFlex[i], chunk.Group == 3,
                    chunk.LeafCorners.Length == 0 ? (byte)0 : chunk.LeafCorners[i], chunk.Bark, !chunk.CastsShadow,
                    panels.Length == 0 ? (byte)0 : panels[i], source.Material == 3 ? pennants.Flex(source, chunk.Group) : (byte)0,
                    water, cuts.Length == 0 ? (byte)0 : cuts[i], quarry,
                    chunk.LeafCorners.Length == 0 ? (byte)0 : LeafCards.Of(chunk.LeafCorners[i], !chunk.CastsShadow, i >> 2));
                return round == null || round[i] == default ? corner : new DistrictCorner(round[i], corner);
            }
        }
    }

    // Where a finished surface goes before the island stands. A browser sends
    // it to the graphics card, so that it never lies in memory with the rest.
    internal interface ICarrier
    {
        object Carry(Shape shape);
        object Carry(Mantle part);
        void Drop(object carried);
    }

    // One still surface, ready to upload, and its far levels once made.
    internal sealed class Model
    {
        public readonly Shape[] Levels = new Shape[1 + Rendering.Levels.Errors.Length];
        public readonly Vector3 Low, High;
        public readonly bool Plain = true, Earth;
        // The same levels once somebody carried them off. No shapes are left then.
        public object[] Carried { get; private set; }
        public Model(Shape whole)
        {
            Levels[0] = whole;
            Earth = whole.Corners[0].Material == 7;
            Low = new Vector3(float.MaxValue); High = new Vector3(float.MinValue);
            foreach (var c in whole.Corners)
            {
                Low = Vector3.Min(Low, c.Position); High = Vector3.Max(High, c.Position);
                Plain &= c.Plain;
            }
        }

        // A piece without them shows its whole self, so this can wait until
        // the island is on screen. Each step is a fraction of a millisecond.
        public IEnumerable<int> Steps(Reducer reducer) => Rendering.Levels.Steps(Levels[0], reducer, Levels);

        // Two levels that are one shape are one thing, and a level without
        // faces is none.
        public void Carry(ICarrier carrier)
        {
            var carried = new object[Levels.Length];
            for (int k = 0; k < carried.Length; k++)
                carried[k] = k > 0 && Levels[k] == Levels[k - 1] ? carried[k - 1] :
                    k > 0 && Levels[k].Faces.Length == 0 ? null : carrier.Carry(Levels[k]);
            Carried = carried;
            Array.Clear(Levels, 0, Levels.Length);
        }

        // What saves most comes first, and hands its memory back first.
        public static int Larger(Model a, Model b) => b.Levels[0].Faces.Length.CompareTo(a.Levels[0].Faces.Length);
    }

    // Cuts everything still and built into pieces while an island loads. A
    // worker does it in one go. A browser rests between the steps.
    public sealed class DistrictModels : IDisposable
    {
        readonly Dictionary<object, List<Model>> made = new Dictionary<object, List<Model>>();
        readonly Dictionary<Mantle, object> grown = new Dictionary<Mantle, object>();
        readonly PigmentRows pigments;
        readonly Pennants pennants;
        readonly ILayeredIsland water;
        Reducer reducer = new Reducer();
        readonly ICarrier carrier;
        readonly IIsland island;
        GroundHeights heights;
        int unread; // face corners of the ground that the heights still miss

        public DistrictModels(IIsland island, IngredientLibrary library) : this(island, library, null) { }

        // With a carrier the far levels are made at once, and nothing of a
        // piece stays in memory.
        internal DistrictModels(IIsland island, IngredientLibrary library, ICarrier carrier)
        {
            this.carrier = carrier;
            this.island = island;
            pigments = new PigmentRows(new DistrictTiles(library));
            pennants = new Pennants(new Harbor(island.Port.Landing));
            water = island as ILayeredIsland;
        }

        // Boats and wheels move, plants have a rule of their own, and the
        // trunks of the old trees go with them.
        static bool Still(Chunk chunk) => chunk.Group == 0 && chunk.LeafCorners.Length == 0 &&
            !chunk.Bark && !chunk.PlantDetail;

        // The reducer's work arrays fit the largest surface it ever saw. Once
        // that is cut, whoever goes on with smaller ones starts afresh.
        internal void Rest() => reducer = new Reducer();

        // Comes before the pieces of each part of the land.
        public void Next(Chunk whole)
        {
            if (heights != null && unread == 0) Rest();
            if (whole.Waterline.Length == 0) return;
            if (heights != null) throw new InvalidOperationException("An island has one ground.");
            heights = GroundHeights.Over(whole);
            unread = whole.Indices.Length;
        }

        // Read off the ground as its pieces were let go of. Null if they were not.
        internal GroundHeights Heights => unread == 0 ? heights : null;

        public IEnumerable<object> Steps(Chunk chunk)
        {
            if (!Still(chunk) || made.ContainsKey(chunk)) yield break;
            var source = new ChunkCorners(chunk, pigments, pennants, water);
            var corners = new DistrictCorner[source.Length];
            for (int i = 0; i < corners.Length; i++)
            {
                corners[i] = source[i];
                if ((i & 4095) == 4095) yield return null;
            }
            foreach (var _ in Steps(chunk, new Shape(corners, chunk.Indices))) yield return null;
        }

        // What is cut lies in memory twice. Let go of all that nobody asks for
        // again: the ground is read for its heights first, and stays where a
        // guardian is fitted to it. What throws no shadow stays for the shelter
        // under it. After this one view can be built from them, and no second.
        public void LetGo(Chunk chunk)
        {
            bool ground = chunk.Waterline.Length > 0;
            if (ground && heights != null) { heights.Lay(chunk); unread -= chunk.Indices.Length; }
            if (!chunk.CastsShadow || !made.ContainsKey(chunk)) return;
            if (ground ? heights == null || District.Guarded(island, chunk) : chunk.Vertices[0].Material == 7) return;
            chunk.LetGo();
        }

        // The courts of a maze stand still too, all but what the run moves. Each
        // is let go of as it is cut, or they would all lie in memory twice.
        public IEnumerable<object> Steps(MazeDrawing maze)
        {
            foreach (var bed in maze.Beds) foreach (var _ in Steps(bed)) yield return null;
        }

        internal IEnumerable<object> Steps(Fittings.Bed bed)
        {
            foreach (var part in new[] { bed.Core, bed.Fine })
            {
                if (part.Indices.Count == 0 || made.ContainsKey(part)) continue;
                var corners = new DistrictCorner[part.Vertices.Count];
                for (int i = 0; i < corners.Length; i++) corners[i] = new DistrictCorner(part.Vertices[i], pigments);
                yield return null;
                foreach (var _ in Steps(part, new Shape(corners, part.Indices.ToArray()))) yield return null;
                part.LetGo();
            }
        }

        // What grows in a court is never cut, and has its coarse shape already.
        internal IEnumerable<object> Grown(Fittings.Bed bed)
        {
            if (carrier == null) yield break;
            foreach (var part in new[] { bed.Solid, bed.Cards, bed.Close, bed.Distant })
            {
                if (part.Empty) continue;
                grown.Add(part, carrier.Carry(part));
                part.LetGo();
                yield return null;
            }
        }

        IEnumerable<object> Steps(object source, Shape whole)
        {
            var pieces = new List<Model>();
            made.Add(source, pieces);
            foreach (var cut in Levels.Cut(whole, reducer))
            {
                var piece = new Model(cut);
                pieces.Add(piece);
                yield return null;
                if (carrier == null) continue;
                foreach (int _ in piece.Steps(reducer)) yield return null;
                piece.Carry(carrier);
                yield return null;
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
        public int Left => made.Count + grown.Count;
        internal Model[] Take(object source) => made.Remove(source, out var pieces) ? pieces.ToArray() : null;

        internal object Take(Mantle part) => grown.Remove(part, out var carried) ? carried : null;

        // What was carried off for an island that nobody came for.
        public void Dispose()
        {
            foreach (var pieces in made.Values)
            foreach (var piece in pieces)
                for (int k = 0; piece.Carried != null && k < piece.Carried.Length; k++)
                    if (piece.Carried[k] != null && (k == 0 || piece.Carried[k] != piece.Carried[k - 1])) carrier.Drop(piece.Carried[k]);
            made.Clear();
            foreach (var carried in grown.Values) carrier.Drop(carried);
            grown.Clear();
        }
    }
}

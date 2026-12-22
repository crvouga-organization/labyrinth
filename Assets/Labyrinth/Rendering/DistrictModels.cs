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
        public int Length => chunk.Vertices.Length;

        public ChunkCorners(Chunk chunk, PigmentRows pigments, in Pennants pennants, ILayeredIsland water)
        {
            if (chunk.LeafFlex.Length != 0 && chunk.LeafFlex.Length != chunk.Vertices.Length)
                throw new ArgumentException("Incomplete leaf attachments", nameof(chunk));
            this.chunk = chunk; this.pigments = pigments; this.pennants = pennants; this.water = water;
            panels = DistrictPanels.Fit(chunk);
            cuts = Finishes.Cuts(chunk, panels);
            quarry = Finishes.Quarry(chunk.Quarry);
        }

        public DistrictCorner this[int i]
        {
            get
            {
                ref readonly var source = ref chunk.Vertices[i];
                return new DistrictCorner(source, pigments, chunk.LeafFlex.Length == 0 ? (byte)0 : chunk.LeafFlex[i], chunk.Group == 3,
                    chunk.LeafCorners.Length == 0 ? (byte)0 : chunk.LeafCorners[i], chunk.Bark, !chunk.CastsShadow,
                    panels.Length == 0 ? (byte)0 : panels[i], source.Material == 3 ? pennants.Flex(source, chunk.Group) : (byte)0,
                    water, cuts.Length == 0 ? (byte)0 : cuts[i], quarry,
                    chunk.LeafCorners.Length == 0 ? (byte)0 : LeafCards.Of(chunk.LeafCorners[i], !chunk.CastsShadow, i >> 2));
            }
        }
    }

    // One still surface at every distance, ready to upload.
    internal sealed class Model
    {
        public readonly Shape[] Levels;
        public readonly Vector3 Low, High;
        public readonly bool Plain = true;
        public Model(Shape[] levels)
        {
            Levels = levels;
            Low = new Vector3(float.MaxValue); High = new Vector3(float.MinValue);
            foreach (var c in levels[0].Corners)
            {
                Low = Vector3.Min(Low, c.Position); High = Vector3.Max(High, c.Position);
                Plain &= c.Plain;
            }
        }
    }

    // Cuts everything still and built into pieces, and gives each piece its
    // far levels, while an island loads. A worker does it in one go. A
    // browser rests between the steps.
    public sealed class DistrictModels
    {
        readonly Dictionary<object, Model[]> made = new Dictionary<object, Model[]>();
        readonly PigmentRows pigments;
        readonly Pennants pennants;
        readonly ILayeredIsland water;
        readonly Reducer reducer = new Reducer();

        public DistrictModels(IIsland island, IngredientLibrary library)
        {
            pigments = new PigmentRows(new DistrictTiles(library));
            pennants = new Pennants(new Harbor(island.Port.Landing));
            water = island as ILayeredIsland;
        }

        // Boats and wheels move, plants have a rule of their own, and the
        // trunks of the old trees go with them.
        static bool Still(Chunk chunk) => (chunk.Group == 0 || chunk.Group == 2) && chunk.LeafCorners.Length == 0 &&
            !chunk.Bark && !chunk.PlantDetail;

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

        // The courts of a maze stand still too, all but what the run moves.
        public IEnumerable<object> Steps(MazeDrawing maze)
        {
            foreach (var bed in maze.Beds)
            {
                var part = bed.Core;
                if (part.Indices.Count == 0 || made.ContainsKey(part)) continue;
                var corners = new DistrictCorner[part.Vertices.Count];
                for (int i = 0; i < corners.Length; i++) corners[i] = new DistrictCorner(part.Vertices[i], pigments);
                yield return null;
                foreach (var _ in Steps(part, new Shape(corners, part.Indices.ToArray()))) yield return null;
            }
        }

        IEnumerable<object> Steps(object source, Shape whole)
        {
            var pieces = new List<Model>();
            foreach (var piece in Levels.Cut(whole, reducer))
            {
                yield return null;
                var levels = new Shape[1 + Levels.Errors.Length];
                foreach (int _ in Levels.Steps(piece, reducer, levels)) yield return null;
                pieces.Add(new Model(levels));
            }
            made.Add(source, pieces.ToArray());
        }

        public DistrictModels Finish(IEnumerable<Chunk> chunks, MazeDrawing maze)
        {
            foreach (var chunk in chunks) foreach (var _ in Steps(chunk)) { }
            if (maze != null) foreach (var _ in Steps(maze)) { }
            return this;
        }

        // Hands the pieces over and forgets them, so that each one's memory
        // is free again once the graphics card has it.
        internal Model[] Take(object source) => made.Remove(source, out var pieces) ? pieces : null;
    }
}

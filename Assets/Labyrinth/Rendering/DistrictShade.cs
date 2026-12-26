using System;
using System.Collections.Generic;
using Labyrinth.Art;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // Low-frequency loss of open sky near the ground. The whole district
    // shares one field, including opposite sides of a mesh or shadow split.
    // Moving objects and high branches belong to the directional shadow map.
    internal sealed class DistrictShade
    {
        public const int Size = 1024;
        public readonly byte[] Cover = new byte[Size * Size];
        public readonly Point Scale, Offset;
        readonly float metresX, metresZ;

        internal DistrictShade(Point low, Point high)
        {
            // The empty border is sampled outside the survey. Give the
            // shortest axis enough span to avoid oversampling narrow islands.
            metresX = Max(128, high.X - low.X + 24) / Size;
            metresZ = Max(128, high.Z - low.Z + 24) / Size;
            Scale = new Point(1 / (Size * metresX), 1 / (Size * metresZ));
            Offset = new Point(.5f - .5f * (low.X + high.X) * Scale.X,
                               .5f - .5f * (low.Z + high.Z) * Scale.Z);
        }

        public static DistrictShade Fit(IIsland island, IReadOnlyList<Chunk> prepared, Woods woods = null)
        {
            DistrictShade field = null;
            foreach (var grown in Steps(island, prepared, woods)) field = grown;
            return field;
        }

        // The same field as it grows. The last time it is whole.
        public static IEnumerable<DistrictShade> Steps(IIsland island, IReadOnlyList<Chunk> prepared, Woods woods = null)
        {
            woods ??= Woods.For(island);
            var field = Empty(island, prepared, woods);
            yield return field;
            foreach (var plot in island.Plots) field.Shelter(plot.Walls);
            foreach (var block in island.Walls) field.Shelter(block);
            yield return field;
            int trees = 0;
            foreach (var tree in woods.Trunks)
            {
                field.Crown(tree, woods);
                if (++trees % 64 == 0) yield return field;
            }
            foreach (var chunk in prepared)
            {
                field.Undergrowth(chunk);
                field.Ledges(chunk);
                yield return field;
            }
        }

        static DistrictShade Empty(IIsland island, IReadOnlyList<Chunk> prepared, Woods woods)
        {
            Point low = island.Port.Center, high = low;
            void Include(Point p)
            {
                low = new Point(Min(low.X, p.X), Min(low.Z, p.Z));
                high = new Point(Max(high.X, p.X), Max(high.Z, p.Z));
            }
            void Footprint(Block b) { Include(b.Center - b.Half); Include(b.Center + b.Half); }
            foreach (var plot in island.Plots) Footprint(plot.Walls);
            foreach (var block in island.Walls) Footprint(block);
            foreach (var tree in woods.Trunks) Include(tree.At);
            foreach (var chunk in prepared)
                if (!chunk.CastsShadow && chunk.LeafCorners.Length > 0)
                    for (int i = 0; i < chunk.Vertices.Length; i += 4)
                        Include(new Point(chunk.Vertices[i].X, chunk.Vertices[i].Z));
            return new DistrictShade(low, high);
        }

        internal void Shelter(Block block) => Paint(block.Center, block.Half, 2.45f, 188);

        // A crown takes the sky over all it covers, a bole what lies at its foot.
        void Crown(in Trunk tree, Woods woods)
        {
            int cover = tree.Kind == Timber.Snag ? 24 :
                woods.StandHistory ? (int)Round(205 * woods.Interception(tree)) : tree.Young ? 84 : 176;
            Paint(tree.At, default, tree.Crown * 1.35f, cover);
            Paint(tree.At, default, Min(2.6f, .4f + tree.Radius * 3.2f), 203);
        }

        internal void Shelter(Stem tree)
        {
            Paint(tree.At, default, Min(9, tree.Height * .44f), 75);
            Paint(tree.At, default, Min(3, .45f + tree.Height * .137f), 203);
        }

        internal void Undergrowth(Chunk chunk)
        {
            // Meadow batches put the two pinned root corners first. Crowns,
            // climbing sprays and rigid fragments leave the ground unchanged.
            if (chunk.CastsShadow || chunk.LeafCorners.Length == 0) return;
            var v = chunk.Vertices;
            for (int i = 0; i + 3 < v.Length; i += 4)
            {
                ref readonly var a = ref v[i];
                ref readonly var b = ref v[i + 1];
                var root = new Point((a.X + b.X) * .5f, (a.Z + b.Z) * .5f);
                float x = b.X - a.X, z = b.Z - a.Z;
                // A tussock can have a pinched base and a much wider
                // head. Use the greater span with a softer edge for grass.
                float u = v[i + 2].X - v[i + 3].X, w = v[i + 2].Z - v[i + 3].Z;
                float span = Sqrt(Max(x * x + z * z, u * u + w * w));
                int weight = chunk.LeafCorners[i] == 5 ? 151 : 139;
                Paint(root, default, Min(1.87f, .33f + span * .99f), weight);
            }
        }

        internal void Ledges(Chunk chunk)
        {
            // WildGround keeps the hard, unshadowed fragments separate
            // from meadow cards, crown, and surveyed ground. Fit only the
            // lowest edge of each exposed riser. Reuse the same footprint
            // and scale as nearby brush, even at a culling boundary.
            if (chunk.CastsShadow || chunk.Group != 0 || chunk.LeafCorners.Length != 0) return;
            var f = chunk.Indices;
            var v = chunk.Vertices;
            for (int i = 0; i < f.Length; i += 3)
            {
                int a = f[i], b = f[i + 1], c = f[i + 2];
                if (v[a].Material != 0 || v[b].Material != 0 || v[c].Material != 0 ||
                    v[a].NY + v[b].NY + v[c].NY > 1.98f) continue;
                if (v[b].Y < v[a].Y) (a, b) = (b, a);
                if (v[c].Y < v[b].Y) (b, c) = (c, b);
                if (v[b].Y < v[a].Y) (a, b) = (b, a);
                float rise = v[c].Y - v[a].Y;
                if (v[a].Y < Harbor.Sea || rise < .23f) continue;
                // A low, almost level edge shelters its full width. If two
                // ends are high, draw the sample closer to the buried toe.
                float weight = .5f * (v[c].Y - v[b].Y) / rise;
                var foot = new Point(v[a].X + weight * (v[b].X - v[a].X),
                                     v[a].Z + weight * (v[b].Z - v[a].Z));
                Paint(foot, default, Min(1.66f, .67f + .73f * rise), (int)Min(153, 36 + 116 * rise));
            }
        }

        // The ceiling on overlap keeps a plant with several sprays as dark
        // as a single plant. Its cover is independent of triangle count/order.
        void Paint(Point centre, Point half, float feather, int amount)
        {
            float cx = (centre.X * Scale.X + Offset.X) * Size - .5f;
            float cz = (centre.Z * Scale.Z + Offset.Z) * Size - .5f;
            float sx = (half.X + feather) / metresX, sz = (half.Z + feather) / metresZ;
            int x0 = Math.Max(1, (int)Ceiling(cx - sx)), x1 = Math.Min(Size - 2, (int)(cx + sx));
            int z0 = Math.Max(1, (int)Ceiling(cz - sz)), z1 = Math.Min(Size - 2, (int)(cz + sz));
            float scale = 1 / Max(.001f, feather * feather);
            for (int z = z0; z <= z1; ++z)
            {
                float dz = Max(0, Abs(z - cz) * metresZ - half.Z);
                for (int x = x0; x <= x1; ++x)
                {
                    float dx = Max(0, Abs(x - cx) * metresX - half.X);
                    float t = Max(0, 1 - (dx * dx + dz * dz) * scale);
                    int at = z * Size + x;
                    Cover[at] = (byte)Math.Max(Cover[at], (int)(t * t * amount + .5f));
                }
            }
        }
    }
}

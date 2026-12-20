using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;

namespace Labyrinth.Simulation
{
    // Cook the same collider from the surveyed corners. The call returns
    // before the tile releases its temporary arrays or publishes the shape.
    [BurstCompile]
    internal static class GroundMesh
    {
        [BurstCompile(FloatMode = FloatMode.Strict, CompileSynchronously = true)]
        internal static void Create(ref NativeArray<float3> vertices, ref NativeArray<int3> faces,
            ref CollisionFilter filter, ref Material surface, out BlobAssetReference<Collider> shape)
        {
            shape = MeshCollider.Create(vertices, faces, filter, surface);
        }
    }

    internal sealed partial class VoyagePhysicsSystem
    {
        // Only collision meshes are resident here. Sample reads the mounted survey.
        // Absolute half-metre samples make neighbouring tiles share identical edges.
        const int Metres = 12, Cells = (int)(Metres / Foundations.Cell), Stride = Cells + 1;

        readonly struct GroundPart
        {
            public readonly Entity Entity;
            public readonly BlobAssetReference<Collider> Shape;
            public readonly float3 Position;
            public readonly Support Bearing;
            public GroundPart(Entity entity, BlobAssetReference<Collider> shape, float3 position, Support bearing)
            {
                Entity = entity; Shape = shape; Position = position; Bearing = bearing;
            }
        }

        readonly struct ParkedCollider
        {
            public readonly BlobAssetReference<Collider> Shape;
            public readonly float3 Position;
            public readonly Support Bearing;
            public ParkedCollider(BlobAssetReference<Collider> shape, float3 position, Support bearing)
            {
                Shape = shape; Position = position; Bearing = bearing;
            }
        }

        // A walked tile used to cook a new mesh and a trunk for every tree,
        // then throw the shapes away at the edge. Park the cooked colliders
        // and put the same blobs back on the bodies.
        const int ParkedTiles = 40;
        readonly Dictionary<int2, List<Stem>> groves = new Dictionary<int2, List<Stem>>();
        readonly Dictionary<int2, List<GroundPart>> tiles = new Dictionary<int2, List<GroundPart>>();
        readonly Dictionary<int2, List<ParkedCollider>> parked = new Dictionary<int2, List<ParkedCollider>>();
        readonly List<int2> parkedOrder = new List<int2>();
        readonly HashSet<int2> required = new HashSet<int2>();
        readonly List<int2> remove = new List<int2>();
        readonly List<BlobAssetReference<Collider>> retired = new List<BlobAssetReference<Collider>>();

        static int2 Tile(Point q) => new int2((int)MathF.Floor(q.X / Metres), (int)MathF.Floor(q.Z / Metres));

        void Keep(Point q, float range)
        {
            var pad = new Point(range, range);
            int2 lo = Tile(q - pad), hi = Tile(q + pad);
            for (int z = lo.y; z <= hi.y; z++)
                for (int x = lo.x; x <= hi.x; x++)
                {
                    var key = new int2(x, z);
                    if (required.Add(key) && !tiles.ContainsKey(key)) AddTile(key);
                }
        }

        void StreamGround()
        {
            required.Clear(); remove.Clear();
            for (int i = 0; i < bodies.Length; i++)
            {
                BodyDrive d = frame[(BodyId)i];
                if (!d.Start.Active) continue;
                float range = (BodyId)i == BodyId.Hunter ? 25 : (BodyId)i == BodyId.Grazer ? 11 : 3;
                Keep(d.Start.Position, range + d.Velocity.Length * Rules.Seconds);
            }
            foreach (var tile in tiles)
                if (!required.Contains(tile.Key)) remove.Add(tile.Key);
            foreach (int2 key in remove)
            {
                var saved = new List<ParkedCollider>(tiles[key].Count);
                foreach (var part in tiles[key])
                {
                    bearings.Remove(part.Entity);
                    EntityManager.DestroyEntity(part.Entity);
                    saved.Add(new ParkedCollider(part.Shape, part.Position, part.Bearing));
                }
                tiles.Remove(key);
                Park(key, saved);
            }
        }

        void Park(int2 key, List<ParkedCollider> saved)
        {
            parked[key] = saved;
            parkedOrder.Add(key);
            while (parkedOrder.Count > ParkedTiles)
            {
                int2 old = parkedOrder[0];
                parkedOrder.RemoveAt(0);
                if (!parked.TryGetValue(old, out var drop)) continue;
                parked.Remove(old);
                foreach (var part in drop) retired.Add(part.Shape);
            }
        }

        void AddTile(int2 key)
        {
            var parts = new List<GroundPart>();
            tiles.Add(key, parts);
            if (parked.TryGetValue(key, out var saved))
            {
                parked.Remove(key);
                parkedOrder.Remove(key);
                int attached = 0;
                try
                {
                    for (; attached < saved.Count; attached++)
                    {
                        var part = saved[attached];
                        parts.Add(new GroundPart(Static(part.Shape, part.Position, part.Bearing, true),
                            part.Shape, part.Position, part.Bearing));
                    }
                }
                catch
                {
                    for (int i = attached; i < saved.Count; i++) retired.Add(saved[i].Shape);
                    throw;
                }
                return;
            }
            Point origin = new Point(key.x * Metres, key.y * Metres);
            var vertices = new NativeArray<float3>(Stride * Stride, Allocator.Temp);
            var faces = new NativeArray<int3>(2 * Cells * Cells, Allocator.Temp);
            try
            {
                int face = 0;
                for (int z = 0; z <= Cells; z++)
                    for (int x = 0; x <= Cells; x++)
                    {
                        int a = x + z * Stride;
                        Point p = new Point(x * Foundations.Cell, z * Foundations.Cell);
                        float y = island.Sample(origin + p).Y;
                        if (!Rules.Finite(y)) throw new InvalidOperationException("Non-finite survey");
                        vertices[a] = At(p, y);
                        if (x == Cells || z == Cells) continue;
                        faces[face++] = new int3(a, a + Stride, a + 1);
                        faces[face++] = new int3(a + 1, a + Stride, a + Stride + 1);
                    }
                if (reliefPatches.TryGetValue(key, out var patch))
                    joints.Refine(origin, patch, island, ref vertices, ref faces);
                var filter = Filter(Ground);
                var surface = SurfaceMaterial(GroundFriction);
                GroundMesh.Create(ref vertices, ref faces, ref filter, ref surface, out var mesh);
                AddPart(mesh, At(origin, 0), Support.Ground);
            }
            finally
            {
                if (faces.IsCreated) faces.Dispose();
                if (vertices.IsCreated) vertices.Dispose();
            }
            if (groves.TryGetValue(key, out var stems))
                foreach (var stem in stems)
                {
                    // The survey supplies height and identity. Approximate trunk girth from height.
                    float radius = Rules.Clamp(stem.Height * 0.028f, 0.08f, 0.55f);
                    float bottom = island.Sample(stem.At).Y;
                    AddPart(Cylinder(radius, stem.Height, Masonry), At(stem.At, bottom + stem.Height / 2), Support.Other);
                }

            void AddPart(BlobAssetReference<Collider> shape, float3 p, Support support)
            {
                try { parts.Add(new GroundPart(Static(shape, p, support, true), shape, p, support)); }
                catch { shape.Dispose(); throw; }
            }
        }

        // Keep unloaded meshes alive until the broadphase releases their references.
        void ReleaseRetiredMeshes()
        {
            foreach (var shape in retired) shape.Dispose();
            retired.Clear();
        }

        void ReleaseGeometry()
        {
            ReleaseRetiredMeshes();
            foreach (var tile in tiles)
                foreach (var part in tile.Value) part.Shape.Dispose();
            foreach (var tile in parked)
                foreach (var part in tile.Value) part.Shape.Dispose();
            foreach (var shape in permanent) shape.Dispose();
            tiles.Clear(); parked.Clear(); parkedOrder.Clear(); permanent.Clear();
            reliefPatches.Clear();
        }
    }
}

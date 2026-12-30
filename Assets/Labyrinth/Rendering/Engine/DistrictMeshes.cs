using System;
using System.Collections.Generic;
using Labyrinth.Art;
using Labyrinth.Contracts;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Labyrinth.Rendering
{
    // One native renderer per spatial chunk. Unity culls its world bounds for
    // each camera and each shadow cascade, so a tree behind the camera can still
    // cast a shadow into view. Moving groups inherit the parent transform.
    internal sealed partial class DistrictMeshes : IDisposable
    {
        static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.UNorm8, 4)
        };

        readonly List<Mesh> owned = new List<Mesh>();
        readonly Material material;
        readonly Pennants pennants;
        readonly ILayeredIsland water;
        readonly HashSet<Mesh> cutouts = new HashSet<Mesh>();
        readonly HashSet<Mesh> plain = new HashSet<Mesh>();
        readonly Dictionary<Mesh, Material[]> grouped = new Dictionary<Mesh, Material[]>();
        readonly HashSet<Mesh> detail = new HashSet<Mesh>();
        readonly List<(MeshRenderer Renderer, Vector3 Center, Vector3 Half, bool Visible)> meadow =
            new List<(MeshRenderer, Vector3, Vector3, bool)>();
        // What the loading cut into pieces, if it did.
        public DistrictModels Models;
        readonly List<Piece> waiting = new List<Piece>();
        IEnumerator<int> work;
        readonly List<Standing> standing = new List<Standing>();
        readonly List<Sighted> sighted = new List<Sighted>(), lands = new List<Sighted>();
        int asked, lit;
        System.Numerics.Vector3 litFrom;

        // A level can lose a whole coating as its small faces disappear.
        // Keep that information alongside the native mesh, even after the
        // browser has returned the CPU buffers to the loading pool.
        internal sealed class Batch
        {
            public readonly Mesh Mesh;
            public readonly int Mask;
            public Batch(Mesh mesh, int mask) { Mesh = mesh; Mask = mask; }
        }

        internal sealed class Piece
        {
            public readonly Batch[] Levels;
            public readonly System.Numerics.Vector3 Low, High;
            public readonly Material Skin;
            public bool Changes
            {
                get
                {
                    if (Model != null) return true;
                    for (int i = 1; i < Levels.Length; i++)
                        if (!ReferenceEquals(Levels[i], Levels[0])) return true;
                    return false;
                }
            }
            public Model Model;     // until the far levels are made
            public Piece(Batch whole, Model model, Material skin)
            {
                Levels = new Batch[model.Levels.Length];
                Levels[0] = whole; Low = model.Low; High = model.High; Skin = skin; Model = model;
            }
            // One whose levels were all made and sent while the island loaded.
            public Piece(Model model, Material skin)
            {
                Levels = Array.ConvertAll(model.Carried, one => (Batch)one);
                Low = model.Low; High = model.High; Skin = skin;
            }
        }

        // One part that stands still. It is drawn unless a wall or a hill hides
        // it, and even then it may throw a shadow somebody sees.
        sealed class Sighted
        {
            public readonly MeshRenderer Renderer;
            public System.Numerics.Vector3 Low, High;
            readonly bool casts, turns;
            bool measured, walled, wallsShade, sunk, misses, away, dull, off;
            ShadowCastingMode mode;
            public Sighted(MeshRenderer renderer, bool turns = false) { Renderer = renderer; this.turns = turns; mode = renderer.shadowCastingMode; casts = mode == ShadowCastingMode.On; }

            // Where it stands, once it has been put there. Something that turns
            // about its own middle needs as much room on every side.
            public void Measure()
            {
                if (measured) return;
                measured = true;
                var box = Renderer.GetComponent<MeshFilter>().sharedMesh.bounds;
                var to = Renderer.transform.localToWorldMatrix;
                Vector3 low = Vector3.positiveInfinity, high = Vector3.negativeInfinity, middle = to.MultiplyPoint3x4(Vector3.zero);
                float reach = 0;
                for (int i = 0; i < 8; i++)
                {
                    var corner = to.MultiplyPoint3x4(box.center + Vector3.Scale(box.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i >> 2) * 2 - 1)));
                    low = Vector3.Min(low, corner); high = Vector3.Max(high, corner);
                    reach = Mathf.Max(reach, (corner - middle).magnitude);
                }
                if (turns) { low = middle - Vector3.one * reach; high = middle + Vector3.one * reach; }
                Low = new System.Numerics.Vector3(low.x, low.y, low.z);
                High = new System.Numerics.Vector3(high.x, high.y, high.z);
            }
            public void Measured(System.Numerics.Vector3 low, System.Numerics.Vector3 high) { measured = true; Low = low; High = high; }

            public void Walls(bool hide, bool shades) { if (walled == hide && wallsShade == shades) return; walled = hide; wallsShade = shades; Apply(); }
            public void Hills(Skyline land, System.Numerics.Vector3 sun, float reach)
            {
                Measure();
                bool hidden = land.Hides(Low, High);
                bool outside = casts && (!land.Reaches(Low, High, sun, reach) || (hidden && !land.Shades(Low, High, sun, reach)));
                if (sunk == hidden && misses == outside) return;
                sunk = hidden;
                misses = outside;
                Apply();
            }
            // Whether it throws a shadow at all as the sun stands.
            public void Throws(bool any) { if (dull != any) return; dull = !any; Apply(); }
            // The hills can be checked in turns. A look over the shoulder
            // needs the houses on the new side to cast immediately.
            public void Shadow(ReadOnlySpan<System.Numerics.Vector4> sides)
            {
                if (!casts || !measured || misses || dull) return;
                bool outside = !ForestPicker.Shades(sides, Low, High, away ? 2 : 0);
                if (outside == away) return;
                away = outside;
                Apply();
            }
            void Apply()
            {
                bool hidden = walled || sunk, throws = casts && !dull && !misses && !away, shades = throws && hidden && (!walled || wallsShade);
                if (off != (hidden && !shades)) Renderer.forceRenderingOff = off = !off;
                var now = shades ? ShadowCastingMode.ShadowsOnly : throws ? ShadowCastingMode.On : ShadowCastingMode.Off;
                if (mode != now) Renderer.shadowCastingMode = mode = now;
            }
        }

        sealed class Standing
        {
            public readonly MeshRenderer Renderer;
            public readonly MeshFilter Filter;
            public readonly Piece Piece;
            public readonly Sighted Sight;
            public readonly System.Numerics.Vector3 Low, High;
            public int Level;
            public Standing(MeshRenderer renderer, Piece piece, System.Numerics.Vector3 shift)
            {
                Renderer = renderer; Filter = renderer.GetComponent<MeshFilter>(); Piece = piece; Sight = new Sighted(renderer);
                Low = piece.Low + shift; High = piece.High + shift;
                Sight.Measured(Low, High);
            }
        }

        public Material Foliage { get; }
        public Material Plain { get; }
        public Material[] Surfaces { get; }
        readonly Material solid;
        const int Simple = 1 << (int)Coating.Count;
        readonly Material[][] bindings = new Material[2 * Simple][];
        Material[] Bindings(Batch batch, Material fallback) => bindings[batch.Mask | (fallback == Plain ? Simple : 0)];
        // Land has a shader of its own.
        public Material Ground;
        // Water that a run lets in. Let go of with the rest.
        public Material Stream;
        public Material Dust; // and what a solved puzzle stirs up
        readonly HashSet<Mesh> ground = new HashSet<Mesh>();
        // Reuse one 512 KiB page across all chunks, including the largest ground mesh.
        DistrictCorner[] page = new DistrictCorner[16384];
        FaceOrder ordered;
        PigmentRows pigments;
        readonly List<(Light Source, float Power, bool Moves)> lanterns = new List<(Light, float, bool)>();
        readonly List<(System.Numerics.Vector3 At, float Range)> pools = new List<(System.Numerics.Vector3, float)>();
        readonly LampPick pick = new LampPick();
        float brightness = -1;
        public int Count => owned.Count;
        public int Lamps => lanterns.Count;
        public long Triangles { get; private set; }

        public DistrictMeshes(Material material, in DistrictTiles tiles, in Pennants pennants,
                              ILayeredIsland water = null)
        {
            this.material = material;
            this.pennants = pennants;
            this.water = water;
            // Keep alpha testing out of the opaque shader variant, especially
            // in the depth and shadow passes on tile-based GPUs.
            if (material)
            {
                Foliage = new Material(material) { name = "Leaves and seed heads" };
                Foliage.EnableKeyword("_FOLIAGE");
                Foliage.SetInt("_Cull", (int)CullMode.Off);
                Foliage.SetInt("_Coverage", 1);
                Foliage.SetShaderPassEnabled(SceneDepth.Tag, false);
                Plain = new Material(material) { name = "Ground, stone and timber" };
                Plain.EnableKeyword("_PLAIN");
                Material Scan(string label, string keyword)
                {
                    var variant = new Material(material) { name = label };
                    variant.EnableKeyword(keyword);
                    return variant;
                }
                var whole = new[] { material, Scan("Planks", "_PLANKS"), Scan("Iron", "_IRON"),
                    Scan("Plaster", "_PLASTER"), Scan("Painted timber", "_PAINTED"),
                    Scan("Canvas and rope", "_CLOTH"), Plain };
                // Paint each finish separately, but a shadow or the depth
                // buffer sees a single solid object. Material pass switches
                // take LightMode tags, including the custom depth pass.
                solid = new Material(material) { name = "Solid silhouette" };
                solid.SetShaderPassEnabled("UniversalForwardOnly", false);
                Surfaces = new Material[whole.Length * 2];
                for (int i = 0; i < whole.Length; ++i)
                {
                    Surfaces[i] = whole[i];
                    var paint = new Material(whole[i]) { name = whole[i].name + " colour" };
                    paint.SetShaderPassEnabled(SceneDepth.Tag, false);
                    paint.SetShaderPassEnabled("ShadowCaster", false);
                    paint.SetShaderPassEnabled("DepthOnly", false);
                    Surfaces[i + whole.Length] = paint;
                }
                // Bindings are shared across pieces. Changing level needs
                // neither a material allocation nor a readback from Unity.
                for (int mask = 1; mask < bindings.Length; ++mask)
                {
                    int n = 0;
                    for (int i = 0; i < (int)Coating.Count; ++i) n += mask >> i & 1;
                    var row = bindings[mask] = new Material[n > 1 ? n + 1 : n];
                    if (n > 1) row[n] = solid;
                    for (int i = 0, at = 0; i < (int)Coating.Count; ++i)
                    {
                        if ((mask & (1 << i)) == 0) continue;
                        int finish = i == 0 && (mask & Simple) != 0 ? (int)Coating.Count : i;
                        row[at++] = Surfaces[finish + (n > 1 ? whole.Length : 0)];
                    }
                }
            }
            pigments = new PigmentRows(tiles);
        }

        public Mesh Upload(Chunk chunk, Transform parent, Vector3 origin)
        {
            var source = new ChunkCorners(chunk, pigments, pennants, water);
            // The hull can fill the screen when boarding. The small
            // moving parts of the davit don't warrant more draws.
            if (chunk.Davit == TenderPart.Cutter && chunk.LeafCorners.Length == 0 && !chunk.PlantDetail &&
                chunk.Vertices[0].Material != 7)
            {
                var corners = source.Length <= page.Length ? page : new DistrictCorner[source.Length];
                for (int i = 0; i < source.Length; ++i) corners[i] = source[i];
                PlaceLights(chunk, parent, origin);
                return Group("District " + Count, new Shape(corners, source.Length, chunk.Indices));
            }
            var mesh = Begin("District " + Count, source.Length, chunk.Indices.Length);
            if (chunk.LeafCorners.Length != 0) cutouts.Add(mesh);
            if (chunk.PlantDetail) detail.Add(mesh);
            if (chunk.Vertices[0].Material == 7) ground.Add(mesh);
            var extent = new DistrictExtent();
            bool simple = true;
            for (int start = 0; start < source.Length; start += page.Length)
            {
                int count = Math.Min(page.Length, source.Length - start);
                for (int i = 0; i < count; ++i)
                {
                    page[i] = source[start + i];
                    extent.Include(page[i].Position);
                    simple &= page[i].Plain;
                }
                mesh.SetVertexBufferData(page, 0, start, count);
            }
            PlaceLights(chunk, parent, origin);
            if (simple) plain.Add(mesh);
            mesh.SetIndices(chunk.Indices, MeshTopology.Triangles, 0, false);
            return Complete(mesh, extent);
        }

        public Mesh Building(string name, Fittings room) => Group(name, Shape.Fitted(room, pigments, page));

        // A single renderer, with no spatial cut or distance swaps. The
        // last range still covers the exact silhouette for depth and sun.
        Mesh Group(string name, Shape whole)
        {
            var batch = Upload(name, whole);
            bool simple = whole.Plain;
            if (batch.Mask != 1) grouped.Add(batch.Mesh, Bindings(batch, simple ? Plain : material));
            else if (simple) plain.Add(batch.Mesh);
            return batch.Mesh;
        }

        // The same surface in pieces, each whole until its far levels are made.
        public Piece[] Upload(string name, Model[] models)
        {
            var pieces = new Piece[models.Length];
            for (int i = 0; i < pieces.Length; i++)
            {
                var skin = models[i].Earth && Ground ? Ground : models[i].Plain ? Plain : material;
                if (models[i].Carried == null)
                {
                    waiting.Add(pieces[i] = new Piece(Upload(name, models[i].Levels[0]), models[i], skin));
                    continue;
                }
                var levels = (pieces[i] = new Piece(models[i], skin)).Levels;
                for (int k = 0; k < levels.Length; k++)
                    if (levels[k] != null && (k == 0 || levels[k] != levels[k - 1]))
                    {
                        levels[k].Mesh.name = name;
                        Own(levels[k]);
                    }
            }
            return pieces;
        }

        // The far levels, a little in every frame while the island is on
        // screen, so that nobody waits for them at the door.
        public void MakeLevels(double seconds)
        {
            if (waiting.Count == 0) return;
            work ??= Making().GetEnumerator();
            double until = Time.realtimeSinceStartupAsDouble + seconds;
            do if (!work.MoveNext()) { waiting.Clear(); work = null; ordered = default; return; }
            while (Time.realtimeSinceStartupAsDouble < until);
        }

        // Two levels that are one shape are one mesh, and a level without
        // faces is none.
        IEnumerable<int> Making()
        {
            waiting.Sort((a, b) => Model.Larger(a.Model, b.Model));
            var reducer = new Reducer();
            foreach (var piece in waiting)
            {
                foreach (int step in piece.Model.Steps(reducer)) yield return step;
                var levels = piece.Model.Levels;
                for (int k = 1; k < levels.Length; k++)
                {
                    piece.Levels[k] = levels[k] == levels[k - 1] ? piece.Levels[k - 1] :
                        levels[k].Faces.Length == 0 ? null : Upload(piece.Levels[0].Mesh.name, levels[k]);
                    yield return 0;
                }
                piece.Model = null;
            }
        }

        Batch Upload(string name, Shape shape)
        {
            var batch = Send(name, shape, ref ordered);
            Own(batch);
            return batch;
        }

        // Whoever asks for it has to let go of it.
        internal static Batch Send(string name, Shape shape, ref FaceOrder ordered)
        {
            var mesh = Blank(name, shape.CornerCount, shape.Faces.Length);
            mesh.SetVertexBufferData(shape.Corners, 0, 0, shape.CornerCount);
            Span<int> counts = stackalloc int[(int)Coating.Count];
            var faces = shape.GroupFaces(counts, ref ordered);
            int mask = 0, sections = 0;
            for (int i = 0; i < counts.Length; ++i)
                if (counts[i] != 0) { mask |= 1 << i; ++sections; }
            mesh.subMeshCount = sections > 1 ? sections + 1 : sections;
            for (int i = 0, first = 0, part = 0; i < counts.Length; ++i)
            {
                if (counts[i] == 0) continue;
                mesh.SetIndices(faces, first, counts[i], MeshTopology.Triangles, part++, false);
                first += counts[i];
            }
            // Unity requires disjoint index ranges. Reuse all vertices and
            // the already ordered CPU array for the one extra GPU range.
            if (sections > 1) mesh.SetIndices(faces, 0, shape.Faces.Length, MeshTopology.Triangles, sections, false);
            return new Batch(Complete(mesh, shape.Extent), mask);
        }

        public void PlaceLights(Chunk chunk, Transform parent, Vector3 origin)
        {
            foreach (var lamp in Lantern.In(chunk.Vertices)) PlaceLight(lamp, parent, origin);
        }

        internal void PlaceLight(Lantern glass, Transform parent, Vector3 origin)
        {
            var lamp = new GameObject("Lantern").AddComponent<Light>();
            lamp.transform.SetParent(parent, false);
            var center = glass.Center;
            lamp.transform.localPosition = origin + new Vector3(center.X, center.Y, center.Z);
            lamp.type = LightType.Point;
            lamp.shadows = LightShadows.None;
            lamp.color = new Color(1, 0.69f, 0.32f);
            lamp.range = glass.Range;
            Keep(lamp, glass.Strength, parent);
        }

        // Repeat the lamps placed since a mark beside a repeated mesh.
        public void RepeatLamps(int from, int to, Transform parent, Vector3 shift)
        {
            for (int i = from; i < to; ++i)
            {
                var (source, power, _) = lanterns[i];
                var lamp = Object.Instantiate(source, parent, false);
                lamp.transform.localPosition = source.transform.localPosition + shift;
                Keep(lamp, power, parent);
            }
        }

        // The launch, a group of its own, carries its lamps along. The land stays.
        void Keep(Light lamp, float power, Transform parent)
        {
            lamp.enabled = false;
            lanterns.Add((lamp, power, parent.parent));
            pools.Add((Place(lamp), lamp.range));
        }

        static System.Numerics.Vector3 Place(Light lamp)
        {
            var at = lamp.transform.position;
            return new System.Numerics.Vector3(at.x, at.y, at.z);
        }

        public void LightLanterns(float amount, Vector3 eye, ReadOnlySpan<System.Numerics.Vector4> sides)
        {
            bool lit = amount > 0.005f;
            if (!lit && brightness == 0) return;
            brightness = lit ? amount : 0;
            if (lit)
            {
                for (int i = 0; i < lanterns.Count; i++) if (lanterns[i].Moves) pools[i] = (Place(lanterns[i].Source), pools[i].Range);
                pick.Choose(pools, new System.Numerics.Vector3(eye.x, eye.y, eye.z), sides, Time.deltaTime * 2);
            }
            for (int i = 0; i < lanterns.Count; i++)
            {
                var (source, power, _) = lanterns[i];
                float now = lit ? power * amount * pick.Share[i] : 0;
                if (source.enabled != now > 0) source.enabled = now > 0;
                if (now > 0 && Mathf.Abs(source.intensity - now) > .002f * power) source.intensity = now;
            }
        }

        public Mesh Upload(string name, Fittings part, bool leaves = false)
        {
            // A part without a surface costs the player that part, never the voyage.
            if (part.Indices.Count == 0)
            {
                Debug.LogWarning("Nothing to draw for " + name);
                var none = new Mesh { name = name };
                owned.Add(none);
                return none;
            }
            var mesh = Begin(name, part.Vertices.Count, part.Indices.Count);
            if (leaves) cutouts.Add(mesh);
            var extent = new DistrictExtent();
            bool simple = true;
            for (int start = 0; start < part.Vertices.Count; start += page.Length)
            {
                int count = Math.Min(page.Length, part.Vertices.Count - start);
                for (int i = 0; i < count; ++i)
                {
                    page[i] = new DistrictCorner(part.Vertices[start + i], pigments);
                    extent.Include(page[i].Position);
                    simple &= page[i].Plain;
                }
                mesh.SetVertexBufferData(page, 0, start, count);
            }
            if (simple) plain.Add(mesh);
            mesh.SetIndices(part.Indices, MeshTopology.Triangles, 0, false);
            return Complete(mesh, extent);
        }

        void Own(Batch batch)
        {
            owned.Add(batch.Mesh);
            // Both a single finish and a split batch have all their
            // triangles in the last range. Count the geometry only once.
            Triangles += batch.Mesh.GetIndexCount(batch.Mesh.subMeshCount - 1) / 3;
        }

        // One that somebody else has filled.
        public void Own(Mesh mesh)
        {
            owned.Add(mesh);
            for (int i = 0; i < mesh.subMeshCount; ++i) Triangles += mesh.GetIndexCount(i) / 3;
        }

        Mesh Begin(string name, int vertices, int indices)
        {
            var mesh = Blank(name, vertices, indices);
            owned.Add(mesh);
            Triangles += indices / 3;
            return mesh;
        }

        static Mesh Blank(string name, int vertices, int indices)
        {
            if (indices == 0 || indices % 3 != 0 || vertices < 3)
                throw new ArgumentException("Incomplete district mesh " + name);
            var mesh = new Mesh();
            mesh.name = name;
            mesh.indexFormat = MeshPolicy.Wide(vertices) ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertexBufferParams(vertices, Layout);
            return mesh;
        }

        static Mesh Complete(Mesh mesh, in DistrictExtent extent)
        {
            // World batches share an origin far from the ship. Preserve the
            // entire local extent across all upload pages before dropping CPU data.
            var lo = extent.Min;
            var hi = extent.Max;
            var bounds = new Bounds();
            bounds.SetMinMax(new Vector3(lo.X, lo.Y, lo.Z), new Vector3(hi.X, hi.Y, hi.Z));
            bounds.Expand(0.54f);
            for (int i = 0; i < mesh.subMeshCount; ++i)
            {
                var section = mesh.GetSubMesh(i);
                section.bounds = bounds;
                section.firstVertex = 0;
                section.vertexCount = mesh.vertexCount;
                mesh.SetSubMesh(i, section, MeshUpdateFlags.DontRecalculateBounds);
            }
            mesh.bounds = bounds;
            mesh.UploadMeshData(true);
            return mesh;
        }

        public Transform Place(Mesh mesh, Transform parent, Vector3 local, bool shadows = true)
        {
            bool leaves = cutouts.Contains(mesh);
            var renderer = Node(mesh, parent, local, Ground && ground.Contains(mesh) ? Ground :
                leaves ? Foliage : plain.Contains(mesh) ? Plain : material, shadows);
            if (grouped.TryGetValue(mesh, out var finishes)) renderer.sharedMaterials = finishes;
            // During assembly the district root is still inactive. The
            // meadow never moves after it is placed.
            if (detail.Contains(mesh))
            {
                var box = mesh.bounds;
                meadow.Add((renderer, box.center + local, box.extents, true));
            }
            return renderer.transform;
        }

        static MeshRenderer Node(Mesh mesh, Transform parent, Vector3 local, Material skin, bool shadows)
        {
            var node = new GameObject(mesh.name);
            node.transform.SetParent(parent, false);
            node.transform.localPosition = local;
            node.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = node.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = skin;
            renderer.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            renderer.receiveShadows = true;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return renderer;
        }

        // parent: the district itself, which never moves.
        public void Place(Piece[] pieces, Transform parent, Vector3 local, bool shadows = true) => Place(pieces, parent, local, shadows, null);

        void Place(Piece[] pieces, Transform parent, Vector3 local, bool shadows, List<Sighted> kept)
        {
            var shift = new System.Numerics.Vector3(local.x, local.y, local.z);
            foreach (var piece in pieces)
            {
                var first = piece.Levels[0];
                var one = Node(first.Mesh, parent, local, piece.Skin, shadows);
                if (first.Mask != 1) one.sharedMaterials = Bindings(first, piece.Skin);
                var stands = new Standing(one, piece, shift);
                // The browser already has every level. A mesh shared by all
                // distances still needs sight and shadow tests, but no swaps.
                if (piece.Changes) standing.Add(stands);
                sighted.Add(stands.Sight);
                if (shadows && Ground && piece.Skin == Ground) lands.Add(stands.Sight);
                kept?.Add(stands.Sight);
            }
        }

        // A part that stands still, in pieces and with levels if the loading made them.
        void Place(string name, Fittings part, Transform parent, Vector3 local, bool shadows, List<Sighted> kept)
        {
            var models = Models?.Take(part);
            if (models != null) { Place(Upload(name, models), parent, local, shadows, kept); return; }
            var one = Place(Upload(name, part), parent, local, shadows: shadows);
            var sight = new Sighted(one.GetComponent<MeshRenderer>());
            sighted.Add(sight);
            kept.Add(sight);
        }

        // A single part that never leaves its place, though it may turn there.
        public Transform Still(Transform one, bool turns = false)
        {
            sighted.Add(new Sighted(one.GetComponent<MeshRenderer>(), turns));
            return one;
        }

        // Colour and shadows share a level, so nothing shades itself.
        public void ShowLevels(Vector3 eye, float focus)
        {
            var from = new System.Numerics.Vector3(eye.x, eye.y, eye.z);
            foreach (var one in standing)
            {
                if (one.Piece.Model != null) continue;
                int level = Levels.At(Levels.Metres(from, one.Low, one.High), focus, one.Level);
                if (level == one.Level) continue;
                var old = one.Piece.Levels[one.Level];
                var next = one.Piece.Levels[level];
                one.Level = level;
                if (next == old) continue;
                if (next != null)
                {
                    one.Filter.sharedMesh = next.Mesh;
                    // Unity draws the last section twice if an extra
                    // material survives from a more detailed level.
                    if (one.Piece.Skin != Ground && (old == null || old.Mask != next.Mask))
                        one.Renderer.sharedMaterials = Bindings(next, one.Piece.Skin);
                }
                one.Renderer.enabled = next != null;
            }
        }

        // The hills hide most of an island from anywhere on it. A share of the
        // parts is asked for in every frame, and all of them after a jump.
        // toward: the sun. reach: metres from the eye that have shadows.
        public void ShowLand(Skyline land, Vector3 eye, System.Numerics.Vector3 sun, float reach,
            ReadOnlySpan<System.Numerics.Vector4> shadow)
        {
            if (sighted.Count == 0) return;
            bool all = land.Look(new System.Numerics.Vector3(eye.x, eye.y, eye.z));
            all |= land.LightChanged(sun, reach);
            for (int i = all ? sighted.Count : (sighted.Count + Skyline.Round - 1) / Skyline.Round; i > 0; i--)
            {
                asked = (asked + 1) % sighted.Count;
                sighted[asked].Hills(land, sun, reach);
            }
            // Most of the land lies in the light itself and shades nothing. One
            // piece within reach is asked in every frame. After a jump of the
            // sun each is taken to throw a shadow until its turn comes.
            if (System.Numerics.Vector3.Dot(sun, litFrom) < .998f) { litFrom = sun; lit = 0; foreach (var one in lands) one.Throws(true); }
            for (int i = lands.Count; i > 0; i--)
            {
                if (lit >= lands.Count) { lit = 0; litFrom = sun; }
                var one = lands[lit++];
                float x = Mathf.Max(0, Mathf.Max(one.Low.X - eye.x, eye.x - one.High.X)), z = Mathf.Max(0, Mathf.Max(one.Low.Z - eye.z, eye.z - one.High.Z)), away = Mathf.Sqrt(x * x + z * z);
                if (away > reach + LandAhead) continue;
                one.Throws(land.Drops(one.Low, one.High, sun, Skyline.Unseen(away)));
                break;
            }
            foreach (var one in sighted) one.Shadow(shadow);
        }
        // Metres beyond the reach of the shadows at which a piece is asked before it is needed.
        const float LandAhead = 20;

        // Test each immutable box in managed memory. Only a crossing
        // needs a renderer call, including for opaque, close-range detail.
        public void ShowMeadow(Vector3 eye)
        {
            for (int i = 0; i < meadow.Count; i++)
            {
                var patch = meadow[i];
                var d = patch.Center - eye;
                bool near = MeshPolicy.NearPlants(d.x, d.y, d.z, patch.Half.x, patch.Half.y, patch.Half.z);
                if (near == patch.Visible) continue;
                patch.Renderer.enabled = near;
                patch.Visible = near;
                meadow[i] = patch;
            }
        }

        public void Finish()
        {
            cutouts.Clear();
            plain.Clear();
            grouped.Clear();
            detail.Clear();
            ground.Clear();
            page = null;
            ordered = default;
            pigments = null;
            Models = null;
        }

        public void Dispose()
        {
            Finish();
            if (Foliage) Object.Destroy(Foliage);
            if (solid) Object.Destroy(solid);
            if (Surfaces != null)
                for (int i = 1; i < Surfaces.Length; ++i) Object.Destroy(Surfaces[i]);
            if (Stream) Object.Destroy(Stream);
            if (Dust) Object.Destroy(Dust);
            DropGrowth();
            meadow.Clear();
            standing.Clear();
            sighted.Clear();
            lands.Clear();
            waiting.Clear();
            work = null;
#if UNITY_WEBGL && !UNITY_EDITOR
            // The root is already hidden. Give back the large uploads now,
            // then about 500 small vertex/index pairs per second. A whole
            // island's deletes in one frame can stall a later WebGL upload
            // for every tab sharing the GPU. The engine owns the timers,
            // even if loading the next chart is cancelled.
            float interval = 4f / Math.Max(2048, owned.Count);
            int small = 0;
            foreach (var mesh in owned)
                if (mesh) Object.Destroy(mesh, mesh.vertexCount > 8192 ? 0 : small++ * interval);
#else
            foreach (var mesh in owned) if (mesh) Object.Destroy(mesh);
#endif
            owned.Clear();
            lanterns.Clear(); pools.Clear();
        }
    }
}

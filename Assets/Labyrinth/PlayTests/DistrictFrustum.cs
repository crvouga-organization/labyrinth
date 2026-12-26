using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Player;
using Labyrinth.Rendering;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Labyrinth.PlayTests
{
    internal static class DistrictFrustum
    {
        public static async Task Check(PlaySnapshot start, CancellationToken token)
        {
            var pin = Resources.Load<TextAsset>("Labyrinth/Ingredients");
            Assert.That(pin, Is.Not.Null);
            string folder = Application.streamingAssetsPath;
            var library = IngredientLibrary.Open(path => File.ReadAllBytes(Path.Combine(folder, path)), pin.text);
            var chunks = await Task.Run(() => District.Build(start.Island, library, groupByStreet: true)
                .SelectMany(District.VisibleSections).ToArray(), token);
            token.ThrowIfCancellationRequested();
            Assert.That(chunks[0].Group, Is.Zero); // Fleet starts with the schooner.
            Assert.That(chunks.Any(c => c.Group == 1), Is.True, "Missing launch");
            Assert.That(chunks.Any(c => c.Group == 2), Is.True, "Missing water");
            Assert.That(chunks.Any(c => c.Group == 0 && c.Vertices.Length > 16384), Is.True,
                "Exercise a fixed mesh spanning more than one upload page");

            var look = new Controls();
            look.Orient(start.Crew[start.Seat]);
            var frame = new ViewFrame(start, start, 0, look, new Preferences());
            var camera = new GameObject("Deck projection").AddComponent<Camera>();
            try
            {
                camera.enabled = false;
                camera.aspect = 16f / 9;
                camera.transform.position = new Vector3(frame.Eye.X, frame.Height, frame.Eye.Z);
                if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                {
                    ProjectWithoutShaders(camera, library, chunks, frame.Boat, start.Island);
                    return;
                }
                using var view = new DistrictView(start.Island, camera, library, chunks).Finish();
                view.Show(frame.Boat, frame.Clock, frame.Seconds, frame.Wind, frame.Rain);
                var shade = (Texture2D)Shader.GetGlobalTexture("_LabShelter");
                Assert.That(shade, Is.Not.Null);
                Assert.That(shade.width, Is.EqualTo(1024));
                Assert.That(shade.height, Is.EqualTo(shade.width));
                Assert.That(shade.isReadable, Is.False);
                Assert.That(shade.wrapMode, Is.EqualTo(TextureWrapMode.Clamp));
                var map = Shader.GetGlobalVector("_LabShelterMap");
                Assert.That(map.x, Is.GreaterThan(0));
                Assert.That(map.y, Is.GreaterThan(0));
                var coast = (Texture2D)Shader.GetGlobalTexture("_LabGround");
                Assert.That(coast, Is.Not.Null);
                Assert.That(coast.width, Is.EqualTo(1024));
                Assert.That(coast.height, Is.EqualTo(coast.width));
                Assert.That(coast.mipmapCount, Is.EqualTo(1));
                Assert.That(coast.isReadable, Is.False);
                Assert.That(coast.wrapMode, Is.EqualTo(TextureWrapMode.Clamp));
                Assert.That(coast.filterMode, Is.EqualTo(FilterMode.Bilinear));
                var projection = Shader.GetGlobalVector("_LabBed");
                Assert.That(projection.x, Is.GreaterThan(0));
                Assert.That(projection.y, Is.GreaterThan(0));
                var root = GameObject.Find("/District " + start.Island.Seed);
                Assert.That(root, Is.Not.Null);
                Inspect(camera, root, chunks, frame.Boat);
            }
            finally { Object.Destroy(camera.gameObject); }
        }

        // The Null graphics device cannot create DistrictView's shader and
        // texture bindings. Use the same native mesh uploader and placement
        // without exposing renderer internals in the game API.
        static void ProjectWithoutShaders(Camera camera, IngredientLibrary library, Chunk[] chunks, Point boat, IIsland island)
        {
            var harbor = island.Port.Harbor;
            camera.fieldOfView = DistrictView.VerticalFov * Mathf.Rad2Deg;
            camera.nearClipPlane = 0.052f;
            camera.farClipPlane = 1650;
            var assembly = typeof(DistrictView).Assembly;
            var tiles = assembly.GetType("Labyrinth.Rendering.DistrictTiles", true);
            var meshes = assembly.GetType("Labyrinth.Rendering.DistrictMeshes", true);
            var material = Resources.Load<Material>("Labyrinth/LabyrinthDistrict");
            using var upload = (IDisposable)meshes.GetConstructors().Single().Invoke(
                new object[] { material, Activator.CreateInstance(tiles, library), new Pennants(harbor),
                               island as ILayeredIsland });
            var put = meshes.GetMethod("Upload", new[] { typeof(Chunk), typeof(Transform), typeof(Vector3) });
            var place = meshes.GetMethod("Place", new[] { typeof(Mesh), typeof(Transform), typeof(Vector3), typeof(bool) });
            var root = new GameObject("Projected district");
            try
            {
                var launch = new GameObject("Landing boat").transform;
                launch.SetParent(root.transform, false);
                launch.localPosition = new Vector3(boat.X, 0, boat.Z);
                foreach (var chunk in chunks)
                {
                    var parent = chunk.Group == 1 ? launch : root.transform;
                    object mesh = put.Invoke(upload, new object[] { chunk, parent, Vector3.zero });
                    place.Invoke(upload, new object[] { mesh, parent, Vector3.zero, chunk.CastsShadow });
                }
                Inspect(camera, root, chunks, boat);
            }
            finally { Object.Destroy(root); }
        }

        static Bounds Source(Chunk chunk)
        {
            // Independently accumulate every original corner, across page
            // boundaries and before any vertex data was released by Unity.
            var min = Vector3.positiveInfinity;
            var max = Vector3.negativeInfinity;
            foreach (var p in chunk.Vertices)
            {
                min.x = Mathf.Min(min.x, p.X); max.x = Mathf.Max(max.x, p.X);
                min.y = Mathf.Min(min.y, p.Y); max.y = Mathf.Max(max.y, p.Y);
                min.z = Mathf.Min(min.z, p.Z); max.z = Mathf.Max(max.z, p.Z);
            }
            var pad = Vector3.one * 0.27f;
            var box = new Bounds();
            box.SetMinMax(min - pad, max + pad);
            return box;
        }

        static void Same(Bounds expected, Bounds actual, string label)
        {
            Assert.That(Vector3.Distance(expected.min, actual.min), Is.LessThan(0.003f), label + " minimum");
            Assert.That(Vector3.Distance(expected.max, actual.max), Is.LessThan(0.003f), label + " maximum");
        }

        static void Inspect(Camera camera, GameObject root, Chunk[] chunks, Point boat)
        {
            var renderers = root.GetComponentsInChildren<MeshRenderer>()
                .Where(r => r.name.StartsWith("District ", StringComparison.Ordinal)).ToDictionary(r => r.name);
            Assert.That(renderers.Count, Is.EqualTo(chunks.Length));
            var source = new Bounds[chunks.Length];
            var actual = new Bounds[chunks.Length];
            for (int i = 0; i < chunks.Length; ++i)
            {
                var chunk = chunks[i];
                var renderer = renderers["District " + i];
                var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                var expected = Source(chunk);
                Same(expected, mesh.bounds, mesh.name);
                var section = mesh.GetSubMesh(0);
                Assert.That(section.firstVertex, Is.Zero, mesh.name);
                Assert.That(section.vertexCount, Is.EqualTo(chunk.Vertices.Length), mesh.name);
                Assert.That(section.indexCount, Is.EqualTo(chunk.Indices.Length), mesh.name);
                Same(expected, section.bounds, mesh.name + " section");
                Same(expected, renderer.localBounds, mesh.name + " local");
                if (chunk.Group == 1) expected.center += new Vector3(boat.X, 0, boat.Z);
                if (chunk.Group == 3) continue; // Turning wheel has its own pivot.
                source[i] = expected;
                actual[i] = renderer.bounds;
                Same(expected, actual[i], mesh.name + " world");
            }

            bool originOutside = false;
            foreach (float down in new[] { 0f, 60f })
            for (int yaw = 0; yaw < 360; yaw += 15)
            {
                camera.transform.rotation = Quaternion.Euler(down, yaw, 0);
                var planes = GeometryUtility.CalculateFrustumPlanes(camera);
                if (down > 0)
                {
                    Assert.That(GeometryUtility.TestPlanesAABB(planes, actual[0]), Is.True, "Deck at yaw " + yaw);
                    originOutside |= !GeometryUtility.TestPlanesAABB(planes, new Bounds(Vector3.zero, Vector3.one * 0.54f));
                }
                for (int i = 0; i < chunks.Length; ++i)
                    if (chunks[i].Group != 3 && GeometryUtility.TestPlanesAABB(planes, source[i]))
                        Assert.That(GeometryUtility.TestPlanesAABB(planes, actual[i]), Is.True,
                            $"District {i} culled at yaw {yaw}, down {down}");
            }
            Assert.That(originOutside, Is.True, "Camera must leave the shared origin behind while seeing the deck");
        }
    }
}

using System;
using System.Collections.Generic;
using Labyrinth.Art;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Labyrinth.Rendering
{
    // One native renderer per spatial chunk. Unity culls its world bounds for
    // each camera and each shadow cascade, so a tree behind the camera can still
    // cast a shadow into view. Moving groups inherit the parent transform.
    internal sealed class DistrictMeshes : IDisposable
    {
        readonly List<Mesh> owned = new List<Mesh>();
        readonly Material material;
        readonly List<Vector3> points = new List<Vector3>();
        readonly List<Vector3> normals = new List<Vector3>();
        readonly List<Color32> pigments = new List<Color32>();
        readonly List<(Light Source, float Power)> lanterns = new List<(Light, float)>();
        float brightness = -1;
        public int Count => owned.Count;
        public long Triangles { get; private set; }

        public DistrictMeshes(Material material) => this.material = material;

        public Mesh Upload(Chunk chunk, Transform parent, Vector3 origin)
        {
            Reset();
            Lantern lamp = default;
            foreach (var v in chunk.Vertices)
            {
                var local = new System.Numerics.Vector3(v.X, v.Y, v.Z);
                if (lamp.Lit && (v.Material != 5 || !lamp.Accepts(local)))
                {
                    PlaceLight(lamp, parent, origin);
                    lamp = default;
                }
                if (v.Material == 5) lamp.Extend(local);
                points.Add(new Vector3(v.X, v.Y, v.Z));
                normals.Add(new Vector3(v.NX, v.NY, v.NZ));
                pigments.Add(new Color32(MeshPolicy.Channel(v.R), MeshPolicy.Channel(v.G),
                                        MeshPolicy.Channel(v.B), (byte)v.Material));
            }
            if (lamp.Lit) PlaceLight(lamp, parent, origin);
            return Upload("District " + Count, chunk.Indices);
        }

        void PlaceLight(Lantern glass, Transform parent, Vector3 origin)
        {
            if (glass.Radius < 0.04f) return;
            var lamp = new GameObject("Lantern").AddComponent<Light>();
            lamp.transform.SetParent(parent, false);
            var center = glass.Center;
            lamp.transform.localPosition = origin + new Vector3(center.X, center.Y, center.Z);
            lamp.type = LightType.Point;
            lamp.shadows = LightShadows.None;
            lamp.color = new Color(1, 0.69f, 0.32f);
            lamp.range = glass.Range;
            lanterns.Add((lamp, glass.Strength));
        }

        public void LightLanterns(float amount)
        {
            if (Mathf.Abs(amount - brightness) < 0.002f) return;
            brightness = amount;
            foreach (var lamp in lanterns)
            {
                lamp.Source.enabled = amount > 0.005f;
                lamp.Source.intensity = lamp.Power * amount;
            }
        }

        public Mesh Upload(string name, Fittings part)
        {
            Reset();
            foreach (var v in part.Vertices)
            {
                points.Add(new Vector3(v.Position.X, v.Position.Y, v.Position.Z));
                normals.Add(new Vector3(v.Normal.X, v.Normal.Y, v.Normal.Z));
                pigments.Add(new Color32((byte)(v.Color >> 16), (byte)(v.Color >> 8), (byte)v.Color, v.Material));
            }
            return Upload(name, part.Indices.ToArray());
        }

        Mesh Upload(string name, int[] indices)
        {
            if (indices.Length == 0 || indices.Length % 3 != 0 || points.Count < 3)
                throw new ArgumentException("Incomplete district mesh " + name);
            var mesh = new Mesh();
            owned.Add(mesh);
            mesh.name = name;
            mesh.indexFormat = MeshPolicy.Wide(points.Count) ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(points);
            mesh.SetNormals(normals);
            mesh.SetColors(pigments);
            // No axis reflection. A triangle whose geometric cross product
            // points toward the eye already projects clockwise on Unity's screen.
            mesh.SetIndices(indices, MeshTopology.Triangles, 0, true);
            var bounds = mesh.bounds;
            bounds.Expand(0.54f); // includes both extremes of wind and water displacement
            mesh.bounds = bounds;
            mesh.UploadMeshData(true);
            Triangles += indices.Length / 3;
            return mesh;
        }

        public Transform Place(Mesh mesh, Transform parent, Vector3 local, bool water = false)
        {
            var node = new GameObject(mesh.name);
            node.transform.SetParent(parent, false);
            node.transform.localPosition = local;
            node.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = node.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = water ? ShadowCastingMode.Off : ShadowCastingMode.On;
            renderer.receiveShadows = true;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return node.transform;
        }

        void Reset()
        {
            points.Clear(); normals.Clear(); pigments.Clear();
        }

        public void Finish()
        {
            Reset();
            points.TrimExcess(); normals.TrimExcess(); pigments.TrimExcess();
        }

        public void Dispose()
        {
            foreach (var mesh in owned) if (mesh) Object.Destroy(mesh);
            owned.Clear();
        }
    }
}

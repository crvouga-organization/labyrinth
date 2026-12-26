using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using V = System.Numerics.Vector3;

namespace Labyrinth.Rendering
{
    // Draws what Props set down, in the calls that Props.Call puts together.
    // The places never change during a run, so a frame only sorts them.
    internal sealed class PropView : IDisposable
    {
        const float Reach = 130;
        static readonly int Grain = Shader.PropertyToID("_RockGrain");
        readonly List<Strewn> laid;
        readonly int[] yards;
        readonly Dictionary<int, Batch> calls = new Dictionary<int, Batch>();

        // A call keeps its ordered instances across frames. Compare identities,
        // not just counts: one basket can leave the picture as another enters.
        sealed class Batch
        {
            public Matrix4x4[] Places = new Matrix4x4[1];
            int[] members = new int[1];
            public int Count;
            int previous;
            bool changed;
            Bounds box;

            public void Add(int index, Matrix4x4[] poses)
            {
                if (Count == Places.Length)
                {
                    Array.Resize(ref Places, 2 * Count);
                    Array.Resize(ref members, 2 * Count);
                }
                if (Count >= previous || members[Count] != index)
                {
                    members[Count] = index;
                    Places[Count] = poses[index];
                    changed = true;
                }
                Count++;
            }

            public Bounds Finish(Mesh mesh)
            {
                if (changed || Count != previous) box = Copies.Box(mesh, Places, 0, Count);
                previous = Count;
                Count = 0;
                changed = false;
                return box;
            }
        }
        readonly Matrix4x4[] places;
        readonly MaterialPropertyBlock[] parts = new MaterialPropertyBlock[Scans.Count];
        readonly Plane[] frustum = new Plane[6];
        readonly Material solid;

        public PropView(IIsland island, RunPlan plan)
        {
            laid = Props.For(island, plan);
            yards = Props.Yards(laid);
            places = new Matrix4x4[laid.Count];
            for (int i = 0; i < laid.Count; i++)
            {
                var t = laid[i];
                var middle = new Vector3(t.At.X, t.At.Y, t.At.Z);
                places[i] = Matrix4x4.TRS(middle, Quaternion.AngleAxis(t.Yaw * Mathf.Rad2Deg, Vector3.up), Vector3.one * t.Size);
            }
            solid = DistrictView.MakeMaterial("LabyrinthRock");
            solid.enableInstancing = true;
        }

        public void Show(Camera camera, ScanMeshes scans)
        {
            if (!scans.Ready) return;
            var at = camera.transform.position;
            var eye = new V(at.x, at.y, at.z);
            GeometryUtility.CalculateFrustumPlanes(camera, frustum);
            for (int i = 0; i < laid.Count; i++)
            {
                var t = laid[i];
                float away = (t.At - eye).Length();
                if (away > Mathf.Min(Reach, 2 * t.Reach)) continue;
                var middle = new Vector3(t.At.X, t.At.Y, t.At.Z);
                // The shadow reaches in from a little outside the picture.
                if (!GeometryUtility.TestPlanesAABB(frustum, new Bounds(middle, Vector3.one * (2 * t.Girth + 1)))) continue;
                int call = Props.Call(t, yards[i], away);
                if (!calls.TryGetValue(call, out var same)) calls.Add(call, same = new Batch());
                same.Add(i, places);
            }
            foreach (var call in calls)
            {
                int n = call.Value.Count, look = call.Key % (3 * Scans.Count), part = look / 3;
                if (n == 0) continue;
                var mesh = scans.At(part, look % 3);
                if (parts[part] == null)
                {
                    scans.Describe(part, parts[part] = new MaterialPropertyBlock());
                    parts[part].SetVector(Grain, new Vector4(-1, 0, 0, 0));
                }
                var draw = new RenderParams(solid)
                {
                    worldBounds = call.Value.Finish(mesh), receiveShadows = true,
                    shadowCastingMode = ShadowCastingMode.On, matProps = parts[part]
                };
                Graphics.RenderMeshInstanced(draw, mesh, 0, call.Value.Places, n);
            }
        }

        public void Dispose()
        {
            if (solid) Object.Destroy(solid);
        }
    }
}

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
        readonly Dictionary<int, List<Matrix4x4>> calls = new Dictionary<int, List<Matrix4x4>>();
        readonly Matrix4x4[] places;
        readonly MaterialPropertyBlock[] parts = new MaterialPropertyBlock[Scans.Count];
        readonly Plane[] frustum = new Plane[6];
        readonly Material solid;

        public PropView(IIsland island, RunPlan plan)
        {
            laid = Props.For(island, plan);
            yards = Props.Yards(laid);
            places = new Matrix4x4[laid.Count];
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
                if (!calls.TryGetValue(call, out var same)) calls.Add(call, same = new List<Matrix4x4>());
                same.Add(Matrix4x4.TRS(middle, Quaternion.AngleAxis(t.Yaw * Mathf.Rad2Deg, Vector3.up), Vector3.one * t.Size));
            }
            foreach (var call in calls)
            {
                int n = call.Value.Count, look = call.Key % (3 * Scans.Count), part = look / 3;
                if (n == 0) continue;
                call.Value.CopyTo(places);
                call.Value.Clear();
                var mesh = scans.At(part, look % 3);
                if (parts[part] == null)
                {
                    scans.Describe(part, parts[part] = new MaterialPropertyBlock());
                    var grain = Props.Grain(part);
                    parts[part].SetVector(Grain, new Vector4(grain.X, grain.Y, grain.Z, grain.W));
                }
                var draw = new RenderParams(solid)
                {
                    worldBounds = Copies.Box(mesh, places, 0, n), receiveShadows = true,
                    shadowCastingMode = ShadowCastingMode.On, matProps = parts[part]
                };
                Graphics.RenderMeshInstanced(draw, mesh, 0, places, n);
            }
        }

        public void Dispose()
        {
            if (solid) Object.Destroy(solid);
        }
    }
}

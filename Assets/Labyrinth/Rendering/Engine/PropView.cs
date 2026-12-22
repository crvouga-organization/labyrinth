using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using V = System.Numerics.Vector3;

namespace Labyrinth.Rendering
{
    // Draws what Props set down, one call for each part and level in sight.
    // The places never change during a run, so a frame only sorts them.
    internal sealed class PropView : IDisposable
    {
        const float Reach = 130;
        static readonly int Grain = Shader.PropertyToID("_RockGrain");
        readonly List<Strewn> laid;
        readonly List<Matrix4x4>[] seen;
        readonly MaterialPropertyBlock[] parts = new MaterialPropertyBlock[Scans.Count];
        readonly Plane[] frustum = new Plane[6];
        readonly Material solid;

        public PropView(IIsland island, RunPlan plan)
        {
            laid = Props.For(island, plan);
            seen = new List<Matrix4x4>[3 * Scans.Count];
            foreach (var t in laid)
                for (int l = 0; l < 3; l++) seen[3 * t.Part + l] ??= new List<Matrix4x4>();
            solid = DistrictView.MakeMaterial("LabyrinthRock");
            solid.enableInstancing = true;
        }

        public void Show(Camera camera, ScanMeshes scans)
        {
            if (!scans.Ready) return;
            var at = camera.transform.position;
            var eye = new V(at.x, at.y, at.z);
            GeometryUtility.CalculateFrustumPlanes(camera, frustum);
            foreach (var t in laid)
            {
                float away = (t.At - eye).Length();
                if (away > Mathf.Min(Reach, 2 * t.Reach)) continue;
                var middle = new Vector3(t.At.X, t.At.Y, t.At.Z);
                // The shadow reaches in from a little outside the picture.
                if (!GeometryUtility.TestPlanesAABB(frustum, new Bounds(middle, Vector3.one * (2 * t.Girth + 1)))) continue;
                seen[3 * t.Part + t.Level(away)].Add(Matrix4x4.TRS(middle, Quaternion.AngleAxis(t.Yaw * Mathf.Rad2Deg, Vector3.up), Vector3.one * t.Size));
            }
            for (int i = 0; i < seen.Length; i++)
            {
                var places = seen[i];
                if (places == null || places.Count == 0) continue;
                int part = i / 3;
                if (parts[part] == null)
                {
                    scans.Describe(part, parts[part] = new MaterialPropertyBlock());
                    parts[part].SetVector(Grain, new Vector4(-1, 0, 0, 0));
                }
                var draw = new RenderParams(solid)
                {
                    worldBounds = new Bounds(at, Vector3.one * (2 * Reach)), receiveShadows = true,
                    shadowCastingMode = ShadowCastingMode.On, matProps = parts[part]
                };
                Graphics.RenderMeshInstanced(draw, scans.At(part, i % 3), 0, places);
                places.Clear();
            }
        }

        public void Dispose()
        {
            if (solid) Object.Destroy(solid);
        }
    }
}

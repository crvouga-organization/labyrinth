using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Labyrinth.Player
{
    // The district discards its CPU triangles at upload. For a single click
    // draw the admitted renderers through a three-pixel crop of the live
    // camera. Depth resolves overlapping foliage, bodies and moving parts.
    // No second district, collider, persistent buffer or frame callback.
    internal static class AtlasPicker
    {
        // Wind along x and z, rain, seconds, as the leaf shader reads them.
        static Vector4 Weather()
        {
            Vector4 wind = Shader.GetGlobalVector("_LabWind"), wet = Shader.GetGlobalVector("_LabWet");
            return new Vector4(wind.x, wind.y, wet.x, wind.w);
        }

        public static bool TryHit(Camera camera, Vector2 viewport, out AtlasHit hit, out Vector3? animalVertex)
        {
            hit = default;
            animalVertex = null;
            var shader = Resources.Load<Shader>("Labyrinth/AtlasPick");
            if (!shader || !shader.isSupported) throw new InvalidOperationException("Survey shader unavailable");
            Ray ray = camera.ViewportPointToRay(viewport);
            Vector3 eye = camera.transform.position;
            float range = camera.farClipPlane / Vector3.Dot(camera.transform.forward, ray.direction);
            Matrix4x4 vp = GL.GetGPUProjectionMatrix(camera.projectionMatrix, true) * camera.worldToCameraMatrix;
            Vector3 centre = vp.MultiplyPoint(ray.GetPoint(16));
            var crop = new Vector4(centre.x, centre.y, camera.pixelWidth / 3f, camera.pixelHeight / 3f);
            var sight = new Vector4(eye.x, eye.y, eye.z, range);
            var active = RenderTexture.active;
            var target = RenderTexture.GetTemporary(3, 3, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            Material solid = null, cards = null;
            Texture2D sample = null;
            try
            {
                using var commands = new CommandBuffer { name = "Inspect visible surface" };
                commands.SetRenderTarget(target);
                commands.ClearRenderTarget(true, true, Color.clear);
                Mesh wildlife = null;
                var found = new List<Renderer>();
                var candidates = new List<Renderer>();
                int draw = Shader.PropertyToID("_SurveyDraw");
                foreach (var root in camera.gameObject.scene.GetRootGameObjects())
                {
                    root.GetComponentsInChildren(false, candidates);
                    foreach (var r in candidates)
                    {
                        if (!(r is MeshRenderer || r is SkinnedMeshRenderer) || !r.enabled || r.forceRenderingOff ||
                            (camera.cullingMask & (1 << r.gameObject.layer)) == 0 ||
                            r.shadowCastingMode == ShadowCastingMode.ShadowsOnly ||
                            !r.bounds.IntersectRay(ray, out float entry) || entry > range) continue;
                        var source = r.sharedMaterial;
                        if (!source) continue;
                        bool cutout = source.IsKeywordEnabled("_FOLIAGE");
                        Material pass = cutout ? cards : solid;
                        if (!pass)
                        {
                            pass = new Material(shader);
                            if (cutout) cards = pass; else solid = pass;
                            pass.SetMatrix("_SurveyVP", vp);
                            pass.SetVector("_SurveyCrop", crop);
                            pass.SetVector("_SurveyEye", sight);
                            pass.SetVector("_SurveyWeather", Weather());
                            pass.SetFloat("_SurveyCards", cutout ? 1 : 0);
                            if (cutout)
                            {
                                pass.SetInt("_Cull", (int)CullMode.Off);
                                pass.SetTexture("_Cutouts", source.GetTexture("_Cutouts"));
                            }
                        }
                        if (r.gameObject.name == "Wildlife" && r is MeshRenderer)
                        {
                            wildlife = r.GetComponent<MeshFilter>().sharedMesh;
                            if (!wildlife || wildlife.vertexCount > 32768)
                                throw new InvalidOperationException("Unsupported wildlife mesh");
                            commands.SetGlobalFloat(draw, -1);
                        }
                        else
                        {
                            found.Add(r);
                            if (found.Count > 2047) throw new InvalidOperationException("Too many intersecting renderers");
                            commands.SetGlobalFloat(draw, found.Count);
                        }
                        // District chunks, tailored bodies and animals each
                        // bind a single submesh with their current transforms.
                        commands.DrawRenderer(r, pass, 0, 0);
                    }
                }
                if (found.Count == 0 && !wildlife) return false;
                commands.SetGlobalFloat(draw, 0);
                Graphics.ExecuteCommandBuffer(commands);
                RenderTexture.active = target;
                sample = new Texture2D(1, 1, TextureFormat.RGBA32, false, true);
                sample.ReadPixels(new Rect(1, 1, 1, 1), 0, 0, false);
                var bytes = sample.GetRawTextureData();
                int tag = bytes[0] * 256 + bytes[1], index = (tag >> 4) - 1;
                float depth = (bytes[2] * 256 + bytes[3]) / 65535f;
                Vector3 point = eye + ray.direction * (depth * depth * range);
                if ((tag & 32768) != 0 && wildlife)
                {
                    int vertex = tag & 32767;
                    if (wildlife.isReadable && vertex < wildlife.vertexCount) animalVertex = wildlife.vertices[vertex];
                    hit = new AtlasHit(new Contracts.Point(point.x, point.z), point.y, AtlasSurface.Animal, "Wildlife");
                    return true;
                }
                if ((uint)index >= found.Count) return false;
                var picked = found[index];
                hit = new AtlasHit(new Contracts.Point(point.x, point.z), point.y, (AtlasSurface)(tag & 15),
                    picked.gameObject.name, picked.transform.parent?.name);
                return true;
            }
            finally
            {
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(target);
                if (sample) Object.Destroy(sample);
                if (solid) Object.Destroy(solid);
                if (cards) Object.Destroy(cards);
            }
        }
    }
}

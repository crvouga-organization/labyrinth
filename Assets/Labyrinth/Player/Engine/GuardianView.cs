using System;
using System.Collections.Generic;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Labyrinth.Player
{
    // One opaque renderer per home. Topology, surface data and surveyed
    // world bounds persist for the life of both levels of detail.
    internal sealed class GuardianView : IDisposable
    {
        readonly GuardianActor actor;
        readonly Camera camera;
        readonly GameObject node;
        readonly MeshFilter filter;
        readonly Mesh near, far;
        Mesh active;

        public PlayContact Onset => actor.Onset;

        public GuardianView(GuardianActor actor, Material surface, Camera camera)
        {
            this.actor = actor;
            this.camera = camera;
            var home = actor.Home;
            var bounds = new Bounds();
            bounds.SetMinMax(new Vector3(home.At.X - home.Radius, actor.Bottom, home.At.Z - home.Radius),
                             new Vector3(home.At.X + home.Radius, home.Y + home.Height, home.At.Z + home.Radius));
            try
            {
                string name = home.Kind.ToString();
                near = Prepare(name, actor.Near, bounds);
                far = Prepare(name, actor.Far, bounds);
                node = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
                node.SetActive(false);
                filter = node.GetComponent<MeshFilter>();
                node.GetComponent<MeshRenderer>().sharedMaterial = surface;
            }
            catch { Dispose(); throw; }
        }

        static Mesh Prepare(string name, GuardianSkin skin, Bounds bounds)
        {
            var mesh = new Mesh { name = name };
            try
            {
                int count = skin.Coat.Length;
                mesh.MarkDynamic();
                mesh.SetVertexBufferParams(count, Animals.Layout);
                mesh.SetVertexBufferData(skin.Coat, 0, 0, count, 1);
                mesh.SetIndices(skin.Indices, MeshTopology.Triangles, 0, false);
                mesh.bounds = bounds;
                return mesh;
            }
            catch { Object.Destroy(mesh); throw; }
        }

        public void Show(in ViewFrame frame, IReadOnlyList<PlayContact> contacts, ContactShade shade)
        {
            shade.Root(actor.Home.At, actor.Home.Y, actor.Near.FootRadius);
            float height = Mathf.Tan(.5f * Mathf.Deg2Rad * camera.fieldOfView);
            float width = height * camera.aspect;
            float diagonal = .95f / Mathf.Sqrt(1 + height * height + width * width);
            var skin = actor.Show(frame, contacts, diagonal);
            if (skin == null)
            {
                if (node.activeSelf) node.SetActive(false);
                return;
            }
            var mesh = skin == actor.Near ? near : far;
            mesh.SetVertexBufferData(skin.Frames, 0, 0, skin.Frames.Length, 0, MeshUpdateFlags.DontRecalculateBounds);
            if (active != mesh) filter.sharedMesh = active = mesh;
            if (!node.activeSelf) node.SetActive(true);
        }

        public void Dispose()
        {
            if (node != null) { node.SetActive(false); Object.Destroy(node); }
            if (near != null) Object.Destroy(near);
            if (far != null) Object.Destroy(far);
        }
    }
}

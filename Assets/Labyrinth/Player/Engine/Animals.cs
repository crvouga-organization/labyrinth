using System;
using System.Collections.Generic;
using Labyrinth.Art;
using Labyrinth.Contracts;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Labyrinth.Player
{
    // The skin owns topology and articulation. Only its posed world-space
    // vertices and normals change after the first upload for an individual.
    internal sealed class Animals : IDisposable
    {
        sealed class Animal : IDisposable
        {
            readonly AnimalSkin skin;
            readonly GameObject node;
            readonly Mesh mesh;
            readonly Vector3[] positions, normals;
            bool uploaded;
            public bool Seen;

            public Animal(ulong identity, ActorPose actor, Material surface)
            {
                skin = actor.Kind switch
                {
                    ActorKind.Sheep => Wildlife.Sheep(identity, actor.Size),
                    ActorKind.Bird => Wildlife.Martin(identity),
                    ActorKind.Hunter => Wildlife.Hunter(identity),
                    _ => throw new ArgumentOutOfRangeException(nameof(actor))
                };
                positions = new Vector3[skin.Mesh.Vertices.Length];
                normals = new Vector3[positions.Length];
                mesh = new Mesh { name = actor.Kind.ToString(),
                    indexFormat = positions.Length > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.MarkDynamic();
                node = new GameObject(mesh.name, typeof(MeshFilter), typeof(MeshRenderer));
                node.GetComponent<MeshFilter>().sharedMesh = mesh;
                node.GetComponent<MeshRenderer>().sharedMaterial = surface;
            }

            public void Show(ActorPose actor, PropPose pose, float phase, float seconds)
            {
                Seen = true;
                if (node.activeSelf != pose.Visible) node.SetActive(pose.Visible);
                if (!pose.Visible) return;
                switch (actor.Kind)
                {
                    case ActorKind.Sheep:
                        skin.PoseSheep(pose.At, pose.Bottom, pose.Yaw, phase, actor.Velocity.Length, actor.Slope,
                            actor.Attention, actor.Pose, seconds);
                        break;
                    case ActorKind.Bird:
                        skin.PoseMartin(pose.At, pose.Bottom, pose.Yaw, phase, actor.Velocity.Length, actor.Climb,
                            actor.Airborne, actor.Feeding, actor.Singing, seconds);
                        break;
                    case ActorKind.Hunter:
                        skin.PoseHunter(pose.At, pose.Bottom, pose.Yaw, actor.Velocity, actor.Climb,
                            actor.Attention, seconds);
                        break;
                }

                var vertices = skin.Mesh.Vertices;
                for (int i = 0; i < vertices.Length; ++i)
                {
                    var p = vertices[i];
                    positions[i] = new Vector3(p.X, p.Y, p.Z);
                    normals[i] = new Vector3(p.NX, p.NY, p.NZ);
                }
                mesh.SetVertices(positions);
                mesh.SetNormals(normals);
                if (!uploaded)
                {
                    var colors = new Color32[vertices.Length];
                    for (int i = 0; i < vertices.Length; ++i)
                    {
                        var p = vertices[i];
                        colors[i] = new Color32(Channel(p.R), Channel(p.G), Channel(p.B), (byte)p.Material);
                    }
                    mesh.SetColors(colors);
                    mesh.SetIndices(skin.Mesh.Indices, MeshTopology.Triangles, 0);
                    uploaded = true;
                }
                mesh.bounds = new Bounds(new Vector3(pose.At.X, pose.Bottom + 0.6f, pose.At.Z), Vector3.one * 4f);
            }

            public void Hide()
            {
                Seen = true;
                if (node.activeSelf) node.SetActive(false);
            }

            static byte Channel(float v) => (byte)(Rules.Clamp(v, 0, 1) * 255 + 0.5f);

            public void Dispose()
            {
                node.SetActive(false);
                Object.Destroy(node);
                Object.Destroy(mesh);
            }
        }

        readonly Material surface;
        readonly Dictionary<(ActorKind, int), Animal> active = new Dictionary<(ActorKind, int), Animal>();
        readonly List<(ActorKind, int)> absent = new List<(ActorKind, int)>();

        public Animals(Material surface) => this.surface = surface;

        public void Show(in ViewFrame frame)
        {
            var before = frame.Previous.Actors;
            var after = frame.Current.Actors;
            int prior = 0;
            for (int i = 0; i < after.Count; ++i)
            {
                var actor = after[i];
                if (actor.Kind == ActorKind.Resident) continue;
                var key = (actor.Kind, actor.Id);
                bool distant = actor.Kind != ActorKind.Hunter &&
                    (actor.Body.At - frame.Eye).Squared > 8100f;
                if (!active.TryGetValue(key, out var animal))
                {
                    if (!actor.Body.Visible || distant) continue;
                    ulong identity = Rules.Stream(frame.Current.Island.Seed, (ulong)actor.Id);
                    animal = new Animal(identity, actor, surface);
                    active.Add(key, animal);
                }
                if (distant)
                {
                    animal.Hide();
                    continue;
                }

                while (prior < before.Count && before[prior].Id < actor.Id) ++prior;
                var pose = actor.Body;
                float phase = actor.Phase;
                if (prior < before.Count && before[prior].Id == actor.Id && before[prior].Kind == actor.Kind)
                {
                    var from = before[prior];
                    pose = ViewFrame.Interpolate(from.Body, pose, frame.Alpha);
                    float delta = phase - from.Phase;
                    phase = from.Phase + (delta - MathF.Round(delta)) * frame.Alpha;
                    phase -= MathF.Floor(phase);
                }
                animal.Show(actor, pose, phase, (float)frame.Seconds);
            }

            foreach (var pair in active)
            {
                if (!pair.Value.Seen) { pair.Value.Dispose(); absent.Add(pair.Key); }
                pair.Value.Seen = false;
            }
            foreach (var key in absent) active.Remove(key);
            absent.Clear();
        }

        public void Dispose()
        {
            foreach (var animal in active.Values) animal.Dispose();
            active.Clear();
        }
    }
}

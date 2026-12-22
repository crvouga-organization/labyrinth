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
        internal static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4, 1),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 3, 1)
        };

        sealed class Animal : IDisposable
        {
            readonly AnimalSkin skin;
            readonly GameObject node;
            readonly Mesh mesh;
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
                int count = skin.Pose.Length;
                mesh = new Mesh { name = actor.Kind.ToString(),
                    indexFormat = count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.MarkDynamic();
                mesh.SetVertexBufferParams(count, Layout);
                mesh.SetVertexBufferData(skin.Coat, 0, 0, count, 1);
                mesh.SetIndices(skin.Indices, MeshTopology.Triangles, 0, false);
                node = new GameObject(mesh.name, typeof(MeshFilter), typeof(MeshRenderer));
                node.GetComponent<MeshFilter>().sharedMesh = mesh;
                node.GetComponent<MeshRenderer>().sharedMaterial = surface;
            }

            public void Show(ActorPose actor, PropPose pose, float phase, float seconds, float crouch = 0)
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
                            actor.Attention, seconds, crouch);
                        break;
                }

                mesh.SetVertexBufferData(skin.Pose, 0, 0, skin.Pose.Length, 0, MeshUpdateFlags.DontRecalculateBounds);
                mesh.bounds = new Bounds(new Vector3(pose.At.X, pose.Bottom + 0.6f, pose.At.Z), Vector3.one * 4f);
            }

            public void Hide()
            {
                Seen = true;
                if (node.activeSelf) node.SetActive(false);
            }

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

        readonly WildlifeView wildlife;

        public Animals(Material surface, WildBatch batch, Camera camera)
        {
            this.surface = surface;
            if (batch != null && batch.Frames.Length > 0) wildlife = new WildlifeView(batch, surface, Layout, camera);
        }

        public void Show(in ViewFrame frame, Labyrinth.Rendering.ContactShade shade)
        {
            wildlife?.Show(frame);
            var before = frame.Previous.Actors;
            var after = frame.Current.Actors;
            int prior = 0;
            for (int i = 0; i < after.Count; ++i)
            {
                var actor = after[i];
                if (actor.Kind == ActorKind.Resident) continue;
                if (actor.Kind == ActorKind.Hunter && frame.Current.HuntPlan?.Edition > 1) continue; // HuntScene.Foes.cs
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
                float crouch = 0;
                if (actor.Kind == ActorKind.Hunter && frame.Current.Hunt != null)
                {
                    // It gathers itself before it leaps. That is the warning.
                    var cat = frame.Current.Hunt.Foes[0];
                    if (cat.State == FoeState.Windup)
                        crouch = Rules.Ease(1.5f * (1 - (cat.Timer + 1 - frame.Alpha) / Foes.Card(FoeKind.Hunter).Windup));
                }
                animal.Show(actor, pose, phase, (float)frame.Seconds, crouch);
                if (!actor.Airborne) shade.Animal(actor.Kind, pose, actor.Slope);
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
            wildlife?.Dispose();
            foreach (var animal in active.Values) animal.Dispose();
            active.Clear();
        }
    }
}

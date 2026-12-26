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
    // The small animals of the island, and on an older expedition the hunter
    // in its own skin: its topology and coat stay, only the posed world-space
    // vertices and normals change after the first upload.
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
                skin = Wildlife.Hunter(identity);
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

            public void Show(ActorPose actor, PropPose pose, float seconds, float crouch)
            {
                Seen = true;
                if (node.activeSelf != pose.Visible) node.SetActive(pose.Visible);
                if (!pose.Visible) return;
                skin.PoseHunter(pose.At, pose.Bottom, pose.Yaw, actor.Velocity, actor.Climb, actor.Attention, seconds, crouch);
                mesh.SetVertexBufferData(skin.Pose, 0, 0, skin.Pose.Length, 0, MeshUpdateFlags.DontRecalculateBounds);
                mesh.bounds = new Bounds(new Vector3(pose.At.X, pose.Bottom + 0.6f, pose.At.Z), Vector3.one * 4f);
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
        readonly AnimalField field;
        readonly AnimalView view;

        public Animals(Material surface, WildBatch batch, AnimalField field, Camera camera)
        {
            this.surface = surface;
            this.field = field;
            if (batch != null && batch.Frames.Length > 0) wildlife = new WildlifeView(batch, surface, Layout, camera);
            view = new AnimalView(camera);
        }

        // What they said since the last observation, for the ear.
        public FlightCalls Flights => field.Flights;
        public int Cries => field.Cries;
        public AnimalCry Cry(int i) => field.Cry(i);
        // Crickets or birds, as many as there would be, unless a foe is by.
        public float Song => field.Song;
        public float Dark => field.News.Night;

        void Tell(in ViewFrame f)
        {
            var news = field.News;
            var view = f.Current;
            news.Tick = view.Tick; news.Seconds = f.Seconds; news.Alpha = f.Alpha; news.Clock = f.Clock; news.Rain = f.Rain; news.Wind = f.Wind;
            news.Eye = new System.Numerics.Vector3(f.Eye.X, f.Height, f.Eye.Z);
            var island = view.Island;
            news.Night = AnimalNews.Dark(f.Clock, island.Frame.North, island.Climate, f.Rain);
            news.Clear();
            float time = (view.Tick - f.Previous.Tick) / (float)Rules.Hz;
            for (int i = 0; i < view.Crew.Count; i++)
            {
                var who = view.Crew[i];
                float pace = time > 0 && i < f.Previous.Crew.Count ? (who.Position - f.Previous.Crew[i].Position).Length / time : 0;
                if (who.Active) news.Add(Presence.Crew, who.Position, who.Y, pace);
            }
            for (int i = 0; i < view.Actors.Count; i++)
            {
                var actor = view.Actors[i];
                news.Resident(island, actor, view.Grip == Grip.Resident && view.Holder == actor.Id);
            }
            news.Add(view.Hunt, field.Places.Maze);
        }

        public ApiaryFlight Bees => field.Bees;

        public void Observe(in ViewFrame frame)
        {
            Tell(frame);
            field.Step();
        }

        public void PressWildlife(ContactShade shade) => wildlife?.Press(shade);

        public void Show(in ViewFrame frame, ContactShade shade, Action<Point, float, ulong> rooting)
        {
            wildlife?.Show(frame, rooting, field.Bees, field.Flights);
            var before = frame.Previous.Actors;
            var after = frame.Current.Actors;
            view.Open();
            field.Show(before, after, frame.Passage, view.Sheet);
            view.Draw(shade);
            int prior = 0;
            for (int i = 0; i < after.Count; ++i)
            {
                var actor = after[i];
                if (actor.Kind != ActorKind.Hunter || frame.Current.HuntPlan?.Edition > 1) continue; // HuntScene.Foes.cs
                var key = (actor.Kind, actor.Id);
                if (!active.TryGetValue(key, out var animal))
                {
                    if (!actor.Body.Visible) continue;
                    ulong identity = Rules.Stream(frame.Current.Island.Seed, (ulong)actor.Id);
                    animal = new Animal(identity, actor, surface);
                    active.Add(key, animal);
                }

                while (prior < before.Count && before[prior].Id < actor.Id) ++prior;
                var pose = actor.Body;
                if (prior < before.Count && before[prior].Id == actor.Id && before[prior].Kind == actor.Kind)
                    pose = ViewFrame.Interpolate(before[prior].Body, pose, frame.Alpha);
                float crouch = 0;
                if (frame.Current.Hunt != null)
                {
                    // It gathers itself before it leaps. That is the warning.
                    var cat = frame.Current.Hunt.Foes[0];
                    if (cat.State == FoeState.Windup)
                        crouch = Rules.Ease(1.5f * (1 - (cat.Timer + 1 - frame.Alpha) / Foes.Card(FoeKind.Hunter).Windup));
                }
                animal.Show(actor, pose, (float)frame.Seconds, crouch);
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
            view?.Dispose();
            foreach (var animal in active.Values) animal.Dispose();
            active.Clear();
        }
    }
}

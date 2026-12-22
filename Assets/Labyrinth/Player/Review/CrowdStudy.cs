#if LABYRINTH_VALIDATION && UNITY_WEBGL && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using Labyrinth.Art;
using Labyrinth.Contracts;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Labyrinth.Player
{
    // Load the renderer as a far richer island would. Repeat the scenery,
    // lamps, residents and animals already on this one, without a new survey
    // or any change to the room. Things overlap and that is expected. Only
    // the private Web validation build contains it. Hold K during admission.
    internal sealed class CrowdStudy
    {
        internal const int Total = 10;
        // Copies need their own IDs, above every one the room hands out.
        const int Stride = 100000;
        // Ground, sea and whole streets keep a single copy.
        const float Reach = 60;

        PlaySnapshot lastSource, lastCopy, olderSource, olderCopy;

        internal static CrowdStudy Prepare()
        {
            var keys = Keyboard.current;
            return keys != null && keys.kKey.isPressed ? new CrowdStudy() : null;
        }

        // Spread copies over the plane at an even density, near enough to
        // stay in the same views as their original.
        static Point Offset(int copy)
        {
            float turn = copy * 2.399963f;
            return new Point(MathF.Sin(turn), MathF.Cos(turn)) * (4.7f * MathF.Sqrt(copy));
        }

        internal static IEnumerable<Vector3> Scenery(IIsland island, Chunk chunk)
        {
            if (chunk.Group != 0 || chunk.Waterline.Length != 0) yield break;
            float lowX = float.MaxValue, lowZ = float.MaxValue, highX = float.MinValue, highZ = float.MinValue;
            foreach (var v in chunk.Vertices)
            {
                lowX = MathF.Min(lowX, v.X); highX = MathF.Max(highX, v.X);
                lowZ = MathF.Min(lowZ, v.Z); highZ = MathF.Max(highZ, v.Z);
            }
            if (MathF.Max(highX - lowX, highZ - lowZ) > Reach) yield break;
            var center = new Point((lowX + highX) * .5f, (lowZ + highZ) * .5f);
            // Copies of the ship would stand between the deck and the view.
            if ((center - new Harbor(island.Port.Landing).Ship).Length < Harbor.ShipHalfLength) yield break;
            float ground = island.Sample(center).Y;
            for (int i = 1; i < Total; ++i)
            {
                Point shift = Offset(i);
                yield return new Vector3(shift.X, island.Sample(center + shift).Y - ground, shift.Z);
            }
        }

        internal ViewFrame Show(in ViewFrame view) =>
            new ViewFrame(view, Fill(view.Previous), Fill(view.Current));

        // The same two snapshots serve several display frames.
        internal PlaySnapshot Fill(PlaySnapshot source)
        {
            if (ReferenceEquals(source, lastSource)) return lastCopy;
            if (ReferenceEquals(source, olderSource)) return olderCopy;
            var actors = new List<ActorPose>(source.Actors.Count * Total);
            for (int i = 0; i < Total; ++i)
            {
                Point shift = i == 0 ? default : Offset(i);
                foreach (var a in source.Actors)
                {
                    if (i != 0 && (a.Kind == ActorKind.Hunter || !a.Body.Visible)) continue;
                    Point at = a.Body.At + shift;
                    float rise = i == 0 ? 0 : source.Island.Sample(at).Y - source.Island.Sample(a.Body.At).Y;
                    actors.Add(i == 0 ? a : new ActorPose(a.Id + i * Stride, a.Kind,
                        new PropPose(at, a.Body.Bottom + rise, a.Body.Yaw), a.Velocity, a.Attention + shift,
                        a.LoadKg, a.Phase, a.Slope, a.Climb, a.Pose, a.Airborne, a.Feeding, a.Singing, a.Size, a.Appearance));
                }
            }
            var copy = source.Presenting(actors);
            olderSource = lastSource; olderCopy = lastCopy;
            lastSource = source; lastCopy = copy;
            return copy;
        }
    }
}
#endif

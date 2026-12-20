using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Labyrinth.Art;
using Labyrinth.Contracts;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckAnimalSkins()
        {
            CheckWildRoutes();
            CheckWildEncounters();
            CheckWildBodies();
            CheckWildBatch();
            Require(Marshal.SizeOf<AnimalSkin.Frame>() == 24 &&
                    Marshal.OffsetOf<AnimalSkin.Frame>("Normal").ToInt32() == 12 &&
                    Marshal.SizeOf<AnimalSkin.Coating>() == 16 &&
                    Marshal.OffsetOf<AnimalSkin.Coating>("Family").ToInt32() == 3 &&
                    Marshal.OffsetOf<AnimalSkin.Coating>("Surface").ToInt32() == 4,
                    "wildlife streams disagree with the renderer");
            var sheep = Wildlife.Sheep(7);
            var hunter = Wildlife.Hunter(7);
            var martin = Wildlife.Martin(7);
            int maxVertices = 0, maxTriangles = 0;
            foreach (AnimalSkin skin in new[] { sheep, hunter, martin, Wildlife.Sheep(18, .71f) })
            {
                var live = skin.Pose;
                var coat = skin.Coat;
                var indices = skin.Indices;
                maxVertices = Math.Max(maxVertices, live.Length);
                maxTriangles = Math.Max(maxTriangles, indices.Length / 3);
                Require(live.Length == coat.Length && indices.Length % 3 == 0 &&
                        live.Length <= 2800 && indices.Length <= 5000 * 3, "wildlife skin budget");
                bool eye = false, fur = false;
                foreach (var dye in coat)
                {
                    var uv = dye.Surface;
                    Require(dye.Family < 4 && Rules.Finite(uv.X) && Rules.Finite(uv.Y) &&
                            (uv.Z == -2 || uv.Z == -3 || uv.Z == -4), "invalid wildlife material");
                    eye |= uv.Z == -2;
                    fur |= uv.Z == -3;
                }
                Require(eye && fur, "lost hair or cornea bindings");
                foreach (int i in indices) Require(i >= 0 && i < live.Length, "wildlife index out of range");
                var original = MemoryMarshal.AsBytes(coat.AsSpan()).ToArray();
                for (int frame = 0; frame < 120; ++frame)
                {
                    float time = frame / 60f, yaw = .9f * time;
                    var at = new Point(31 + time, -67 + time);
                    var look = at + Point.Forward(yaw + .48f);
                    float phase = time - MathF.Floor(time);
                    if (skin == martin)
                        skin.PoseMartin(at, 1, yaw, phase, 2, .75f, frame < 80, frame >= 100, false, time);
                    else if (skin == hunter)
                        skin.PoseHunter(at, 1, yaw, new Point(1, 1), 0, look, time);
                    else
                        skin.PoseSheep(at, 1, yaw, phase, 1.41f, .24f, look, 1, time);
                    foreach (ref readonly var vertex in live.AsSpan())
                    {
                        var d = Vector3.Abs(vertex.At - new Vector3(at.X, 1.6f, at.Z));
                        Require(d.X < 2 && d.Y < 2 && d.Z < 2, "animal exceeded its shadow bounds");
                        Require(MathF.Abs(vertex.Normal.LengthSquared() - 1) < .001f,
                                "non-unit wildlife normal");
                    }
                }
                Require(skin.Pose == live && skin.Coat == coat && skin.Indices == indices &&
                        MemoryMarshal.AsBytes(coat.AsSpan()).SequenceEqual(original),
                        "animal movement replaced its buffers or repainted the coat");
            }
            CheckAnimalResponse(Wildlife.Sheep(7), Wildlife.Sheep(7), ActorKind.Sheep);
            CheckAnimalResponse(Wildlife.Hunter(7), Wildlife.Hunter(7), ActorKind.Hunter);
            CheckAnimalResponse(Wildlife.Martin(7), Wildlife.Martin(7), ActorKind.Bird);
            Console.WriteLine($"Wildlife up to {maxVertices} vertices, {maxTriangles} triangles, " +
                              "24 B posed / 16 B static, unchanged hoof, paw and perch contacts");
        }

        // One observation differs, with the same body, support and clock.
        static void CheckAnimalResponse(AnimalSkin quiet, AnimalSkin active, ActorKind kind)
        {
            var target = Point.Forward(.63f);
            int contacts = 0;
            float movement = 0;
            for (int frame = 0; frame < 30; ++frame)
            {
                float time = frame / 60f;
                if (kind == ActorKind.Bird)
                {
                    quiet.PoseMartin(default, 0, 0, 0, 0, 0, false, false, false, time);
                    active.PoseMartin(default, 0, 0, 0, 0, 0, false, false, true, time);
                }
                else if (kind == ActorKind.Sheep)
                {
                    quiet.PoseSheep(default, 0, 0, 0, 0, 0, default, 0, time);
                    active.PoseSheep(default, 0, 0, 0, 0, 0, default, 2, time);
                }
                else
                {
                    quiet.PoseHunter(default, 0, 0, default, 0, default, time);
                    active.PoseHunter(default, 0, 0, default, 0, target, time);
                }
                for (int i = 0; i < quiet.Pose.Length; ++i)
                {
                    var a = quiet.Pose[i].At;
                    var b = active.Pose[i].At;
                    float delta = Vector3.Distance(a, b);
                    if (quiet.Coat[i].Surface.Z == -2) movement = MathF.Max(movement, delta);
                    if (a.Y > .001f) continue;
                    Require(a.Y >= -.001f && delta < .00001f, "head motion disturbed the feet");
                    contacts++;
                }
            }
            Require(contacts >= 60 && movement > (kind == ActorKind.Bird ? .003f : .08f),
                    "lost contact or no visible response to grazing, song or attention");
        }
    }
}

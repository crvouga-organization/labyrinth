using System.Collections.Generic;
using Labyrinth.Contracts;
using UnityEngine;
using UnityEngine.Rendering;
using N4 = System.Numerics.Matrix4x4;

namespace Labyrinth.Rendering
{
    // Places what MazeDrawing prepared and moves what the run says moves.
    public sealed partial class HuntScene
    {
        const float FlameRange = 34;
        const int MazeLights = 3;
        MazeDrawing maze;
        Mesh[] mazeShapes, mazeFlames, mazeWaters;
        RenderParams torrent;
        Vector3[] flameAt;
        readonly Light[] mazeLights = new Light[MazeLights];
        readonly int[] nearest = new int[MazeLights];

        partial void BuildMaze(IIsland island, DistrictMeshes meshes, Transform parent)
        {
            if (maze == null) maze = new MazeDrawing(plan, island);
            maze.Finish();
            foreach (var bed in maze.Beds)
            {
                meshes.Place("Maze court", bed.Core, parent, At(bed.At, bed.Y));
                if (bed.Fine.Indices.Count > 0) meshes.Place("Maze detail", bed.Fine, parent, At(bed.At, bed.Y), shadows: false);
                if (bed.Leaves.Indices.Count > 0)
                    meshes.Place(meshes.Upload("Maze leaves", bed.Leaves, leaves: true), parent, At(bed.At, bed.Y), shadows: false);
            }
            var shapes = maze.Live.Shapes;
            mazeShapes = new Mesh[shapes.Count];
            for (int i = 0; i < mazeShapes.Length; i++) mazeShapes[i] = meshes.Upload("Maze piece " + i, shapes[i]);
            var waters = maze.Live.Waters;
            mazeWaters = new Mesh[waters.Count];
            if (waters.Count > 0)
                torrent = new RenderParams(meshes.Stream = DistrictView.MakeMaterial("LabyrinthStream"))
                {
                    shadowCastingMode = ShadowCastingMode.Off, receiveShadows = true, lightProbeUsage = LightProbeUsage.Off
                };
            for (int i = 0; i < mazeWaters.Length; i++) meshes.Own(mazeWaters[i] = WaterMeshes.Upload("Maze flood " + i, waters[i]));
            mazeFlames = new Mesh[(int)GlowKind.Count];
            for (int i = 0; i < mazeFlames.Length; i++) mazeFlames[i] = meshes.Upload("Maze flame " + i, Fittings.Glow((GlowKind)i));
            flameAt = new Vector3[maze.Glows.Count];
            for (int i = 0; i < flameAt.Length; i++) { var at = maze.Glows[i].At; flameAt[i] = new Vector3(at.X, at.Y, at.Z); }
            for (int i = 0; i < MazeLights; i++)
            {
                var light = mazeLights[i] = new GameObject("Maze flame").AddComponent<Light>();
                light.transform.SetParent(parent, false);
                light.type = LightType.Point;
                light.shadows = LightShadows.None;
                light.enabled = false;
            }
        }

        partial void ShowMaze(RunState before, RunState run, float alpha, float time, Vector3 eye, float dt)
        {
            var pieces = maze.Live.Pieces;
            for (int i = 0; i < pieces.Count; i++)
            {
                var piece = pieces[i];
                float x = piece.At.X - eye.x, z = piece.At.Z - eye.z;
                if (x * x + z * z > piece.Range * piece.Range) continue;
                if (!maze.Live.Pose(piece, before, run, alpha, time, out int shape, out N4 pose)) continue;
                if (piece.Kind == PieceKind.Water) Graphics.RenderMesh(torrent, mazeWaters[shape], 0, Convert(pose));
                else Draw(mazeShapes[shape], Convert(pose));
            }

            // Every flame nearby is drawn. The nearest few give light.
            for (int k = 0; k < MazeLights; k++) nearest[k] = -1;
            for (int i = 0; i < flameAt.Length; i++)
            {
                float far = (flameAt[i] - eye).sqrMagnitude;
                if (far > FlameRange * FlameRange || !maze.Glows[i].Burns(run, i)) continue;
                float flicker = 1 + .09f * Mathf.Sin(time * 11 + i * 1.7f) + .06f * Mathf.Sin(time * 19 + i);
                Draw(mazeFlames[(int)maze.Glows[i].Kind], Matrix4x4.TRS(flameAt[i], Turn(i * 1.3f + Mathf.Floor(time * 8) * .9f), new Vector3(1, flicker, 1)));
                for (int k = 0, one = i; k < MazeLights; k++)
                {
                    if (nearest[k] >= 0 && (flameAt[nearest[k]] - eye).sqrMagnitude <= (flameAt[one] - eye).sqrMagnitude) continue;
                    int other = nearest[k];
                    nearest[k] = one;
                    if (other < 0) break;
                    one = other;
                }
            }
            for (int k = 0; k < MazeLights; k++)
            {
                var light = mazeLights[k];
                bool on = nearest[k] >= 0;
                if (light.enabled != on) light.enabled = on;
                if (!on) continue;
                var glow = maze.Glows[nearest[k]];
                var (range, power, r, g, b) = glow.Light;
                light.transform.position = flameAt[nearest[k]] + Vector3.up * .1f;
                light.range = range;
                light.color = new Color(r, g, b);
                // Fades in and out with distance, so none of them pops.
                float near = Mathf.Clamp01(1.4f - (flameAt[nearest[k]] - eye).magnitude / 20);
                light.intensity = power * near * (1 + .1f * Mathf.Sin(time * 11 + nearest[k] * 1.7f));
            }
        }
    }
}

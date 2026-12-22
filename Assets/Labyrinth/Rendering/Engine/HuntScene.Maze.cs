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
        const float FlameRange = 34, CandleRange = 20;
        const int MazeLights = 3;
        MazeDrawing maze;
        Mesh[] mazeShapes, mazeFlames, mazeWaters;
        RenderParams torrent;
        Vector3[] flameAt;
        readonly Light[] mazeLights = new Light[MazeLights];
        readonly int[] nearest = new int[MazeLights];

        IEnumerable<object> BuildMaze(DistrictMeshes meshes, Transform parent)
        {
            foreach (var bed in maze.Beds)
            {
                meshes.PlaceCourt(bed, parent, At(bed.At, bed.Y));
                yield return null;
            }
            var shapes = maze.Live.Shapes;
            mazeShapes = new Mesh[shapes.Count];
            for (int i = 0; i < mazeShapes.Length; i++)
            {
                mazeShapes[i] = meshes.Upload("Maze piece " + i, shapes[i]);
                yield return null;
            }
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
            yield return null;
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
                var kind = maze.Glows[i].Kind;
                bool fire = kind == GlowKind.Fire, candle = kind == GlowKind.Candle;
                Draw(mazeFlames[(int)kind], Matrix4x4.TRS(flameAt[i], Turn(i * 1.3f), new Vector3(1, fire || candle ? 1 : flicker, 1)));
                if (fire) Burn(AirKind.Fire, flameAt[i], .62f, .64f, time + i * 3.7f);
                if (candle && far < CandleRange * CandleRange) Burn(AirKind.Candle, flameAt[i], .09f, .09f, time + i * 3.7f);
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

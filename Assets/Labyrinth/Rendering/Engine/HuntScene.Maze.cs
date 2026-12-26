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
        const float FlameRange = 34, CandleRange = 12;
        const int MazeLights = 3, SoftCandles = 16;
        MazeDrawing maze;
        Mesh[] mazeShapes, mazeFlames, mazeWaters;
        RenderParams torrent;
        Vector3[] flameAt;
        readonly Light[] mazeLights = new Light[MazeLights];
        readonly int[] nearest = new int[MazeLights], soft = new int[SoftCandles];

        IEnumerable<object> BuildMaze(DistrictMeshes meshes, Transform parent)
        {
            foreach (var bed in maze.Beds)
            {
                meshes.PlaceCourt(bed, parent, At(bed.At, bed.Y));
                yield return null;
            }
            maze.LetGo();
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

        partial void ShowMaze(RunState before, RunState run, float alpha, float time, Vector3 eye, float dt, ContactShade contacts)
        {
            var pieces = maze.Live.Pieces;
            for (int i = 0; i < pieces.Count; i++)
            {
                var piece = pieces[i];
                float x = piece.At.X - eye.x, z = piece.At.Z - eye.z;
                if (x * x + z * z > piece.Range * piece.Range) continue;
                if (!maze.Live.Pose(piece, before, run, alpha, time, out int shape, out N4 pose)) continue;
                if (piece.Kind == PieceKind.Pot && plan.Edition >= 3) contacts.Crockery(pose, piece.At.Y);
                if (piece.Kind == PieceKind.Water) Graphics.RenderMesh(torrent, mazeWaters[shape], 0, Convert(pose));
                else if (piece.Kind == PieceKind.Spores)
                {
                    var (age, thick) = maze.Live.Cloud(piece, run, alpha);
                    Stir(AirKind.Pollen, Convert(pose), 1, age, thick);
                }
                else Draw(mazeShapes[shape], Convert(pose));
            }

            // Every flame nearby is drawn. The nearest few give light. Of the
            // candles the nearest burn softly, and the rest are small and solid:
            // a library has a hundred.
            for (int k = 0; k < MazeLights; k++) nearest[k] = -1;
            for (int k = 0; k < SoftCandles; k++) soft[k] = -1;
            void Solid(int i)
            {
                var kind = maze.Glows[i].Kind;
                if (kind == GlowKind.Fire) Draw(mazeFlames[(int)kind], Matrix4x4.TRS(flameAt[i], Turn(i * 1.3f), Vector3.one));
                else Draw(mazeFlames[(int)kind], Matrix4x4.TRS(flameAt[i], Turn(i * 1.3f + Mathf.Floor(time * 8) * .9f), new Vector3(1, 1 + .09f * Mathf.Sin(time * 11 + i * 1.7f) + .06f * Mathf.Sin(time * 19 + i), 1)));
            }
            for (int i = 0; i < flameAt.Length; i++)
            {
                float far = (flameAt[i] - eye).sqrMagnitude;
                if (far > FlameRange * FlameRange || !maze.Glows[i].Burns(run, i)) continue;
                int rest = i;
                if (maze.Glows[i].Kind == GlowKind.Fire) Burn(AirKind.Fire, flameAt[i], .62f, .64f, time + i * 3.7f);
                else if (maze.Glows[i].Kind == GlowKind.Candle && far < CandleRange * CandleRange)
                    for (int k = 0; k < SoftCandles && rest >= 0; k++)
                    {
                        if (soft[k] >= 0 && (flameAt[soft[k]] - eye).sqrMagnitude <= (flameAt[rest] - eye).sqrMagnitude) continue;
                        (soft[k], rest) = (rest, soft[k]);
                    }
                if (rest >= 0) Solid(rest);
                for (int k = 0, one = i; k < MazeLights; k++)
                {
                    if (nearest[k] >= 0 && (flameAt[nearest[k]] - eye).sqrMagnitude <= (flameAt[one] - eye).sqrMagnitude) continue;
                    int other = nearest[k];
                    nearest[k] = one;
                    if (other < 0) break;
                    one = other;
                }
            }
            for (int k = 0; k < SoftCandles && soft[k] >= 0; k++) Burn(AirKind.Candle, flameAt[soft[k]], .09f, .09f, time + soft[k] * 3.7f);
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

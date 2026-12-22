using System.Collections.Generic;
using Labyrinth.Contracts;
using UnityEngine;
using N4 = System.Numerics.Matrix4x4;

namespace Labyrinth.Rendering
{
    // Puzzles in the player: courts, slabs and bars placed once, and whatever
    // the live state moves drawn while somebody is near enough to see it.
    public sealed partial class HuntScene
    {
        const float PuzzleRange = 46;

        PuzzleStage[] courts;
        readonly List<Mesh[]> puzzleShapes = new List<Mesh[]>(); // by piece, then by size
        readonly List<(PuzzleMesh Mesh, int Kind, N4 At)> posed = new List<(PuzzleMesh, int, N4)>();
        Transform[] bars;
        Vector3[] barsUp;
        readonly List<(int Puzzle, Vector3 At, Light Source)> braziers = new List<(int, Vector3, Light)>();

        partial void BuildPuzzles(IIsland island, DistrictMeshes meshes, Transform parent)
        {
            courts = new PuzzleStage[plan.Puzzles.Count];
            for (int i = 0; i < courts.Length; i++)
            {
                var stage = courts[i] = new PuzzleStage(plan, i, island);
                var at = new Vector3(stage.Origin.X, stage.Origin.Y, stage.Origin.Z);
                string name = stage.Puzzle.Kind + " court";
                meshes.Place(meshes.Upload(name, stage.Still), parent, at);
                if (stage.Puzzle.Lamps.Length > 0) meshes.Place(meshes.Upload(name + " milestones", stage.Milestones(island)), parent, at);
                foreach (var (mesh, kind) in stage.Shapes())
                {
                    while (puzzleShapes.Count <= (int)mesh) puzzleShapes.Add(null);
                    var sizes = puzzleShapes[(int)mesh] ??= new Mesh[10];
                    if (sizes[kind] == null) sizes[kind] = meshes.Upload(mesh + " " + kind, Fittings.PuzzlePart(mesh, kind));
                }
            }
            Mesh cold = null;
            for (int i = 0; i < plan.Spots.Count; i++)
            {
                var spot = plan.Spots[i];
                if (spot.Kind == SpotKind.Riddle && spot.Arg == 1)
                    meshes.Place(meshes.Upload("Told on stone", Fittings.Slab(plan.Puzzles[spot.Link], 1)), parent, At(spot.At, spot.Y)).localRotation = Turn(spot.Facing.Yaw);
                if (spot.Kind != SpotKind.Brazier) continue;
                meshes.Place(cold ??= meshes.Upload("Brazier", Fittings.Brazier()), parent, At(spot.At, spot.Y));
                var light = new GameObject("Brazier").AddComponent<Light>();
                light.transform.SetParent(parent, false);
                light.transform.position = At(spot.At, spot.Y + 1.3f);
                light.type = LightType.Point;
                light.shadows = LightShadows.None;
                light.color = new Color(1, .62f, .28f);
                light.range = 11;
                light.enabled = false;
                braziers.Add((spot.Link, At(spot.At, spot.Y + .78f), light));
            }
            bars = new Transform[plan.Bars.Count];
            barsUp = new Vector3[bars.Length];
            for (int i = 0; i < bars.Length; i++)
            {
                var bar = plan.Bars[i];
                barsUp[i] = At(bar.Wall.At, bar.Wall.Y);
                meshes.Place(meshes.Upload("Bar jambs", Fittings.BarFrame(bar.Wall, island, plan.Puzzles[bar.Puzzle])), parent, barsUp[i]);
                bars[i] = meshes.Place(meshes.Upload("Bars", Fittings.Bars(bar.Wall, island)), parent, barsUp[i]);
            }
        }

        bool puzzlesShown;
        partial void ShowPuzzles(RunState before, RunState run, float alpha, float time, Vector3 eye, float dt)
        {
            for (int i = 0; i < bars.Length; i++)
            {
                float sunk = run.Sunk(i);
                bool up = sunk < 1;
                if (bars[i].gameObject.activeSelf != up) bars[i].gameObject.SetActive(up);
                if (up) bars[i].localPosition = barsUp[i] - Vector3.up * (Fittings.BarDrop * Mathf.Lerp(i < before.Puzzles.Length ? before.Sunk(i) : sunk, sunk, alpha));
            }
            float flicker = 1 + .1f * Mathf.Sin(time * 11.3f) + .07f * Mathf.Sin(time * 17.9f + 1);
            foreach (var (puzzle, at, source) in braziers)
            {
                bool lit = run.Puzzles[puzzle].Solved;
                if (source.enabled != lit) source.enabled = lit;
                if (!lit || (at - eye).sqrMagnitude > PropRange * PropRange) continue;
                source.intensity = 3.2f * flicker;
                Draw(flames, Matrix4x4.TRS(at, Quaternion.AngleAxis(Mathf.Floor(time * 9) * 41, Vector3.up), new Vector3(1, flicker, 1)));
            }
            for (int i = 0; i < courts.Length; i++)
            {
                var stage = courts[i];
                var live = run.Puzzles[i];
                if (puzzlesShown) stage.Follow(live, dt); else stage.Settle(live);
                // Milestones reach further than the court they are lit from.
                bool trail = live.Solved && stage.Puzzle.Lamps.Length > 0;
                float x = stage.Origin.X - eye.x, z = stage.Origin.Z - eye.z;
                if (x * x + z * z > PuzzleRange * PuzzleRange && !trail) continue;
                posed.Clear();
                stage.Pose(plan, live, (run.Ticks - 1) % 1000000 + alpha, time, posed);
                foreach (var (mesh, kind, at) in posed)
                {
                    if (trail && (new Vector2(at.M41 - eye.x, at.M43 - eye.z)).sqrMagnitude > PuzzleRange * PuzzleRange) continue;
                    Draw(puzzleShapes[(int)mesh][kind], Convert(at));
                }
            }
            puzzlesShown = true;
        }
    }
}

using System.Collections.Generic;
using Labyrinth.Contracts;
using UnityEngine;
using UnityEngine.Rendering;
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
        readonly List<(int Puzzle, Vector3 At, Light Source, GameObject Cold, GameObject Warm)> braziers = new List<(int, Vector3, Light, GameObject, GameObject)>();
        Mesh kindled;
        // What a solving stirs up: a mesh for each kind, and one lamp for the court nearest by.
        static readonly int burst = Shader.PropertyToID("_Burst");
        readonly Mesh[] airs = new Mesh[(int)AirKind.Count];
        readonly List<(AirKind Kind, N4 At, float Size, float Age, float Strength)> stirred = new List<(AirKind, N4, float, float, float)>();
        readonly List<MaterialPropertyBlock> breaths = new List<MaterialPropertyBlock>();
        RenderParams dust;
        Light won;
        readonly Light[] blazes = new Light[6]; // four lamps and two candles

        IEnumerable<object> BuildPuzzles(IIsland island, DistrictMeshes meshes, Transform parent)
        {
            courts = new PuzzleStage[plan.Puzzles.Count];
            for (int i = 0; i < courts.Length; i++)
            {
                var stage = courts[i] = new PuzzleStage(plan, i, island);
                var at = new Vector3(stage.Origin.X, stage.Origin.Y, stage.Origin.Z);
                string name = stage.Puzzle.Kind + " court";
                meshes.Still(meshes.Place(meshes.Upload(name, stage.Still), parent, at));
                if (stage.Puzzle.Lamps.Length > 0) meshes.Still(meshes.Place(meshes.Upload(name + " milestones", stage.Milestones(island)), parent, at));
                foreach (var (mesh, kind) in stage.Shapes())
                {
                    while (puzzleShapes.Count <= (int)mesh) puzzleShapes.Add(null);
                    var sizes = puzzleShapes[(int)mesh] ??= new Mesh[(int)PuzzleKind.Count];
                    if (sizes[kind] == null) sizes[kind] = meshes.Upload(mesh + " " + kind, Fittings.PuzzlePart(mesh, kind));
                }
                yield return null;
            }
            Mesh cold = null, warm = null;
            for (int i = 0; i < plan.Spots.Count; i++)
            {
                var spot = plan.Spots[i];
                if (spot.Kind == SpotKind.Riddle && spot.Arg == 1)
                    meshes.Still(meshes.Place(meshes.Upload("Told on stone", Fittings.Slab(plan.Puzzles[spot.Link], 1)), parent, At(spot.At, spot.Y))).localRotation = Turn(spot.Facing.Yaw);
                if (spot.Kind != SpotKind.Brazier) continue;
                // Snow lies on it until it burns.
                var before = meshes.Still(meshes.Place(cold ??= meshes.Upload("Brazier", Fittings.Brazier()), parent, At(spot.At, spot.Y))).gameObject;
                var after = meshes.Still(meshes.Place(warm ??= meshes.Upload("Burning brazier", Fittings.Brazier(true)), parent, At(spot.At, spot.Y))).gameObject;
                after.SetActive(false);
                var light = meshes.Lit.Kindle(new GameObject("Brazier").AddComponent<Light>());
                light.transform.SetParent(parent, false);
                light.transform.position = At(spot.At, spot.Y + 1.3f);
                light.type = LightType.Point;
                light.shadows = LightShadows.None;
                light.color = new Color(1, .62f, .28f);
                light.range = 11;
                light.enabled = false;
                braziers.Add((spot.Link, At(spot.At, spot.Y + .78f), light, before, after));
            }
            if (cold) kindled = meshes.Upload("Coals of a brazier", Fittings.BrazierCoals());
            yield return null;
            bars = new Transform[plan.Bars.Count];
            barsUp = new Vector3[bars.Length];
            for (int i = 0; i < bars.Length; i++)
            {
                var bar = plan.Bars[i];
                barsUp[i] = At(bar.Wall.At, bar.Wall.Y);
                meshes.Still(meshes.Place(meshes.Upload("Bar jambs", Fittings.BarFrame(bar.Wall, island, plan.Puzzles[bar.Puzzle])), parent, barsUp[i]));
                bars[i] = meshes.Place(meshes.Upload("Bars", Fittings.Bars(bar.Wall, island)), parent, barsUp[i]);
                yield return null;
            }
        }

        void BuildAir(DistrictMeshes meshes, Transform parent)
        {
            dust = new RenderParams(meshes.Dust = DistrictView.MakeMaterial("LabyrinthDust"))
            {
                shadowCastingMode = ShadowCastingMode.Off, receiveShadows = true, lightProbeUsage = LightProbeUsage.Off
            };
            var layout = new[]
            {
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.UNorm8, 4)
            };
            var corners = new List<MarkCorner>();
            var faces = new List<int>();
            for (int i = 0; i < airs.Length; i++)
            {
                corners.Clear(); faces.Clear();
                PuzzleAir.Write((AirKind)i, corners, faces);
                var mesh = airs[i] = new Mesh { name = "Puzzle " + (AirKind)i };
                mesh.SetVertexBufferParams(corners.Count, layout);
                mesh.SetVertexBufferData(corners, 0, 0, corners.Count);
                mesh.SetIndices(faces, MeshTopology.Triangles, 0, false);
                mesh.bounds = new Bounds(Vector3.up * 1.5f, Vector3.one * 7);
                meshes.Own(mesh);
            }
            won = Glowing("Solved court", meshes, parent);
            for (int i = 0; i < blazes.Length; i++) blazes[i] = Glowing("Court fire", meshes, parent);
        }

        static Light Glowing(string name, DistrictMeshes meshes, Transform parent)
        {
            var light = meshes.Lit.Kindle(new GameObject(name).AddComponent<Light>());
            light.transform.SetParent(parent, false);
            light.type = LightType.Point;
            light.shadows = LightShadows.None;
            light.color = new Color(1, .70f, .38f);
            light.range = 9;
            light.enabled = false;
            return light;
        }

        // A burning lamp lights its place, from as far off as anybody sees by it.
        void Blaze(int nth, in N4 at, float size, Vector3 eye, float flicker)
        {
            if (nth >= blazes.Length) return;
            var light = blazes[nth];
            var place = new Vector3(at.M41, at.M42 + PuzzleAir.Middle * at.M22, at.M43);
            var (range, power) = PuzzleAir.Light(size);
            float near = Mathf.Clamp01((34 - (place - eye).magnitude) / 8);
            if (light.enabled != near > 0) light.enabled = near > 0;
            if (near <= 0) return;
            light.transform.position = place;
            light.range = range;
            light.intensity = power * near * flicker;
        }

        // From here on a fire is so small that a few cards do.
        const float AfarRange = 25;
        Vector3 onlooker;

        // Any fire of the game, "wide" and "tall" times a metre. "Age" is the time, and a little more for each, so that no two burn alike.
        void Burn(AirKind kind, Vector3 at, float wide, float tall, float age) =>
            Stir(kind, Matrix4x4.TRS(at, Quaternion.identity, new Vector3(wide, tall, wide)), wide, age, 1);

        int breath, breathed;
        void Stir(AirKind kind, in Matrix4x4 at, float size, float age, float strength)
        {
            if (breathed != Time.frameCount) { breathed = Time.frameCount; breath = 0; }
            if (kind == AirKind.Fire && ((Vector3)at.GetColumn(3) - onlooker).sqrMagnitude > AfarRange * AfarRange) kind = AirKind.Afar;
            int nth = breath++;
            while (breaths.Count <= nth) breaths.Add(new MaterialPropertyBlock());
            breaths[nth].SetVector(burst, new Vector4(age, strength, size, PuzzleAir.Dye(kind)));
            dust.matProps = breaths[nth];
            Graphics.RenderMesh(dust, airs[(int)kind], 0, at);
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
            int burning = 0;
            float flicker = 1 + .1f * Mathf.Sin(time * 11.3f) + .07f * Mathf.Sin(time * 17.9f + 1);
            foreach (var (puzzle, at, source, unlit, hot) in braziers)
            {
                bool lit = run.Puzzles[puzzle].Solved;
                if (source.enabled != lit) { source.enabled = lit; unlit.SetActive(!lit); hot.SetActive(lit); }
                if (!lit || (at - eye).sqrMagnitude > PropRange * PropRange) continue;
                source.intensity = 3.2f * flicker;
                Draw(kindled, Matrix4x4.Translate(at));
                Burn(AirKind.Fire, at, 1, 1, time + puzzle * 2.3f);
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
                stirred.Clear();
                if (x * x + z * z <= PuzzleRange * PuzzleRange) stage.Airs(plan, live, time, stirred);
                foreach (var (kind, at, size, age, strength) in stirred)
                {
                    Stir(kind, Convert(at), size, age, strength);
                    if (kind == AirKind.Fire) Blaze(burning++, at, size, eye, 1 + .08f * Mathf.Sin(age * 11) + .05f * Mathf.Sin(age * 19));
                }
                foreach (var (mesh, kind, at) in posed)
                {
                    if (trail && (new Vector2(at.M41 - eye.x, at.M43 - eye.z)).sqrMagnitude > PuzzleRange * PuzzleRange) continue;
                    Draw(puzzleShapes[(int)mesh][kind], Convert(at));
                }
            }
            for (int i = burning; i < blazes.Length; i++) if (blazes[i] != null && blazes[i].enabled) blazes[i].enabled = false;
            // Bars grind down into dust of their own.
            for (int i = 0; i < bars.Length; i++)
            {
                float since = courts[plan.Bars[i].Puzzle].Since;
                if (since > 0 && since < PuzzleAir.Lasts && (barsUp[i] - eye).sqrMagnitude < PuzzleRange * PuzzleRange)
                    Stir(AirKind.Roll, Matrix4x4.TRS(barsUp[i], Quaternion.identity, Vector3.one * 1.5f), 1.5f, since, 1);
            }
            // One lamp for all of them: the solved court nearest to whoever looks.
            float near = 20 * 20, warm = 0;
            foreach (var stage in courts)
            {
                if (stage.Since < 0) continue;
                var heart = stage.HeartAt;
                var at = new Vector3(heart.X, heart.Y, heart.Z);
                float far = (at - eye).sqrMagnitude;
                if (far >= near) continue;
                near = far;
                warm = stage.Warmth * Mathf.Clamp01((20 - Mathf.Sqrt(far)) / 6) * (.94f + .06f * flicker);
                won.transform.position = at;
            }
            if (won != null)
            {
                bool lit = warm > .02f;
                if (won.enabled != lit) won.enabled = lit;
                if (lit) won.intensity = warm;
            }
            puzzlesShown = true;
        }
    }
}

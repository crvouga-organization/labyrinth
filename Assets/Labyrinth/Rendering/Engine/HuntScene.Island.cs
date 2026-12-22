using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using UnityEngine;

namespace Labyrinth.Rendering
{
    // The country between the town and the maze. Everything stands where the
    // plan has put it, and changes when the authority says that it has.
    public sealed partial class HuntScene
    {
        // Something that comes or goes with the state of the run.
        struct Change { public GameObject Piece; public Func<RunState, bool> When; public bool Shown; }

        readonly List<Change> changes = new List<Change>();
        List<(Point At, float Y, int Spot)> beacons;
        Transform tollPole;
        float tollLean = 38;
        Mesh noose, billow, songbird;

        IEnumerable<object> BuildIsland(IIsland island, DistrictMeshes meshes, Transform parent)
        {
            var shapes = new Dictionary<string, Mesh>();
            foreach (var piece in IslandPieces.For(plan, island))
            {
                if (!shapes.TryGetValue(piece.Key, out var mesh))
                {
                    yield return null;
                    shapes.Add(piece.Key, mesh = meshes.Upload(piece.Key, piece.Shape()));
                }
                var placed = meshes.Still(meshes.Place(mesh, parent, At(piece.At, piece.Y), !piece.Flat));
                placed.localRotation = Turn(piece.Yaw);
                placed.localScale = new Vector3(piece.Wide, piece.Tall, piece.Wide);
                if (piece.When == null) continue;
                placed.gameObject.SetActive(false);
                changes.Add(new Change { Piece = placed.gameObject, When = piece.When });
            }
            yield return null;
            beacons = IslandPieces.Beacons(plan);
            if (plan.Tolled)
                tollPole = meshes.Place(meshes.Upload("Toll pole", Fittings.TollPole()), parent, At(plan.Gate, island.Sample(plan.Gate).Y) +
                    Turn(plan.GateAhead.Yaw) * new Vector3(-IslandPieces.TollReach, IslandPieces.TollPivot, 0));
            noose = meshes.Upload("Snare", Fittings.Noose());
            billow = meshes.Upload("Smoke", Fittings.Billow(plan.Theme == Theme.Ashen ? 0x6f6d6au : 0x9ba3a2u));
            songbird = meshes.Upload("Songbird", Fittings.Songbird());
        }

        partial void ShowIsland(RunState before, RunState run, float alpha, float time, Vector3 eye, float dt)
        {
            for (int i = 0; i < changes.Count; i++)
            {
                var c = changes[i];
                bool shown = c.When(run);
                if (c.Shown == shown) continue;
                c.Piece.SetActive(shown);
                c.Shown = shown;
                changes[i] = c;
            }
            foreach (var fire in beacons)
                if (run.Has(fire.Spot, RunState.Opened))
                    Draw(flames, Matrix4x4.TRS(At(fire.At, fire.Y), Quaternion.AngleAxis(Mathf.Floor(time * 9) * 41, Vector3.up),
                        new Vector3(1.3f, 1.7f + .15f * Mathf.Sin(time * 11), 1.3f)));
            if (tollPole != null)
            {
                bool open = run.Knows(Mark.TollPaid) || run.Knows(Mark.Truce) || run.Awake;
                tollLean = Mathf.MoveTowards(tollLean, open ? 82 : 38, dt * 40);
                tollPole.localRotation = Turn(plan.GateAhead.Yaw) * Quaternion.AngleAxis(tollLean, Vector3.forward);
            }
            foreach (var snare in run.Snares)
                if (snare.Set) Draw(noose, Matrix4x4.TRS(At(snare.At, snare.Y), Turn(snare.At.X * 3), Vector3.one));
            for (int i = 0; i < run.Clouds.Length; i++)
            {
                var cloud = run.Clouds[i];
                if (cloud.Life <= 0) continue;
                float age = (IslandRules.SmokeLife - cloud.Life + alpha) / Rules.Hz, left = cloud.Life / (float)Rules.Hz;
                float size = Rules.Ease(age * 1.4f) * Rules.Ease(left * .5f);
                for (int k = 0; k < 7; k++)
                {
                    float a = k * 2.4f + time * .1f, r = 2.1f * Mathf.Sqrt(k / 7f), tall = .5f + .35f * (k % 3) + .12f * Mathf.Sin(time * .7f + k);
                    Draw(billow, Matrix4x4.TRS(At(cloud.At, cloud.Y) + new Vector3(Mathf.Sin(a) * r, tall, Mathf.Cos(a) * r) * size,
                        Quaternion.Euler(0, k * 77 + time * 9, 0), Vector3.one * (size * (.8f + .13f * (k % 3)))));
                }
            }
            if (run.Bird > 0)
                Draw(songbird, Matrix4x4.TRS(At(run.BirdAt, run.BirdY) + Vector3.up * (.02f * Mathf.Abs(Mathf.Sin(time * 9))),
                    Quaternion.Euler(-14 * Mathf.Max(0, Mathf.Sin(time * 5)), time * 34, 0), Vector3.one));
        }
    }
}

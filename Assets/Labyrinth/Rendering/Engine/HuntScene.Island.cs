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
        // One thing in two states. Only the shape on show is active.
        struct Change
        {
            public Transform Before, After;
            public Func<RunState, bool> When;
            public bool Known, Is;
        }

        readonly List<Change> changes = new List<Change>();
        readonly List<(Vector3 At, int Spot)> beacons = new List<(Vector3, int)>();
        Transform tollPole;
        float tollLean = 38;
        Mesh noose, billow, songbird;

        partial void BuildIsland(IIsland island, DistrictMeshes meshes, Transform parent)
        {
            var shapes = new Dictionary<(string, int), Mesh>();
            Mesh Shape(string name, int key, Func<Fittings> make)
            {
                if (!shapes.TryGetValue((name, key), out var mesh)) shapes.Add((name, key), mesh = meshes.Upload(name + " " + key, make()));
                return mesh;
            }
            void Two(Transform before, Transform after, Func<RunState, bool> when)
            {
                if (after != null) after.gameObject.SetActive(false);
                changes.Add(new Change { Before = before, After = after, When = when });
            }

            for (int i = 0; i < plan.Spots.Count; i++)
            {
                var spot = plan.Spots[i];
                var root = roots[i];
                int index = i, arg = spot.Arg;
                switch (spot.Kind)
                {
                    case SpotKind.Place:
                        meshes.Place(Shape("Place", arg, () => Fittings.Landmark((PlaceKind)arg)), root, default);
                        break;
                    case SpotKind.Errand:
                        var quest = plan.Jobs[arg].Quest;
                        var ready = (Mark)((int)Mark.Ready0 + arg);
                        Two(meshes.Place(Shape("Errand", (int)quest, () => Fittings.Token(quest, false)), root, default),
                            meshes.Place(Shape("Errand done", (int)quest, () => Fittings.Token(quest, true)), root, default),
                            run => run.Has(index, RunState.Opened) || run.Knows(ready));
                        if (quest is Quest.Lamp or Quest.Watch)
                            for (int k = 0; k < plan.Spots.Count; k++)
                                if (plan.Place(k) == PlaceKind.Beacon) beacons.Add((roots[k].position + Vector3.up * 2.95f, i));
                        break;
                    case SpotKind.Lore:
                        meshes.Place(Shape("Old stone", arg, () => Fittings.Writing(arg)), root, default);
                        break;
                    case SpotKind.Blind:
                        Two(meshes.Place(Shape("Blind", 0, () => Fittings.Blind(false)), root, default),
                            meshes.Place(Shape("Blind", 1, () => Fittings.Blind(true)), root, default), run => run.Has(index, RunState.Opened));
                        break;
                    case SpotKind.Pool:
                        var pool = plan.Pools[arg];
                        meshes.Place(meshes.Upload("Pool", Fittings.Puddle(pool, island, plan.Card.Cold)), parent, At(pool.At, pool.Y), shadows: false);
                        var boards = meshes.Place(Shape("Boards", 0, () => Fittings.Boards(pool.Radius)), parent, At(pool.At, pool.Y + .02f));
                        boards.localRotation = Turn(Along(island, pool.At).Yaw);
                        Two(null, boards, run => (run.Planked & 1 << arg) != 0);
                        break;
                    case SpotKind.Person:
                        var who = (Person)arg;
                        if (who > Person.Keeper) break;
                        meshes.Place(Shape("Dressing", arg % 2, () => Fittings.Dressing(plan.Theme, arg)), root, default);
                        if (who is Person.Healer or Person.Builder)
                            Two(null, meshes.Place(Shape("Shutters", 0, Fittings.Shuttered), root, default), run => !run.Present(index));
                        break;
                }
                if (!plan.Shut(i)) continue;
                var grown = meshes.Place(Shape("Brambles", 0, () => Fittings.Bramble(false)), root, default);
                var stubs = meshes.Place(Shape("Brambles", 1, () => Fittings.Bramble(true)), root, default);
                float wide = spot.Solid + .3f;
                grown.localScale = new Vector3(wide, Mathf.Lerp(1, wide, .5f), wide);
                stubs.localScale = new Vector3(wide, 1, wide);
                Two(grown, stubs, run => run.Has(index, RunState.Cut));
            }

            // The dead walk from somewhere. On a haunted island every grave is
            // open from the start. Elsewhere the last two open in the night.
            for (int i = 0; i < plan.Walkers.Count; i++)
            {
                bool late = plan.Theme != Theme.Haunted;
                if (late && i < plan.Walkers.Count - 2 || plan.Walkers[i].Kind != FoeKind.Acolyte) continue;
                Point road = plan.Walkers[i].At, ahead = Along(island, road);
                Point at = default;
                float best = 1.2f;
                foreach (int side in new[] { 1, -1 })
                {
                    Point p = road + ahead.Right * (4.6f * side);
                    var here = island.Sample(p);
                    bool clear = here.Depth <= 0;
                    foreach (var s in plan.Spots) clear &= s.At.Distance(p) > s.Solid + 1.6f;
                    float step = Mathf.Abs(here.Y - island.Sample(road).Y);
                    if (clear && step < best) { best = step; at = p; }
                }
                if (best == 1.2f) continue;
                var grave = meshes.Place(Shape("Grave", 0, Fittings.Grave), parent, At(at, island.Sample(at).Y));
                grave.localRotation = Turn(ahead.Yaw);
                if (late) Two(null, grave, run => run.Since(Dawn.Graves));
            }

            if (plan.Tolled)
            {
                float y = island.Sample(plan.Gate).Y;
                var turn = Turn(plan.GateAhead.Yaw);
                meshes.Place(Shape("Toll posts", 0, Fittings.TollPosts), parent, At(plan.Gate, y)).localRotation = turn;
                tollPole = meshes.Place(Shape("Toll pole", 0, Fittings.TollPole), parent, At(plan.Gate, y) + turn * new Vector3(-2.15f, 1.2f, 0));
            }
            noose = Shape("Snare", 0, Fittings.Noose);
            billow = Shape("Smoke", 0, () => Fittings.Billow(plan.Theme == Theme.Ashen ? 0x6f6d6au : 0x9ba3a2u));
            songbird = Shape("Songbird", 0, Fittings.Songbird);
        }

        static Point Along(IIsland island, Point at)
        {
            Point way = new Point(0, 1);
            float near = float.MaxValue;
            for (int i = 1; i < island.Road.Count; i++)
            {
                Point leg = island.Road[i] - island.Road[i - 1];
                if (leg.Squared < .01f) continue;
                float t = Rules.Clamp((at - island.Road[i - 1]).Dot(leg) / leg.Squared, 0, 1), off = at.Distance(island.Road[i - 1] + leg * t);
                if (off < near) { near = off; way = leg.Unit; }
            }
            return way;
        }

        partial void ShowIsland(RunState before, RunState run, float alpha, float time, Vector3 eye, float dt)
        {
            for (int i = 0; i < changes.Count; i++)
            {
                var c = changes[i];
                bool now = c.When(run);
                if (c.Known && c.Is == now) continue;
                if (c.Before != null) c.Before.gameObject.SetActive(!now);
                if (c.After != null) c.After.gameObject.SetActive(now);
                c.Known = true;
                c.Is = now;
                changes[i] = c;
            }
            foreach (var fire in beacons)
                if (run.Has(fire.Spot, RunState.Opened))
                    Draw(flames, Matrix4x4.TRS(fire.At, Quaternion.AngleAxis(Mathf.Floor(time * 9) * 41, Vector3.up),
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

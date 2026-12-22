using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using UnityEngine;
using UnityEngine.Rendering;
using N4 = System.Numerics.Matrix4x4;

namespace Labyrinth.Rendering
{
    // Draws one run over the district it takes place in. Fixed furniture is
    // placed once. Whatever moves is drawn from the authority's own state,
    // so nothing here decides or remembers an outcome.
    public sealed partial class HuntScene
    {
        const float FoeRange = 78, PropRange = 120;

        struct Track
        {
            public FoeKind Kind;
            public FoeState State;
            public int Began;
            public float Walked, Pace;
            public Vector3 Last;
            public bool Known;
        }

        struct Flash { public int Kind; public Vector3 At; public double Born; public float Size; }

        readonly RunPlan plan;
        readonly Material material;
        readonly Transform[] roots;
        readonly Transform[] lids, turning, glowing, ropes;
        readonly float[] lidTurn, dial;
        readonly Transform[] teeth, falls;
        readonly Mesh[][] beasts = new Mesh[(int)FoeKind.Count][];
        readonly Mesh[] weapons = new Mesh[(int)Ware.Count + 1], piles = new Mesh[(int)Ware.Count], thrown = new Mesh[5], puffs = new Mesh[5];
        readonly Mesh flames, lamp;
        readonly List<(Light Source, float Power)> fires = new List<(Light, float)>();
        readonly List<Vector3> hearths = new List<Vector3>();
        readonly Light[] lamps = new Light[Rules.Crew];
        readonly Light glow;
        readonly Track[] tracks = new Track[RunState.MostFoes];
        readonly N4[] pose = new N4[FoeMotion.MostParts];
        readonly List<Flash> flashes = new List<Flash>();
        RenderParams solid;

        internal HuntScene(RunPlan plan, IIsland island, DistrictMeshes meshes, Material material, Transform parent, MazeDrawing maze = null)
        {
            this.plan = plan;
            this.maze = maze;
            this.material = material;
            solid = new RenderParams(material)
            {
                shadowCastingMode = ShadowCastingMode.On, receiveShadows = true, lightProbeUsage = LightProbeUsage.Off
            };
            var shapes = new Dictionary<int, Mesh>();
            Mesh Shape(int key, Func<Fittings> make)
            {
                if (!shapes.TryGetValue(key, out var mesh)) shapes.Add(key, mesh = meshes.Upload("Run piece " + key, make()));
                return mesh;
            }
            int count = plan.Spots.Count;
            roots = new Transform[count];
            lids = new Transform[count]; turning = new Transform[count]; glowing = new Transform[count]; ropes = new Transform[count];
            lidTurn = new float[count]; dial = new float[count];
            for (int i = 0; i < count; i++)
            {
                var spot = plan.Spots[i];
                var root = new GameObject(spot.Kind.ToString()).transform;
                root.SetParent(parent, false);
                root.SetPositionAndRotation(At(spot.At, spot.Y), Turn(spot.Facing.Yaw));
                roots[i] = root;
                Transform Put(Mesh mesh, Vector3 at = default) => meshes.Place(mesh, root, at);
                int kind = 1000 + (int)spot.Kind * 40;
                switch (spot.Kind)
                {
                    case SpotKind.Person:
                        var who = (Person)spot.Arg;
                        if (who == Person.Sedge) break;
                        Put(Shape(kind + spot.Arg, () => Fittings.Stall(who).Footed(IslandPieces.Fall(island, spot))));
                        if (who == Person.Smith) Fire(root.TransformPoint(new Vector3(.62f, 1.2f, .4f)), 5, 1.6f);
                        break;
                    case SpotKind.Part: case SpotKind.Riddle: case SpotKind.Brazier: break; // drawn with their puzzle
                    case SpotKind.Chest: case SpotKind.TurnCoffer: case SpotKind.KeyCoffer: case SpotKind.RuneCoffer: case SpotKind.BellCoffer: case SpotKind.Prize:
                        var box = spot.Kind;
                        Put(Shape(kind, () => Fittings.Casket(box, false)));
                        lids[i] = Put(Shape(kind + 1, () => Fittings.Casket(box, true)), new Vector3(0, Fittings.CasketRim, Fittings.CasketBack));
                        break;
                    case SpotKind.Rune:
                        Put(Shape(kind, Fittings.PillarFoot));
                        turning[i] = Put(Shape(kind + 1, Fittings.Pillar));
                        break;
                    case SpotKind.Bell:
                        int size = spot.Arg;
                        turning[i] = Put(Shape(kind + size, () => Fittings.Bell(size, false)));
                        glowing[i] = Put(Shape(kind + 10 + size, () => Fittings.Bell(size, true)));
                        glowing[i].gameObject.SetActive(false);
                        break;
                    case SpotKind.Chime: Put(Shape(kind, Fittings.Chime)); break;
                    case SpotKind.Hearth:
                        Put(Shape(kind, () => Fittings.Prop(SpotKind.Hearth, 0, plan)));
                        hearths.Add(root.position + Vector3.up * .06f);
                        Fire(root.position + Vector3.up * .8f, 11, 3.4f);
                        break;
                    case SpotKind.Hold:
                        Put(Shape(kind, () => Fittings.Prop(SpotKind.Hold, 0, plan)));
                        ropes[i] = Put(Shape(kind + 1, Fittings.HungRope));
                        ropes[i].gameObject.SetActive(false);
                        break;
                    case SpotKind.Place: case SpotKind.Errand: case SpotKind.Lore: case SpotKind.Pool: case SpotKind.Blind: break; // BuildIsland
                    default:
                        int arg = spot.Kind is SpotKind.Mural or SpotKind.Fallen ? spot.Arg : 0;
                        var prop = spot.Kind;
                        Put(Shape(kind + arg, () => Fittings.Prop(prop, arg, plan)));
                        break;
                }
            }

            void Fire(Vector3 at, float range, float power)
            {
                var light = new GameObject("Fire").AddComponent<Light>();
                light.transform.SetParent(parent, false);
                light.transform.position = at;
                light.type = LightType.Point;
                light.shadows = LightShadows.None;
                light.color = new Color(1, .62f, .28f);
                light.range = range;
                fires.Add((light, power));
            }

            teeth = new Transform[plan.Spikes.Count];
            for (int i = 0; i < teeth.Length; i++)
            {
                var lane = plan.Spikes[i];
                var turn = Turn(lane.Across.Yaw - Mathf.PI / 2);
                meshes.Place(Shape(1, Fittings.SpikePlate), parent, At(lane.At, lane.Y)).localRotation = turn;
                teeth[i] = meshes.Place(Shape(2, Fittings.SpikeTeeth), parent, At(lane.At, lane.Y));
                teeth[i].localRotation = turn;
            }
            falls = new Transform[plan.Falls.Count];
            for (int i = 0; i < falls.Length; i++)
            {
                var wall = plan.Falls[i];
                ulong seed = plan.Seed + (ulong)i;
                falls[i] = meshes.Place(Shape(3 + i, () => Fittings.Rubble(seed)), parent, At(wall.At, wall.Y));
                falls[i].localRotation = Turn(wall.Normal.Yaw);
                falls[i].gameObject.SetActive(false);
            }
            for (int i = 0; i < plan.Trails.Count; i++) Trail(plan.Trails[i], island, meshes, parent);
            var spire = plan.Maze.Spire;
            if (spire != null) meshes.Place(meshes.Upload("Spire", Fittings.Spire(spire, island.Seed)), parent, At(spire.At, spire.Floor));
            // The stone behind them already throws the shadow.
            foreach (var bed in Fittings.Hedges(plan, island))
            {
                meshes.Place(meshes.Upload("Hedge", bed.Core), parent, At(bed.At, bed.Y), shadows: false);
                meshes.Place(meshes.Upload("Hedge leaves", bed.Leaves, leaves: true), parent, At(bed.At, bed.Y), shadows: false);
            }

            for (int i = 0; i < beasts.Length; i++)
            {
                var parts = Fittings.Beast((FoeKind)i);
                beasts[i] = new Mesh[parts.Length];
                for (int k = 0; k < parts.Length; k++) beasts[i][k] = meshes.Upload(((FoeKind)i).ToString() + " " + k, parts[k]);
            }
            for (int i = 1; i < (int)Ware.Count; i++) { var ware = (Ware)i; if (Wares.IsWeapon(ware)) weapons[i] = Shape(100 + i, () => Fittings.Weapon(ware)); }
            weapons[(int)Ware.Count] = Shape(100 + (int)Ware.Count, () => Fittings.Weapon(Ware.Count));
            for (int i = 1; i < piles.Length; i++) { var ware = (Ware)i; piles[i] = Shape(200 + i, () => Fittings.Pile(ware)); }
            for (int i = 1; i < thrown.Length; i++) { int kind = i; thrown[i] = Shape(300 + i, () => Fittings.Thrown(kind)); puffs[i] = Shape(310 + i, () => Fittings.Puff(kind)); }
            flames = Shape(320, Fittings.Flames);
            lamp = Shape(321, Fittings.HandLamp);

            Light Point(string name, Color color)
            {
                var light = new GameObject(name).AddComponent<Light>();
                light.transform.SetParent(parent, false);
                light.type = LightType.Point;
                light.shadows = LightShadows.None;
                light.color = color;
                light.enabled = false;
                return light;
            }
            for (int i = 0; i < lamps.Length; i++) lamps[i] = Point("Crew lantern", new Color(1, .72f, .38f));
            glow = Point("Burning Tideglass", new Color(1, .8f, .42f));
            if (plan.Edition < 2) return;
            BuildMaze(island, meshes, parent);
            BuildPuzzles(island, meshes, parent);
            BuildIsland(island, meshes, parent);
        }

        // What the second edition adds. Each part draws itself in its own file.
        partial void BuildMaze(IIsland island, DistrictMeshes meshes, Transform parent);
        partial void BuildPuzzles(IIsland island, DistrictMeshes meshes, Transform parent);
        partial void BuildIsland(IIsland island, DistrictMeshes meshes, Transform parent);
        partial void ShowMaze(RunState before, RunState run, float alpha, float time, Vector3 eye, float dt);
        partial void ShowPuzzles(RunState before, RunState run, float alpha, float time, Vector3 eye, float dt);
        partial void ShowIsland(RunState before, RunState run, float alpha, float time, Vector3 eye, float dt);

        static Vector3 At(Point at, float y) => new Vector3(at.X, y, at.Z);
        static Quaternion Turn(float radians) => Quaternion.AngleAxis(radians * Mathf.Rad2Deg, Vector3.up);

        // A stake at the roadside and stones to follow. One mesh for each way.
        static void Trail(Point[] way, IIsland island, DistrictMeshes meshes, Transform parent)
        {
            if (way == null || way.Length < 2) return;
            var f = new Fittings();
            Point start = way[0];
            float ground = island.Sample(start).Y;
            Point ahead = (way[1] - way[0]).Unit;
            Point stake = start + ahead * 1.2f + ahead.Right * .9f;
            f.Lay(Fittings.Stake(), stake - start, island.Sample(stake).Y - ground, ahead.Yaw);
            float left = 1.6f;
            int n = 0;
            for (int i = 1; i < way.Length; i++)
            {
                Point step = way[i] - way[i - 1];
                float length = step.Length;
                while (left < length)
                {
                    Point at = way[i - 1] + step * (left / length) + step.Unit.Right * (n % 2 == 0 ? .17f : -.17f);
                    if (island.Sample(at).Depth < .1f)
                        f.Lay(Fittings.Flagstone(n % 3), at - start, island.Sample(at).Y - ground, n * 1.7f);
                    n++;
                    left += 1.15f + .5f * Rules.Unit(island.Seed, (ulong)n);
                }
                left -= length;
            }
            meshes.Place(meshes.Upload("Trail", f), parent, At(start, ground), shadows: false);
        }

        public Mesh Weapon(Ware ware) => weapons[(int)ware];
        public Mesh Ember => thrown[1];

        public void Show(RunState before, RunState run, float alpha, double seconds, Vector3 eye)
        {
            float dt = Time.deltaTime, time = (float)(seconds % 4096);
            for (int i = 0; i < roots.Length; i++)
            {
                var spot = plan.Spots[i];
                if (lids[i] != null)
                {
                    float open = run.Has(i, RunState.Opened) ? 1 : 0;
                    if (lidTurn[i] != open)
                    {
                        lidTurn[i] = Mathf.MoveTowards(lidTurn[i], open, dt * 1.8f);
                        lids[i].localRotation = Quaternion.AngleAxis(-108 * Rules.Ease(lidTurn[i]), Vector3.right);
                    }
                }
                else if (spot.Kind == SpotKind.Rune)
                {
                    float want = -90 * run.Dials[spot.Arg];
                    dial[i] = Mathf.MoveTowardsAngle(dial[i], want, dt * 190);
                    turning[i].localRotation = Quaternion.AngleAxis(dial[i], Vector3.up);
                }
                else if (spot.Kind == SpotKind.Bell)
                {
                    bool lit = run.BellLit == spot.Arg;
                    if (glowing[i].gameObject.activeSelf != lit)
                    {
                        glowing[i].gameObject.SetActive(lit);
                        turning[i].gameObject.SetActive(!lit);
                    }
                }
                else if (ropes[i] != null)
                {
                    bool hung = run.Has(i, RunState.Opened);
                    if (ropes[i].gameObject.activeSelf != hung) ropes[i].gameObject.SetActive(hung);
                }
                else if (spot.Kind == SpotKind.Herb)
                {
                    bool left = !spot.A.Empty && !run.Has(i, 1);
                    if (roots[i].gameObject.activeSelf != left) roots[i].gameObject.SetActive(left);
                }
            }

            for (int i = 0; i < teeth.Length; i++)
            {
                // Quick up, slow down. A few millimetres show at the warning click.
                float beat = plan.Spikes[i].Beat((ulong)run.Ticks) - 1 + alpha;
                const float rise = Spikes.Period - Spikes.Up;
                float up = beat >= rise ? Mathf.Clamp01((beat - rise + 1) * .5f) : beat < 6 ? 1 - beat / 6f :
                    beat >= rise - Spikes.Warn ? .1f + .02f * Mathf.Sin(beat * 2.2f) : 0;
                teeth[i].localPosition = At(plan.Spikes[i].At, plan.Spikes[i].Y + .92f * up);
            }
            for (int i = 0; i < falls.Length; i++)
            {
                bool down = run.AwakeTicks > 0;
                if (falls[i].gameObject.activeSelf != down) falls[i].gameObject.SetActive(down);
                if (!down) continue;
                float t = Mathf.Clamp01((run.AwakeTicks - 1 + alpha) / 45f);
                falls[i].localPosition = At(plan.Falls[i].At, plan.Falls[i].Y - 4.4f * (1 - t * t));
            }
            float flicker = 1 + .1f * Mathf.Sin(time * 11.3f) + .07f * Mathf.Sin(time * 17.9f + 1);
            for (int i = 0; i < fires.Count; i++) fires[i].Source.intensity = fires[i].Power * flicker;
            foreach (var at in hearths)
                if ((at - eye).sqrMagnitude < PropRange * PropRange)
                    Draw(flames, Matrix4x4.TRS(at, Quaternion.AngleAxis(Mathf.Floor(time * 9) * 41, Vector3.up), new Vector3(1, flicker, 1)));

            for (int i = 0; i < run.Piles.Count; i++)
            {
                var pile = run.Piles[i];
                Draw(piles[(int)pile.Ware], Matrix4x4.TRS(At(pile.At, pile.Y), Turn(pile.At.X * 3), Vector3.one));
            }
            for (int i = 0; i < run.Missiles.Length; i++)
            {
                var m = run.Missiles[i];
                if (m.Kind == 0) continue;
                var from = before.Missiles[i];
                Vector3 at = At(m.At, m.Y);
                if (from.Kind == m.Kind && from.At.Distance(m.At) < 2) at = Vector3.Lerp(At(from.At, from.Y), at, alpha);
                Draw(thrown[m.Kind], Matrix4x4.TRS(at, Turn(m.Velocity.Yaw) * Quaternion.AngleAxis(m.Kind == 1 ? 0 : time * 500, Vector3.right), Vector3.one));
            }
            for (int i = 1; i < run.FoeCount; i++)
                Show(i, i < before.FoeCount ? before.Foes[i] : run.Foes[i], run.Foes[i], alpha, time, eye, dt);

            for (int i = flashes.Count - 1; i >= 0; i--)
            {
                var flash = flashes[i];
                float age = (float)(seconds - flash.Born) / .45f;
                if (age < 0 || age >= 1) { flashes.RemoveAt(i); continue; }
                float wide = flash.Size * Rules.Ease(age * 2.4f), thin = 1 - age * age;
                Draw(puffs[flash.Kind], Matrix4x4.TRS(flash.At, Turn(i), new Vector3(wide, wide * thin, wide)));
            }
            if (plan.Edition < 2) return;
            ShowMaze(before, run, alpha, time, eye, dt);
            ShowPuzzles(before, run, alpha, time, eye, dt);
            ShowIsland(before, run, alpha, time, eye, dt);
        }

        void Show(int index, in Foe before, in Foe foe, float alpha, float time, Vector3 eye, float dt)
        {
            ref Track track = ref tracks[index];
            if (foe.Kind != track.Kind || !track.Known) track = new Track { Kind = foe.Kind, State = foe.State, Began = foe.Timer, Known = true, Last = At(foe.At, foe.Y) };
            if (foe.State != track.State) { track.State = foe.State; track.Began = foe.Timer + 1; }
            bool steady = before.Kind == foe.Kind && before.At.Distance(foe.At) < 2;
            Vector3 at = steady ? Vector3.Lerp(At(before.At, before.Y), At(foe.At, foe.Y), alpha) : At(foe.At, foe.Y);
            float moved = (at - track.Last).magnitude;
            track.Last = at;
            if (moved < 2 && dt > 0)
            {
                track.Walked = (track.Walked + moved) % 1000;
                track.Pace += (moved / dt - track.Pace) * (1 - Mathf.Exp(-12 * dt));
            }
            var parts = beasts[(int)foe.Kind];
            if (parts.Length == 0 || (at - eye).sqrMagnitude > FoeRange * FoeRange || !foe.Alive && foe.Timer >= FoeMotion.Remains) return;
            var card = Foes.Card(foe.Kind);
            int span = foe.Kind == FoeKind.Warden ? track.Began : foe.State switch
            {
                FoeState.Windup => card.Windup, FoeState.Strike => card.Strike, FoeState.Recover => card.Recover, _ => track.Began
            };
            float progress = !foe.Alive ? (foe.Timer + alpha) / FoeMotion.Remains :
                foe.Timer < 0 ? 1 : 1 - (foe.Timer + 1 - alpha) / Mathf.Max(1, span);
            FoeMotion.Pose(foe.Kind, foe.State, progress, track.Walked, track.Pace, time, pose);
            float yaw = steady ? Mathf.LerpAngle(before.Yaw * Mathf.Rad2Deg, foe.Yaw * Mathf.Rad2Deg, alpha) : foe.Yaw * Mathf.Rad2Deg;
            var root = Matrix4x4.TRS(at, Quaternion.AngleAxis(yaw, Vector3.up), Vector3.one);
            for (int i = 0; i < parts.Length; i++) Draw(parts[i], root * Convert(pose[i]));
        }

        // Row vectors there, column vectors here.
        internal static Matrix4x4 Convert(in N4 m) => new Matrix4x4(
            new Vector4(m.M11, m.M12, m.M13, m.M14), new Vector4(m.M21, m.M22, m.M23, m.M24),
            new Vector4(m.M31, m.M32, m.M33, m.M34), new Vector4(m.M41, m.M42, m.M43, m.M44));

        void Draw(Mesh mesh, Matrix4x4 place) => Graphics.RenderMesh(solid, mesh, 0, place);

        public void Burst(int kind, Point at, float y, double seconds, float size)
        {
            if (flashes.Count < 16) flashes.Add(new Flash { Kind = kind, At = At(at, y), Born = seconds, Size = size });
        }

        // Light belongs to whoever holds the lantern. It swings a little.
        public void Lantern(int seat, bool lit, Point at, float y, float yaw, double seconds, bool own)
        {
            var light = lamps[seat];
            if (light.enabled != lit) light.enabled = lit;
            if (!lit) return;
            var hand = At(at + Point.Forward(yaw) * .32f + Point.Forward(yaw).Right * -.3f, y + 1.12f);
            light.transform.position = hand + Vector3.up * .25f;
            light.range = 15;
            light.intensity = 4.6f * (1 + .04f * Mathf.Sin((float)(seconds % 512) * 9));
            if (!own) Draw(lamp, Matrix4x4.TRS(hand, Turn(yaw), Vector3.one));
        }

        public void Shine(bool on, Point at, float y)
        {
            if (glow.enabled != on) glow.enabled = on;
            if (!on) return;
            glow.transform.position = At(at, y + .4f);
            glow.range = 20;
            glow.intensity = 6;
        }
    }
}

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
        const float PropRange = 120;

        struct Flash { public int Kind; public Vector3 At; public double Born; public float Size; }

        readonly RunPlan plan;
        readonly Material material;
        readonly Transform[] roots;
        readonly Transform[] lids, turning, glowing, ropes;
        readonly float[] lidTurn, dial;
        readonly Transform[] teeth, falls;
        readonly Mesh[] weapons = new Mesh[(int)Ware.Count + 1], piles = new Mesh[(int)Ware.Count], thrown = new Mesh[5];
        Mesh lamp;
        readonly List<(Light Source, float Power)> fires = new List<(Light, float)>();
        readonly List<(int Spot, Vector3 At, Light Source)> hearths = new List<(int, Vector3, Light)>();
        Mesh coals;
        readonly Light[] lamps = new Light[Rules.Crew];
        Light glow;
        readonly List<Flash> flashes = new List<Flash>();
        RenderParams solid;

        // Whole once Steps are done.
        internal HuntScene(RunPlan plan, Material material)
        {
            this.plan = plan;
            this.material = material;
            solid = new RenderParams(material)
            {
                shadowCastingMode = ShadowCastingMode.On, receiveShadows = true, lightProbeUsage = LightProbeUsage.Off
            };
            int count = plan.Spots.Count;
            roots = new Transform[count];
            lids = new Transform[count]; turning = new Transform[count]; glowing = new Transform[count]; ropes = new Transform[count];
            lidTurn = new float[count]; dial = new float[count];
            teeth = new Transform[plan.Spikes.Count];
            falls = new Transform[plan.Falls.Count];
        }

        internal IEnumerable<object> Steps(IIsland island, DistrictMeshes meshes, Transform parent, MazeDrawing drawing = null)
        {
            var shapes = new Dictionary<int, Mesh>();
            Mesh Shape(int key, Func<Fittings> make)
            {
                if (!shapes.TryGetValue(key, out var mesh)) shapes.Add(key, mesh = meshes.Upload("Run piece " + key, make()));
                return mesh;
            }
            for (int i = 0; i < roots.Length; i++)
            {
                if (i % 8 == 7) yield return "furniture";
                var spot = plan.Spots[i];
                var root = new GameObject(spot.Kind.ToString()).transform;
                root.SetParent(parent, false);
                root.SetPositionAndRotation(At(spot.At, spot.Y), Turn(spot.Facing.Yaw));
                roots[i] = root;
                if (Fittings.Elsewhere(spot.Kind)) continue;
                Transform Put(Mesh mesh, Vector3 at = default) => meshes.Still(meshes.Place(mesh, root, at), true);
                int kind = 1000 + (int)spot.Kind * 40;
                switch (spot.Kind)
                {
                    case SpotKind.Person:
                        var who = (Person)spot.Arg;
                        if (who == Person.Sedge || spot.InShop) break;
                        if (plan.Keeper(spot) is Peddler cart)
                        {
                            var pitch = Fittings.TradeCart(cart).Footed(IslandPieces.Fall(island, spot));
                            Put(Shape(kind + spot.Arg, () => pitch));
                            meshes.PlaceLight(pitch.WorkLight(), root, default);
                        }
                        else Put(Shape(kind + spot.Arg, () => Fittings.Stall(who).Footed(IslandPieces.Fall(island, spot))));
                        if (who == Person.Smith) Fire(root.TransformPoint(new Vector3(.62f, 1.2f, .4f)), 5, 1.6f);
                        break;
                    case SpotKind.Chest: case SpotKind.TurnCoffer: case SpotKind.KeyCoffer: case SpotKind.RuneCoffer: case SpotKind.BellCoffer: case SpotKind.Prize:
                        var box = spot.Kind;
                        Put(Shape(kind, () => Fittings.Casket(box, false)));
                        lids[i] = Put(Shape(kind + 1, () => Fittings.Casket(box, true)), new Vector3(0, Fittings.CasketRim, Fittings.CasketBack));
                        break;
                    case SpotKind.Wreck when plan.Edition >= 3:
                        var grade = Fittings.WreckTilt(plan, (Wreckage)spot.Arg);
                        root.localRotation *= Quaternion.Euler(grade.X * Mathf.Rad2Deg, 0, grade.Z * Mathf.Rad2Deg);
                        Put(Shape(kind + spot.Arg, () => Fittings.Prop(spot.Kind, spot.Arg, plan)));
                        var hinge = Fittings.WreckHinge((Wreckage)spot.Arg);
                        lids[i] = Put(Shape(kind + 4, Fittings.WreckCover),
                                      new Vector3(hinge.X, hinge.Y, hinge.Z));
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
                    case SpotKind.Hut when plan.Hut != null:
                        var room = Fittings.Prop(spot.Kind, 0, plan);
                        Put(Shape(kind, () => room));
                        meshes.PlaceLight(room.WorkLight(), root, default);
                        break;
                    case SpotKind.Hearth:
                        var stand = plan.SupportAt(spot);
                        if (stand.Lift > 0) Put(meshes.Upload("Hearth stand", Fittings.FireStand(stand)));
                        else Put(Shape(kind, () => Fittings.Prop(SpotKind.Hearth, 0, plan)));
                        coals = Shape(kind + 1, Fittings.CampCoals);
                        var bed = root.position + Vector3.up * stand.Lift;
                        hearths.Add((i, bed, Fire(bed + Vector3.up * .8f, 11, 3.4f)));
                        break;
                    case SpotKind.Hold:
                        Put(Shape(kind, () => Fittings.Prop(SpotKind.Hold, 0, plan)));
                        ropes[i] = Put(Shape(kind + 1, Fittings.HungRope));
                        ropes[i].gameObject.SetActive(false);
                        break;
                    default:
                        int arg = spot.Kind is SpotKind.Mural or SpotKind.Fallen ? spot.Arg : 0;
                        var prop = spot.Kind;
                        Put(Shape(kind + arg, () => Fittings.Prop(prop, arg, plan)));
                        break;
                }
            }

            Light Fire(Vector3 at, float range, float power)
            {
                var light = new GameObject("Fire").AddComponent<Light>();
                light.transform.SetParent(parent, false);
                light.transform.position = at;
                light.type = LightType.Point;
                light.shadows = LightShadows.None;
                light.color = new Color(1, .62f, .28f);
                light.range = range;
                fires.Add((light, power));
                return light;
            }

            yield return "furniture";
            for (int i = 0; i < teeth.Length; i++)
            {
                var lane = plan.Spikes[i];
                var turn = Turn(lane.Across.Yaw - Mathf.PI / 2);
                meshes.Still(meshes.Place(Shape(1, Fittings.SpikePlate), parent, At(lane.At, lane.Y))).localRotation = turn;
                teeth[i] = meshes.Place(Shape(2, Fittings.SpikeTeeth), parent, At(lane.At, lane.Y));
                teeth[i].localRotation = turn;
            }
            yield return "traps";
            for (int i = 0; i < falls.Length; i++)
            {
                var wall = plan.Falls[i];
                ulong seed = plan.Seed + (ulong)i;
                falls[i] = meshes.Place(Shape(3 + i, () => Fittings.Rubble(seed)), parent, At(wall.At, wall.Y));
                falls[i].localRotation = Turn(wall.Normal.Yaw);
                falls[i].gameObject.SetActive(false);
            }
            for (int i = 0; i < plan.Trails.Count; i++)
            {
                // A fall or a stranding leaves its own traces.
                if (i == plan.SalvageTrail) continue;
                yield return "trails";
                Trail(plan.Trails[i], island, meshes, parent);
            }
            maze = (drawing ?? new MazeDrawing(plan, island)).Finish();
            foreach (var bed in maze.Beds)
            {
                yield return "hedges";
                meshes.Place(bed, parent, At(bed.At, bed.Y));
            }
            meshes.Watch(maze.Sight);
            yield return "hedges";

            for (int i = 1; i < (int)Ware.Count; i++) { var ware = (Ware)i; if (Wares.IsWeapon(ware)) weapons[i] = Shape(100 + i, () => Fittings.Weapon(ware)); }
            weapons[(int)Ware.Count] = Shape(100 + (int)Ware.Count, () => Fittings.Weapon(Ware.Count));
            for (int i = 1; i < piles.Length; i++) { var ware = (Ware)i; piles[i] = Shape(200 + i, () => Fittings.Pile(ware)); }
            for (int i = 1; i < thrown.Length; i++) { int kind = i; thrown[i] = Shape(300 + i, () => Fittings.Thrown(kind)); }
            lamp = Shape(321, Fittings.HandLamp);
            yield return "wares";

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
            foreach (object _ in BuildFoes(island, meshes, parent)) yield return "foes";
            BuildAir(meshes, parent); // hearths and blows are older than the puzzles
            if (plan.Edition < 2) yield break;
            foreach (object _ in BuildMaze(meshes, parent)) yield return "maze";
            foreach (object _ in BuildPuzzles(island, meshes, parent)) yield return "puzzles";
            foreach (object _ in BuildIsland(island, meshes, parent)) yield return "island pieces";
        }

        // What the second edition adds. Each part draws itself in its own file.
        partial void ShowMaze(RunState before, RunState run, float alpha, float time, Vector3 eye, float dt, ContactShade contacts);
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
            meshes.Still(meshes.Place(meshes.Upload("Trail", f), parent, At(start, ground), shadows: false));
        }

        public Mesh Weapon(Ware ware) => weapons[(int)ware];
        public Mesh Ember => thrown[1];

        public void Show(RunState before, RunState run, float alpha, double seconds, Vector3 eye, ContactShade contacts,
                         in Harbor harbor, int phase, in BoatPose launch, in Ride ride)
        {
            float dt = Time.deltaTime, time = (float)(seconds % 4096);
            onlooker = eye;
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
            foreach (var (spot, at, source) in hearths)
            {
                // One that is out heals nobody, and has to look it.
                bool burns = run.Burning(spot);
                if (source.enabled != burns) source.enabled = burns;
                if (!burns || (at - eye).sqrMagnitude >= PropRange * PropRange) continue;
                Draw(coals, Matrix4x4.Translate(at));
                Burn(AirKind.Fire, at + Vector3.up * .10f, .75f, .95f, time + at.x);
            }

            if (run.Piles.Count > 0)
            {
                var current = harbor.Passage(phase);
                for (int i = 0; i < run.Piles.Count; i++)
                {
                    var pile = run.Piles[i];
                    Draw(piles[(int)pile.Ware], Convert(IslandPieces.LooseGear(pile, harbor, current, launch, ride)));
                }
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
            ShowFoes(before, run, alpha, time, eye, dt, contacts);

            for (int i = flashes.Count - 1; i >= 0; i--)
            {
                var flash = flashes[i];
                float since = (float)(seconds - flash.Born);
                var (air, size, tall, strength) = PuzzleAir.Burst(flash.Kind, flash.Size, since);
                if (since < 0 || strength <= 0) { flashes.RemoveAt(i); continue; }
                Stir(air, Matrix4x4.TRS(flash.At, Turn(flash.At.x * 7), new Vector3(size, size * tall, size)), size, since, strength);
            }
            if (plan.Edition < 2) return;
            ShowMaze(before, run, alpha, time, eye, dt, contacts);
            ShowPuzzles(before, run, alpha, time, eye, dt);
            ShowIsland(before, run, alpha, time, eye, dt);
        }

        public void Bundle(Ware ware, in N4 pose) => Draw(piles[(int)ware], Convert(pose));

        // Row vectors there, column vectors here.
        public static Matrix4x4 Convert(in N4 m) => new Matrix4x4(
            new Vector4(m.M11, m.M12, m.M13, m.M14), new Vector4(m.M21, m.M22, m.M23, m.M24),
            new Vector4(m.M31, m.M32, m.M33, m.M34), new Vector4(m.M41, m.M42, m.M43, m.M44));

        void Draw(Mesh mesh, Matrix4x4 place) => Graphics.RenderMesh(solid, mesh, 0, place);

        public void Burst(int kind, Point at, float y, double seconds, float size)
        {
            if (flashes.Count < 16) flashes.Add(new Flash { Kind = kind, At = At(at, y), Born = seconds, Size = size });
        }

        // Light belongs to whoever carries the lantern, and burns where it
        // hangs. `place` puts the top of its ring in the hand.
        public void Lantern(int seat, bool lit, Point at, float y, in N4 place, double seconds)
        {
            var light = lamps[seat];
            heads[seat] = seconds > 0 ? At(at, y + 1.6f) : (Vector3?)null; // for whoever is watching them
            if (light.enabled != lit) light.enabled = lit;
            if (!lit) return;
            var flame = Fittings.Flames(place, at, y);
            light.transform.position = new Vector3(flame.X, flame.Y, flame.Z);
            light.range = 15;
            light.intensity = 4.6f * (1 + .04f * Mathf.Sin((float)(seconds % 512) * 9));
            Draw(lamp, Convert(place));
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

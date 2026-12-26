using System;
using System.Linq;
using System.Numerics;
using Labyrinth.Checks.Journey;
using Labyrinth.Contracts;
using Labyrinth.Motion;
using Labyrinth.Player;
using Labyrinth.Rendering;
using Labyrinth.Session;
using Labyrinth.Simulation;
using Labyrinth.World;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckStoreRoutes(Chart chart)
        {
            var island = chart.First;
            var plan = RunPlan.For(island);
            Require(RunPlan.For(island, 0, 2).Supply == null, "The old expedition acquired a new rival");
            if (plan.Supply is not Scavenger road) return;
            var at = road.Turns[0];
            var hearth = plan.Spots[road.Fire];
            Require(at.Back < 0 && at.At.Distance(hearth.At) < 2.5f && at.At.Distance(hearth.At) >= hearth.Solid + Scavenger.Radius &&
                    hearth.Kind == SpotKind.Hearth && road.Turns.Count <= 256, "Provisioner has no clear change of watch");
            for (int i = 1; i < road.Turns.Count; ++i)
                Require(road.Turns[i].Back >= 0 && road.Turns[i].Back < i, "Field track has no way home");
            foreach (var path in road.Paths)
            {
                var spot = plan.Spots[path.Index];
                int k = path.First;
                Require(road.Turns[k].Back == path.Turn, $"Spur near {spot.At} skips a bend");
                while (road.Turns[k].Next >= 0) k = road.Turns[k].Next;
                var end = road.Turns[k];
                var table = new Fittings().Provisions(spot);
                Require(end.Store == path.Index && end.At.Distance(Scavenger.Stand(spot)) < .021f &&
                    end.At.Distance(spot.At) >= spot.Solid + Scavenger.Radius &&
                    table.Vertices.All(v => v.Position.X * v.Position.X + v.Position.Z * v.Position.Z <= spot.Solid * spot.Solid) &&
                    table.Vertices.Any(v => MathF.Abs(v.Position.Y - Scavenger.TableY) < .001f), $"No table support at {spot.At}");
            }
        }

        // This is the whole trip from the camp. Empty trips, obstructions and
        // long walks are results too. A store is never selected by this fixture.
        static void CheckStores(Chart chart)
        {
            CheckStoreRoutes(chart);
            var island = chart.First;
            var contacts = new SurveyContacts();
            using var game = new Expedition(island, chart.Second, contacts, new VillageLife(), hunt: true);
            game.Join(0);
            var plan = game.HuntPlan;
            CheckGuardSight(game, island, contacts);
            int index = Array.FindIndex(game.Hunt.Foes, x => Scavenger.Is(x));
            if (index < 0)
            {
                Console.WriteLine($"Stores {island.Seed} no occupied field camp");
                return;
            }
            var way = plan.Supply;
            var cast = new HuntCast(plan, People);
            while (cast.Step()) { }
            var motion = new BodyMotion(cast.Rivals[index % 2]);
            var input = new Command[1];
            void Tick(Expedition g, Verb action = Verb.None, Point walk = default)
            {
                var p = g[0];
                input[0] = new Command(p.Ack + 1, walk, p.Yaw, -.24f, action, p.Selected);
                g.Step(input);
            }
            Expedition Reload(byte[] bytes) => Expedition.Restore(bytes, island, chart.Second, new SurveyContacts(), new VillageLife());
            CheckSongbird(game, island, contacts, Reload, g => Tick(g));
            // A caller at the verge gives the person on his own outbound
            // walk a sound, not a known enemy. Preserve both the stranger's
            // silence and a renewed call from the same piece of ground.
            bool PassingSound(Foe away, Mind search)
            {
                var turn = way.Turns[search.Step];
                if (away.State != FoeState.Prowl || search.Phase != Scavenger.Seek || search.Clock <= 0 ||
                    turn.Back < 0 || away.At.Distance(way.Turns[turn.Back].At) < 7 || away.At.Distance(turn.At) < 5) return false;
                var d = (turn.At - away.At).Unit;
                foreach (int side in new[] { -1, 1 })
                {
                    Point at = away.At + d * 6 + d.Right * (14 * side);
                    var land = island.Sample(at);
                    if (land.Depth > .1f || MathF.Abs(land.Y - away.Y) > 4 ||
                        !contacts.Clear(away.At, away.Y + 1.6f, at, land.Y + 1.1f)) continue;
                    using var quiet = Reload(game.Checkpoint());
                    if (!quiet.Stands(0, at, land.Y, away.At)) continue;
                    using var warned = Reload(quiet.Checkpoint());
                    ref var body = ref warned.Hunt.Foes[index];
                    ref var mind = ref warned.Hunt.Minds[index];
                    int calls = 0;
                    var pose = new BodyMotion(cast.Rivals[index % 2]);
                    float lead = 0, far = 0;
                    byte[] listen = null;
                    for (int k = 0; k < 5 * Rules.Hz; ++k)
                    {
                        var prior = body;
                        short cycle = mind.Clock;
                        Tick(quiet);
                        Tick(warned, k == 0 ? Verb.Call : Verb.None);
                        foreach (ref readonly var e in warned.Events)
                            if (e.Kind == VoyageEventKind.Voice && e.Target == RunStory.FirstRival + index % 2) calls++;
                        if (k == 0)
                        {
                            Require(body.State == FoeState.Notice && mind.Aim.Distance(at) < .01f, "missed a clear call across the road");
                            Require(quiet.Hunt.Foes[index].State == FoeState.Prowl, "heard a call the traveller never made");
                        }
                        if (!Scavenger.LookingBack(body, mind)) continue;
                        var drift = body.At - prior.At;
                        far = MathF.Max(far, body.At.Distance(away.At));
                        var input = new BodyInput(body.At, body.Y, body.Yaw, drift * Rules.Hz, default, default)
                            { Life = Condition.Awake, Gaze = Point.Forward(body.Yaw) * 5 };
                        HuntScavenger.Observe(island, pose, plan, warned.Hunt, index, 1, ref input, cycle);
                        var shown = pose.Step(input, Rules.Seconds);
                        if (drift.Squared > .000001f)
                        {
                            var from = Point.Forward(body.Yaw);
                            var to = (at - body.At).Unit;
                            float Error(Point facing) => MathF.Acos(Math.Clamp(facing.Dot(to), -1, 1));
                            lead = MathF.Max(lead, Error(from) - Error(Point.Forward(shown.EyeYaw)));
                        }
                        else if (body.Timer == Scavenger.Listen - 1)
                        {
                            Require(input.Alarm > .9f && input.Gaze.Unit.Dot((at - body.At).Unit) > .99f,
                                "stopped without looking back towards the last sound");
                            listen = warned.Checkpoint();
                        }
                    }
                    Require(listen != null && calls == 1 && lead > .08f && far > 1 &&
                            mind.Phase == Scavenger.Seek && body.State == FoeState.Prowl &&
                            body.At.Distance(turn.At) < away.At.Distance(turn.At) + far - .4f,
                        $"No recovery at {away.At}, calls {calls}, retreat {far:F2} m, eye lead {lead:F2} rad, {body.State}/{mind.Phase}");

                    // The signal may have come from the actual way back.
                    // An alarm is no reason to run towards its source.
                    Point rear = away.At - d * 15;
                    var bank = island.Sample(rear);
                    using var behind = Reload(game.Checkpoint());
                    if (bank.Depth <= .1f && MathF.Abs(bank.Y - away.Y) < 4 &&
                        contacts.Clear(away.At, away.Y + 1.6f, rear, bank.Y + 1.1f) &&
                        behind.Stands(0, rear, bank.Y, away.At))
                    {
                        Tick(behind, Verb.Call);
                        var confirmed = behind.Hunt.Foes[index];
                        Require(confirmed.State == FoeState.Notice, "missed the caller on the way back");
                        for (int i = 1; i <= 2 * Rules.Hz; ++i)
                        {
                            Tick(behind);
                            Require(behind.Hunt.Foes[index].At.Distance(rear) >= 14.98f, "retreated towards the caller");
                        }
                    }

                    using var reply = Reload(listen);
                    using var held = Reload(listen);
                    using var repeat = Reload(listen);
                    Tick(reply, Verb.Call); Tick(repeat, Verb.Call); Tick(held);
                    Require(reply.Checkpoint().SequenceEqual(repeat.Checkpoint()), "heard the call differently on reload");
                    ref var listener = ref reply.Hunt.Foes[index];
                    bool reaches = contacts.Clear(listener.At, listener.Y + 1.6f, at, land.Y + 1.1f) &&
                                   MathF.Abs(listener.Y - land.Y) < 5;
                    Require((reply.Hunt.Minds[index].Phase == Scavenger.Home) == reaches &&
                            Scavenger.LookingBack(held.Hunt.Foes[index], held.Hunt.Minds[index]),
                        $"Same retreat after a second call at {at}, clear {reaches}");
                    Console.WriteLine($"A passing sound at {at}, withdrew {far:F2} m, one warning, eye lead {lead:F2} rad, second call clear {reaches}");
                    return true;
                }
                return false;
            }

            bool checkedSound = false, checkedDog = false;
            var run = game.Hunt;
            ref var f = ref run.Foes[index];
            ref var m = ref run.Minds[index];
            var glass = game[BodyId.Tideglass].Position;
            int store = -1, plants = 0, lifts = 0, planks = 0;
            float reach = 0, step = 0, palm = 0, metres = 0, sole = 0;
            var last = default(BodyPose);
            byte[] before = null, held = null;
            byte untouched = 0;
            for (int t = 0; t < 2 * Rules.Day && m.Phase != Scavenger.Rest; ++t)
            {
                var a = f;
                var prior = m;
                Tick(game);
                if (!checkedDog && m.Phase == Scavenger.Seen && t % Rules.Hz == 0)
                    checkedDog = WaitForGuard(game, island, index, contacts, cast, Reload, g => Tick(g));
                if (!checkedSound && t % Rules.Hz == 0) checkedSound = PassingSound(f, m);
                int next = way.Turns[m.Step].Store;
                if (f.State == FoeState.Rest && next >= 0 && f.Timer == Scavenger.Lift + 12)
                {
                    store = next;
                    before = game.Checkpoint();
                    untouched = run.Spots[store];
                }
                float travel = a.At.Distance(f.At);
                Require(travel * Rules.Hz <= 2.83f, $"Rival crossed {travel:F3} m in one tick at {f.At}");
                metres += travel;
                for (int half = 1; half <= 2; ++half)
                {
                    float alpha = half * .5f;
                    var p = ViewFrame.Interpolate(new PropPose(a.At, a.Y, a.Yaw), new PropPose(f.At, f.Y, f.Yaw), alpha);
                    var body = new BodyInput(p.At, p.Bottom, p.Yaw, (f.At - a.At) * Rules.Hz, default, default)
                        { Life = Condition.Awake, Gaze = Point.Forward(p.Yaw) * 5 };
                    HuntScavenger.Observe(island, motion, plan, run, index, alpha, ref body, prior.Clock);
                    var now = motion.Step(body, 1f / 60);
                    if (t > 0) step = MathF.Max(step, Vector3.Distance(last.Pelvis, now.Pelvis));
                    if (m.Laden)
                    {
                        Require(body.Handles.Active && !game.Won, "Carrier let go of the only visible parcel");
                        palm = MathF.Max(palm, MathF.Max(Vector3.Distance(now.LeftArm.Hand, body.Handles.Left),
                                                         Vector3.Distance(now.RightArm.Hand, body.Handles.Right)));
                        reach = MathF.Max(reach, MathF.Max(now.LeftArm.GripError, now.RightArm.GripError));
                    }
                    if (now.LeftFoot.Landed || now.RightFoot.Landed) plants++;
                    foreach (var boot in new[] { now.LeftFoot, now.RightFoot })
                    {
                        if (boot.Pressure <= .9f) continue;
                        var at = new Point(boot.Sole.X, boot.Sole.Z);
                        bool crossing = island.Port.Bridge.Contains(at);
                        if (crossing) ++planks;
                        float y = crossing ? island.Port.Bridge.Top : island.Sample(at).Y;
                        sole = MathF.Max(sole, MathF.Abs(boot.Sole.Y - y));
                    }
                    last = now;
                }
                if (m.Laden && !prior.Laden)
                {
                    lifts++;
                    var spot = plan.Spots[store];
                    Require(f.At.Distance(Scavenger.Stand(spot)) < .05f && m.Count == spot.A.Count && m.Loot == spot.A.Ware &&
                        run.Spots[store] == (untouched | RunState.Opened | 1), "The wrong lot, reserve or coins moved");
                    held = game.Checkpoint();
                }
            }
            string result = $"Stores {island.Seed} {way.Paths.Count} spurs, {game.Tick} ticks, {metres:F1} m, {plants} plants, " +
                            $"{planks} readings on the bridge, lifted {lifts} at {store}, " +
                            $"step {step:F3}, sole {sole:F3}, palm {palm:F3}, reach {reach:F3} m";
            Console.WriteLine(result);
            if (!checkedSound) Console.WriteLine($"No exposed shoulder for a distant caller on {island.Seed}");
            Require(m.Phase == Scavenger.Rest && f.At.Distance(way.Turns[0].At) < .03f && !m.Laden &&
                    lifts <= 1 && game[BodyId.Tideglass].Position.Equals(glass) && game.Grip == Grip.Free,
                    $"{result}, last at {f.At} heading for {way.Turns[m.Step].At}");
            Require(step < .11f && sole < .025f, result);
            if (held == null) return;
            var source = plan.Spots[store];
            var good = source.A;
            var home = f.At;
            var pile = run.Piles.Single(p => p.Ware == good.Ware && p.At.Distance(home) < .6f);
            Require(pile.Count == good.Count && MathF.Abs(pile.Y - island.Sample(pile.At).Y) < .015f &&
                    plants > 0 && palm < .02f && reach < .012f, result);

            // Same watcher at the same distance behind the next lift. A
            // call can warn before either player has touched the parcel.
            using var witness = Reload(before);
            var place = witness.Hunt.Foes[index].At + source.Facing * 3.8f;
            Require(witness.Stands(0, place, island.Sample(place).Y, source.At), "No room for observer behind the table");
            var watched = witness.Checkpoint();
            using var call = Reload(watched);
            using var replay = Reload(watched);
            int alarm = 0;
            for (int i = 0; i < 25; ++i)
            {
                Tick(witness); Tick(call, i == 0 ? Verb.Call : Verb.None); Tick(replay, i == 0 ? Verb.Call : Verb.None);
                foreach (ref readonly var e in call.Events)
                    if (e.Kind == VoyageEventKind.Voice && e.Target == RunStory.FirstRival + index % 2) alarm++;
            }
            Require(call.Checkpoint().SequenceEqual(replay.Checkpoint()) && alarm == 1 && call.Hunt.Spots[store] == untouched &&
                    !call.Hunt.Minds[index].Laden && witness.Hunt.Minds[index].Count == good.Count,
                    $"A single alarm at {place} failed to interrupt the lift, heard {alarm}");

            // The view from the same side of the table is within the
            // ordinary Search offer. Empty hands cannot take that lot twice.
            using (var early = Reload(before))
            {
                var behind = source.At + source.Facing.Right * (source.Solid + .61f);
                Require(early.Stands(0, behind, island.Sample(behind).Y, source.At), "No place for an early visitor");
                Tick(early);
                var bag = early.Hunt.Crew[0];
                Require(bag.Hint == RunHint.Search && bag.HintArg == store, $"No Search at {behind}, got {bag.Hint} {bag.HintArg}");
                Tick(early, Verb.Use);
                for (int i = 0; i < Scavenger.Search; ++i) Tick(early);
                Require(bag.Find(good.Ware) >= 0 && !early.Hunt.Minds[index].Laden &&
                        early.Hunt.Spots[store] == (untouched | RunState.Opened | 1), "The rival took a visitor's lot");
            }

            // Get in the way of the retreat. Wait out an obstruction and
            // walk sideways. The same person should resume from that foot.
            ref var retreat = ref call.Hunt.Foes[index];
            var direction = (way.Turns[call.Hunt.Minds[index].Step].At - retreat.At).Unit;
            Point block = retreat.At + direction * 1.35f;
            Require(call.Stands(0, block, island.Sample(block).Y, retreat.At), "No room to obstruct a retreat");
            for (int i = 0; i < 80; ++i) Tick(call);
            var stalled = retreat.At;
            float space = block.Distance(stalled) - Mechanics.SailorRadius - Scavenger.Radius;
            Require(space >= -.001f && space < .10f, $"Retreat crossed the observer at {block}, clearance {space:F3} m");
            using var delayed = Reload(call.Checkpoint());
            for (int i = 0; i < 42; ++i)
            {
                var walk = i < 16 ? direction.Right : default;
                Tick(call, walk: walk); Tick(delayed, walk: walk);
            }
            Require(retreat.At.Distance(stalled) > 1 && call.Checkpoint().SequenceEqual(delayed.Checkpoint()),
                    $"The retreat never resumed past {block} or the restart changed it");

            // A hurt carrier must set down what they really have. Fill the
            // loose-item slots to test delayed ownership even after death.
            foreach (bool full in new[] { false, true })
            {
                using var wound = Reload(held);
                var r = wound.Hunt;
                ref var rival = ref r.Foes[index];
                var at = rival.At + source.Facing * .94f;
                Require(wound.Stands(0, at, island.Sample(at).Y, rival.At), "Can't approach the carrier");
                if (full)
                {
                    rival.Health = 1;
                    r.Piles.Add(new Pile { Ware = Ware.Rope, Count = 1, At = at, Y = island.Sample(at).Y });
                    while (r.Piles.Count < RunState.MostPiles)
                        r.Piles.Add(new Pile { Ware = Ware.Rope, Count = 1, At = f.At, Y = f.Y });
                }
                int health = rival.Health;
                Tick(wound, Verb.Attack);
                for (int i = 0; i < 20 && rival.Health == health; ++i) Tick(wound);
                Require(rival.Health < health && r.Minds[index].Laden == full, "A blow lost the parcel or left it in two places");
                using var released = Reload(wound.Checkpoint());
                if (full)
                {
                    Tick(released);
                    Require(released.Hunt.Crew[0].Hint == RunHint.Take, "No way to lift the last rope");
                    Tick(released, Verb.Use);
                }
                for (int i = 0; i < 4; ++i) Tick(released);
                int landed = released.Hunt.Piles.Count(p => p.Ware == good.Ware && p.Count == good.Count && p.At.Distance(at) < 1.6f);
                Require(!released.Hunt.Minds[index].Laden && landed == 1 &&
                    released.Hunt.Spots[store] == (untouched | RunState.Opened | 1), "The recovered parcel was copied or lost");
                var load = released.Hunt.Crew[0];
                Require(load.Hint == RunHint.Take, $"No way to recover the parcel by {at}, offered {load.Hint}");
                Tick(released, Verb.Use);
                int slot = load.Find(good.Ware);
                Require(slot >= 0 && load.Count[slot] == good.Count && released.Hunt.Piles.All(p => p.Ware != good.Ware),
                        "The same parcel exists in the pocket and on the ground");
            }
        }
    }
}

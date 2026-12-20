using System;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using Labyrinth.Checks.Voyage;
using Labyrinth.Contracts;
using Labyrinth.Simulation;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void VoyageChecks(string[] args)
        {
            // Compare measured inputs, navigation and reward observations independently.
            LandingReference();
            using var reference = ReadFixture("voyage-v1.json");
            JsonElement root = reference.RootElement;
            Require(root.GetProperty("schema").GetInt32() == 1 && root.GetProperty("hz").GetInt32() == Rules.Hz,
                    "wrong voyage fixture");
            JsonElement moments = root.GetProperty("moments");
            CommandsReference(moments);
            CheckpointChecks();
            ProgressCheckpoints();
            EncounterChecks();
            OutfittingChecks();
            RingChecks();
            MeasuredIsland Site(string id, Supplier channel, bool reverse)
            {
                JsonElement start = moments.GetProperty(id + "-start");
                var seat = new Point(start.GetProperty("x").GetSingle(), start.GetProperty("z").GetSingle());
                Point offset = new Harbor(default).Seat(0);
                return new MeasuredIsland(Rules.ParseSeed(start.GetProperty("seed").GetString()),
                    seat - offset, channel, reverse, start.GetProperty("crossing").GetProperty("stores").GetByte());
            }
            using var pair = new Walk(Site("0", Supplier.Shop, false), Site("1", Supplier.TradingBoat, true));
            RoundTrip(pair, moments, false);
            using var wrap = new Walk(Supplier.Merchant, seed: ulong.MaxValue);
            RoundTrip(wrap, moments, true);
            SupportChecks();
            Waterworks();
            EastCourt();
            FarLever();
            NightWatch();
            Daylight();
            ContactCues();
            CrewChecks();
            Counter();
            RailContacts();
            Hands();
            WaterContact();
            Console.WriteLine("Voyage checks passed on measured test contacts. No Unity solver or generated terrain in this run.");
        }

        static void SupportChecks()
        {
            using var w = new Walk();
            w.Land(true);
            w.Approach();
            w.Approach(1);
            w.Late(2);
            w.Go(w.At(28, 72), 2);
            w.Go(w.At(28, 87.25f), 2);
            w.Go(w.At(19, 72));
            w.Go(w.At(19, 82));
            w.Go(w.At(20.35f, 82));
            w.Wait(6 * Rules.Hz);
            var solo = w.Game[DoorId.Lock];
            Require(solo.Load == 72 && MathF.Abs(solo.Lift - 1) < 0.06f && !w.Game.Caught, "one-way partial load");
            using var side = w.Fork();
            using var noImpulse = w.Fork();
            side.Contacts.SideOnly = true;
            noImpulse.Contacts.NoImpulse = true;
            side.Wait(4 * Rules.Hz); noImpulse.Wait(4 * Rules.Hz);
            Require(side.Game[DoorId.Lock].Load == 0 && noImpulse.Game[DoorId.Lock].Lift == 0,
                    "side brush or missing normal impulse");
            w.Go(w.At(23, 72), 1);
            w.Go(w.At(23, 82), 1);
            using var alone = w.Fork();
            w.Go(w.At(22.4f, 82), 1);
            w.Until(() => w.Game[DoorId.Lock].Lift > 2, 90, "combined load");
            Require(w.Game[DoorId.Lock].Load == 144, "combined load");
            w.Go(w.At(23, 82), 1);
            w.Go(w.At(28, 88), 2);
            w.Wait(5 * Rules.Hz);
            var blocked = w.Game[DoorId.Lock];
            Require(!w.Game.Caught && MathF.Abs(blocked.Lift - Mechanics.SailorHeight) < 0.01f, "stalled gate");
            w.Reload();
            w.Go(w.At(28, 86.5f), 2);
            w.Wait(6 * Rules.Hz);
            Require(MathF.Abs(w.Game[DoorId.Lock].Lift - 1) < 0.06f, "withdrawal");
            w.Go(w.At(22.4f, 82), 1);
            w.Catch(true);
            alone.Wait((int)(w.Game.Tick - alone.Game.Tick));
            Require(!alone.Game.Caught && alone.Game[DoorId.Lock].Load == 72 &&
                w.Game[BodyId.Ballast].Position.Equals(alone.Game[BodyId.Ballast].Position) &&
                w.Game[BodyId.Ballast].Position.Equals(w.Site.Works.Ballast), "two people without ballast");
            w.Go(w.At(23, 82), 1); w.Go(w.At(19, 82));
            Require(w.Game[DoorId.Lock].Load == 0 && w.Game.Caught, "unloaded catch");
            w.Go(w.At(28, 92), 2);
            w.Contacts.Obstruction = new Block(w.At(28, 93), new Point(0.5f, 0.05f), 4);
            Require(!w.Contacts.Clear(w.At(28, 92), 1.6f, w.At(28, 94), 1.6f), "interposed wall");
            Console.WriteLine($"Lock 72 kg {solo.Lift:F3} m, obstructed {blocked.Lift:F3} m, " +
                $"144 kg {w.Game[DoorId.Lock].Lift:F3} m, unloaded shortcut {w.Game[DoorId.Shortcut].Lift:F3} m");
        }

        static void LandingReference()
        {
            using var doc = ReadFixture("landing-v1.json");
            var f = doc.RootElement;
            Require(f.GetProperty("schema").GetInt32() == 1 && f.GetProperty("hz").GetInt32() == Rules.Hz &&
                    f.GetProperty("steps").GetArrayLength() == 551,
                    "wrong landing reference");
            using var walk = new Walk(seed: Rules.ParseSeed(f.GetProperty("seed").GetString()));
            var game = walk.Game;
            game.Join(0);
            float horizontal = 0, vertical = 0, pier = 0;
            foreach (JsonElement step in f.GetProperty("steps").EnumerateArray())
            {
                var c = ReadCommand(step.GetProperty("input"));
                var e = step.GetProperty("expected");
                Require(c.Valid, "recorded command");
                walk.Step(c);
                Sailor me = game[0];
                var expected = new Point(e.GetProperty("x").GetSingle(), e.GetProperty("z").GetSingle());
                horizontal = MathF.Max(horizontal, me.Position.Distance(expected));
                float dy = MathF.Abs(me.Y - e.GetProperty("y").GetSingle());
                if (game.Harbor.OnPier(expected)) pier = MathF.Max(pier, dy);
                else vertical = MathF.Max(vertical, dy);
                Point boat = new Point(e.GetProperty("boat_x").GetSingle(), e.GetProperty("boat_z").GetSingle());
                Require(game.Tick == e.GetProperty("tick").GetUInt64() && game.Phase == e.GetProperty("phase").GetInt32() &&
                    game.Clock == e.GetProperty("clock").GetInt32() && me.Ack == e.GetProperty("ack").GetUInt64() &&
                    me.Yaw == e.GetProperty("yaw").GetSingle() && me.Pitch == e.GetProperty("pitch").GetSingle() &&
                    game.Harbor.Boat(game.Phase).Distance(boat) < 0.001f && !game.Won, "recorded landing schedule");
            }
            // 551 open-loop inputs on level frictionless bearings, with a different
            // collision model. Compare phase exactly and bound cumulative drift separately.
            // The recorded foot is 37.6 mm above the flat test pier at tick 534.
            Console.WriteLine($"Landing reference {game.Tick} commands, max planar {horizontal:F4} m, " +
                              $"deck {vertical:F4} m, pier {pier:F4} m");
            Require(horizontal <= 0.45f && vertical <= 0.025f && pier < 0.04f &&
                    game[0].Position.Distance(game.Harbor.Landing) < 0.6f,
                    "open-loop landfall drift");
        }

        static void CommandsReference(JsonElement moments)
        {
            using var stream = OpenFixture("inputs-v1.ndjson.gz");
            using var text = new StreamReader(new GZipStream(stream, CompressionMode.Decompress));
            var crew = new Crew(new Harbor(default));
            crew.Join(0);
            int commands = 0, duplicate = 0, reload = 0;
            ulong ack = 0;
            string line;
            while ((line = text.ReadLine()) != null)
            {
                using var doc = JsonDocument.Parse(line);
                var op = doc.RootElement;
                if (op.TryGetProperty("reload", out JsonElement id))
                {
                    JsonElement state = moments.GetProperty(id.GetString());
                    Require(state.GetProperty("ack").GetUInt64() == crew[0].Ack, "recorded checkpoint ack");
                    reload++;
                }
                else if (op.TryGetProperty("join", out _)) crew.Join(0);
                else if (op.TryGetProperty("leave", out _)) crew.Leave(0);
                else
                {
                    Command c = ReadCommand(op);
                    Require(c.Valid && crew.Observe(new[] { c }), "unbounded input log");
                    Require(c.Sequence == ack || c.Sequence == ack + 1, "ack gap");
                    if (c.Sequence == ack) duplicate++;
                    Require(crew.Intent(0).Sequence == (c.Sequence == ack ? 0 : c.Sequence), "replayed use");
                    ack = c.Sequence; commands++;
                }
            }
            Require(commands == 27547 && reload == 27 && duplicate == 3 && ack == 27544, "incomplete reference input log");
            Console.WriteLine($"Reference admission {commands} inputs, {reload} checkpoint acks, {duplicate} stale commands");
        }

        static void ReturningJob(Walk crew)
        {
            // Same returning sailor, load and supply counter. The lock alone
            // no longer suffices. Walk back before and after setting the lever.
            using var job = crew.Fork();
            job.Press(Verb.None, slot: Outfitter.TalkSlot);
            job.Use(UseAction.Talk);
            job.Approach(); job.Push(); job.Catch(true); job.Enter(); job.MoveBarrel();
            job.Go(job.At(0, 157));
            using var early = job.Fork();
            early.Press(Verb.None);
            job.Use(UseAction.Lever);
            void Report(Walk visit)
            {
                visit.Go(visit.At(0, 144));
                visit.Go(visit.At(0, 59));
                visit.Go(visit.At(0, 12));
                var port = visit.Site.Port;
                visit.Go(port.Counter);
                visit.Press(Verb.None, look: port.Seller - port.Counter, slot: Outfitter.TalkSlot);
                visit.Press(Verb.Use);
                visit.Reload();
            }
            Report(early); Report(job);
            Require(early.Game.Caught && !early.Game.Latched && job.Game.Latched &&
                    early.Game[0].Commission == Commission.Accepted && job.Game[0].Commission == Commission.Reported &&
                    job.Game[0].Credit == early.Game[0].Credit + Outfitter.JobCredit && job.Game[2].Equals(early.Game[2]) &&
                    early.Game.Hold.Count == 1 && job.Game.Hold.Count == 1 && !job.Game.Found && !early.Game.Found,
                    "returning job lost its lever condition or changed the absent account");
        }

        static void RoundTrip(Walk w, JsonElement moments, bool wrap)
        {
            for (int leg = 0; leg < 2; leg++)
            {
                ulong seed = w.Site.Seed;
                if (wrap) Require(seed == (leg == 0 ? ulong.MaxValue : 0), "wrong wrap landfall");
                w.Game.Join(0);
                w.Game.Join(2);
                w.Game.Leave(2);
                w.Reload();
                var start = w.Game.Snapshot();
                Require(start.Run == leg && start.Phase == 0 && !start.Found && !start.Won &&
                        start.Hold.Count == leg && start.Grip == Grip.Free && start.Lid == 0, "fresh voyage");
                w.Land(reload: true);
                w.Supply();
                if (leg == 1) ReturningJob(w);
                w.Approach();
                w.Push();
                w.Catch(true);
                w.Enter();
                if (leg == 0) { w.TakeFruit(); w.Offer(); }
                else w.MoveBarrel();
                w.Chest(true);
                w.Retrieve(true);
                w.Go(w.At(0, 91));
                w.Reload();
                ulong elapsed = w.Game.Tick;
                using var control = w.Fork();
                control.Go(control.At(28, 91));
                control.Go(control.At(28, 85), through: DoorId.Lock);
                control.Go(control.At(0, 85));
                w.Go(w.At(0, 85), through: DoorId.Shortcut);
                ulong direct = w.Game.Tick - elapsed, detour = control.Game.Tick - elapsed;
                Require(control.Game.HeldBy(0) && control.Game[0].Position.Distance(w.Game[0].Position) < 0.07f &&
                        detour > direct + 12 * Rules.Hz, "no useful loaded saving");
                Require(w.Game.HeldBy(0) && w.Site.Local(w.Game[BodyId.Tideglass].Position).Z < 88, "cargo out");
                w.Go(w.At(0, 91), through: DoorId.Shortcut);
                Require(w.Game.HeldBy(0) && w.Site.Local(w.Game[BodyId.Tideglass].Position).Z > 88, "cargo back");
                w.Go(w.At(0, 85), through: DoorId.Shortcut);
                Require(w.Game.Tick > elapsed && w.Game.HeldBy(0) && !w.Game.Won, "loaded shortcut");
                w.Go(w.At(0, 59));
                Require(w.Game[0].Provisions < 120 && w.Game[0].Provisions > 0, "meal used only on foot");
                DeckCargo(w);
                w.Home(true);
                w.Reload();
                w.Contacts.HoldCradleReaction = true;
                w.Wait(24);
                Require(!w.Game.Won && w.Game.Hold.Count == leg && w.Contacts.SocketContacts > 0 &&
                        w.Game[0].Credit == start[0].Credit && w.Game[2].Credit == start[2].Credit,
                        "socket proximity without impulse");
                w.Contacts.HoldCradleReaction = false;
                w.Wait(1);
                var end = w.Game.Snapshot();
                Require(end.Won && !w.Village.Seen.Active && end.Hold.Count == leg + 1 && end.Hold[leg] == seed &&
                    end.PaidMask == 5 && end[0].Trophies == leg + 1 && end[2].Trophies == leg + 1 &&
                    end[0].Credit == (leg + 1) * Outfitter.BankCredit && end[2].Credit == end[0].Credit &&
                    !end[2].Online && start.Hold.Count == leg && !start.Won && !start.Found, "single payout");
                int paid = 0, banked = 0;
                foreach (var e in w.Game.Events)
                {
                    Require(e.Tick == end.Tick && e.Seed == seed && e.Run == leg, "causal event identity");
                    if (e.Kind == VoyageEventKind.Banked) banked++;
                    if (e.Kind == VoyageEventKind.Paid) paid |= 1 << e.Seat;
                }
                Require(banked == 1 && paid == end.PaidMask, "claim events");
                if (!wrap)
                {
                    var observed = moments.GetProperty(leg + "-banked");
                    Require(observed.GetProperty("won").GetBoolean() == end.Won &&
                        observed.GetProperty("hold").GetUInt32() == end.Hold.Count &&
                        observed.GetProperty("trophy").GetBoolean() == (end[0].Trophies > 0) &&
                        observed.GetProperty("cargo").GetProperty("grip").GetString() == end.Grip.ToString(),
                        "recorded reward state");
                    for (int i = 0; i <= leg; i++)
                        Require(Rules.ParseSeed(observed.GetProperty("display")[i].GetString()) == end.Hold[i], "display");
                }
                w.Reload();
                w.Game.Join(3);
                Require(w.Game[3].Trophies == 0 && w.Game[3].Credit == 0, "late join payout");
                Command repeated = w.Press(Verb.Use);
                w.Step(repeated);
                w.Game.Leave(3);
                w.Game.Leave(0);
                ulong tick = w.Game.Tick;
                w.Wait(10);
                Require(w.Game.Tick == tick, "empty world advanced");
                w.Reload(); w.Game.Join(0);
                Require(w.Game.Hold.Count == leg + 1 && w.Game[0].Trophies == leg + 1 &&
                    w.Game[0].Credit == end[0].Credit && w.Game[2].Credit == end[2].Credit &&
                    w.Game[BodyId.Tideglass].Position.Equals(end.Cargo.Position), "duplicate or lost reward");
                Require(w.LargestCargoStep < 0.28f, "teleported Tideglass");
                Console.WriteLine($"Voyage {leg + 1} seed {seed}, {end.Tick} ticks, hold {end.Hold.Count}, " +
                    $"shortcut {direct} vs {detour} ticks, " +
                    $"paid mask {paid}, {w.Reloads} cumulative reloads, max cargo step {w.LargestCargoStep:F3} m");
                if (leg == 0)
                {
                    Command next = w.Press(Verb.New);
                    Require(w.Contacts.Detachments == 1 && w.Contacts.Bindings == 2, "island attachment lifetime");
                    Require(w.Game.Events.Length == 1 && w.Game.Events[0].Kind == VoyageEventKind.Next &&
                        w.Game.Events[0].Sequence == 1 && w.Game.Events[0].Tick == 0 &&
                        w.Game.Events[0].CommandSequence == next.Sequence, "voyage change event");
                    w.Reload();
                    w.Step(next);
                    Require(w.Game.Run == 1 && w.Game.Island.Seed == w.Second.Seed && w.Game.Hold[0] == seed &&
                        !w.Game.Participated(2) && w.Game[2].Trophies == 1 &&
                        w.Game[2].Credit == Outfitter.BankCredit && w.Game[0].Credit == Outfitter.BankCredit, "transfer and duplicate New");
                }
            }
        }
    }
}

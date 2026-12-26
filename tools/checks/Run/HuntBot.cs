using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Labyrinth.Checks.Journey;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Simulation;
using Labyrinth.Tests.Journey;
using Labyrinth.World;
using Labyrinth.Session;

namespace Labyrinth.Checks.Run
{
    // How somebody plays. Nerve is the share of tells answered in time.
    internal readonly struct Habits
    {
        internal readonly string Name;
        internal readonly float Nerve;
        internal readonly bool Prepare, Explore;
        internal Habits(string name, float nerve, bool prepare, bool explore)
        {
            Name = name; Nerve = nerve; Prepare = prepare; Explore = explore;
        }
    }

    internal sealed class HuntReport
    {
        internal ulong Seed;
        internal string Habit, End = "", Where = "Deck";
        internal bool Won, Stuck;
        internal int Ticks, Day, Clock, Dodges, Blows, Hurts, Healed, Kills, Coins, HunterVisits, Drops, Reloads, Falls, Rescues;
        internal readonly List<string> Log = new List<string>();
        internal readonly Dictionary<string, int> Stage = new Dictionary<string, int>();
        internal readonly Dictionary<string, int> Harm = new Dictionary<string, int>();
        internal readonly Dictionary<string, int> Toll = new Dictionary<string, int>(); // health lost in each stage
        internal readonly SortedDictionary<AreaKind, Spell> Areas = new SortedDictionary<AreaKind, Spell>(); // what it did where
        internal string Boss = "";
        internal int Stalked, Chased, Driven;   // what the Hunter did: followed unseen, ran in, was made to leave
        internal float Leap;                    // the furthest it went in one tick, metres
        internal int Silent = int.MaxValue;     // the shortest time it could be heard before it struck, ticks
        internal string Arrival = ""; // what was left on meeting the Warden
        internal int Crew = 1, Attempt;
        internal string Left = "";    // the crew when the bot stopped
        internal readonly List<Fall> Down = new List<Fall>();
        internal readonly int[] Standing = new int[Rules.Crew + 1]; // ticks with so many on their feet
        internal readonly Dictionary<string, int> Led = new Dictionary<string, int>(), Mates = new Dictionary<string, int>(); // health lost by cause
        internal float Minutes => Ticks * Rules.Seconds / 60;
    }

    // One player with a map of the walls, legal inputs and no privileges in
    // the authority. It reads the same state that a screen would show.
    internal sealed partial class HuntBot : IDisposable
    {
        sealed class RunOver : Exception { internal RunOver(string why) : base(why) { } }
        sealed class Blocked : Exception { internal Blocked(string why) : base(why) { } }

        const float Turn = 7f * Rules.Seconds, Open = 2.0f;
        readonly Habits habit;
        readonly HuntReport report;
        // The world belongs to whoever plays the first seat. The others look at the same one.
        VillageLife shore = new VillageLife();
        Expedition voyage;
        VillageLife life { get => lead.shore; set => lead.shore = value; }
        Expedition game { get => lead.voyage; set => lead.voyage = value; }
        readonly Chart chart;
        readonly bool second;
        readonly IIsland site;
        readonly RunPlan plan;
        readonly Command[] input;
        readonly List<Point> trail;
        internal Action<Expedition, VillageLife> Watch; // sees the authority after every tick
        internal Expedition Game => game;
        internal ReadOnlySpan<Command> Input => input; // what everybody just pressed
        readonly byte[] digest;
        internal string Keep; // where to leave a checkpoint of every stage and every ending
        readonly HashSet<string> kept = new HashSet<string>();
        readonly Dictionary<(float, bool, int), Passages> maps;
        readonly Dictionary<int, int> ignored = new Dictionary<int, int>();
        internal static bool trace;
        ulong rolls;
        int answered = -1, engaged = -1, since, quarryHealth, fighting;
        int lastTally, quiet;
        bool answer;
        byte health;
        string scene = "Deck";
        string stage { get => lead.scene; set => lead.scene = value; }

        RunState Run => game.Hunt;
        Vital Me => Run.Crew[seat];
        Sailor Self => game[seat];
        Point Here => game[seat].Position;
        Harbor Harbor => game.Harbor;
        bool Loaded => game.HeldBy(seat);

        // The same player on another day: only the luck differs.
        internal HuntBot(Chart chart, bool second, Habits habit, int mates = 0, int attempt = 0, bool able = false)
        {
            lead = this;
            trail = new List<Point>();
            maps = new Dictionary<(float, bool, int), Passages>();
            rolls = (ulong)attempt << 32;
            // The same identity a room gives its game, so a room can open what the bot leaves.
            digest = new RoomChart(chart.First.Seed, chart.Encode()).Digest.ToArray();
            input = new Command[1 + mates];
            this.habit = habit;
            this.chart = chart;
            this.second = second;
            var a = second ? chart.Second : chart.First;
            site = a;
            game = new Expedition(a, second ? chart.First : chart.Second, new SurveyContacts(yielding: true), life, chartDigest: digest, hunt: true);
            plan = game.HuntPlan;
            for (int i = 0; i < input.Length; i++) game.Join(i);
            health = Me.Health;
            report = new HuntReport { Seed = a.Seed, Habit = habit.Name, Crew = 1 + mates, Attempt = attempt };
            for (int i = 0; i < input.Length; i++) had[i] = Run.Crew[i].Health;
            company = Enumerable.Range(1, able ? mates : 0).Select(i => new HuntBot(this, i)).ToArray();
        }

        internal HuntReport Play()
        {
            try
            {
                try { Voyage(); }
                catch (RunOver e) { report.End = e.Message; }
                Succeed();
            }
            catch (Blocked e) { report.End = "STUCK " + e.Message; report.Stuck = true; }
            catch (InvalidDataException e) { report.End = "STUCK " + e.Message; report.Stuck = true; }
            report.Won = game.Won;
            report.Left = Muster(report.End);
            report.Day = Run.Day;
            report.Clock = game.Clock;
            report.Kills = Me.Kills;
            report.Coins = Run.Coins;
            report.Where = stage;
            return report;
        }

        // Whoever leads is dead, and the run goes on for the others. They stand where they are.
        internal void Outlive(int ticks)
        {
            for (int t = 0; t < ticks && !game.Won && !game.Wipe; t++)
            {
                for (int i = 0; i < input.Length; i++) input[i] = new Command(game[i].Ack + 1, default, game[i].Yaw, 0);
                if (!game.Step(input)) throw new InvalidOperationException("Authority stopped with a survivor");
                Watch?.Invoke(game, life);
            }
        }

        // A trace is read while it runs: a bot that never ends has no log to print.
        void Say(string line)
        {
            report.Log.Add($"{game.Tick / (float)Rules.Hz / 60,5:F1} day {Run.Day} hp {Me.Health,2}/{Me.Most} coins {Run.Coins,3} {stage}: {(seat == 0 ? "" : $"mate {seat} ")}{line}");
            if (trace) Console.Error.WriteLine($"{habit.Name} {report.Log[^1]}");
        }

        void Enter(string name) { stage = name; Say($"at {Here.X:F0},{Here.Z:F0} with {Kit()}"); }

        string Kit()
        {
            var parts = new List<string> { Wares.Card(Me.Weapon).Name };
            if (Me.Armour != Ware.None) parts.Add(Wares.Card(Me.Armour).Name);
            for (int i = 0; i < Me.Pocket.Length; i++) if (Me.Count[i] > 0) parts.Add($"{Me.Count[i]} {Wares.Card(Me.Pocket[i]).Name}");
            return string.Join(", ", parts) + $", oil {Me.Oil / Rules.Hz}s";
        }

        // Every input passes through here.
        void Tick(Point walk = default, Point? look = null, Verb verb = Verb.None, int slot = -1, float pitch = -.08f)
        {
            Sailor p = Self;
            float yaw = p.Yaw;
            // Keep the weight pointed down the open seat beside the
            // keeper as the hull turns. A fixed compass bearing would
            // swing it into the occupied starboard seat.
            if (!look.HasValue && Loaded && Harbor.Davits && game.Phase > Harbor.Crossing &&
                game.Seat(seat).Body.On(Support.Boat)) look = -Harbor.Passage(game.Phase).Forward;
            if (look is Point d && d.Squared > .0001f)
                yaw += Rules.Clamp(Arc(d.Yaw - yaw), -Turn, Turn);
            float tilt = p.Pitch + Rules.Clamp(pitch - p.Pitch, -Turn, Turn);
            Submit(new Command(p.Ack + 1, walk, yaw, tilt, verb, (byte)(slot < 0 ? p.Selected : slot)));
        }

        void Submit(Command command)
        {
            if (!command.Valid) throw new InvalidOperationException("Illegal input " + command.Walk.Length);
            input[seat] = command;
            if (seat > 0) Yield(); else Beat();
            Settle();
        }

        // Everybody else decides from the same moment, and then it passes.
        void Beat()
        {
            for (int i = 1; i < input.Length; i++)
            {
                var command = helpers ? Idle(i) : i <= company.Length ? company[i - 1].Decide() : Follow(i);
                input[i] = WaitByLadder(i, command);
            }
            if (!game.Step(input)) throw new InvalidOperationException(game.Wipe ? $"The run was over already, felled by {Cause(Me.Felled)} at {Here} in {AreaHere}, day {Run.Day}" : $"The authority took no step for {input[0].Walk} {input[0].Action} at {Here} in {AreaHere}, day {Run.Day}");
            Heard();
            foreach (var mate in company) mate.Heard();
            if (Harbor.Davits && stage == "Crossing" && game.Phase == Harbor.Crossing)
                for (int i = 0; i < input.Length; ++i)
                    if (game.Seat(i).Body.On(Support.Pier)) landed |= 1 << i;
            if (company.Length > 0) Tread();
            watch?.Invoke();
            report.Ticks++;
            if (trace && report.Ticks % 9000 == 0) Say(string.Join(" < ", new System.Diagnostics.StackTrace().GetFrames().Take(7).Select(f => f.GetMethod().Name)) + $" warden {Run.Foes[1].State} {Run.Foes[1].Timer} {Run.Foes[1].At} me {Here} engaged {engaged}");
            report.Stage[stage] = report.Stage.GetValueOrDefault(stage) + 1;
            foreach (var e in game.Events)
            {
                if (e.Kind == VoyageEventKind.Struck && e.Seat == 0)
                {
                    report.Hurts++;
                    string by = Cause((byte)e.Target);
                    if (Duelling && Foes.Boss((FoeKind)e.Target)) by = Blamed(by);
                    int lost = Math.Max(0, health - Me.Health);
                    report.Harm[by] = report.Harm.GetValueOrDefault(by) + lost;
                    report.Toll[stage] = report.Toll.GetValueOrDefault(stage) + lost;
                    int from = -1;
                    for (int i = 0; i < Run.FoeCount; i++)
                        if (Run.Foes[i].Alive && (byte)Run.Foes[i].Kind == e.Target && (from < 0 || Run.Foes[i].At.Distance(Here) < Run.Foes[from].At.Distance(Here))) from = i;
                    Say($"hurt {lost} by {by}, at {Here} y {Self.Y:F1}" + (from < 0 ? "" : $" from {Run.Foes[from].At} y {Run.Foes[from].Y:F1} {Run.Foes[from].State}"));
                }
                if (e.Kind == VoyageEventKind.Hit && e.Seat == 0) report.Blows++;
                if (e.Kind == VoyageEventKind.Felled && e.Seat == 0) Say($"felled {Foes.Card(Run.Foes[e.Target].Kind).Name}");
                if (e.Kind == VoyageEventKind.Dawn) Say("dawn");
                if (e.Kind == VoyageEventKind.Broke) Say("something broke");
            }
            Dwell(Math.Max(0, health - Me.Health));
            health = Me.Health;
            Trail();
            Muster();
            for (int i = 0; i < input.Length; i++)
            {
                if (game[i].Life == Condition.Down && !fallen.Contains(i)) { fallen.Add(i); report.Falls++; Say($"{(i == 0 ? "I" : "mate " + i)} fell to {Cause(Run.Crew[i].Felled)}"); }
                if (game[i].Life == Condition.Awake && fallen.Remove(i)) { report.Rescues++; Say($"{(i == 0 ? "I am" : "mate " + i + " is")} up"); }
            }
            Watch?.Invoke(game, life);
            if (Keep != null) Moments();
            if (report.Ticks % 2711 == 0) Reload();
        }

        // What came of it, for this one.
        void Settle()
        {
            if (game.Wipe || Self.Life == Condition.Dead) throw new RunOver("killed by " + Cause(Me.Felled));
            // Nothing to be done but hope that somebody comes.
            if (Self.Life == Condition.Down) { Tick(); return; }
            if (game.Won) throw new RunOver("won");
            if (report.Ticks > Patience) throw new Blocked("ran out of patience");
        }

        const int Patience = 150 * 60 * Rules.Hz;

        // The first time each thing happens, for somebody to look at later.
        void Moments()
        {
            void Save(string name, int after = 0)
            {
                if (kept.Contains(name) || game.Tick < Due(name, after)) return;
                kept.Add(name);
                Directory.CreateDirectory(Keep);
                File.WriteAllBytes(Path.Combine(Keep, $"{kept.Count:D2}-{name}.voyage"), game.Checkpoint());
            }
            Save(stage.ToLowerInvariant(), 2 * Rules.Hz);
            if (Me.Speaker >= 0) Save(Me.Page.ToString().ToLowerInvariant());
            for (int i = 0; i < Run.FoeCount; i++)
            {
                Foe f = Run.Foes[i];
                if (f.Alive && f.At.Distance(Here) < 6 && Attacking(f)) Save("attacked by " + f.Kind.ToString().ToLowerInvariant());
            }
            if (Run.Awake && Loaded) Save("carrying", 3 * Rules.Hz);
            if (game.Won) Save("won");
            if (game.Wipe) Save("lost");
        }

        readonly Dictionary<string, ulong> due = new Dictionary<string, ulong>();
        ulong Due(string name, int after)
        {
            if (!due.TryGetValue(name, out ulong at)) due[name] = at = game.Tick + (ulong)after;
            return at;
        }

        readonly HashSet<int> fallen = new HashSet<int>();

        // Company. It keeps to the leader's own steps, hits what comes close
        // and helps the leader up. It never dodges.
        Command Follow(int seat)
        {
            Sailor p = game[seat];
            Vital v = Run.Crew[seat];
            Tread();
            if (Harbor.Davits && stage == "Crossing" && game.Phase != Harbor.Crossing) return Board(seat);
            if (Disembark(seat, out var ashore)) return ashore;
            if (ComeAboard(seat, out var passenger)) return passenger;
            Point goal = trail[Math.Max(0, trail.Count - 1 - 3 * seat)] - p.Position, look = goal;
            // Catch up along the trail, never across the walls.
            int near = -1;
            for (int i = Math.Max(0, trail.Count - 400); i < trail.Count - 3 * seat; i++)
                if (trail[i].Distance(p.Position) < 1.1f) near = i;
            if (near >= 0) goal = trail[Math.Min(trail.Count - 1, near + 2)] - p.Position;
            Verb verb = Verb.None;
            if (Self.Life == Condition.Down)
            {
                look = Here - p.Position;
                if (Here.Distance(p.Position) < 5) goal = look.Length > 1 ? look : default;
                if (game.Hint(seat).Action == UseAction.Rescue) verb = Verb.Use;
            }
            for (int i = 0; i < Run.FoeCount; i++)
            {
                Foe f = Run.Foes[i];
                Point d = f.At - p.Position;
                if (!f.Alive || f.Kind == FoeKind.Porter || f.State is FoeState.Rest or FoeState.Prowl || Foes.Hidden(f) || d.Length > 2.4f) continue;
                look = d;
                if (v.Ready == 0 && v.Swing == 0 && verb == Verb.None) verb = Verb.Attack;
            }
            float yaw = p.Yaw + (look.Squared > .01f ? Rules.Clamp(Arc(look.Yaw - p.Yaw), -Turn, Turn) : 0);
            Point walk = goal.Length < .15f ? default : goal.Unit * MathF.Min(goal.Length > 1 ? Walking.Sprint : 1, goal.Length * 6);
            return new Command(p.Ack + 1, walk, yaw, -.08f, verb, p.Selected);
        }

        // Quit and come back, in the middle of whatever was going on.
        void Reload()
        {
            byte[] saved = game.Checkpoint();
            game.Dispose();
            life = new VillageLife();
            game = Expedition.Restore(saved, second ? chart.Second : chart.First, second ? chart.First : chart.Second,
                                      new SurveyContacts(yielding: true), life, chartDigest: digest);
            if (!saved.AsSpan().SequenceEqual(game.Checkpoint())) throw new InvalidDataException("a run changed when it was reloaded");
            report.Reloads++;
        }

        internal static string Cause(byte cause) =>
            cause < (byte)FoeKind.Count ? Foes.Card((FoeKind)cause).Name : ((Harm)cause).ToString().ToLowerInvariant();

        static float Arc(float a) => MathF.Atan2(MathF.Sin(a), MathF.Cos(a));
        bool Lucky(float chance) => Rules.Unit(site.Seed * 31 + (ulong)(habit.Nerve * 100), ++rolls) < chance;

        // ------------------------------------------------------------ walking

        Passages Map(float pad, Point? target = null)
        {
            var key = (pad, Run.Awake, Bars());
            if (!maps.TryGetValue(key, out var map)) maps[key] = map = Passages.Country(site, plan, pad, Run.Awake, key.Item3);
            // A keeper's door or a return from it may be outside all
            // errands. Only expand the survey for this particular leg.
            if (target.HasValue && (!map.Covers(Here) || !map.Covers(target.Value)))
                return Passages.Country(site, plan, pad, Run.Awake, key.Item3, from: Here, target: target);
            return map;
        }

        List<Point> Way(Point target)
        {
            Exception last = null;
            var seen = Creatures();
            for (int pass = 0; pass < 2; pass++)
                foreach (float pad in Loaded ? new[] { 1.25f, .9f, .55f } : new[] { .6f, .42f })
                    try { return Map(pad, target).Route(game, target, seat, Loaded ? 2.3f : Open, pass == 0 ? seen : null); }
                    catch (InvalidDataException e) { last = e; }
            throw new Blocked(last.Message);
        }

        // Livestock and people at rest are as solid as a wall, and in plain sight.
        List<(Point, float)> Creatures()
        {
            var seen = new List<(Point, float)>();
            var ranges = WildlifeRoutes.For(site).Ranges;
            for (int i = 0; i < ranges.Count; i++)
            {
                WildRange range = ranges[i];
                if (!range.Walking) continue;
                for (int slot = 0; slot < range.Slots; slot++)
                {
                    var state = new WildEncounter(range.Index, slot);
                    foreach (var w in game.Encounters) if (w.Key == state.Key) state = w;
                    if (range.ObserveSlot(WildEncounter.Clock(game.Clock, state.Delay), slot, out _, out var pose) &&
                        (pose = state.Place(pose)).At.Distance(Here) < (wary > 0 ? 20 : 9) && pose.At.Distance(Here) > .5f)
                        seen.Add((pose.At, MathF.Min(.65f * range.Species.Length + wary, pose.At.Distance(Here) - .4f)));
                }
            }
            foreach (var r in life.Village.Residents)
                if (r.Position.Distance(Here) < 5 && r.Position.Distance(Here) > 1) seen.Add((r.Position, .4f));
            Shunned(seen);
            return seen;
        }

        // Room left round each animal, more after walking into the middle of a flock.
        float wary;

        // An animal on the plate opens the last gate, and it falls shut behind
        // whoever slipped in. The lever beside it opens it for good.
        bool LetOut()
        {
            int bay = plan.Maze.Find(Here);
            float need = Loaded ? 2.3f : Open;
            if (leaving || bay < 0 || plan.Maze.Bays[bay].Ring != Ring.Heart || game[DoorId.Sluice].Lift >= need) return false;
            leaving = true;
            try
            {
                PullLatch();
                // Every pull lifts it by some teeth, and there it holds.
                for (int i = 0; i < 400 && game[DoorId.Sluice].Lift < need && Press(UseAction.Lever); i++) { }
            }
            catch (Blocked) { }
            finally { leaving = false; }
            bool open = game[DoorId.Sluice].Lift >= need;
            Say(open ? "let itself out by the lever" : "is shut in with the gate at " + game[DoorId.Sluice].Lift);
            return open;
        }

        bool leaving;

        void PullLatch()
        {
            Point latch = site.Works.Latch;
            Go(latch + (Here - latch).Unit * .9f, .3f);
            Face(latch, -.25f);
            Press(UseAction.Lever);
        }

        void Go(Point target, float near = .15f, Func<bool> until = null)
        {
            LeaveShop();
            Thaw();
            for (int attempt = 0; attempt < 14; attempt++)
            {
                if (Here.Distance(target) <= near) { wary = 0; return; }
                bool again = false;
                List<Point> way;
                try { way = Way(target); }
                catch (Blocked) when (attempt < 6)
                {
                    if (StepDown() || LetOut() || WadeOut() || StepOut(target)) continue;
                    // Hemmed in by people at a bridge end, say. Step aside and look again.
                    for (int i = 0; i < 20 + attempt * 10; i++)
                    {
                        int bay = plan.Maze.Find(Here);
                        Point aside = bay >= 0 && attempt % 2 == 0 ? (plan.Maze.Bays[bay].At - Here).Unit : Point.Forward(Self.Yaw + attempt * 2.4f);
                        if (!Defend()) Tick(aside * .6f);
                    }
                    continue;
                }
                foreach (var p in way)
                {
                    int stall = 0;
                    float best = float.MaxValue;
                    bool final = p.Distance(target) < .05f;
                    while (Here.Distance(p) > (final ? near : .3f))
                    {
                        if (until != null && until()) return;
                        if (Held) { Tick(); stall = 0; continue; }
                        if (Shelter()) { again = true; break; }
                        if (Defend()) { if (Here.Distance(p) > best + 1.5f) { again = true; break; } continue; }
                        if (Rally()) { stall = 0; if (Here.Distance(p) > best + 1.5f) { again = true; break; } continue; }
                        Point d = p - Here;
                        if (d.Length < best - .02f) { best = d.Length; stall = 0; }
                        else if (++stall > Rules.Hz * 5 / 4) { Say($"held up at {Here} y {Self.Y:F2} before {p}, item {game[BodyId.Tideglass].Position} loaded {Loaded}{Beside()}"); Shoo(); again = true; break; }
                        float pace = d.Length < .9f || Loaded && stage != "Escape" ? 1 : Walking.Sprint;
                        if (Softly() || Hush()) pace = 1;
                        Point walk = d.Unit * MathF.Min(pace, MathF.Max(.12f, d.Length * 6));
                        if (Halt(walk) || Beware(walk)) { Tick(look: d); stall = 0; continue; }
                        Tick(walk, d);
                    }
                    if (again) break;
                }
                if (Here.Distance(target) <= near + .1f) return;
                wary = 0;
                if (StepOut(target)) continue;
                Point flock = default;
                int beasts = 0;
                foreach (var (where, _) in Creatures()) if (where.Distance(Here) < 4) { flock += where; beasts++; }
                if (beasts > 1)
                {
                    // They wait for whoever stands among them. Back out and go round.
                    Point off = Here - flock * (1f / beasts);
                    if (off.Unit.Squared < .5f) off = Point.Forward(Self.Yaw) * -1;
                    Point was = Here;
                    for (int i = 0; i < 70; i++) if (!Defend()) Tick(Dry(off));
                    if (Here.Distance(was) < .5f && plan.Maze.Find(Here) < 0) PushOut();
                    wary = .3f * (attempt + 1);
                    continue;
                }
                // Something soft is in the way. Give it a moment and look again.
                if (Loaded && attempt % 4 == 3) { Tick(verb: Verb.Drop); slips++; return; } // and take it up from another side
                for (int i = 0; i < 12 + attempt * 6; i++)
                    if (!Defend()) Tick((attempt % 2 == 0 ? Point.Forward(Self.Yaw).Right : -Point.Forward(Self.Yaw).Right) * .8f);
            }
            throw new Blocked($"{stage} from {Here} to {target}");
        }

        // In the thick of a herd nobody can back out. They draw back from a
        // shout, so shout, and go wherever that leaves the most room.
        void PushOut()
        {
            Say($"hemmed in by animals at {Here}, shouts and pushes out");
            Point way = default, was = Here;
            for (int i = 0; i < 8 * Rules.Hz && Here.Distance(was) < 4; i++)
            {
                if (Defend()) continue;
                if (i % 15 == 0)
                {
                    var herd = Creatures().Select(c => c.Item1 - Here).Where(d => d.Length < 4).ToList();
                    float Room(Point to) => herd.Where(d => d.Dot(to) > 0).Select(d => MathF.Abs(d.Dot(to.Right))).DefaultIfEmpty(4).Min();
                    way = Enumerable.Range(0, 24).Select(k => Point.Forward(k * MathF.PI / 12)).Where(to => !Shut(Here + to * .6f) && !Shut(Here + to * 1.4f)).OrderByDescending(Room).FirstOrDefault();
                }
                Tick(way, way, verb: i % 45 == 0 ? Verb.Call : Verb.None);
            }
        }

        // No way leads through standing water or into a house, so nobody backs
        // into either. Along the bank or the wall instead, as near to where they meant to go as it allows.
        Point Dry(Point off)
        {
            foreach (float turn in new[] { 0, .5f, -.5f, 1, -1, 1.5f, -1.5f })
            {
                Point way = Point.Forward(off.Yaw + turn);
                if (!Shut(Here + way * .5f) && !Shut(Here + way)) return way;
            }
            return default;
        }

        bool Wet(Point at) => site.Sample(at).Depth > .01f && !site.Port.Bridge.Contains(at) &&
                              !Harbor.OnPier(at) && !Harbor.OnBoat(at, game.Phase) && !Harbor.OnShip(at);

        bool Shut(Point at) => Wet(at) || site.Plots.Any(p => p.Walls.Contains(at, .35f));

        // Pushed in at somebody's door, with no business there: out by it again.
        // From behind its leaf first, and then straight through.
        bool StepOut(Point target)
        {
            foreach (var plot in site.Plots)
            {
                if (!plot.Walls.Contains(Here, 0) || plot.Walls.Contains(target, 0)) continue;
                Point off = plot.Door - plot.Walls.Center;
                Point way = MathF.Abs(off.X) * plot.Walls.Half.Z > MathF.Abs(off.Z) * plot.Walls.Half.X ? new Point(MathF.Sign(off.X), 0) : new Point(0, MathF.Sign(off.Z));
                Say($"leaves the house at {plot.Walls.Center} by its door");
                Walk(plot.Door - way * 1.9f, 150, .25f);
                Walk(plot.Door - way * .6f, 90, .2f);
                return Walk(plot.Door + way * 1.2f, 90, .3f);
            }
            return false;
        }

        // Straight to the nearest bank, for whoever stands in water all the same.
        bool WadeOut()
        {
            if (!Wet(Here)) return false;
            for (float far = .5f; far < 16; far += .5f)
                for (int k = 0; k < 16; k++)
                {
                    Point way = Point.Forward(k * MathF.PI / 8), bank = Here + way * (far + .5f);
                    if (Wet(Here + way * far) || Wet(bank)) continue;
                    Say($"wades out of the water from {Here} to {bank}");
                    return Walk(bank, 90 + (int)(far * 60), .3f);
                }
            return false;
        }

        // Animals that crowd the glass wait for it as it waits for them. They
        // draw back from a shout, and from somebody who stands off for a while.
        void Shoo()
        {
            Point glass = game[BodyId.Tideglass].Position;
            if (!Loaded || !Creatures().Any(c => c.Item1.Distance(glass) < 1.7f)) return;
            for (int i = 0; i < 3 * Rules.Hz; i++)
                if (!Defend()) Tick(look: glass - Here, verb: i % 45 == 0 ? Verb.Call : Verb.None);
        }

        // What stands within arm's reach, for the record of a held-up walk.
        string Beside()
        {
            var near = new List<string>();
            Point at = Here;
            foreach (var s in plan.Spots) if (s.At.Distance(at) < 3 + s.Solid) near.Add($"{s.Kind} {s.At}");
            foreach (var t in plan.Woods.Trunks) if (t.At.Distance(at) < 2.2f) near.Add($"tree {t.At}");
            foreach (var g in Guardians.For(site)) if (g.At.Distance(at) < 4) near.Add($"guardian {g.At}");
            foreach (var r in life.Village.Residents) if (r.Position.Distance(at) < 2.5f) near.Add($"resident {r.Position} {r.Job}");
            foreach (var r in IslandRelief.For(site).Rocks) if (r.Center.Distance(at) < 2 + r.Radius * 1.4f) near.Add($"rock {r.Center} {r.Radius:F1}");
            foreach (var r in IslandRelief.For(site).Timber) if (r.Center.Distance(at) < 4) near.Add($"log {r.Center}");
            for (int i = 0; i < Run.FoeCount; i++) if (Run.Foes[i].Alive && Run.Foes[i].At.Distance(at) < 4) near.Add($"{Run.Foes[i].Kind} {Run.Foes[i].State}");
            foreach (var w in site.Walls) if (w.Contains(at, 1.5f)) near.Add($"wall {w.Center} {w.Half} top {w.Top:F1}");
            foreach (var w in IslandRelief.For(site).Masonry) if (MathF.Abs(w.Center.X - at.X) < w.Bounds.X + 1.5f && MathF.Abs(w.Center.Z - at.Z) < w.Bounds.Z + 1.5f) near.Add($"slab {w.Center} {w.Bounds}");
            foreach (var pl in site.Plots) if (pl.Walls.Contains(at, 1.5f)) near.Add($"house {pl.Walls.Center}");
            foreach (var (where, room) in Creatures()) if (where.Distance(at) < 5) near.Add($"animal {where} {room:F2}");
            foreach (var stone in Stones.For(site, plan).All) if (stone.At.Distance(at) < stone.Radius + 1.5f) near.Add($"stone {stone.At} {stone.Radius:F2}");
            var probe = new List<string>();
            for (int k = 0; k < 8; k++) { Point q = at + Point.Forward(k * MathF.PI / 4) * .13f; probe.Add($"{site.Sample(q).Y - Self.Y:F2}"); }
            near.Add("rise " + string.Join(" ", probe));
            foreach (var (animal, _) in Creatures()) near.Add($"creature {animal}, {animal.Distance(game[BodyId.Tideglass].Position):F2} from the glass");
            for (int k = 0; k < 4; k++) { var b = game[(BodyId)((int)BodyId.Tideglass + k)]; if (b.Position.Distance(at) < 3) near.Add($"body {(BodyId)((int)BodyId.Tideglass + k)} {b.Position}"); }
            var ground = site.Sample(at);
            near.Add($"depth {ground.Depth:F2} floor {ground.Y:F2} bridge {site.Port.Bridge.Center} half {site.Port.Bridge.Half} landing {Harbor.Landing} support {game.Seat(seat).Body.Support} life {Self.Life} online {Self.Online} wading {plan.Pools.Any(o => o.At.Distance(at) < o.Radius)} climb {Me.Climb} speaker {Me.Speaker} page {Me.Page} push {Me.Push} dodge {Me.Dodge} mates {string.Join(" ", Enumerable.Range(1, 3).Select(k => game.Seat(k).Body.Active + " " + game.Seat(k).Body.Position))}");
            return near.Count == 0 ? "" : ", beside " + string.Join(", ", near);
        }

        // Wait for the lane to drop. It clicks before it rises.
        bool Halt(Point walk)
        {
            foreach (var spike in plan.Spikes)
            {
                if (spike.At.Distance(Here) > 5 || spike.Contains(Here, .35f)) continue;
                if (!spike.Contains(Here + walk.Unit * .5f, .4f)) continue;
                if (spike.Beat((ulong)Run.Ticks) > Labyrinth.Contracts.Spikes.Period - Labyrinth.Contracts.Spikes.Up - 24) return true;
            }
            return false;
        }

        void Face(Point at, float pitch = -.3f)
        {
            for (int i = 0; i < 45; i++)
            {
                if (Defend()) continue;
                Point d = at - Here;
                if (MathF.Abs(Arc(d.Yaw - Self.Yaw)) < .01f && MathF.Abs(Self.Pitch - pitch) < .01f) return;
                Tick(look: d, pitch: pitch);
            }
        }

        void Wait(int ticks) { for (int i = 0; i < ticks; i++) if (!Defend()) Tick(); }

        void Until(Func<bool> done, int budget, string what)
        {
            for (int i = 0; i < budget; i++) { if (done()) return; if (!Defend()) Tick(); }
            throw new Blocked(what);
        }

        bool Press(UseAction action)
        {
            for (int i = 0; i < 3 * Rules.Hz; i++)
            {
                if (game.Hint(seat).Action == action) { Tick(verb: Verb.Use); return true; }
                if (!Defend()) Tick();
            }
            Say($"no {action}, offered {game.Hint(seat).Action} {Me.Hint}");
            return false;
        }

        // ------------------------------------------------------------ fighting

        static bool Attacking(in Foe f) => f.State is FoeState.Windup or FoeState.Strike or FoeState.Sweep or FoeState.Slam or FoeState.Charge or FoeState.Leap or FoeState.Swoop;

        // Whether a blow lands within a few ticks if nothing is done.
        bool Landing(in Foe f, float gap)
        {
            var card = Foes.Card(f.Kind);
            float reach = card.Radius + Mechanics.SailorRadius + 1.1f + card.Lunge;
            switch (f.State)
            {
                case FoeState.Windup when f.Kind is FoeKind.Crier or FoeKind.Crawler or FoeKind.FeverSac: return f.Kind == FoeKind.FeverSac && f.Timer <= 2 && gap < 2.8f;
                case FoeState.Windup when Foes.Boss(f.Kind): return false;
                case FoeState.Leap: return f.Timer <= 6 && gap < (Foes.Boss(f.Kind) ? 4.4f : 3.4f);
                case FoeState.Swoop: return gap < 4.8f && (Here - f.At).Dot(Point.Forward(f.Yaw)) > .6f * gap;
                case FoeState.Windup: return f.Kind != FoeKind.Acolyte && f.Timer <= 2 && gap < reach;
                case FoeState.Strike: return gap < reach;
                case FoeState.Sweep:
                case FoeState.Slam: return f.Timer is <= 7 and >= 3 && gap < Foes.Blow(f.Kind, f.State).Reach + .5f;
                case FoeState.Charge: return f.Timer < 0 && gap < 4.6f;
                default: return false;
            }
        }

        int ducked = -1;
        bool ducks;
        // Out of the way of what an acolyte threw. The hand glowed and the
        // stone is slow, so whoever was looking has time for it.
        bool Duck()
        {
            for (int i = 0; i < Run.Missiles.Length; i++)
            {
                var m = Run.Missiles[i];
                if (m.Kind == 0 || m.Owner >= 0) continue;
                Point d = Here - m.At;
                float speed = m.Velocity.Length, ahead = d.Dot(m.Velocity.Unit), off = d.Dot(m.Velocity.Unit.Right);
                if (ahead < 0 || ahead > speed * (Loaded ? .7f : .34f) || MathF.Abs(off) > .8f) continue;
                int thrown = i * 100000 + (Run.Ticks + m.Life) % 100000;
                if (thrown != ducked) { ducked = thrown; ducks = Lucky(habit.Nerve); }
                if (!ducks || Me.Dodge > 0) continue;
                Point side = m.Velocity.Unit.Right * (off < 0 ? -1 : 1);
                bool roll = !Loaded && Me.DodgeWait == 0;
                if (roll) report.Dodges++;
                Tick(side, m.At - Here, roll ? Verb.Dodge : Verb.None);
                return true;
            }
            return false;
        }

        bool Defend()
        {
            if (Self.Life != Condition.Awake) return false;
            bool night = game.Clock >= Rules.Dusk;
            // A drowned glass puts the lamp out by itself, and a press beside it only lights it again for a moment.
            if (!game.Quenched(0) && Me.Lit != (night && Me.Oil > 0)) { Tick(verb: Verb.Lamp); if (++fighting % 900 == 0) Say($"lamp {Me.Lit} oil {Me.Oil} climb {Me.Climb}"); return true; }
            // Nothing can follow a boat, and nobody should step out of one.
            if (game.Phase % Harbor.Crossing != 0 && Harbor.OnBoat(Here, game.Phase)) return false;
            if (Clear() || Shelter() || Statue() || Duck()) return true;
            int best = -1;
            float range = float.MaxValue;
            for (int i = 0; i < Run.FoeCount; i++)
            {
                ref Foe f = ref Run.Foes[i];
                if (!f.Alive || f.Kind == FoeKind.Porter || f.State is FoeState.Rest or FoeState.Prowl or FoeState.Flee || Foes.Hidden(f)) continue;
                float gap = f.At.Distance(Here);
                if (gap > 13 || MathF.Abs(f.Y - Self.Y) > 2.4f) continue;
                if (Landing(f, gap))
                {
                    int tell = i * 1000 + (Run.Ticks + Math.Max(0, (int)f.Timer)) / 45;
                    if (answered / 1000 != i || Math.Abs(answered - tell) > 1) { answered = tell; answer = Lucky(habit.Nerve); }
                    if (answer && Me.Dodge == 0 && Me.DodgeWait == 0 && !Loaded)
                    {
                        Point away = (Here - f.At).Unit, side = away.Right;
                        if (f.State == FoeState.Charge || Foes.Boss(f.Kind)) away = side;
                        else if ((report.Dodges & 1) == 0) away = (away + side).Unit;
                        report.Dodges++;
                        Tick(away, f.At - Here, Verb.Dodge);
                        return true;
                    }
                }
                if (ignored.TryGetValue(i, out int until) && Run.Ticks < until) continue;
                if (!Foes.Boss(f.Kind) && gap > 9 && f.State != FoeState.Chase) continue;
                if (f.Kind == FoeKind.Moth && gap > 3.5f || f.Kind == FoeKind.Sentinel && gap > 4.5f || !Worth(f, gap)) continue;
                if (gap < range) { range = gap; best = i; }
            }
            if (Heal(range) || Aid(range)) return true;
            if (best < 0) { engaged = -1; return false; }
            if (Loaded)
            {
                // Hands full. Put it down only when something is close.
                if (range > (Escorted() ? 2.6f : 5.5f)) return false;
                report.Drops++;
                if (best == 0) report.HunterVisits++;
                Tick(verb: Verb.Drop);
                return true;
            }
            Fight(best, range);
            return true;
        }

        readonly Dictionary<int, int> forsaken = new Dictionary<int, int>(), spent = new Dictionary<int, int>();
        void Fight(int i, float gap)
        {
            Foe f = Run.Foes[i];
            if (engaged != i || quarryHealth != f.Health) { engaged = i; since = Run.Ticks; quarryHealth = f.Health; }
            else if (Run.Ticks - since > 10 * Rules.Hz && !Foes.Boss(f.Kind)) { ignored[i] = Run.Ticks + 20 * Rules.Hz; engaged = -1; }
            // A pack that cannot get here takes turns being the nearest. When
            // nobody has hurt anybody for a while, leave the lot of them.
            int tally = Me.Health;
            for (int k = 0; k < Run.FoeCount; k++) tally = tally * 31 + Run.Foes[k].Health;
            if (tally != lastTally) { lastTally = tally; quiet = Run.Ticks; }
            else if (Run.Ticks - quiet > 25 * Rules.Hz && !Foes.Boss(f.Kind))
            {
                for (int k = 0; k < Run.FoeCount; k++) if (!Foes.Boss(Run.Foes[k].Kind)) ignored[k] = Run.Ticks + 40 * Rules.Hz;
                quiet = Run.Ticks; engaged = -1;
            }
            if (++fighting % 900 == 0) Say($"still fighting {f.Kind} {f.State} {f.Timer} hp {f.Health} at {f.At} gap {gap:F1}, from {Here}, ready {Me.Ready} bay {plan.Maze.Find(Here)} its {plan.Maze.Find(f.At)}");
            // Two on one chain behind bars pick each other up for as long as
            // somebody knocks them down. A minute of that is enough.
            spent[i] = spent.GetValueOrDefault(i) + 1;
            if (spent[i] > 60 * Rules.Hz && !Foes.Boss(f.Kind))
            {
                spent[i] = 0;
                forsaken[i] = forsaken.GetValueOrDefault(i) + 1;
                ignored[i] = Run.Ticks + (20 << Math.Min(4, forsaken[i])) * Rules.Hz;
                engaged = -1;
                Say($"leaves the {f.Kind} at {f.At} alone");
            }
            var card = Foes.Card(f.Kind);
            var arm = Wares.Card(Me.Weapon);
            Point d = f.At - Here;
            // What came down on this very spot lies in no direction, and any blow finds it.
            bool facing = gap < .1f || d.Unit.Dot(Point.Forward(Self.Yaw)) > MathF.Max(.86f, arm.Arc);
            float strike = arm.Reach + card.Radius - .15f;
            // Nothing has landed for a while, so there is a corner in the way.
            // Go right up to it, and if that does not help either, leave it be.
            int idle = Run.Ticks - since;
            if (idle > 8 * Rules.Hz) strike = MathF.Min(strike, card.Radius + 1.1f);
            if (idle > 30 * Rules.Hz && f.Kind != FoeKind.Warden)
            {
                // The second time for longer, and so on. Nobody spends a day on one.
                forsaken[i] = forsaken.GetValueOrDefault(i) + 1;
                ignored[i] = Run.Ticks + (20 << Math.Min(4, forsaken[i])) * Rules.Hz;
                engaged = -1;
            }

            if (Foes.Boss(f.Kind) && Bane(f, i, gap, facing)) return;
            if (Manage(f, i, gap, strike, facing)) return;
            // It is stone while it is watched. Turn away, listen and roll.
            if (f.Kind == FoeKind.Sentinel && Me.Weapon != Ware.Maul && f.State is FoeState.Notice or FoeState.Chase or FoeState.Windup or FoeState.Strike && gap < 5)
            {
                Tick(f.State == FoeState.Windup && !answer ? Free(-d.Unit) * .5f : default, -d);
                return;
            }
            bool danger = Attacking(f) && !(f.State == FoeState.Windup && f.Timer > arm.Windup + 2 && gap < strike && f.Kind != FoeKind.Hunter);
            // Stand close to him and roll at the last moment, or, with no roll
            // ready, get right out of his reach.
            if (f.State is FoeState.Sweep or FoeState.Slam)
                danger = f.Timer > 2 && Me.DodgeWait > f.Timer - 4 && gap < Foes.Blow(f.Kind, f.State).Reach + .4f;
            if (danger && f.Kind != FoeKind.Acolyte && f.Kind != FoeKind.Moth && f.Kind != FoeKind.Rat)
            {
                // Out of reach is the best defence. Stay face to face.
                Point back = f.State is FoeState.Charge or FoeState.Swoop or FoeState.Leap ? d.Unit.Right : -d.Unit;
                Tick(Free(back) * (Foes.Boss(f.Kind) ? Walking.Sprint : 1), d);
                return;
            }
            bool opening = !Foes.Boss(f.Kind) || f.State == FoeState.Exposed || f.State == FoeState.Recover && f.Timer > arm.Windup;
            if (opening && gap < strike && facing && Me.Ready == 0 && Me.Swing == 0) { Tick(d.Unit * .3f, d, Verb.Attack); return; }
            Point goal = gap > strike - .3f ? d.Unit : gap < strike - 1 && Me.Ready > 6 ? Free(-d.Unit) : default;
            // Round whatever is built between the two, not into it.
            bool round = gap > 1.6f && plan.Built.Crosses(Here, Self.Y + .5f, f.At, f.Y + .5f, Run, Run.Ticks, .3f);
            if (gap > 7 || round || Foes.Boss(f.Kind) && plan.Maze.Find(f.At) != plan.Maze.Find(Here))
            {
                var way = Steer(f.At);
                goal = way.Unit;
            }
            else goal = Free(goal);
            Tick(goal * (gap > 4 ? Walking.Sprint : 1), d);
        }

        // Finding out that there is no way takes a search of the whole island,
        // so remember it until one of the two has moved or two seconds are gone.
        (Point From, Point To, int Until) shut;
        (Point To, Point Next, int Until) steered;
        Point Steer(Point to)
        {
            if (Run.Ticks < shut.Until && shut.From.Distance(Here) < .5f && shut.To.Distance(to) < .5f) return to - Here;
            // Three more people who look at the map thirty times a second would take all day.
            if (lead.company.Length > 0 && Run.Ticks < steered.Until && steered.To.Distance(to) < 1 && steered.Next.Distance(Here) > .4f) return steered.Next - Here;
            try { foreach (var p in Way(to)) if (p.Distance(Here) > .4f) { steered = (to, p, Run.Ticks + 12); return p - Here; } }
            catch (Blocked) { shut = (Here, to, Run.Ticks + 2 * Rules.Hz); }
            return to - Here;
        }

        // Keep off the stone while giving ground.
        Point Free(Point way)
        {
            if (way.Squared < .01f) return default;
            foreach (float turn in new[] { 0f, .6f, -.6f, 1.2f, -1.2f, 1.7f, -1.7f })
            {
                Point d = Point.Forward(way.Yaw + turn), at = Here + d * 1.1f;
                bool shut = false;
                foreach (var wall in site.Walls) if (wall.Contains(at, .3f)) { shut = true; break; }
                foreach (var spike in plan.Spikes) shut |= spike.Contains(at, .3f);
                if (!shut) return d * way.Length;
            }
            return default;
        }

        int bane;
        bool Bane(in Foe f, int index, float gap, bool facing)
        {
            Ware feared = index == 1 ? plan.Bane : Foes.Bane(f.Kind);
            int slot = Me.Find(feared);
            if (slot < 0 || !Run.Knows(Mark.Weakness) || Run.Ticks < bane || (index == 1 ? Run.Wary : Run.Minds[index].Clock) > 0 ||
                f.State is FoeState.Exposed or FoeState.Notice or FoeState.Sunk or FoeState.Swoop or FoeState.Leap || Me.Ready > 0) return false;
            if (index != 1 && feared == plan.Bane && Me.Count[slot] < 2) return false; // kept for the greater one
            if (feared != Ware.Handbell && (gap > 8 || gap < 2.5f)) return false;
            if (!facing) { Tick(look: f.At - Here); return true; }
            float pitch = feared == Ware.Handbell ? 0 : f.Y > Self.Y + 1.5f ? .16f : Rules.Clamp((gap - 9) * .05f, -.35f, .1f);
            if (Self.Selected != slot || MathF.Abs(Self.Pitch - pitch) > .05f) { Tick(look: f.At - Here, slot: slot, pitch: pitch); return true; }
            bane = Run.Ticks + 60;
            Tick(look: f.At - Here, verb: Verb.Consume, slot: slot, pitch: pitch);
            return true;
        }

        bool Heal(float threat)
        {
            int missing = Me.Most - Me.Health;
            if (Me.Ready > 0 || Loaded || threat < 2.2f) return false;
            Ware use = Ware.None;
            // Oil is better in the lamp than in a pocket, and rum before a duel than after.
            if (threat > 6 && Me.Oil < RunRules.MostOil - RunRules.Flask && Me.Find(Ware.Flask) >= 0) use = Ware.Flask;
            else if (threat is > 5 and < 16 && Run.Numb[seat] == 0 && !Run.Knows(Mark.WardenDown) && Run.Foes[1].At.Distance(Here) < 16 && Me.Find(Ware.Rum) >= 0) use = Ware.Rum;
            if (use != Ware.None) { Tick(verb: Verb.Consume, slot: Me.Find(use)); return true; }
            if (missing == 0) return false;
            if (Me.Fever > 0 && Me.Find(Ware.Tonic) >= 0) use = Ware.Tonic;
            else if (missing >= 2 && Me.Find(Ware.Bread) >= 0) use = Ware.Bread;
            else if (missing >= 2 && Me.Find(Ware.Broth) >= 0) use = Ware.Broth;
            else if (missing >= 4 && Me.Find(Ware.Honey) >= 0 && threat > 14) use = Ware.Honey;
            else if (missing >= 4 && Me.Find(Ware.Bandage) >= 0) use = Ware.Bandage;
            else if (missing >= 5 && Me.Find(Ware.Tonic) >= 0) use = Ware.Tonic;
            if (use == Ware.None) return false;
            if (threat < 9 && Me.Health > 5) return false;
            int slot = Me.Find(use);
            report.Healed++;
            Tick(verb: Verb.Consume, slot: slot);
            return true;
        }

        // ------------------------------------------------------------ hands

        ServiceBay visiting;

        bool Approach(int i, float extra = .75f)
        {
            Spot s = plan.Spots[i];
            if (s.InShop)
            {
                if (!ServiceBay.TryGet(site, s.Link, out var shop)) throw new Blocked("lost shop lease");
                if (!visiting.Host.Equals(shop.Host))
                {
                    LeaveShop();
                    Go(shop.Approach);
                    Straight(shop.Turn);
                    Straight(shop.Aisle);
                    visiting = shop;
                }
                Straight(shop.Caller);
                Face(shop.Host);
                return Me.HintArg == i;
            }
            Point side = s.Facing.Squared > .1f ? s.Facing : (Here - s.At).Unit;
            float off = s.Solid + extra;
            foreach (Point d in new[] { side, side.Right, -side.Right, (Here - s.At).Unit, -side })
                try
                {
                    Go(s.At + d * off, .35f);
                    Face(s.At);
                    if (s.Kind == SpotKind.Person && s.Arg == (byte)Person.Sedge && plan.Hut is WoodlandHut hut &&
                        hut.Inside(Here) && Run.Host.Step > 0)
                    {
                        if (Me.Hint == RunHint.Ring && Me.HintArg == hut.Index) Tick(verb: Verb.Use);
                        for (int k = 0; k <= HutLife.Asleep && Run.Host.Step > 0; ++k) Wait(1);
                        if (Run.Host.Step > 0) Say($"Sedge stopped in the aisle at {Run.Host.At(hut)}");
                    }
                    if (Me.HintArg == i) return true;
                }
                catch (Blocked) { }
            Say($"cannot reach {s.Kind} at {s.At}");
            return false;
        }

        void Search(int i)
        {
            if (plan.Lookout is TimberLookout watch && watch.Index == i) { SearchLookout(watch); return; }
            if (!Approach(i)) return;
            if (Me.Hint is RunHint.Cut or RunHint.Burn || Me.Hint == RunHint.Tear && Me.Health > 6) { Tick(verb: Verb.Use); Wait(6); Face(plan.Spots[i].At); }
            for (int n = 0; n < 5 && Me.HintArg == i && Me.Hint == RunHint.Search; n++)
            {
                Tick(verb: Verb.Use);
                Wait(6);
                Face(plan.Spots[i].At);
            }
        }

        int Find(SpotKind kind, int arg = -1, Ring? ring = null)
        {
            for (int i = 0; i < plan.Spots.Count; i++)
                if (plan.Spots[i].Kind == kind && (arg < 0 || plan.Spots[i].Arg == arg) && (ring == null || plan.Spots[i].Ring == ring)) return i;
            return -1;
        }

        bool Meet(Person who)
        {
            int i = Find(SpotKind.Person, (int)who);
            if (i < 0 || !Approach(i, 1f) || Me.Hint != RunHint.Talk) return false;
            Tick(verb: Verb.Use);
            Wait(12);
            return Me.Speaker == i;
        }

        // Picks the first allowed reply that matches, the way a finger would.
        bool Reply(Func<Choice, bool> wanted)
        {
            if (Me.Page == Talk.None) return false;
            for (int n = 0; n < 4; n++)
            {
                int at = Run.Reply(Me.Page, n);
                if (at < 0) return false;
                if (!wanted(plan.Read(Me.Page).Choices[at])) continue;
                Tick(slot: n);
                if (Me.Hint != RunHint.Choose) return false;
                Tick(verb: Verb.Use, slot: n);
                Wait(8);
                return true;
            }
            return false;
        }

        bool Turnto(Talk page) => Reply(c => c.Next == page && c.Cost == 0 && c.Take == Ware.None);
        bool Buy(Ware ware) => Me.Fits(ware) && Reply(c => c.Give == ware && c.Cost > 0);
        void LeaveShop()
        {
            if (!visiting.Fitted) return;
            Straight(visiting.Aisle);
            Straight(visiting.Turn);
            Straight(visiting.Approach);
            visiting = default;
        }

        void Leave()
        {
            LeaveShop();
            for (int i = 0; i < 4 && Me.Speaker >= 0; i++)
            {
                Point back = -Point.Forward(Self.Yaw);
                for (int k = 0; k < 24 && Me.Speaker >= 0; k++) if (!Defend()) Tick(back);
            }
        }
        void Read(int i)
        {
            if (i < 0 || !Approach(i, 1f) || Me.Hint != RunHint.Read) return;
            Tick(verb: Verb.Use);
            Wait(60);
            Tick(verb: Verb.Use);
        }

        // ------------------------------------------------------------ the run

        void Voyage()
        {
            Enter("Crossing");
            if (Duelling) { Equip(); Enthrone(); }
            Embark();
            Gather();
            Press(UseAction.Ashore);
            Until(() => game.Phase == Harbor.Crossing, 2 * Harbor.Crossing, "launch");
            if (Harbor.Davits && input.Length > 1)
            {
                // Use the port side of the brow while the opposite
                // passenger is still sitting on the starboard bench.
                Straight(Harbor.Berth + new Point(PortLane, .617f));
                Straight(Harbor.Berth + new Point(PortLane, 1.28f));
            }
            Straight(Harbor.Landing);
            if (Harbor.Davits)
                Until(() => landed == (1 << input.Length) - 1, 6 * Rules.Hz, "crew stepping onto the pier");
            if (habit.Prepare) { Toll(); Prepare(); }
            if (habit.Explore && plan.Edition > 1) { Favours(); Company(); Thaw(200 * Rules.Hz); }
            Enter("March");
            if (game.Clock > Rules.Dusk - 60 * Rules.Hz) Camp();
            var door = site.Works.Entrance;
            Go(door.Along(-3), .4f);
            Go(door.Along(4), .6f);
            Hedge();
            Stone();
            Heart();
            Escape();
        }

        void Embark()
        {
            if (!Harbor.Davits) { Straight(Harbor.Boat(0) + new Point(-.28f, 1)); return; }
            Straight(Harbor.Ship + new Point(-1, 2.16f));
            Straight(Harbor.Ship + new Point(-1.02f, Tender.Station));
            Straight(Harbor.Boat(0));
            if (input.Length > 1)
            {
                Straight(Thwart(0));
                Face(Thwart(1), -.08f);
            }
        }

        void BackOnDeck()
        {
            if (Harbor.Davits)
            {
                Point opening = Harbor.Ship + new Point(-1.79f, Tender.Station);
                Face(opening, -.08f);
                Wait(15);
                Straight(opening);
                Straight(Harbor.Ship + new Point(-1.39f, 2.42f));
            }
            Straight(Harbor.Ship + new Point(.58f, 4));
        }

        void Straight(Point to)
        {
            for (int i = 0; i < 900 && Here.Distance(to) > .08f; i++)
            {
                Point d = to - Here;
                Tick(d.Unit * MathF.Min(1, d.Length * 6), d);
            }
            // A near miss at a shop can still leave its counter in
            // reach. At a gate or thwart it can block another sailor.
            float reach = Harbor.Davits && (stage is "Crossing" or "Launch") ? .08f : .5f;
            if (Here.Distance(to) > reach) throw new Blocked($"{stage} straight from {Here} y {Self.Y:F2} to {to}, support {game.Seat(seat).Body.Support}, phase {game.Phase}, loaded {Loaded}{Beside()}");
        }

        // Out of the water, along the pier, and ring for the launch.
        void Ashore()
        {
            for (int attempt = 0; attempt < 6 && Here.Distance(Harbor.Landing) > .3f; attempt++)
                foreach (var p in Labyrinth.Tests.Journey.Passages.Swim(site, Here, game.Phase).Route(Here, Harbor.Landing))
                {
                    float best = float.MaxValue;
                    int stall = 0;
                    while (Here.Distance(p) > .2f && stall < 45)
                    {
                        Point d = p - Here;
                        if (d.Length < best - .02f) { best = d.Length; stall = 0; } else stall++;
                        Tick(d.Unit * MathF.Min(1, d.Length * 6), d);
                    }
                    if (stall < 45) continue;
                    for (int i = 0; i < 12; i++) Tick((p - Here).Unit.Right * (attempt % 2 == 0 ? .7f : -.7f)); // round the cask
                    break;
                }
            Straight(Harbor.Landing);
            if (game.Phase == Harbor.Crossing) return;
            Straight(Harbor.Recall(0));
            Press(UseAction.Recall);
            Until(() => game.Phase == Harbor.Crossing, 2 * Harbor.Crossing, "the launch to come back");
        }

        // Falls out of the launch half way home, and has to get back aboard by hand.
        internal float Castaway()
        {
            Embark();
            Press(UseAction.Ashore);
            Until(() => game.Phase == Harbor.Crossing, 2 * Harbor.Crossing, "launch");
            Press(UseAction.Home);
            Until(() => game.Phase >= Harbor.Crossing * 3 / 2, Harbor.Crossing, "half way");
            for (int i = 0; i < 300 && Harbor.OnBoat(Here, game.Phase); i++) Tick(new Point(1, 0), new Point(1, 0), i % 40 == 20 ? Verb.Dodge : Verb.None);
            if (Harbor.OnBoat(Here, game.Phase)) return 0;
            Until(() => game.Phase == 0, 2 * Harbor.Crossing, "the launch to leave");
            int start = report.Ticks;
            Ashore();
            float took = (report.Ticks - start) * Rules.Seconds;
            Straight(Harbor.Berth);
            Press(UseAction.Home);
            Until(() => game.Phase == 0, 2 * Harbor.Crossing, "home berth");
            BackOnDeck();
            return took;
        }

        void Camp()
        {
            Go(Harbor.Landing, .4f);
            Say("camps");
            for (int i = 0; i < 40 * Rules.Hz && !game.CanSleep(0); i++) if (!Defend()) Tick();
            byte day = Run.Day;
            Tick(verb: Verb.Sleep);
            for (int i = 0; i < Rules.Day && Run.Day == day; i++) Tick();
            Say("slept");
        }

        IEnumerable<int> Nearest(Func<Spot, bool> wanted)
        {
            var left = Enumerable.Range(0, plan.Spots.Count).Where(i => wanted(plan.Spots[i])).ToList();
            while (left.Count > 0)
            {
                int next = left.OrderBy(i => plan.Spots[i].At.Distance(Here)).First();
                left.Remove(next);
                yield return next;
            }
        }

        void Prepare()
        {
            Enter("Forage");
            foreach (int i in Nearest(s => s.Ring == Ring.None && (s.Holds || s.Kind is SpotKind.Shrine or SpotKind.Mural)))
            {
                if (game.Clock > Rules.Dusk - 100 * Rules.Hz) break;
                Spot s = plan.Spots[i];
                if (s.Holds) Search(i);
                else if (s.Kind == SpotKind.Mural) Read(i);
                else if (Approach(i) && Me.Hint == RunHint.Offer) Tick(verb: Verb.Use);
            }
            Enter("Town");
            if (Meet(Person.Sedge) && !Run.Knows(Mark.Weakness))
            {
                if (Turnto(Talk.SedgeAsk) && Reply(c => c.Set == Mark.Weakness)) Say("learned the weakness"); 
                if (Me.Page == Talk.SedgeTell) Turnto(Talk.Sedge);
                if (Me.Page != Talk.Sedge) Turnto(Talk.Sedge);
                if (plan.Bane != Ware.Firepot && Turnto(Talk.SedgeShop)) for (int k = 0; k < 2; k++) if (Me.Find(plan.Bane) < 0 || Me.Count[Me.Find(plan.Bane)] < 2) Buy(plan.Bane);
            }
            Leave();
            if (Meet(Person.Healer) && Me.Find(Ware.Moonwort) >= 0 && Turnto(Talk.HealerJob) && Reply(c => c.Take == Ware.Moonwort))
            {
                Reply(c => c.Set == Mark.Weakness);
                Say("paid the healer in moonwort");
            }
            Leave();
            if (Meet(Person.Smith))
            {
                if (Me.Find(Ware.Hammerhead) >= 0 && Turnto(Talk.SmithJob)) Reply(c => c.Give == Ware.Maul);
                else if (Turnto(Talk.SmithArms) && Me.Weapon == Ware.Knife)
                {
                    // What one lays down for something better, the next one takes up.
                    foreach (var mate in company) if (mate.Me.Weapon == Ware.Knife && Run.Coins >= 20) Buy(Ware.Spear);
                    if (!Buy(Ware.Axe)) Buy(Ware.Spear);
                }
                Leave();
                Handover();
                if (Me.Armour == Ware.None && Run.Coins >= 7 && Meet(Person.Smith) && Turnto(Talk.SmithArmour)) { if (!Buy(Ware.Mail)) Buy(Ware.Jerkin); }
            }
            Leave();
            if (Run.Knows(Mark.Weakness) && plan.Bane == Ware.Firepot && Meet(Person.Builder)) { Buy(Ware.Firepot); Buy(Ware.Firepot); }
            Leave();
            if (Run.Coins >= 3 && Meet(Person.Healer)) while (Run.Coins >= 3 && Buy(Ware.Bandage)) { }
            Leave();
            Share();
        }

        void Loot(Ring ring)
        {
            var wanted = habit.Explore ? 99 : 0;
            if (habit.Explore) Wander(ring);
            foreach (int i in Nearest(s => s.Ring == ring && (s.Holds || s.Kind is SpotKind.Mural)).Take(wanted).ToList())
            {
                Recover(ring);
                Share();
                Spot s = plan.Spots[i];
                if (seat > 0 && Run.Has(i, RunState.Opened)) continue; // the last leader had it
                if (s.Kind == SpotKind.TurnCoffer || plan.Lofts.Any(l => l.Chest == i)) continue;
                if (s.Kind == SpotKind.KeyCoffer && Me.Find(Ware.Key) < 0 || s.Kind == SpotKind.RuneCoffer && !Runes(ring) ||
                    s.Kind == SpotKind.BellCoffer && !Bells(ring) || s.Kind == SpotKind.Prize && !Solve(s.Link)) continue;
                if (s.Kind == SpotKind.Grave && !Unearth(i)) continue;
                if (s.Kind == SpotKind.Mural) Read(i); else Search(i);
            }
            foreach (var kind in new[] { SpotKind.Hearth, SpotKind.Brazier })
            {
                int fire = Find(kind, ring: ring);
                if (fire < 0 || !habit.Explore || Me.Health >= Me.Most || Run.Has(fire, RunState.Warmed) || kind == SpotKind.Brazier && !Solve(plan.Spots[fire].Link)) continue;
                if (!Approach(fire) || Me.Hint != RunHint.Warm) continue;
                Tick(verb: Verb.Use);
                Say("warmed up");
            }
            if (habit.Explore) Breathe(ring);
        }

        bool Runes(Ring ring)
        {
            if (Run.Knows(Mark.RunesOpen)) return true;
            if (!Run.Knows(Mark.Runes)) return false;
            for (int k = 0; k < 3; k++)
            {
                int i = Find(SpotKind.Rune, k);
                if (i < 0 || !Approach(i)) return false;
                for (int n = 0; n < 4 && Run.Dials[k] != plan.Rune(k); n++) { Tick(verb: Verb.Use); Wait(5); }
            }
            if (Run.Knows(Mark.RunesOpen)) Say("solved the pillars");
            return Run.Knows(Mark.RunesOpen);
        }

        bool Bells(Ring ring)
        {
            if (Run.Knows(Mark.BellsOpen)) return true;
            int chime = Find(SpotKind.Chime);
            if (chime < 0 || !Approach(chime) || Me.Hint != RunHint.Listen) return false;
            Tick(verb: Verb.Use);
            var heard = new List<int>();
            for (int i = 0; i < 150; i++)
            {
                if (!Defend()) Tick();
                foreach (var e in game.Events) if (e.Kind == VoyageEventKind.Chimed && e.Seat < 0 && Run.ChimePlay > 0) heard.Add(e.Target);
            }
            foreach (int bell in heard.Take(4)) if (Approach(Find(SpotKind.Bell, bell)) && Me.Hint == RunHint.Ring) { Tick(verb: Verb.Use); Wait(4); }
            Say(Run.Knows(Mark.BellsOpen) ? "solved the bells" : $"failed the bells after {string.Join(" ", heard)}");
            return Run.Knows(Mark.BellsOpen);
        }

        void Hedge()
        {
            Enter("Hedge");
            Unbar(Ring.Hedge);
            Loot(Ring.Hedge);
            if (habit.Explore) Barter(Ring.Hedge);
            Enter("Sledge");
            var w = site.Works;
            Point axis = (w.Pan - w.Ballast).Unit;
            for (int attempt = 0; attempt < 8 && !game.Caught; attempt++)
            {
                // The lock wants the stone and the person. See the fight out first.
                for (int i = 0; i < 40 * Rules.Hz && Defend(); i++) { }
                Point stone = game[BodyId.Ballast].Position;
                Go(stone - axis * (game[BodyId.Ballast].On(Support.Pan) ? 2.4f : 1.55f), .12f);
                Point end = w.Pan - axis * (Mechanics.SailorRadius + Mechanics.BallastHalf);
                for (int i = 0; i < 25 * Rules.Hz && Here.Distance(end) > .06f; i++)
                {
                    if (Defend()) { if ((Here - end).Dot(axis.Right) is > .4f or < -.4f) break; continue; }
                    Point d = end - Here;
                    Tick(d.Unit * MathF.Min(1, d.Length * 6), axis);
                }
                for (int i = 0; i < 10 * Rules.Hz && !game.Caught; i++)
                    if (Defend()) { if (Here.Distance(end) > 1) break; } else Tick();
            }
            if (!game.Caught) throw new Blocked($"weight lock, stone {game[BodyId.Ballast].Position} from {w.Ballast} on {game[BodyId.Ballast].Support}, pan {w.Pan}, me {Here}{Beside()}");
            Until(() => game[DoorId.Lock].Lift >= Open, 10 * Rules.Hz, "lock lift");
            Say("opened the weight lock");
            Go(w.Lock.Along(3.5f), .5f);
        }

        // Whatever is left in the purse has nowhere else to go.
        void Spend(bool hurt = false)
        {
            if (Run.Coins < 8 || !Meet(Person.Quint)) return;
            int had = Run.Coins;
            if (hurt && Turnto(Talk.QuintSmall)) { for (int i = 0; i < 3 && Run.Coins >= 5 && Buy(Ware.Bandage); i++) { } Turnto(Talk.Quint); }
            if (Me.Weapon == Ware.Knife || Me.WeaponWear > Wares.Card(Me.Weapon).Wear * .7f)
                if (Turnto(Talk.QuintSteel)) { if (!Buy(Ware.Axe)) Buy(Ware.Spear); Turnto(Talk.Quint); }
            if (!Run.Knows(Mark.Weakness) && Reply(c => c.Set == Mark.Weakness)) Turnto(Talk.Quint);
            // For the way out: something whole to wear, and the charm.
            if (Turnto(Talk.QuintOut))
            {
                if (Me.Armour != Ware.Mail) Buy(Ware.Mail);
                if (Me.ArmourWear + Me.WeaponWear > 9) Reply(c => c.Deed == Deed.Repair);
                Buy(Ware.Charm);
                Turnto(Talk.Quint);
            }
            if (Me.Edge == 0 && Me.Weapon != Ware.Knife && Turnto(Talk.QuintSteel)) { Reply(c => c.Deed == Deed.Sharpen); Turnto(Talk.Quint); }
            if (Turnto(Talk.QuintSmall)) while (Run.Coins >= 5 && Buy(Ware.Bandage)) { }
            Say($"spent {had - Run.Coins} with Quint and now has {Kit()}");
            Leave();
            Treat();
            Share();
        }

        void Stone()
        {
            Enter("Stone");
            Unbar(Ring.Stone);
            Loot(Ring.Stone);
            if (habit.Explore) { Barter(Ring.Stone); Spend(); Breathe(Ring.Stone); }
            Enter("Sluice");
            Barrel();
            Say("opened the sluice");
        }

        // Anything heavy opens it, a stray animal too, until it steps off.
        void Barrel()
        {
            var w = site.Works;
            for (int attempt = 0; attempt < 5 && game[DoorId.Sluice].Lift < Open; attempt++)
            {
                Point barrel = game[BodyId.Barrel].Position, axis = (w.Plate - barrel).Unit;
                if (!game[BodyId.Barrel].On(Support.Plate))
                {
                    Go(barrel - axis * 1.3f, .15f);
                    Face(barrel, -.45f);
                    if (!Press(UseAction.TakeBarrel)) continue;
                    Point end = w.Plate - axis * 1.4f;
                    for (int i = 0; i < 20 * Rules.Hz && Here.Distance(end) > .06f && game.Holder == seat; i++)
                    {
                        Point d = end - Here;
                        Tick(d.Unit * MathF.Min(1, d.Length * 6), axis);
                    }
                    for (int i = 0; i < 15; i++) Tick();
                    if (game.Holder == seat) Press(UseAction.ReleaseBarrel);
                }
                for (int i = 0; i < 8 * Rules.Hz && game[DoorId.Sluice].Lift < Open; i++) if (!Defend()) Tick();
            }
            if (game[DoorId.Sluice].Lift < Open) throw new Blocked("sluice");
        }

        void Heart()
        {
            var w = site.Works;
            if (habit.Explore)
                for (int i = 0; i < 4 && Me.Health <= Me.Most - 2; i++) { byte was = Me.Health; Wait(24); if (Me.Health == was) break; }
            Enter("Warden");
            report.Boss = Foes.Card(plan.Boss).Name;
            report.Arrival = $"{Me.Health}/{Me.Most} health, {Run.Coins} coins, {Kit()}";
            int start = Run.Ticks, waited = 0;
            Regroup(7, 40);
            for (int attempt = 0; w.Sluice.Along(4).Distance(Here) > 1; attempt++)
                try { Go(w.Sluice.Along(4), .6f); }
                catch (Blocked) when (attempt < 3 && game[DoorId.Sluice].Lift < Open) { Barrel(); }
            while (!Run.Knows(Mark.WardenDown))
            {
                if (Defend()) waited = 0;
                else
                {
                    // Neither may stand at the door for ever. Somebody has to walk in.
                    if (++waited > 4 * Rules.Hz) { waited = 0; Go(plan.Arena, 3.5f, () => Run.Foes[1].At.Distance(Here) < 5); }
                    else if (Here.Distance(plan.Arena) > 4) Go(plan.Arena, 3.5f, () => Run.Foes[1].State != FoeState.Rest);
                    Tick();
                    if (++fighting % 900 == 0) { Foe f = Run.Foes[1]; Say($"idle, warden {f.State} {f.Timer} hp {f.Health} at {f.At} y {f.Y:F1}, me {Here} {Self.Y:F1} bay {plan.Maze.Find(Here)}"); }
                }
                if (Run.Ticks - start > 12 * 60 * Rules.Hz) throw new Blocked("the Warden never fell");
            }
            Say($"beat {report.Boss} in {(Run.Ticks - start) / Rules.Hz} s");
            Enter("Chest");
            if (Duelling) throw new RunOver("beaten");
            Loot(Ring.Heart);
            if (!game.Latched) PullLatch();
            Point front = JourneyDriver.ChestApproach(site);
            Go(w.Chest + front * 1.25f, .1f);
            Face(w.Chest, -.64f);
            Press(UseAction.Unseal);
            Until(() => game.Lid == Harbor.Open, 2 * Harbor.Open, "lid");
            float half = front.Dot(w.Sluice.Outward) < -.5f ? Chest.Half.Z : Chest.Half.X;
            Point stance = w.Chest + front * (half + Mechanics.SailorRadius + .04f);
            // Somebody who is struck while bending over it steps up to it again.
            for (int attempt = 0; attempt < 6 && !Loaded; attempt++)
            {
                if (attempt > 0) { for (int i = 0; i < 40 * Rules.Hz && Defend(); i++) { } Go(w.Chest + front * 1.25f, .1f); }
                for (int i = 0; i < 60 && Here.Distance(stance) > .05f; i++) { Point d = stance - Here; Tick(d.Unit * MathF.Min(1, d.Length * 6), -front, pitch: -.64f); }
                Face(w.Chest, -.64f);
                Press(UseAction.Lift);
                for (int i = 0; i < Rules.Hz; i++) Tick(look: -front, pitch: -.64f);
            }
            if (!Loaded) throw new Blocked("the lift");
            for (int i = 0; i < 90 && Here.Distance(w.Chest) < JourneyDriver.WithdrawMetres && Loaded; i++) Tick(front, -front);
        }

        void Escape()
        {
            Enter("Escape");
            int lost = 0;
            int start = Run.Ticks;
            while (true)
            {
                if (!Loaded && !Regrip()) continue;
                if (Here.Distance(Harbor.Landing) < 1.2f || Harbor.OnPier(Here)) break;
                if (Run.Ticks - start > 40 * 60 * Rules.Hz) throw new Blocked("the way home");
                // The outer gate may still be rising, or something may stand
                // in the only gap. Look again before calling it shut.
                try { if (habit.Explore) while (Loaded && OverWall(Harbor.Landing)) { } Go(Harbor.Landing, .4f, () => !Loaded); lost = 0; }
                catch (Blocked e) when (++lost < 12) { if (lost == 3) Say(e.Message + Beside()); Wait(45); }
            }
            Enter("Launch");
            for (int trip = 0; ; trip++)
            {
                while (!(Loaded && Here.Distance(Harbor.Berth) < .3f))
                {
                    if (!Loaded && !Regrip()) continue;
                    if (Here.Distance(Harbor.Landing) > 1.5f && !Harbor.OnPier(Here)) { Go(Harbor.Landing, .4f, () => !Loaded); continue; }
                    // Line up with the planks first. There are casks at the landing.
                    try { if (MathF.Abs(Here.X - Harbor.Landing.X) > .25f && !Harbor.OnBoat(Here, game.Phase)) Straight(new Point(Harbor.Landing.X, Here.Z)); Straight(Harbor.Berth); }
                    catch (Blocked) when (++lost < 24) { Tick(verb: Verb.Drop); }
                }
                if (trip == 0) Say($"reached the launch {(Run.Ticks - start) / Rules.Hz} s after waking the maze");
                GatherAtPier();
                Press(UseAction.Home);
                Until(() => game.Phase == 0, 2 * Harbor.Crossing, "home berth");
                if (Harbor.OnBoat(Here, 0)) break;
                if (trip == 3) throw new Blocked("overboard again");
                Say("overboard");
                Ashore();
            }
            FinishPassage();
        }

        // A carrier can fall on the water. Their successor can pick
        // up the same glass aboard and still walk it through the gate.
        void FinishPassage()
        {
            if (game.Phase > Harbor.Crossing)
                Until(() => game.Phase == 0, Harbor.Crossing, "recovered passage");
            // The glass sweeps the starboard aft seat as we turn.
            // Let its occupant step through the gate first.
            int first = seat + 1;
            if (Harbor.Davits && first < input.Length && game[first].Active &&
                game[first].Position.Distance(Harbor.Boat(0) + ReturnPlace(1)) < .15f)
            {
                lead.precede = first;
                Until(() => !game[first].Active || game[first].Position.X - Harbor.Boat(0).X > 2,
                    4 * Rules.Hz, "making room to turn the glass");
            }
            if (!Loaded)
            {
                if (Harbor.OnBoat(Here, 0)) Straight(Harbor.Boat(0));
                int start = report.Ticks;
                while (!Loaded)
                {
                    if (report.Ticks - start > 12 * Rules.Hz) throw new Blocked("recovering the glass aboard");
                    int was = report.Ticks;
                    Regrip();
                    if (report.Ticks == was) Tick();
                }
            }
            if (Harbor.OnBoat(Here, 0)) BackOnDeck();
            else Straight(Harbor.Ship + new Point(.58f, 4));
            ClearTheGate();
            Face(Harbor.Cradle, -.62f);
            Press(UseAction.Stow);
            Until(() => game.Won, 5 * Rules.Hz, "the cradle");
        }

        int slips; // tries in a row from sides where something was in the way
        bool Regrip()
        {
            if (Defend()) return false;
            Body item = game[BodyId.Tideglass];
            // Two metres off over a wall is not near it. Round by the ways to the
            // court it lies in, as anybody would.
            int court = plan.Maze.Find(item.Position);
            if (court >= 0 && Walled(Here, item.Position))
                try { Go(plan.Maze.Bays[court].At, .8f); } catch (Blocked) { }
            if (Fetch(item)) return true;
            Point d = Here - item.Position;
            // From where they stand, as anybody would try first, and then from
            // a side with room to stand on.
            if (d.Length < 1.2f && MathF.Abs(Self.Y - item.Y) < 1) Face(item.Position, -.7f);
            // It may lie up or down a stair, where only a straight step leads.
            for (int t = 0; t < 45 && slips == 0 && d.Length < 4 && game.Hint(seat).Action != UseAction.Lift; t++)
            {
                if (Defend()) return false;
                Point to = game[BodyId.Tideglass].Position - Here;
                Tick(to.Unit, to, pitch: -.7f);
            }
            // Or a step to one side, or back to where they came from.
            if (slips == 0 && (Here - item.Position).Length < 2.5f)
                foreach (Point stand in Enumerable.Range(0, 12).Select(k => item.Position + Point.Forward(k * MathF.PI / 6) * .85f)
                             .Where(p => !plan.Built.Inside(p, item.Y, item.Y + 1.6f, .3f, Run, Run.Ticks)).OrderBy(p => p.Distance(Here)).ToList())
                    for (int t = 0; t < 24 && game.Hint(seat).Action != UseAction.Lift && Here.Distance(stand) > .1f; t++)
                    {
                        if (Defend()) return false;
                        Tick((stand - Here).Unit * MathF.Min(1, Here.Distance(stand) * 4), item.Position - Here, pitch: -.7f);
                    }
            if (game.Hint(seat).Action == UseAction.Lift) return Lift();
            float yaw = d.Yaw;
            for (int turn = 0; turn < 6; turn++)
            {
                if (d.Length < .9f || slips + turn > 0) d = Point.Forward(yaw + (slips + turn) * 1.1f);
                Point stand = item.Position + d.Unit * .85f;
                if (!Walled(stand, item.Position) && !plan.Built.Inside(stand, item.Y, item.Y + 1.6f, .32f, Run, Run.Ticks)) break;
            }
            try { Go(item.Position + d.Unit * .85f, .2f, () => Loaded); }
            catch (Blocked) when (slips % 6 != 0) { slips++; return false; }
            catch (Blocked) { }
            Face(item.Position, -.7f);
            if (++fighting % 900 == 0) Say($"cannot lift {game.Grip} at {game[BodyId.Tideglass].Position} y {game[BodyId.Tideglass].Y:F2} from {Here} y {Self.Y:F2}, offered {game.Hint(seat, out var why).Action} {why}{Beside()}");
            if (game.Hint(seat).Action != UseAction.Lift) { slips++; if (!Defend()) Tick((item.Position - Here).Unit * .4f, item.Position - Here); return false; }
            return Lift();
        }

        // Whether the old masonry stands between two places.
        bool Walled(Point a, Point b) => Enumerable.Range(0, 21).Any(k => site.Walls.Any(w => w.Contains(a + (b - a) * (k * .05f), 0)));

        bool Lift()
        {
            Tick(verb: Verb.Use);
            for (int i = 0; i < Harbor.ReachDuration + 4 && !Loaded; i++) Tick();
            if (Loaded) slips = 0; else slips++;
            return Loaded;
        }

        public void Dispose()
        {
            Dismiss();
            game.Dispose();
        }
    }
}

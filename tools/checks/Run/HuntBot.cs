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
        internal int Ticks, Day, Dodges, Blows, Hurts, Healed, Kills, Coins, HunterVisits, Drops;
        internal readonly List<string> Log = new List<string>();
        internal readonly Dictionary<string, int> Stage = new Dictionary<string, int>();
        internal readonly Dictionary<string, int> Harm = new Dictionary<string, int>();
        internal float Minutes => Ticks * Rules.Seconds / 60;
    }

    // One player with a map of the walls, legal inputs and no privileges in
    // the authority. It reads the same state that a screen would show.
    internal sealed class HuntBot : IDisposable
    {
        sealed class RunOver : Exception { internal RunOver(string why) : base(why) { } }
        sealed class Blocked : Exception { internal Blocked(string why) : base(why) { } }

        const float Turn = 7f * Rules.Seconds, Open = 2.0f;
        readonly Habits habit;
        readonly HuntReport report;
        readonly VillageLife life = new VillageLife();
        readonly Expedition game;
        readonly IIsland site;
        readonly RunPlan plan;
        readonly Command[] input = new Command[1];
        readonly Dictionary<(float, bool), Passages> maps = new Dictionary<(float, bool), Passages>();
        readonly Dictionary<int, int> ignored = new Dictionary<int, int>();
        ulong rolls;
        int answered = -1, engaged = -1, since, quarryHealth, fighting;
        bool answer;
        byte health;
        string stage = "Deck";

        RunState Run => game.Hunt;
        Vital Me => Run.Crew[0];
        Sailor Self => game[0];
        Point Here => game[0].Position;
        Harbor Harbor => game.Harbor;
        bool Loaded => game.HeldBy(0);

        internal HuntBot(Chart chart, bool second, Habits habit)
        {
            this.habit = habit;
            var a = second ? chart.Second : chart.First;
            site = a;
            game = new Expedition(a, second ? chart.First : chart.Second, new SurveyContacts(yielding: true), life, hunt: true);
            plan = game.HuntPlan;
            game.Join(0);
            health = Me.Health;
            report = new HuntReport { Seed = a.Seed, Habit = habit.Name };
        }

        internal HuntReport Play()
        {
            try { Voyage(); }
            catch (RunOver e) { report.End = e.Message; }
            catch (Blocked e) { report.End = "STUCK " + e.Message; report.Stuck = true; }
            catch (InvalidDataException e) { report.End = "STUCK " + e.Message; report.Stuck = true; }
            report.Won = game.Won;
            report.Day = Run.Day;
            report.Kills = Me.Kills;
            report.Coins = Run.Coins;
            report.Where = stage;
            return report;
        }

        void Say(string line) => report.Log.Add(
            $"{game.Tick / (float)Rules.Hz / 60,5:F1} day {Run.Day} hp {Me.Health,2}/{Me.Most} coins {Run.Coins,3} {stage}: {line}");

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
            if (look is Point d && d.Squared > .0001f)
                yaw += Rules.Clamp(Arc(d.Yaw - yaw), -Turn, Turn);
            float tilt = p.Pitch + Rules.Clamp(pitch - p.Pitch, -Turn, Turn);
            input[0] = new Command(p.Ack + 1, walk, yaw, tilt, verb, (byte)(slot < 0 ? p.Selected : slot));
            if (!input[0].Valid) throw new InvalidOperationException("Illegal input " + walk.Length);
            if (!game.Step(input)) throw new InvalidOperationException("Authority stopped");
            report.Ticks++;
            report.Stage[stage] = report.Stage.GetValueOrDefault(stage) + 1;
            foreach (var e in game.Events)
            {
                if (e.Kind == VoyageEventKind.Struck && e.Seat == 0)
                {
                    report.Hurts++;
                    string by = Cause((byte)e.Target);
                    int lost = Math.Max(0, health - Me.Health);
                    report.Harm[by] = report.Harm.GetValueOrDefault(by) + lost;
                    Say($"hurt {lost} by {by}");
                }
                if (e.Kind == VoyageEventKind.Hit && e.Seat == 0) report.Blows++;
                if (e.Kind == VoyageEventKind.Felled && e.Seat == 0) Say($"felled {Foes.Card(Run.Foes[e.Target].Kind).Name}");
                if (e.Kind == VoyageEventKind.Dawn) Say("dawn");
                if (e.Kind == VoyageEventKind.Broke) Say("something broke");
            }
            health = Me.Health;
            if (game.Wipe || Self.Life == Condition.Dead || Self.Life == Condition.Down)
                throw new RunOver("killed by " + Cause(Me.Felled));
            if (game.Won) throw new RunOver("won");
            if (report.Ticks > 150 * 60 * Rules.Hz) throw new Blocked("ran out of patience");
        }

        internal static string Cause(byte cause) =>
            cause < (byte)FoeKind.Count ? Foes.Card((FoeKind)cause).Name : ((Harm)cause).ToString().ToLowerInvariant();

        static float Arc(float a) => MathF.Atan2(MathF.Sin(a), MathF.Cos(a));
        bool Lucky(float chance) => Rules.Unit(site.Seed * 31 + (ulong)(habit.Nerve * 100), ++rolls) < chance;

        // ------------------------------------------------------------ walking

        Passages Map(float pad)
        {
            var key = (pad, Run.Awake);
            if (!maps.TryGetValue(key, out var map)) maps[key] = map = Passages.Country(site, plan, pad, Run.Awake);
            return map;
        }

        List<Point> Way(Point target)
        {
            Exception last = null;
            foreach (float pad in Loaded ? new[] { 1.25f, .9f, .55f } : new[] { .6f, .42f })
                try { return Map(pad).Route(game, target, 0, Loaded ? 2.3f : Open); }
                catch (InvalidDataException e) { last = e; }
            throw new Blocked(last.Message);
        }

        void Go(Point target, float near = .15f, Func<bool> until = null)
        {
            for (int attempt = 0; attempt < 14; attempt++)
            {
                if (Here.Distance(target) <= near) return;
                bool again = false;
                foreach (var p in Way(target))
                {
                    int stall = 0;
                    float best = float.MaxValue;
                    bool final = p.Distance(target) < .05f;
                    while (Here.Distance(p) > (final ? near : .3f))
                    {
                        if (until != null && until()) return;
                        if (Defend()) { if (Here.Distance(p) > best + 1.5f) { again = true; break; } continue; }
                        Point d = p - Here;
                        if (d.Length < best - .02f) { best = d.Length; stall = 0; }
                        else if (++stall > Rules.Hz * 5 / 4) { Say($"held up at {Here} y {Self.Y:F2} before {p}, item {game[BodyId.Tideglass].Position} loaded {Loaded}"); again = true; break; }
                        float pace = d.Length < .9f || Loaded && stage != "Escape" ? 1 : Walking.Sprint;
                        Point walk = d.Unit * MathF.Min(pace, MathF.Max(.12f, d.Length * 6));
                        if (Halt(walk)) { Tick(look: d); stall = 0; continue; }
                        Tick(walk, d);
                    }
                    if (again) break;
                }
                if (Here.Distance(target) <= near + .1f) return;
                // Something soft is in the way. Give it a moment and look again.
                for (int i = 0; i < 12 + attempt * 6; i++)
                    if (!Defend()) Tick((attempt % 2 == 0 ? Point.Forward(Self.Yaw).Right : -Point.Forward(Self.Yaw).Right) * .8f);
            }
            throw new Blocked($"{stage} from {Here} to {target}");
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
                if (game.Hint(0).Action == action) { Tick(verb: Verb.Use); return true; }
                if (!Defend()) Tick();
            }
            Say($"no {action}, offered {game.Hint(0).Action} {Me.Hint}");
            return false;
        }

        // ------------------------------------------------------------ fighting

        static bool Attacking(in Foe f) => f.State is FoeState.Windup or FoeState.Strike or FoeState.Sweep or FoeState.Slam or FoeState.Charge;

        // Whether a blow lands within a few ticks if nothing is done.
        bool Landing(in Foe f, float gap)
        {
            var card = Foes.Card(f.Kind);
            float reach = card.Radius + Mechanics.SailorRadius + 1.1f + card.Lunge;
            switch (f.State)
            {
                case FoeState.Windup: return f.Kind != FoeKind.Acolyte && f.Timer <= 2 && gap < reach;
                case FoeState.Strike: return gap < reach;
                case FoeState.Sweep: return f.Timer is <= 7 and >= 3 && gap < 4.9f;
                case FoeState.Slam: return f.Timer is <= 7 and >= 3 && gap < 5.9f;
                case FoeState.Charge: return f.Timer < 0 && gap < 4.6f;
                default: return false;
            }
        }

        bool Defend()
        {
            if (Self.Life != Condition.Awake) return false;
            bool night = game.Clock >= Rules.Dusk;
            if (Me.Lit != (night && Me.Oil > 0)) { Tick(verb: Verb.Lamp); return true; }
            int best = -1;
            float range = float.MaxValue;
            for (int i = 0; i < Run.FoeCount; i++)
            {
                ref Foe f = ref Run.Foes[i];
                if (!f.Alive || f.Kind == FoeKind.Porter || f.State is FoeState.Rest or FoeState.Prowl or FoeState.Flee) continue;
                float gap = f.At.Distance(Here);
                if (gap > 13 || MathF.Abs(f.Y - Self.Y) > 2.4f) continue;
                if (Landing(f, gap))
                {
                    int tell = i * 1000 + (Run.Ticks + Math.Max(0, (int)f.Timer)) / 45;
                    if (answered / 1000 != i || Math.Abs(answered - tell) > 1) { answered = tell; answer = Lucky(habit.Nerve); }
                    if (answer && Me.Dodge == 0 && Me.DodgeWait == 0 && !Loaded)
                    {
                        Point away = (Here - f.At).Unit, side = away.Right;
                        if (f.State == FoeState.Charge) away = side;
                        else if ((report.Dodges & 1) == 0) away = (away + side).Unit;
                        report.Dodges++;
                        Tick(away, f.At - Here, Verb.Dodge);
                        return true;
                    }
                }
                if (ignored.TryGetValue(i, out int until) && Run.Ticks < until) continue;
                if (f.Kind != FoeKind.Warden && gap > 9 && f.State != FoeState.Chase) continue;
                if (f.Kind == FoeKind.Moth && gap > 3.5f) continue;
                if (gap < range) { range = gap; best = i; }
            }
            if (Heal(range)) return true;
            if (best < 0) { engaged = -1; return false; }
            if (Loaded)
            {
                // Hands full. Put it down only when something is close.
                if (range > 5.5f) return false;
                report.Drops++;
                if (best == 0) report.HunterVisits++;
                Tick(verb: Verb.Drop);
                return true;
            }
            Fight(best, range);
            return true;
        }

        void Fight(int i, float gap)
        {
            Foe f = Run.Foes[i];
            if (engaged != i || quarryHealth != f.Health) { engaged = i; since = Run.Ticks; quarryHealth = f.Health; }
            else if (Run.Ticks - since > 10 * Rules.Hz && f.Kind != FoeKind.Warden) { ignored[i] = Run.Ticks + 20 * Rules.Hz; engaged = -1; }
            if (++fighting % 900 == 0) Say($"still fighting {f.Kind} {f.State} {f.Timer} hp {f.Health} at {f.At} gap {gap:F1}, from {Here}, ready {Me.Ready} bay {plan.Maze.Find(Here)} its {plan.Maze.Find(f.At)}");
            var card = Foes.Card(f.Kind);
            var arm = Wares.Card(Me.Weapon);
            Point d = f.At - Here;
            bool facing = d.Unit.Dot(Point.Forward(Self.Yaw)) > MathF.Max(.86f, arm.Arc);
            float strike = arm.Reach + card.Radius - .15f;

            if (f.Kind == FoeKind.Warden && Bane(f, gap, facing)) return;
            bool danger = Attacking(f) && !(f.State == FoeState.Windup && f.Timer > arm.Windup + 2 && gap < strike && f.Kind != FoeKind.Hunter);
            if (f.State is FoeState.Sweep or FoeState.Slam) danger = f.Timer > 2;
            if (danger && f.Kind != FoeKind.Acolyte && f.Kind != FoeKind.Moth && f.Kind != FoeKind.Rat)
            {
                // Out of reach is the best defence. Stay face to face.
                Point back = f.State == FoeState.Charge ? d.Unit.Right : -d.Unit;
                Tick(Free(back) * (f.Kind == FoeKind.Warden ? Walking.Sprint : 1), d);
                return;
            }
            bool opening = f.Kind != FoeKind.Warden || f.State == FoeState.Exposed || f.State == FoeState.Recover && f.Timer > arm.Windup;
            if (opening && gap < strike && facing && Me.Ready == 0 && Me.Swing == 0) { Tick(d.Unit * .3f, d, Verb.Attack); return; }
            Point goal = gap > strike - .3f ? d.Unit : gap < strike - 1 && Me.Ready > 6 ? Free(-d.Unit) : default;
            if (gap > 7 || f.Kind == FoeKind.Warden && plan.Maze.Find(f.At) != plan.Maze.Find(Here))
            {
                var way = Steer(f.At);
                goal = way.Unit;
            }
            else goal = Free(goal);
            Tick(goal * (gap > 4 ? Walking.Sprint : 1), d);
        }

        Point Steer(Point to)
        {
            try { foreach (var p in Way(to)) if (p.Distance(Here) > .4f) return p - Here; }
            catch (Blocked) { }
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
        bool Bane(in Foe f, float gap, bool facing)
        {
            int slot = Me.Find(plan.Bane);
            if (slot < 0 || !Run.Knows(Mark.Weakness) || Run.Ticks < bane || Run.Wary > 0 || f.State is FoeState.Exposed or FoeState.Notice || Me.Ready > 0) return false;
            if (plan.Bane != Ware.Handbell && (gap > 8 || gap < 2.5f)) return false;
            if (!facing) { Tick(look: f.At - Here); return true; }
            float pitch = plan.Bane == Ware.Handbell ? 0 : Rules.Clamp((gap - 9) * .05f, -.35f, .1f);
            if (Self.Selected != slot || MathF.Abs(Self.Pitch - pitch) > .05f) { Tick(look: f.At - Here, slot: slot, pitch: pitch); return true; }
            bane = Run.Ticks + 60;
            Tick(look: f.At - Here, verb: Verb.Consume, slot: slot, pitch: pitch);
            return true;
        }

        bool Heal(float threat)
        {
            int missing = Me.Most - Me.Health;
            if (missing == 0 || Me.Ready > 0 || Loaded || threat < 2.2f) return false;
            Ware use = Ware.None;
            if (Me.Fever > 0 && Me.Find(Ware.Tonic) >= 0) use = Ware.Tonic;
            else if (missing >= 2 && Me.Find(Ware.Bread) >= 0) use = Ware.Bread;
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

        bool Approach(int i, float extra = .75f)
        {
            Spot s = plan.Spots[i];
            Point side = s.Facing.Squared > .1f ? s.Facing : (Here - s.At).Unit;
            float off = s.Solid + extra;
            foreach (Point d in new[] { side, side.Right, -side.Right, (Here - s.At).Unit, -side })
                try
                {
                    Go(s.At + d * off, .35f);
                    Face(s.At);
                    if (Me.HintArg == i) return true;
                }
                catch (Blocked) { }
            Say($"cannot reach {s.Kind} at {s.At}");
            return false;
        }

        void Search(int i)
        {
            if (!Approach(i)) return;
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
                if (!wanted(RunStory.Read(Me.Page).Choices[at])) continue;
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
        void Leave() { for (int i = 0; i < 4 && Me.Speaker >= 0; i++) { Point back = -Point.Forward(Self.Yaw); for (int k = 0; k < 24 && Me.Speaker >= 0; k++) if (!Defend()) Tick(back); } }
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
            Straight(Harbor.Boat(0) + new Point(-.28f, 1));
            Press(UseAction.Ashore);
            Until(() => game.Phase == Harbor.Journey, 2 * Harbor.Journey, "launch");
            Straight(Harbor.Landing);
            if (habit.Prepare) Prepare();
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

        void Straight(Point to)
        {
            for (int i = 0; i < 900 && Here.Distance(to) > .08f; i++)
            {
                Point d = to - Here;
                Tick(d.Unit * MathF.Min(1, d.Length * 6), d);
            }
            if (Here.Distance(to) > .5f) throw new Blocked($"{stage} straight to {to}");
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
                else if (Turnto(Talk.SmithArms) && Me.Weapon == Ware.Knife) { if (!Buy(Ware.Axe)) Buy(Ware.Spear); }
                Leave();
                if (Me.Armour == Ware.None && Run.Coins >= 7 && Meet(Person.Smith) && Turnto(Talk.SmithArmour)) { if (!Buy(Ware.Mail)) Buy(Ware.Jerkin); }
            }
            Leave();
            if (Run.Knows(Mark.Weakness) && plan.Bane == Ware.Firepot && Meet(Person.Builder)) { Buy(Ware.Firepot); Buy(Ware.Firepot); }
            Leave();
            if (Run.Coins >= 3 && Meet(Person.Healer)) while (Run.Coins >= 3 && Buy(Ware.Bandage)) { }
            Leave();
        }

        void Loot(Ring ring)
        {
            var wanted = habit.Explore ? 99 : 0;
            foreach (int i in Nearest(s => s.Ring == ring && (s.Holds || s.Kind is SpotKind.Mural)).Take(wanted).ToList())
            {
                Spot s = plan.Spots[i];
                if (s.Kind == SpotKind.KeyCoffer && Me.Find(Ware.Key) < 0 || s.Kind == SpotKind.RuneCoffer && !Runes(ring) ||
                    s.Kind == SpotKind.BellCoffer && !Bells(ring)) continue;
                if (s.Kind == SpotKind.Mural) Read(i); else Search(i);
            }
            int fire = Find(SpotKind.Hearth, ring: ring);
            if (fire >= 0 && habit.Explore && Me.Health < Me.Most && !Run.Has(fire, RunState.Warmed) && Approach(fire) && Me.Hint == RunHint.Warm)
            {
                Tick(verb: Verb.Use);
                Say("warmed up");
            }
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
            Loot(Ring.Hedge);
            Enter("Sledge");
            var w = site.Works;
            Point axis = (w.Pan - w.Ballast).Unit;
            for (int attempt = 0; attempt < 4 && !game.Caught; attempt++)
            {
                Point stone = game[BodyId.Ballast].Position;
                if (!game[BodyId.Ballast].On(Support.Pan)) Go(stone - axis * 1.55f, .12f);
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
            if (!game.Caught) throw new Blocked("weight lock");
            Until(() => game[DoorId.Lock].Lift >= Open, 10 * Rules.Hz, "lock lift");
            Say("opened the weight lock");
            Go(w.Lock.Along(3.5f), .5f);
        }

        void Stone()
        {
            Enter("Stone");
            Loot(Ring.Stone);
            Enter("Sluice");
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
                    for (int i = 0; i < 20 * Rules.Hz && Here.Distance(end) > .06f && game.Holder == 0; i++)
                    {
                        Point d = end - Here;
                        Tick(d.Unit * MathF.Min(1, d.Length * 6), axis);
                    }
                    for (int i = 0; i < 15; i++) Tick();
                    if (game.Holder == 0) Press(UseAction.ReleaseBarrel);
                }
                for (int i = 0; i < 8 * Rules.Hz && game[DoorId.Sluice].Lift < Open; i++) if (!Defend()) Tick();
            }
            if (game[DoorId.Sluice].Lift < Open) throw new Blocked("sluice");
            Say("opened the sluice");
        }

        void Heart()
        {
            var w = site.Works;
            if (habit.Explore)
                for (int i = 0; i < 4 && Me.Health <= Me.Most - 2; i++) { byte was = Me.Health; Wait(24); if (Me.Health == was) break; }
            Enter("Warden");
            int start = Run.Ticks;
            Go(w.Sluice.Along(4), .6f);
            while (!Run.Knows(Mark.WardenDown))
            {
                if (!Defend())
                {
                    if (Here.Distance(plan.Arena) > 4) Go(plan.Arena, 3.5f, () => Run.Foes[1].State != FoeState.Rest);
                    Tick();
                    if (++fighting % 900 == 0) { Foe f = Run.Foes[1]; Say($"idle, warden {f.State} {f.Timer} hp {f.Health} at {f.At} y {f.Y:F1}, me {Here} {Self.Y:F1} bay {plan.Maze.Find(Here)}"); }
                }
                if (Run.Ticks - start > 12 * 60 * Rules.Hz) throw new Blocked("the Warden never fell");
            }
            Say($"beat the Warden in {(Run.Ticks - start) / Rules.Hz} s");
            Enter("Chest");
            Loot(Ring.Heart);
            if (!game.Latched)
            {
                Go(w.Latch + (Here - w.Latch).Unit * .9f, .3f);
                Face(w.Latch, -.25f);
                Press(UseAction.Lever);
            }
            Point front = JourneyDriver.ChestApproach(site);
            Go(w.Chest + front * 1.25f, .1f);
            Face(w.Chest, -.64f);
            Press(UseAction.Unseal);
            Until(() => game.Lid == Harbor.Open, 2 * Harbor.Open, "lid");
            float half = front.Dot(w.Sluice.Outward) < -.5f ? Chest.Half.Z : Chest.Half.X;
            Point stance = w.Chest + front * (half + Mechanics.SailorRadius + .04f);
            for (int i = 0; i < 60 && Here.Distance(stance) > .05f; i++) { Point d = stance - Here; Tick(d.Unit * MathF.Min(1, d.Length * 6), -front, pitch: -.64f); }
            Face(w.Chest, -.64f);
            Press(UseAction.Lift);
            for (int i = 0; i < Rules.Hz; i++) Tick(look: -front, pitch: -.64f);
            if (!Loaded) throw new Blocked("the lift");
            for (int i = 0; i < 90 && Here.Distance(w.Chest) < 2.6f && Loaded; i++) Tick(front, -front);
        }

        void Escape()
        {
            Enter("Escape");
            int lost = 0;
            int start = Run.Ticks;
            while (true)
            {
                if (!Loaded && !Regrip()) continue;
                if (Here.Distance(Harbor.Landing) < 1.2f) break;
                if (Run.Ticks - start > 40 * 60 * Rules.Hz) throw new Blocked("the way home");
                // The outer gate may still be rising, or something may stand
                // in the only gap. Look again before calling it shut.
                try { Go(Harbor.Landing, .4f, () => !Loaded); lost = 0; }
                catch (Blocked) when (++lost < 12) { Wait(45); }
            }
            Enter("Launch");
            while (!(Loaded && Here.Distance(Harbor.Berth) < .3f))
            {
                if (!Loaded && !Regrip()) continue;
                Straight(Harbor.Berth);
            }
            Say($"reached the launch {(Run.Ticks - start) / Rules.Hz} s after waking the maze");
            Press(UseAction.Home);
            Until(() => game.Phase == 0, 2 * Harbor.Journey, "home berth");
            Straight(Harbor.Ship + new Point(.58f, 4));
            Face(Harbor.Cradle, -.62f);
            Press(UseAction.Stow);
            Until(() => game.Won, 5 * Rules.Hz, "the cradle");
        }

        bool Regrip()
        {
            if (Defend()) return false;
            Body item = game[BodyId.Tideglass];
            Point d = Here - item.Position;
            try { Go(item.Position + d.Unit * .85f, .2f, () => Loaded); }
            catch (Blocked) { }
            Face(item.Position, -.7f);
            if (game.Hint(0).Action != UseAction.Lift) { if (!Defend()) Tick((item.Position - Here).Unit * .4f, item.Position - Here); return false; }
            Tick(verb: Verb.Use);
            for (int i = 0; i < Harbor.ReachDuration + 4 && !Loaded; i++) Tick();
            return Loaded;
        }

        public void Dispose() => game.Dispose();
    }
}

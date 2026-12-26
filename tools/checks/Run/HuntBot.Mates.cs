using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Labyrinth.Contracts;
using Labyrinth.Simulation;

namespace Labyrinth.Checks.Run
{
    // A crew of people who can all play. Each has a head of their own, with
    // the leader's skill and their own luck: they roll, mend, pick things up,
    // help whoever is down, and carry on when the leader is dead. Only one of
    // them thinks at a time, so a run is the same every time it is played.
    internal sealed partial class HuntBot
    {
        readonly HuntBot lead;        // whoever has the first seat and lets time pass
        readonly int seat;
        readonly HuntBot[] company;   // the others who can think
        readonly SemaphoreSlim go = new SemaphoreSlim(0), done = new SemaphoreSlim(0);
        Thread head;
        Exception broke;
        bool gone, over;
        string halt;                  // why whoever leads now cannot go on

        HuntBot(HuntBot lead, int seat)
        {
            this.lead = lead;
            this.seat = seat;
            chart = lead.chart; second = lead.second; site = lead.site; plan = lead.plan; digest = lead.digest;
            habit = lead.habit; input = lead.input; trail = lead.trail; maps = lead.maps; report = lead.report;
            rolls = lead.rolls | (ulong)seat << 24;
            company = Array.Empty<HuntBot>();
            health = Me.Health;
        }

        // The first in the order of seats who is not dead.
        int Head
        {
            get
            {
                for (int i = 0; i < input.Length; i++) if (game[i].Life != Condition.Dead) return i;
                return 0;
            }
        }

        // The head of whoever goes in front.
        HuntBot Front { get { int first = Head; return first > 0 && first <= lead.company.Length ? lead.company[first - 1] : lead; } }

        Command Idle(int seat) => new Command(game[seat].Ack + 1, default, game[seat].Yaw, 0);

        // One decision from this one, asked for by the leader.
        Command Decide()
        {
            if (gone) return Idle(seat);
            if (head == null)
            {
                head = new Thread(Think, 16 << 20) { IsBackground = true };
                head.Start();
            }
            go.Release();
            done.Wait();
            if (broke != null) throw new Blocked($"mate {seat} broke down: {broke}");
            return input[seat];
        }

        void Think()
        {
            go.Wait();
            try { if (!lead.over) Serve(); }
            catch (RunOver) { }
            catch (Exception e) { broke = e; }
            finally { gone = true; if (!lead.over) input[seat] = Idle(seat); done.Release(); }
        }

        void Yield()
        {
            done.Release();
            go.Wait();
            if (lead.over) throw new RunOver("left");
        }

        void Dismiss()
        {
            over = true;
            foreach (var mate in company)
            {
                if (mate.head == null) continue;
                mate.go.Release();
                mate.head.Join();
            }
        }

        void Heard()
        {
            foreach (var e in game.Events)
            {
                if (e.Kind == VoyageEventKind.Broke) Wrongs++;
                if (e.Kind == VoyageEventKind.Chimed) chimes.Add(e.Target);
            }
        }

        void Tread()
        {
            if (Front.aloft != null) return;
            Point at = game[Head].Position;
            if (trail.Count == 0 || trail[trail.Count - 1].Distance(at) > .35f) trail.Add(at);
        }

        // Whoever comes after looks at the map from here on, not at old steps.
        void Forget()
        {
            if (lead.company.Length == 0) return;
            trail.Clear();
            trail.Add(Here);
        }

        // The leader is dead and somebody else is not. The voyage is theirs now.
        void Succeed()
        {
            if (company.Length == 0 || game.Won || game.Wipe || Self.Life != Condition.Dead) return;
            string first = report.End == "" ? "killed by " + Cause(Me.Felled) : report.End;
            while (!game.Won && !game.Wipe && halt == null)
            {
                input[0] = Idle(0);
                Beat();
                if (report.Ticks > Patience) halt = "STUCK ran out of patience";
            }
            report.End = game.Won ? $"{first}, and mate {Head} brought it home" : halt ?? $"{first}, and the rest after them";
            report.Stuck = halt != null && halt.StartsWith("STUCK", StringComparison.Ordinal);
        }

        void Serve()
        {
            while (Head != seat)
            {
                int was = report.Ticks;
                try { Accompany(); }
                catch (Blocked) { }
                catch (System.IO.InvalidDataException) { }
                if (report.Ticks == was) Tick();
            }
            Say("leads now");
            try { Resume(); }
            catch (RunOver e) when (!game.Won && !game.Wipe && Self.Life != Condition.Dead) { lead.halt = e.Message; }
            catch (Blocked e) { lead.halt = $"STUCK mate {seat}: {e.Message}"; }
            catch (System.IO.InvalidDataException e) { lead.halt = $"STUCK mate {seat}: {e.Message}"; }
        }

        // From wherever the last one left it.
        void Resume()
        {
            Leave();
            if (!Run.Awake)
            {
                if (!Run.Knows(Mark.WardenDown) && game[DoorId.Sluice].Lift < Open)
                {
                    if (plan.Maze.Find(Here) < 0) { var door = site.Works.Entrance; Go(door.Along(-3), .4f); Go(door.Along(4), .6f); }
                    if (!game.Caught) Hedge();
                    Stone();
                }
                Heart();
            }
            Escape();
        }

        // ------------------------------------------------------- side by side

        int reached, lagging, vaulted;
        bool walking, errand;
        Loft? aloft;                  // where this one is climbing about while the rest wait

        void Accompany()
        {
            Sailor front = game[Head];
            if (Self.Life == Condition.Asleep) { Tick(); return; }
            if (stage == "Crossing" && game.Phase != Harbor.Crossing) { Submit(Board(seat)); return; }
            if (Disembark(seat, out var ashore)) { Submit(ashore); return; }
            bool aboard = Harbor.OnBoat(Here, game.Phase);
            if (aboard && game.Phase % Harbor.Crossing != 0) { Tick(); return; }
            if (stage == "Launch" && Harbor.Davits && game.Phase == Harbor.Crossing &&
                Harbor.OnBoat(front.Position, game.Phase) && (aboard || Harbor.OnPier(Here)))
            {
                // On the way back, leave room for the load at centre.
                // Waiting at normal following distance would leave the
                // last sailor straddling the hinge when the brow lifts.
                var bow = Harbor.Passage(game.Phase);
                Point local = bow.Local(Here);
                if (local.Z < Tender.HalfLength + 1.2f)
                {
                    int rank = seat - Head;
                    Point target = rank >= 3 ? new Point(0, Tender.Toe + .53f) :
                        new Point(local.Z > 1.022f ? 0 : rank == 1 ? -.39f : .39f, .73f);
                    Point d = bow.World(target) - Here;
                    if (d.Length > .09f) Tick(d.Unit * MathF.Min(1, d.Length * 5), d);
                    else Tick(look: front.Position - Here);
                    return;
                }
            }
            // Nobody swims after a launch that has gone.
            if (stage == "Launch" && !aboard && game.Phase != Harbor.Crossing) { if (!Defend()) Tick(); return; }
            if (front.Life == Condition.Asleep)
            {
                if (game.CanSleep(seat)) { Tick(verb: Verb.Sleep); return; }
                if (!Defend()) Step(front.Position - Here);
                return;
            }
            if (Defend()) return;
            if (Held) { Tick(); return; }
            Thaw(40 * Rules.Hz);
            if (errand) { try { Spend(); } finally { errand = false; } return; }
            if (Front.aloft is Loft up)
            {
                if (up.Foot.Distance(Here) > 4.5f) Go(up.Foot, 3.5f, () => Front.aloft == null); else if (!Collect()) Tick(look: Here - up.Foot);
                return;
            }
            if (Collect() || Warm() || Aside(front.Position)) return;
            bool quay = stage == "Crossing" || stage == "Launch";
            float gap = front.Position.Distance(Here), near = quay ? .5f + .6f * seat : 1.6f + .5f * seat;
            if (gap < near || !walking && gap < near + (quay ? .3f : 2.2f))
            {
                walking = false;
                reached = trail.Count;
                // Somebody looks the other way.
                Tick(look: gap > .3f ? Here - front.Position : default);
                return;
            }
            walking = true;
            Trudge(front.Position, gap);
        }

        // Along the leader's own steps, and by the map where those are lost.
        void Trudge(Point front, float gap)
        {
            int near = -1;
            if (reached > trail.Count) reached = 0;
            for (int i = Math.Max(0, trail.Count - 600); i < trail.Count; i++) if (trail[i].Distance(Here) < 1.1f) near = i;
            lagging = near > reached ? 0 : lagging + 1;
            if (near > reached) reached = near;
            if (near < 0 || lagging > 60)
            {
                lagging = 0;
                reached = 0;
                if (gap > 10 && Run.Ticks > vaulted)
                {
                    vaulted = Run.Ticks + 15 * Rules.Hz;
                    climbed.Clear();
                    if (OverWall(front)) return;
                }
                Go(front, 2.5f, () => game[Head].Position.Distance(Here) < 3.5f || trail[trail.Count - 1].Distance(front) > 12);
                return;
            }
            Step(trail[Math.Min(trail.Count - 1, near + 2)] - Here, gap > 3);
        }

        void Step(Point d, bool run = false)
        {
            float pace = run && !Softly() && !Hush() ? Walking.Sprint : 1;
            Point walk = d.Unit * MathF.Min(pace, d.Length * 6);
            if (Pit(walk)) lagging = 61;
            if (d.Length < .05f || Pit(walk) || Halt(walk) || Beware(walk)) Tick(look: d); else Tick(walk, d);
        }

        // Whether the next step is onto the stakes. There is no way out of them,
        // and none for whoever lends a hand.
        bool Pit(Point walk)
        {
            Point to = Here + walk.Unit * .5f;
            foreach (var s in plan.Stakes)
                if (MathF.Abs(to.X - s.At.X) < s.Half.X + .25f && MathF.Abs(to.Z - s.At.Z) < s.Half.Z + .25f) return true;
            return false;
        }

        bool Impaled(Point at)
        {
            foreach (var s in plan.Stakes)
                if (MathF.Abs(at.X - s.At.X) < s.Half.X + .1f && MathF.Abs(at.Z - s.At.Z) < s.Half.Z + .1f) return true;
            return false;
        }

        int tarried, hurried;
        // Nobody who has friends goes on alone. Whoever leads waits for the last
        // of them, goes back if that one is in a fight, and gives up in the end.
        bool Rally()
        {
            if (lead.company.Length == 0 || Head != seat || Run.Ticks < hurried) return false;
            int last = -1;
            for (int k = 0; k < input.Length; k++)
                if (k != seat && game[k].Life == Condition.Awake && game[k].Position.Distance(Here) > 14 &&
                    (last < 0 || game[k].Position.Distance(Here) > game[last].Position.Distance(Here))) last = k;
            if (last < 0) { tarried = 0; return false; }
            foreach (var spike in plan.Spikes) if (spike.Contains(Here, .6f)) return false;
            foreach (var h in plan.Hazards) if (h.At.Distance(Here) < 3.5f && !Run.Still(h.Kind)) return false;
            if (++tarried > (Run.Awake ? 10 : 25) * Rules.Hz)
            {
                hurried = Run.Ticks + 45 * Rules.Hz;
                tarried = 0;
                Say($"goes on without mate {last}, {game[last].Position.Distance(Here):F0} m behind at {game[last].Position}");
                return false;
            }
            Point d = game[last].Position - Here;
            bool pressed = last > 0 && lead.company[last - 1].engaged >= 0;
            if (pressed && !Loaded && d.Length < 45) { Point way = Steer(game[last].Position); Step(way, true); }
            else Tick(look: d);
            return true;
        }

        // Shoulder to shoulder, before something that wants all of them.
        void Regroup(float within, int seconds)
        {
            if (lead.company.Length == 0) return;
            for (int i = 0; i < seconds * Rules.Hz && Enumerable.Range(0, input.Length).Any(k => k != seat && game[k].Life == Condition.Awake && game[k].Position.Distance(Here) > within); i++)
                if (!Defend()) Tick();
        }

        // There is one purse. When the first has bought what they need the
        // others have their turn.
        void Treat()
        {
            if (lead.company.Length == 0 || Head != seat) return;
            foreach (var mate in lead.company) mate.errand = mate != this && mate.Self.Life == Condition.Awake && mate.Here.Distance(Here) < 20;
            for (int i = 0; i < 60 * Rules.Hz && lead.company.Any(m => m.errand && m.Self.Life == Condition.Awake); i++) if (!Defend()) Tick();
            foreach (var mate in lead.company) mate.errand = false;
        }

        // Everybody has a place in the launch, and it waits for them.
        Point Thwart(int id) => Harbor.Boat(0) + new Point(id < 2 ? -.42f : .42f, id % 2 == 0 ? .82f : -.82f);

        readonly int[] boarding = new int[Rules.Crew];
        int landed;

        // The track of the first sailor starts on the opposite thwart.
        // Step into the aisle before attempting the narrow brow. The two
        // forward passengers go first, then the pair beside the stern.
        bool Disembark(int id, out Command command)
        {
            command = default;
            if (!Harbor.Davits || stage != "Crossing" || game.Phase != Harbor.Crossing) return false;
            var passenger = game[id];
            var boat = Harbor.Passage(game.Phase);
            Point at = boat.Local(passenger.Position);
            if (at.Z > Tender.HalfLength + .75f) return false;
            int ahead = id == 2 ? 0 : id == 1 && input.Length > 2 ? 2 : id == 3 ? 1 : 0;
            if (game[ahead].Life == Condition.Awake && boat.Local(game[ahead].Position).Z < at.Z + .86f)
            {
                command = Idle(id);
                return true;
            }
            float z = MathF.Abs(at.X) > .14f ? MathF.Min(at.Z, Tender.Toe - .44f) : Tender.HalfLength + 1;
            Point d = boat.World(new Point(0, z)) - passenger.Position;
            float yaw = passenger.Yaw + Rules.Clamp(Arc(d.Yaw - passenger.Yaw), -Turn, Turn);
            command = new Command(passenger.Ack + 1, d.Unit * MathF.Min(1, d.Length * 5), yaw, -.08f, Verb.None, passenger.Selected);
            return true;
        }

        // Both the independent hunters and the follower-only trial have
        // to walk through the gate and leave its moving board clear.
        Command Board(int id)
        {
            Point place;
            var sailor = game[id];
            if (Harbor.Davits)
            {
                int step = boarding[id];
                if (game.Phase != 0 || step == 0 && game[id - 1].Position.Distance(Thwart(id - 1)) > .21f)
                    return Idle(id);
                place = step switch
                {
                    0 => Harbor.Ship + new Point(-1, 2.16f),
                    1 => Harbor.Ship + new Point(-1.02f, Tender.Station),
                    2 => Harbor.Boat(0) + new Point(id < 2 ? -.33f : .33f, 0),
                    _ => Thwart(id)
                };
                if (step < 3 && sailor.Position.Distance(place) < .14f) boarding[id]++;
            }
            else place = Harbor.Boat(0) + new Point(id % 2 == 0 ? -.7f : .7f, id < 2 ? 1.6f : -.4f);
            Point d = place - sailor.Position;
            Point walk = game.Phase == 0 && d.Length > .1f ? d.Unit * MathF.Min(1, d.Length * 6) : default;
            float yaw = sailor.Yaw + (d.Squared > .0001f ? Rules.Clamp(Arc(d.Yaw - sailor.Yaw), -Turn, Turn) : 0);
            return new Command(sailor.Ack + 1, walk, yaw, -.08f, Verb.None, sailor.Selected);
        }

        void Gather()
        {
            if (input.Length == 1 || !Harbor.Davits && company.Length == 0) return;
            for (int i = 0; i < 20 * Rules.Hz; ++i)
            {
                bool seated = true;
                for (int id = 0; id < input.Length; ++id)
                    seated &= Harbor.Davits ? game[id].Position.Distance(Thwart(id)) < .21f :
                                             Harbor.OnBoat(game[id].Position, 0, .42f, .95f);
                if (seated) return;
                Tick();
            }
            throw new Blocked($"boarding the ship's boat{Beside()}");
        }

        readonly HashSet<int> cramped = new HashSet<int>(); // puzzles with nowhere to stand aside
        // Whoever works on something is given the floor.
        bool Aside(Point front)
        {
            for (int i = 0; i < plan.Puzzles.Count; i++)
            {
                var p = plan.Puzzles[i];
                if (Live(i).Solved || p.At.Distance(front) > 4.6f || p.At.Distance(Here) > 9) continue;
                Point at = p.Local(Here);
                if (MathF.Abs(at.X) < 3.6f && MathF.Abs(at.Z) < 3.6f && !cramped.Contains(i))
                {
                    int was = report.Ticks;
                    try { Go(p.Place(1.1f * (seat - 2), 4.4f), .7f); }
                    catch (Blocked) { cramped.Add(i); }
                    if (report.Ticks > was) return true;
                }
                Tick(look: Here - front);
                return true;
            }
            return false;
        }

        // Beside a fire, still, for as long as it helps.
        bool Warm()
        {
            if (Me.Health >= Me.Most * 3 / 4) return false;
            Point front = game[Head].Position;
            for (int i = 0; i < plan.Spots.Count; i++)
            {
                Spot s = plan.Spots[i];
                if (s.Kind != SpotKind.Hearth || s.Ring == Ring.None || !Run.Burning(i) || s.At.Distance(front) > 6 || s.At.Distance(Here) > 9) continue;
                if (Run.Mending(seat, Here, false)) { Tick(look: Here - s.At); return true; }
                Go(s.At + (s.Facing + s.Facing.Right * (seat - 1.5f)).Unit * 2.2f, .5f);
                return true;
            }
            return false;
        }

        // ---------------------------------------------------- what is shared

        static bool Mends(Ware ware) => Wares.Card(ware).Use is WareUse.Heal or WareUse.Cure && ware != Ware.Rum;
        static int Balms(Vital v) { int n = 0; for (int k = 0; k < v.Pocket.Length; k++) if (v.Count[k] > 0 && Mends(v.Pocket[k])) n += v.Count[k]; return n; }
        static float Worth(Ware arm) { var card = Wares.Card(arm); return card.Power / (float)(card.Windup + card.Recover) + .02f * card.Reach; }

        readonly Dictionary<Point, int> tried = new Dictionary<Point, int>();

        // Something on the ground that would do this one good.
        bool Collect()
        {
            for (int i = 0; i < Run.Piles.Count; i++)
            {
                var pile = Run.Piles[i];
                if (pile.At.Distance(Here) > 9 || MathF.Abs(pile.Y - Self.Y) > 1.2f || tried.GetValueOrDefault(pile.At) > 2) continue;
                bool good = Wares.IsWeapon(pile.Ware) ? Worth(pile.Ware) > Worth(Me.Weapon) : Wares.IsArmour(pile.Ware) ? Me.Armour == Ware.None :
                    Mends(pile.Ware) && Me.Fits(pile.Ware, pile.Count) && Balms(Me) < 3;
                if (!good || Nearer(pile.At)) continue;
                tried[pile.At] = tried.GetValueOrDefault(pile.At) + 1;
                Go(pile.At + (Here - pile.At).Unit * .7f, .35f);
                Face(pile.At, -.6f);
                if (Me.Hint == RunHint.Take) { Tick(verb: Verb.Use); Say($"takes the {Wares.Card(pile.Ware).Name}"); }
                return true;
            }
            return false;
        }

        // Until the others have taken what was laid down for them.
        void Handover()
        {
            if (company.Length == 0) return;
            for (int i = 0; i < 6 * Rules.Hz && Run.Piles.Any(p => p.At.Distance(Here) < 4 && Wares.IsWeapon(p.Ware) && company.Any(m => m.Self.Life == Condition.Awake && Worth(m.Me.Weapon) < Worth(p.Ware))); i++)
                if (!Defend()) Tick();
        }

        bool Nearer(Point at)
        {
            for (int i = 0; i < input.Length; i++)
                if (i != seat && i != Head && game[i].Life == Condition.Awake && game[i].Position.Distance(at) < Here.Distance(at) - .01f) return true;
            return false;
        }

        int refused;
        // Put down what somebody beside us needs more.
        void Share()
        {
            if (company.Length == 0 && seat == 0 || Loaded || Run.Awake || Run.Ticks < refused) return;
            for (int k = 0; k < input.Length; k++)
            {
                if (k == seat || game[k].Life != Condition.Awake || game[k].Position.Distance(Here) > 8 || Balms(Run.Crew[k]) > 0) continue;
                int slot = -1, slots = 0;
                for (int i = 0; i < Me.Pocket.Length; i++)
                    if (Me.Count[i] > 0 && Mends(Me.Pocket[i])) { slots++; if (slot < 0 || Me.Count[i] < Me.Count[slot]) slot = i; }
                if (slots < 2) return;
                Ware what = Me.Pocket[slot];
                byte some = Me.Count[slot];
                Tick(slot: slot);
                if (!game.CanLay(seat)) return;
                Tick(verb: Verb.Drop, slot: slot);
                if (Me.Count[slot] == some) return;
                Say($"puts down {some} {Wares.Card(what).Name} for mate {k}");
                for (int i = 0; i < 6 * Rules.Hz && Balms(Run.Crew[k]) == 0; i++) if (!Defend()) Tick();
                if (Balms(Run.Crew[k]) == 0) { refused = Run.Ticks + 180 * Rules.Hz; return; }
            }
        }

        // Whether it is worth staying by the fire.
        bool Worn()
        {
            if (Me.Health < Me.Most * 3 / 4) return true;
            foreach (var mate in company)
                if (mate.Self.Life == Condition.Awake && mate.Here.Distance(Here) < 12 && mate.Me.Health < mate.Me.Most / 2) return true;
            return false;
        }

        // Whoever is down has less than half a minute. One goes, and the rest
        // keep things off the two of them.
        bool Aid(float threat)
        {
            bool alone = true;
            for (int k = 0; k < input.Length; k++) alone &= k == seat || game[k].Life != Condition.Awake;
            bool crew = lead.company.Length > 0;
            if (Loaded && !(crew && alone) || threat < 3 && !(crew && !alone)) return false;
            for (int i = 0; i < input.Length; i++)
            {
                if (i == seat || game[i].Life != Condition.Down) continue;
                Point d = game[i].Position - Here;
                if (crew && Impaled(game[i].Position)) continue;
                if (d.Length > 30 || crew && !alone && Taken(i, d.Length)) continue;
                if (Loaded) { Tick(verb: Verb.Drop); return true; }
                if (game.Hint(seat).Action == UseAction.Rescue) { Tick(look: d, verb: Verb.Use); return true; }
                // Something else within reach is offered first. Look away from it.
                if (crew && d.Length < 1) { Tick(look: Point.Forward(Self.Yaw + 1)); return true; }
                Point walk = d.Length < 1 ? default : (d.Length > 4 ? Steer(game[i].Position).Unit : d.Unit) * (d.Length > 2 ? Walking.Sprint : 1);
                Tick(crew && walk.Squared > 0 && Pit(walk) ? default : walk, d);
                return true;
            }
            return false;
        }

        // Somebody with free hands is close enough to deal with it.
        bool Escorted()
        {
            if (lead.company.Length == 0) return false;
            for (int k = 0; k < input.Length; k++)
                if (k != seat && game[k].Life == Condition.Awake && game[k].Position.Distance(Here) < 9 && Run.Crew[k].Health > 3) return true;
            return false;
        }

        bool Taken(int who, float mine)
        {
            for (int k = 0; k < input.Length; k++)
                if (k != seat && k != who && game[k].Life == Condition.Awake && !game.HeldBy(k) &&
                    (game[k].Position.Distance(game[who].Position), k).CompareTo((mine, seat)) < 0) return true;
            return false;
        }
    }
}

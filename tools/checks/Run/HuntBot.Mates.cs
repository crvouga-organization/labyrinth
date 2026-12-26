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
            bool Aboard(Point p) => Harbor.OnBoat(p, game.Phase) || Harbor.OnShip(p);
            if (stage == "Launch" && Harbor.Davits && (game.Phase == 0 || game.Phase > Harbor.Crossing) &&
                Aboard(Here) && Aboard(game[BodyId.Tideglass].Position))
            {
                FinishPassage();
                return;
            }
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
            if (ComeAboard(seat, out var passenger)) { Submit(passenger); return; }
            bool aboard = Harbor.OnBoat(Here, game.Phase);
            if (aboard && game.Phase % Harbor.Crossing != 0) { Tick(); return; }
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
        // Leave a boot's width and 46 mm for the turn onto the brow.
        const float PortLane = Mechanics.SailorRadius - Tender.Landing + .046f;
        Point Thwart(int id) => Harbor.Boat(0) + new Point(id < 2 ? -.42f : .42f, id % 2 == 0 ? .722f : -.788f);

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
            int ahead = id == 2 ? 0 : id == 1 && input.Length > 2 ? 2 : id == 3 ? 1 : 0;
            bool onPier = at.Z > Tender.HalfLength + .75f;
            if (onPier && (!game.Seat(id).Body.On(Support.Pier) || !game.Seat(ahead).Body.On(Support.Pier)))
                return false;
            if (game[ahead].Life == Condition.Awake && boat.Local(game[ahead].Position).Z < at.Z + .86f)
            {
                command = Idle(id);
                return true;
            }
            if (onPier) return false;
            float lane = id == 1 && at.Z < -.08f ? PortLane : 0;
            float z = MathF.Abs(at.X - lane) > .14f ? MathF.Min(at.Z, Tender.Toe - .44f) : Tender.HalfLength + 1;
            Point d = boat.World(new Point(lane, z)) - passenger.Position;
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
            Point aim = Harbor.Davits && boarding[id] == 3 && walk.Squared == 0 ? Thwart(id ^ 1) - place : d;
            float yaw = sailor.Yaw + (aim.Squared > .0001f ? Rules.Clamp(Arc(aim.Yaw - sailor.Yaw), -Turn, Turn) : 0);
            return new Command(sailor.Ack + 1, walk, yaw, -.08f, Verb.None, sailor.Selected);
        }

        void Gather()
        {
            if (input.Length == 1 || !Harbor.Davits && company.Length == 0) return;
            for (int i = 0; i < 20 * Rules.Hz; ++i)
            {
                bool seated = true;
                for (int id = 0; id < input.Length; ++id)
                    seated &= Harbor.Davits
                        ? game.Seat(id).Body.On(Support.Boat) && game[id].Position.Distance(Thwart(id)) < .11f &&
                          MathF.Abs(Arc(game[id].Yaw - (Thwart(id ^ 1) - Thwart(id)).Yaw)) < .10f
                        : Harbor.OnBoat(game[id].Position, 0, .42f, .95f);
                if (seated) return;
                Tick();
            }
            throw new Blocked($"boarding the ship's boat{Beside()}");
        }

        // When the carrier turns down the brow, the first free pair of
        // hands can go down the open side of the weight to the after seat.
        // This leaves both forward benches for those still coming aboard.
        static Point ReturnPlace(int rank) => rank == 1 ? new Point(.604f, -.766f) :
            new Point(rank == 2 ? -.462f : .434f, .708f);
        static Point LookAcross(int rank) => new Point(0, rank == 1 ? 1 : -1);

        // Give the weight the short line to the cradle. Two people
        // go to the trophy rail and another waits forward of the mast.
        Point WatchPlace(int rank) => Harbor.Ship + (rank switch
        {
            1 => ShipLayout.Trophies + new Point(1.11f, .94f),
            2 => ShipLayout.Foremast + new Point(-.48f, 1.27f),
            _ => ShipLayout.Trophies + new Point(.99f, -.36f)
        });

        bool ComeAboard(int id, out Command order)
        {
            order = default;
            if (!Harbor.Davits || stage != "Launch" || id <= Head) return false;
            var rider = game[id];
            var boat = Harbor.Passage(game.Phase);
            Point p = boat.Local(rider.Position);
            bool aboard = Harbor.OnBoat(rider.Position, game.Phase);
            int rank = id - Head;
            if (aboard && (game.Phase > Harbor.Crossing || game.Phase == 0 && game[Head].Life == Condition.Down))
            {
                order = Idle(id);
                if (lead.fallen.Count == 0) return true;
                var offer = game.Hint(id);
                if (offer.Action != UseAction.Rescue) return true;
                for (int i = Head + 1; i < id; i++)
                {
                    if (!game[i].Active) continue;
                    var other = game.Hint(i);
                    if (other.Action == UseAction.Rescue && other.Target == offer.Target) return true;
                }
                order = new Command(rider.Ack + 1, default, rider.Yaw, rider.Pitch, Verb.Use, rider.Selected);
                return true;
            }
            // The road can deliver two followers abreast. Let the
            // one ahead clear the pier entrance before falling in.
            if (game.Phase == Harbor.Crossing && rank > 1 && Harbor.OnPier(game[Head].Position) &&
                !aboard && !Harbor.OnPier(rider.Position) && rider.Position.Distance(Harbor.Landing) < 5)
            {
                var prior = game[id - 1];
                if (prior.Active && prior.Position.Distance(Harbor.Landing) < 5 &&
                    prior.Position.Z > Harbor.Landing.Z - .96f)
                {
                    order = Idle(id);
                    return true;
                }
            }
            Point to;
            float arrival = .06f;
            if (game.Phase == Harbor.Crossing && (Harbor.OnBoat(game[Head].Position, game.Phase) ||
                Harbor.OnPier(game[Head].Position)) && (aboard || Harbor.OnPier(rider.Position)))
            {
                // Stagger the queue on the sloping board. The first
                // passenger goes round the glass on the starboard side.
                // The last keeps to that edge past the occupied thwart.
                var spot = ReturnPlace(rank);
                var prior = boat.Local(game[id - 1].Position);
                if (game[id - 1].Active && prior.Z > 1.26f) to = new Point(0, prior.Z + .84f);
                else if (rank > 1 && game[id - 1].Active && (rank == 2 ? prior.Z > .323f : prior.X > -.306f))
                    to = new Point(0, rank == 2 ? 1.574f : 2.381f);
                else if (rank == 3 && p.Z > .794f) to = new Point(.249f, .69f);
                else if (rank == 3) to = spot;
                else if (MathF.Abs(p.X) < .24f && p.Z > .776f) to = new Point(0, .686f);
                // The 73 mm rail on the 1.04 m half beam leaves
                // 657 mm for the centre of a 310 mm radius sailor.
                // Reach that lane before turning past the carrier.
                else if (rank == 1 && p.Z > .3f && p.X < .63f)
                {
                    to = new Point(.65f, .674f);
                    arrival = .018f;
                }
                else if (rank == 1 && p.Z > -.3f) to = new Point(.65f, -.6f);
                else to = spot;
            }
            else if (game.Phase == 0 && (aboard || (lead.returning & 1 << id) != 0 && Harbor.OnShip(rider.Position)))
            {
                var prior = game[id - 1];
                if (id != lead.precede && (boat.Local(game[Head].Position).X < 1.28f ||
                    prior.Active && boat.Local(prior.Position).X < 1.28f)) { order = Idle(id); return true; }
                Point deck = rider.Position - Harbor.Ship;
                if (aboard && id == lead.precede && p.Z < -.404f) to = new Point(.638f, -.25f);
                else if (aboard && id != lead.precede && MathF.Abs(p.Z) > .071f) to = new Point(-.091f, 0);
                else if (deck.X < -1.52f && deck.Z < 1.27f) to = new Point(-Tender.Offset - 1.36f, 0);
                else if (rank == 2 && deck.Z < 1.8f)
                    to = boat.Local(Harbor.Ship + new Point(-1.08f, 2.1f));
                else to = boat.Local(WatchPlace(rank));
            }
            else return false;
            Point move = boat.World(to) - rider.Position;
            Point walk = move.Length > arrival ? move.Unit * MathF.Min(1, move.Length * 6) : default;
            Point gaze = walk.Squared > 0 ? walk : game.Phase == 0 ? Harbor.Cradle - rider.Position : LookAcross(rank);
            var yaw = rider.Yaw + Rules.Clamp(Arc(gaze.Yaw - rider.Yaw), -Turn, Turn);
            order = new Command(rider.Ack + 1, walk, yaw, -.08f, Verb.None, rider.Selected);
            return true;
        }

        int returning, precede = -1;
        void GatherAtPier()
        {
            if (!Harbor.Davits || input.Length == 1) return;
            lead.precede = -1;
            lead.returning = 0;
            for (int i = seat + 1; i < input.Length; i++)
                if (game[i].Active && (Harbor.OnPier(game[i].Position) || Harbor.OnBoat(game[i].Position, game.Phase)))
                    lead.returning |= 1 << i;
            var boat = Harbor.Passage(game.Phase);
            bool Ready(int i) => (lead.returning & 1 << i) == 0 || !game[i].Active ||
                game.Seat(i).Body.On(Support.Boat) && game[i].Position.Distance(boat.World(ReturnPlace(i - seat))) < .076f &&
                MathF.Abs(Arc(game[i].Yaw - LookAcross(i - seat).Yaw)) < .12f;
            Until(() => Enumerable.Range(seat + 1, input.Length - seat - 1).All(Ready), 16 * Rules.Hz, "waiting for passengers at the pier");
        }

        void ClearTheGate()
        {
            if (lead.returning == 0) return;
            bool Clear(int i) => (lead.returning & 1 << i) == 0 || !game[i].Active ||
                game.Seat(i).Body.On(Support.Ship) && Harbor.OnShip(game[i].Position) &&
                game[i].Position.Distance(WatchPlace(i - seat)) < .081f &&
                MathF.Abs(Arc(game[i].Yaw - (Harbor.Cradle - game[i].Position).Yaw)) < .12f;
            Until(() => Enumerable.Range(seat + 1, input.Length - seat - 1).All(Clear), 10 * Rules.Hz, "disembarking on the ship");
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

        // A follower can approach a lit hearth from the other side of
        // its court. Keep their place on the arc if it fits. Otherwise
        // turn towards the open side before trying the way round.
        bool Warm()
        {
            if (Me.Health >= Me.Most * 3 / 4) return false;
            Point front = game[Head].Position;
            for (int i = 0; i < plan.Spots.Count; i++)
            {
                Spot s = plan.Spots[i];
                if (s.Kind != SpotKind.Hearth || s.Ring == Ring.None || !Run.Burning(i) || s.At.Distance(front) > 6 || s.At.Distance(Here) > 9) continue;
                if (Run.Mending(seat, Here, false, Self.Y) && plan.ByHearth(s, Here, Self.Y, Run))
                {
                    Tick(look: Here - s.At);
                    return true;
                }
                Point arc = s.Facing.Right * (seat - 1.5f);
                for (int step = 0; step <= 3; step++)
                {
                    Point place = s.At + (s.Facing + arc * (1 - step * .5f)).Unit * 2.2f;
                    if (site.FittedWalls().Any(w => w.Contains(place, Mechanics.SailorRadius)) ||
                        !plan.ByHearth(s, place, null, Run)) continue;
                    if (step > 0) Say($"turning aside to warm at {s.At} from {Here}, aiming for {place}");
                    int was = report.Ticks;
                    Go(place, .5f);
                    if (report.Ticks > was) return true;
                }
                Say($"no clear space by the hearth at {s.At} from {Here}");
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

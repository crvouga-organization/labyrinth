using System;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    // What the island does to a run: its weather, its rules, what comes out
    // after dark and what follows the treasure to the quay.
    public sealed partial class Expedition
    {
        // Where a foe belongs when it is not the maze.
        const short Hiding = RunPlan.BlindHome, Walker = RunPlan.WatchHome, Paid = -4, Pack = -5;
        const float Quench = 9;

        ThemeCard Theme => plan.Card;

        // The first tooth slips as the spring is released at the toy.
        void BirdNote() => Tell(VoyageEventKind.Chimed, run.BirdAt, run.BirdY + .2f, target: 1, value: 45);

        partial void StepIsland()
        {
            for (int seat = 0; seat < Rules.Crew; seat++)
            {
                if (!crew[seat].Active) continue;
                if (Theme.Cold) Chill(seat);
                if (run.Guard[seat] > 0) run.Guard[seat]--;
                if (run.Balm[seat] > 0 && run.Ticks % 45 == 0) { run.Balm[seat]--; Mend(seat, 1); }
                if (Quenched(seat)) Of(seat).Lit = false;
                AskToll(seat);
            }
            for (int i = 0; i < run.Clouds.Length; i++) if (run.Clouds[i].Life > 0) run.Clouds[i].Life--;
            if (run.Bird > 0 && --run.Bird % 40 == 0) BirdNote();
            Trip();
            BearCurse();
            if (plan.Edition < 3 && Clock == Rules.Dusk) SendWalkers();
            if (plan.Edition < 3 && run.AwakeTicks == 2) Reckon();
            if (run.Awake) Pursue();
            StepJobs();
            StepParty();
        }

        // Rain does not wait for the chart's own weather on a flooded island.
        Air Skies(Air air) => run == null || plan.Edition < 2 || Theme.Rain <= air.Rain ? air :
            new Air(air.DaylightHours, Theme.Rain, air.Wind);

        // ------------------------------------------------------------- cold

        // Heat goes in the wind and comes back beside a fire. Running, a
        // hedge at your back, a lantern and good wool all help.
        void Chill(int seat)
        {
            Sailor p = crew[seat];
            Vital v = Of(seat);
            bool ship = Harbor.OnShip(p.Position) || Harbor.OnBoat(p.Position, Phase);
            if (ship || plan.Hut?.Inside(p.Position) == true || Sheltered(p.Position) || ByForge(p.Position))
            {
                run.Warmth[seat] = (ushort)Math.Min(IslandRules.MostWarmth, run.Warmth[seat] + 14);
                return;
            }
            float loss = Clock >= Rules.Night ? IslandRules.NightCold : 1;
            if (v.Lit) loss *= IslandRules.LanternWarmth;
            if (v.Armour == Ware.Cloak) loss *= IslandRules.CloakWarmth;
            if (plan.Maze.Contains(p.Position)) loss *= .7f;
            if (p.Moving && crew.Intent(seat).Walk.Length > 1) loss *= .6f;
            if (Island.Sample(p.Position).Water - p.Y > .5f) loss *= 8;
            // Whole ticks only. The remainder is spread evenly over time.
            int whole = (int)loss;
            if (Rules.Unit((ulong)seat + 0x434f4c44, (ulong)run.Ticks) < loss - whole) whole++;
            run.Warmth[seat] = (ushort)Math.Max(0, run.Warmth[seat] - whole);
            if (run.Warmth[seat] == 0 && run.Ticks % IslandRules.Freeze == 0) Hurt(seat, 1, (byte)Harm.Cold, default, pierce: true);
        }

        bool ByForge(Point p)
        {
            foreach (var s in plan.Spots)
                // The mill keeps cold irons beside the flour. Only an
                // open-air smith still works over an exposed coal fire.
                if (s.Kind == SpotKind.Person && s.Arg == (byte)Person.Smith)
                    return !s.InShop && s.At.Distance(p) < 4.5f;
            return false;
        }

        // -------------------------------------------------------- the ground

        bool Wading(int seat)
        {
            Sailor p = crew[seat];
            for (int i = 0; i < plan.Pools.Count; i++)
            {
                var pool = plan.Pools[i];
                if ((run.Planked & 1 << i) != 0 || (p.Position - pool.At).Squared > pool.Radius * pool.Radius || MathF.Abs(p.Y - pool.Y) > 1.2f) continue;
                return true;
            }
            return false;
        }

        float Footing(int seat)
        {
            float pace = 1;
            if (Wading(seat)) pace *= IslandRules.WadePace;
            if (run.Frozen(seat)) pace *= .88f;
            if (!HeldBy(seat)) return pace;
            if (plan.Curse == Curse.Gathering) pace *= 1 - .3f * MathF.Min(1, run.Heft / (float)IslandRules.FullLoad);
            // A second pair of hands under the glass.
            if (run.Beside(MateKind.Bram, crew[seat].Position, 5)) pace *= 1.1f;
            return pace;
        }

        int Burn(int seat)
        {
            if (run.Beside(MateKind.Wren, crew[seat].Position, 9) && run.Ticks % 2 == 0) return 0;
            return Theme.Burn;
        }

        // ------------------------------------------------- seeing and hiding

        // How far this foe could make this hunter out today. Nothing at all
        // when there is smoke between them, or a bargain.
        float Veil(in Foe f, int seat, float range, bool witness)
        {
            if (!witness && (Peaceful(f) || Kin(f))) return 0;
            Sailor p = crew[seat];
            bool running = p.Moving && crew.Intent(seat).Walk.Length > 1, fog = run.Since(Dawn.Fog);
            range *= Theme.Sight;
            if (fog) range *= .75f;
            if (running) range *= Theme.Noise * (fog ? 1.3f : 1);
            if (Of(seat).Armour == Ware.Cloak) range *= .72f;
            if (Theme.Pools > 0 && Wading(seat)) range *= 1.5f;
            if (SmokeBetween(f.At, p.Position)) return 0;
            if (f.Home == Hiding && f.State == FoeState.Rest && plan.Covered(f.Anchor, run))
                range = MathF.Min(range, IslandRules.AmbushSight);
            return range;
        }

        bool SmokeBetween(Point from, Point to)
        {
            foreach (var cloud in run.Clouds)
            {
                if (cloud.Life == 0) continue;
                Point d = to - from;
                float u = Rules.Clamp((cloud.At - from).Dot(d) / MathF.Max(.01f, d.Squared), 0, 1);
                if ((from + d * u).Distance(cloud.At) < 3.2f) return true;
            }
            return false;
        }

        // Tollmen keep their word until the glass comes through.
        bool Peaceful(in Foe f) => f.Kind == FoeKind.Rival && !Scavenger.Is(f) && plan.Tolled && !f.Woken &&
            (run.Knows(Mark.Truce) || (plan.Edition >= 3 || !run.Awake && !run.Knows(Mark.TollRun)) &&
                f.Anchor.Distance(plan.Gate) < 12);

        void Provoke(ref Foe f, int seat)
        {
            if (seat < 0) return;
            if (Peaceful(f)) run.Learn(Mark.TollRun);
            if (plan.Edition >= 3 && (Peaceful(f) || Kin(f))) f.Woken = true;
        }

        void AskToll(int seat)
        {
            if (!plan.Tolled || run.Knows(Mark.TollPaid) || run.Knows(Mark.Truce) ||
                plan.Edition < 3 && (run.Awake || run.Knows(Mark.TollRun))) return;
            Point d = crew[seat].Position - plan.Gate;
            float along = d.Dot(plan.GateAhead);
            if (along < 1.5f || along > 6 || MathF.Abs(d.Dot(plan.GateAhead.Right)) > 6.5f) return;
            if (plan.Edition >= 3)
            {
                for (int i = 2; i < run.FoeCount; i++)
                {
                    ref Foe guard = ref run.Foes[i];
                    if (!guard.Alive || !Peaceful(guard) ||
                        !Sees(guard, seat, Foes.Card(guard.Kind).Sight, witness: true)) continue;
                    guard.Woken = true;
                    run.Learn(Mark.TollRun);
                    Tell(VoyageEventKind.Voice, guard.At, guard.Y + 1.5f, value: 90);
                }
                return;
            }
            run.Learn(Mark.TollRun);
            Tell(VoyageEventKind.Voice, plan.Gate, Floor(plan.Gate) + 1.5f, value: 90);
        }

        bool AtSong(in Foe f, int index)
        {
            const float close = 1.2f;
            float gap = f.At.Distance(run.BirdAt);
            if (gap <= close) return true;
            if (plan.Edition < 3 || f.Kind != FoeKind.Hound) return false;
            // A second nose can follow the sound over a companion's
            // shoulder. Both need not have their feet in the same spot.
            var dog = Foes.Card(f.Kind);
            float span = 2 * dog.Radius;
            if (gap > close + span) return false;
            for (int i = 1; i < run.FoeCount; ++i)
            {
                ref var other = ref run.Foes[i];
                if (i == index || other.Kind != f.Kind || !other.Alive || MathF.Abs(other.Y - f.Y) > dog.Height ||
                    other.At.Distance(run.BirdAt) > close || f.At.Distance(other.At) > 1.35f * span ||
                    !contacts.Clear(f.At, f.Y + dog.AimHeight, other.At, other.Y + dog.AimHeight)) continue;
                return true;
            }
            return false;
        }

        // Once the hind paws bear weight, turn the shoulders toward
        // the first usable step. Push off over one more beat.
        float PushOff(ref Foe f, ref Mind mind, Point way)
        {
            if (mind.Clock <= 0) return 1;
            if (mind.Clock == Foes.HoundRise)
            {
                Point lead = Lead(f.At, way);
                Point d = lead - f.At;
                if (d.Squared > .01f && Point.Forward(f.Yaw).Dot(d.Unit) < .98f)
                {
                    Face(ref f, lead, 7);
                    return 0;
                }
            }
            mind.Clock--;
            return 1 - mind.Clock / (float)Foes.HoundRise;
        }

        // Something other than a hunter has this one's attention.
        bool Stray(ref Foe f, int index, float pace, int mate)
        {
            // Only a sleeping hound needs time to get to its feet.
            // A new target, an interruption or a lost sound cancels it.
            bool hound = plan.Edition >= 3 && f.Kind == FoeKind.Hound;
            ref var mind = ref run.Minds[index];
            if (hound && f.State != FoeState.Prowl) mind.Clock = 0;
            if (f.State is not (FoeState.Rest or FoeState.Prowl or FoeState.Notice or FoeState.Chase)) return false;
            if (run.Bird > 0 && f.Kind != FoeKind.Sentinel && !Foes.Boss(f.Kind) && f.At.Distance(run.BirdAt) < 32 &&
                (f.Target < 0 || crew[f.Target].Position.Distance(f.At) > 5))
            {
                f.Target = -1;
                if (hound)
                {
                    mind.Aim = run.BirdAt;
                    if (f.State == FoeState.Rest) mind.Clock = 2 * Foes.HoundRise;
                }
                if (f.State != FoeState.Prowl) Enter(ref f, FoeState.Prowl, 0);
                if (hound && mind.Clock > Foes.HoundRise) { mind.Clock--; return true; }
                if (!AtSong(f, index))
                {
                    Point way = Waypoint(f.At, run.BirdAt);
                    if (hound)
                    {
                        if (SlipPast(f, index, way, Foes.Card(f.Kind), out var flank)) way = flank;
                        pace *= PushOff(ref f, ref mind, way);
                        if (pace <= 0) return true;
                    }
                    Pace(ref f, way, pace * .85f, mate: mate);
                }
                else if (hound) { mind.Clock = 0; Face(ref f, run.BirdAt, 7); }
                return true;
            }
            if (hound) mind.Clock = 0;
            if (plan.Edition >= 3 || f.Home != Walker || f.State > FoeState.Prowl || (run.Ticks + index) % 5 == 0) return false;
            // Up and down the same road they always took.
            float beat = .5f + .5f * MathF.Sin(run.Ticks * .0011f + index * 1.9f);
            Point goal = Island.Road[(int)(beat * (Island.Road.Count - 1))];
            f.State = FoeState.Prowl;
            Pace(ref f, Waypoint(f.At, goal), pace * .4f, mate: mate);
            f.Anchor = f.At;
            return true;
        }

        void Trip()
        {
            for (int k = 0; k < run.Snares.Length; k++)
            {
                if (!run.Snares[k].Set) continue;
                for (int i = 1; i < run.FoeCount; i++)
                {
                    ref Foe f = ref run.Foes[i];
                    if (!f.Alive || f.Kind is FoeKind.Porter or FoeKind.Moth || Foes.Boss(f.Kind) || f.At.Distance(run.Snares[k].At) > .8f ||
                        MathF.Abs(f.Y - run.Snares[k].Y) > 1) continue;
                    Tell(VoyageEventKind.Clicked, f.At, f.Y + .3f, target: i, value: 65);
                    run.Snares[k] = default;
                    Enter(ref f, FoeState.Stunned, 5 * Rules.Hz);
                    break;
                }
            }
        }

        // ---------------------------------------------------------- the days

        int Spawn(FoeKind kind, Point at, short home, bool woken, FoeState state = FoeState.Rest)
        {
            int slot = Vacant();
            if (slot < 0) return -1;
            run.Foes[slot] = new Foe
            {
                Kind = kind, At = at, Anchor = at, Y = Floor(at), Home = home, Target = -1, Woken = woken, State = state,
                Yaw = (Island.Port.Center - at).Yaw,
                Health = (short)MathF.Ceiling(Foes.Card(kind).Health * RunRules.FoeHealth(run.Threat, 1))
            };
            return slot;
        }

        static void Vanish(ref Foe f) { f.State = FoeState.Dead; f.Timer = 300; f.Target = -1; }

        void SendWalkers()
        {
            // Nobody walks whose bones have been covered.
            bool graves = run.Since(Dawn.Graves), quiet = plan.Theme == Contracts.Theme.Haunted && run.Knows(Mark.Truce);
            int count = Math.Min(plan.Walkers.Count, quiet ? 0 : Theme.Nights + (graves ? 2 : 0));
            for (int i = quiet && graves ? Theme.Nights : 0; i < count; i++)
            {
                var den = plan.Walkers[i];
                if (!Watched(den.At, 16)) Spawn(den.Kind, den.At, Walker, false);
            }
        }

        // Called when the day turns, before what sleeps on the island is refilled.
        void NewDay()
        {
            if (plan.Edition < 3)
                for (int i = 2; i < run.FoeCount; i++)
                    if (run.Foes[i].Home == Walker && run.Foes[i].Alive && !Watched(run.Foes[i].At, 20)) Vanish(ref run.Foes[i]);
            int night = run.Day - 2;
            if (night < plan.Dawns.Count)
                switch (plan.Dawns[night])
                {
                    case Dawn.Thief when plan.Edition < 3:
                        int i = plan.Looted;
                        if (i >= 0 && !run.Has(i, RunState.Opened)) run.Spots[i] |= RunState.Opened | RunState.CoinsTaken | RunState.Cut | 7;
                        break;
                    case Dawn.Raiders when plan.Edition < 3:
                        for (int k = 0; k < 2; k++)
                        {
                            Point p = Island.Road[Island.Road.Count * (k + 1) / 3];
                            if (!Watched(p, 20)) Spawn(FoeKind.Rival, p, Walker, false);
                        }
                        break;
                }
            PayParty();
        }

        // ----------------------------------------------------- the way home

        // The town hears it. So does everybody who has been waiting for it.
        void Reckon()
        {
            foreach (var hide in plan.Ambushes)
            {
                if (run.Has(hide.Spot, RunState.Opened) || Watched(hide.At, 10)) continue;
                int count = hide.Count + (run.Day > 2 ? 1 : 0);
                for (int i = 0; i < count; i++)
                {
                    int slot = Spawn(hide.Kind, hide.At + (hide.Road - hide.At).Unit.Right * (i * .9f - .4f), Hiding, false);
                    if (slot >= 0) run.Foes[slot].Yaw = (hide.Road - hide.At).Yaw;
                }
            }
            for (int i = 0; i < plan.Jobs.Count; i++)
                if (plan.Jobs[i].Card.Friend && run.Knows(Mark.Paid0 + (byte)i))
                    Enlist(MateKind.Friend, plan.Quay + new Point(1.6f * i - 2.4f, 2.4f), 0);
        }

        bool Outside(Point p) => !plan.Maze.Contains(p) && !Harbor.OnBoat(p, Phase) && !Harbor.OnShip(p);

        // The gate keeps opening behind whoever is running. Speed is the
        // only thing that keeps the pack small.
        void Pursue()
        {
            Point glass = this[BodyId.Tideglass].Position;
            if (!Outside(glass)) return;
            if (run.AwakeTicks % (5 * Rules.Hz) == 0) Tell(VoyageEventKind.Chimed, Island.Port.Beacon, Floor(Island.Port.Beacon) + 6, target: 3, value: 95);
            if (plan.Edition >= 3) return;
            if (run.AwakeTicks % IslandRules.PackEvery != 0 || run.Packs >= IslandRules.MostPack) return;
            var door = Island.Works.Entrance;
            Point gate = door.Along(4);
            if (Watched(gate, 14)) return;
            int hunting = 0;
            for (int i = 1; i < run.FoeCount; i++) if (run.Foes[i].Alive && run.Foes[i].Woken) hunting++;
            if (hunting > 9) return;
            run.Packs++;
            var kind = Theme.Night is FoeKind.Briar or FoeKind.Rival or FoeKind.FeverSac ? FoeKind.Hound : Theme.Night;
            // One to throw and one to chase is as many as a running crew can read.
            for (int i = 0; i < 2; i++)
                Spawn(i == 1 && kind == FoeKind.Acolyte ? FoeKind.Rat : kind, gate + door.Outward.Right * (1.6f * i - .8f), Pack, true, FoeState.Prowl);
            Tell(VoyageEventKind.Growl, gate, Floor(gate) + 1, value: 95);
        }

        // ---------------------------------------------------------- the glass

        public bool Quenched(int seat) => run != null && run.Awake && plan.Curse == Curse.Drowning && !Won &&
            this[BodyId.Tideglass].Position.Distance(crew[seat].Position) < Quench;

        void BearCurse()
        {
            if (!run.Awake || Won) return;
            Body glass = this[BodyId.Tideglass];
            int holder = -1;
            for (int seat = 0; seat < Rules.Crew; seat++) if (HeldBy(seat)) holder = seat;
            bool aboard = Harbor.OnShip(glass.Position) || Harbor.OnBoat(glass.Position, Phase);
            switch (plan.Curse)
            {
                case Curse.Jealous:
                    if (holder >= 0) run.Resting = false;
                    else if (!run.Resting && Grip == Grip.Free && !aboard && run.AwakeTicks > 60)
                    {
                        run.Resting = true;
                        Tell(VoyageEventKind.Growl, glass.Position, glass.Y + .4f, value: 100);
                        Draw(glass.Position, 40, Nearest(glass.Position));
                    }
                    break;
                case Curse.Gathering:
                    run.Heft = (ushort)(holder >= 0 ? Math.Min(run.Heft + 1, IslandRules.FullLoad) : Math.Max(run.Heft - 24, 0));
                    break;
                case Curse.Greedy:
                    if (holder < 0 || run.Ticks % IslandRules.GreedBeat != 0) break;
                    Vital v = Of(holder);
                    int slot = -1;
                    for (int i = 0; i < v.Pocket.Length; i++) if (v.Count[i] > 0) { slot = i; break; }
                    if (slot >= 0) { v.Spend(slot); Tell(VoyageEventKind.Used, glass.Position, glass.Y, holder, (int)Ware.Bread); }
                    else Hurt(holder, 1, (byte)Harm.Greed, default, pierce: true);
                    break;
            }
        }

        int Nearest(Point at)
        {
            int best = -1;
            for (int seat = 0; seat < Rules.Crew; seat++)
                if (crew[seat].Active && (best < 0 || crew[seat].Position.Distance(at) < crew[best].Position.Distance(at))) best = seat;
            return best;
        }
    }
}

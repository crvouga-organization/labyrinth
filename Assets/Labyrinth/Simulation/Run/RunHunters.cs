using System;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    // A hunt is one permadeath run on one island. Voyages saved before runs
    // existed have no state here and keep the rules they were started with.
    public sealed partial class Expedition
    {
        readonly bool hunting;
        RunPlan plan;
        RunState run;

        public RunState Hunt => run;
        public RunPlan HuntPlan => plan;
        bool GateOpen => Clock < Rules.Night || run != null && run.Awake;

        void BeginRun(RunState saved, RunPlan begun = null)
        {
            plan = null;
            run = null;
            if (!hunting) return;
            plan = begun ?? RunPlan.For(Island, Run) ?? throw new ArgumentException("A hunt needs a surveyed maze");
            _ = plan.Walks;
            run = saved ?? new RunState(plan);
            if (saved == null) Rouse();
        }

        Vital Of(int seat) => run.Crew[seat];

        void Tell(VoyageEventKind kind, Point at, float y, int seat = -1, int target = -1, float value = 60)
        {
            // Never let a busy fight crowd out a mechanism or a rescue.
            if (eventCount < 44) Notify(kind, at, seat, target, value, y);
        }

        // Timers that belong to a body, before anybody chooses what to do.
        void BreatheRun()
        {
            run.Ticks++;
            if (run.Awake) run.AwakeTicks++;
            if (run.BellGlow > 0 && --run.BellGlow == 0) run.BellLit = 255;
            for (int seat = 0; seat < Rules.Crew; seat++)
            {
                ref Sailor p = ref crew.Mutable(seat);
                if (!p.Occupied) continue;
                Vital v = Of(seat);
                if (v.Mercy == RunRules.Returning)
                {
                    var will = crew.Intent(seat);
                    if (p.Online && (will.Walk.Squared > .01f || will.Action != Verb.None)) v.Mercy = 60;
                    continue;
                }
                if (v.Mercy > 0) v.Mercy--;
                if (v.Dodge > 0) v.Dodge--;
                if (v.DodgeWait > 0) v.DodgeWait--;
                if (v.Ready > 0) v.Ready--;
                v.Push = v.Push.Squared < .04f ? default : v.Push * .8f;
                if (!p.Active) { v.Speaker = -1; v.Page = Talk.None; v.Climb = 0; continue; }
                if (v.Lit)
                {
                    int burn = plan.Edition > 1 ? Burn(seat) : plan.Theme == Contracts.Theme.Haunted && run.Ticks % 2 == 0 ? 2 : 1;
                    v.Oil = (ushort)Math.Max(0, v.Oil - burn);
                    if (v.Oil == 0) v.Lit = false;
                }
                if (v.Swing > 0 && --v.Swing == 0) Land(seat);
                if (v.Climb > 0 && --v.Climb == 0) Climbed(seat);
                if (v.Fever > 0 && run.Ticks % RunRules.PoisonBeat == 0)
                {
                    v.Fever--;
                    Hurt(seat, 1, (byte)Harm.Fever, default, pierce: true);
                }
                if (HeldBy(seat) && plan.Curse == Curse.Thirsting && run.Ticks % RunRules.ThirstBeat == 0)
                    Hurt(seat, 1, (byte)Harm.Thirst, default, pierce: true);
                if (v.Speaker >= 0 && !Attending(p, v)) { v.Speaker = -1; v.Page = Talk.None; }
                int bay = plan.Maze.Find(p.Position);
                if (bay >= 0) run.Deepest = Math.Max(run.Deepest, (byte)plan.Maze.Bays[bay].Ring);
            }
            PlayChime();
            if (!run.Awake && Found) Wake();
            if (plan.Edition < 2) return;
            StepMaze(); StepPuzzles(); StepIsland(); StepWater();
        }

        // Once a tick, before anybody acts. Foes step with the other foes.
        partial void StepMaze();
        partial void StepPuzzles();
        partial void StepIsland();

        bool Attending(in Sailor p, Vital v)
        {
            Spot s = plan.Spots[v.Speaker];
            float reach = s.Solid + 2.4f;
            Point at = run.Address(s, out float y);
            return (at - p.Position).Squared < reach * reach && MathF.Abs(y - p.Y) < 2 && AcrossCounter(p, s, at, y);
        }

        // Pace, momentum and knocks, before the contact solve.
        Point Stride(int seat, Point walk, Point ordinary)
        {
            Vital v = Of(seat);
            if (v.Climb > 0) return default;
            if (Snared(seat)) return v.Push;
            if (v.Dodge > 0) return v.Dash * RunRules.DodgeSpeed;
            float pace = 1;
            if (v.Swing > 0) pace *= RunRules.SwingPace;
            if (v.Armour == Ware.Mail) pace *= .95f;
            pace *= Mired(crew[seat].Position, crew[seat].Y);
            if (HeldBy(seat) && plan.Curse == Curse.Leaden) pace *= RunRules.HeavyPace;
            if (plan.Edition > 1) pace *= Footing(seat);
            return ordinary * pace + v.Push;
        }

        void Dodge(int seat)
        {
            Vital v = Of(seat);
            Sailor p = crew[seat];
            if (v.DodgeWait > 0 || v.Climb > 0 || Snared(seat) || HeldBy(seat) || Holder == seat) return;
            Point walk = crew.Intent(seat).Walk;
            v.Dash = walk.Squared > .04f ? walk.Unit : Point.Forward(p.Yaw) * -1f;
            v.Dodge = RunRules.DodgeTicks;
            v.DodgeWait = RunRules.DodgeRest;
            v.Swing = 0;
            Tell(VoyageEventKind.Foot, p.Position, p.Y, seat, value: 4);
        }

        // Nothing sees, hunts or hurts somebody who has yet to move.
        bool Quarry(int seat) => crew[seat].Active && Of(seat).Mercy != RunRules.Returning;

        // Returns whether it landed. A dodge or a moment's mercy avoids it.
        bool Hurt(int seat, int harm, byte cause, Point from, bool pierce = false)
        {
            ref Sailor p = ref crew.Mutable(seat);
            Vital v = Of(seat);
            if (p.Life != Condition.Awake || !p.Online || !pierce && (v.Mercy > 0 || v.Dodge > 0)) return false;
            if (plan.Edition > 1 && (harm = Shield(seat, harm, cause, pierce)) < 0) return false;
            if (!pierce && v.Armour != Ware.None)
            {
                harm = Math.Max(1, harm - Wares.Card(v.Armour).Power);
                if (++v.ArmourWear >= Wares.Card(v.Armour).Wear) { v.Armour = Ware.None; v.ArmourWear = 0; }
            }
            v.Health = (byte)Math.Max(0, v.Health - harm);
            v.Felled = cause;
            if (!pierce)
            {
                v.Mercy = RunRules.Mercy;
                // A nip stops nobody's arm, or three rats would hold a grown
                // person still until there was nothing left of them.
                if (harm > 1 || plan.Edition < 2) v.Swing = 0;
                v.Speaker = -1;
                if (plan.Edition < 2) v.Climb = 0;
                if (from.Squared > 0) v.Push = (p.Position - from).Unit * (2 + harm);
                if (harm >= 3 && (HeldBy(seat) || Holder == seat)) Release(seat);
                if (plan.Theme == Contracts.Theme.Plague && v.Armour != Ware.Herbmask && cause is (byte)FoeKind.Rat or (byte)FoeKind.Hound)
                    v.Fever = (byte)Math.Max((int)v.Fever, 3);
            }
            Tell(VoyageEventKind.Struck, p.Position, p.Y + 1.1f, seat, cause, 40 + 12 * harm);
            if (v.Health > 0 || plan.Edition > 1 && Spared(seat)) return true;
            p.Life = Condition.Down;
            bleed[seat] = RunRules.Bleed;
            run.Killer = cause;
            Release(seat);
            v.Swing = v.Dodge = v.Climb = 0;
            Notify(VoyageEventKind.Down, p.Position, seat, y: p.Y);
            return true;
        }

        void Mend(int seat, int points)
        {
            Vital v = Of(seat);
            v.Health = (byte)Math.Min(v.Most, v.Health + points);
        }

        // Whether somebody there, with their feet at this height, is on stakes.
        bool Staked(Point at, float y)
        {
            for (int i = 0; i < plan.Stakes.Count; i++)
            {
                var (mid, half, floor) = plan.Stakes[i];
                if (MathF.Abs(at.X - mid.X) <= half.X && MathF.Abs(at.Z - mid.Z) <= half.Z && y <= floor + 1.7f) return true;
            }
            return false;
        }

        // The parapet round them is level and the ground is not, so from the low
        // side it hides whoever lies behind it. Raised arms still reach over.
        const float Raised = 2.15f;
        bool OverEdge(Sailor p, Sailor hurt) => run != null && Staked(hurt.Position, hurt.Y) && WithinReach(p, hurt.Position, hurt.Y) &&
            contacts.Clear(p.Position, p.Y + Raised, hurt.Position, p.Y + Raised);

        // Nobody can get up on stakes. Whoever is helped off them is pulled
        // over the edge, to the side of whoever does it: the first free place
        // on the same floor, looking away from the stakes first, and in the
        // helper's own steps where there is none.
        void PullClear(int seat, Point by, float y)
        {
            ref Sailor p = ref crew.Mutable(seat);
            if (!Staked(p.Position, p.Y)) return;
            float away = (by - p.Position).Yaw;
            for (int k = 0; k <= 12; k++)
            {
                Point at = k == 12 ? by : by + Point.Forward(away + (k + 1) / 2 * (k % 2 == 0 ? 1 : -1) * (MathF.PI / 6)) * .75f;
                float floor = MathF.Max(Floor(at), plan.Built.Footing(at, y, run, run.Ticks, out _));
                if (Staked(at, floor) || k < 12 && (MathF.Abs(floor - y) > Buildings.Step || !contacts.Clear(by, y + .8f, at, floor + .8f, .3f) ||
                    plan.Built.Inside(at, floor, floor + Mechanics.SailorHeight, Mechanics.SailorRadius, run, run.Ticks) ||
                    Stones.For(Island, plan).Blocked(at, floor, Mechanics.SailorRadius))) continue;
                bodies[seat] = new Body(at, floor + .02f, p.Yaw, support: Support.Ground);
                p.Position = at;
                p.Y = floor + .02f;
                return;
            }
        }

        void StandUp(int seat, int helper, Point by, float y)
        {
            PullClear(seat, by, y);
            ref Sailor p = ref crew.Mutable(seat);
            p.Life = Condition.Awake;
            bleed[seat] = 0;
            Vital v = Of(seat);
            v.Health = 4;
            v.Mercy = 60;
            Notify(VoyageEventKind.Rescued, p.Position, helper, seat, y: p.Y);
        }

        // Everybody still here is dead and the living have gone away. The run
        // waits for them, but the dead may choose not to.
        public bool Deserted
        {
            get
            {
                if (run == null || Won || Wipe) return false;
                int here = 0;
                for (int i = 0; i < Rules.Crew; i++)
                {
                    if (!crew[i].Online) continue;
                    if (crew[i].Life != Condition.Dead) return false;
                    here++;
                }
                return here > 0;
            }
        }

        // Nobody returns at dawn. A run ends when nobody can stand anyone up.
        void SurviveRun(ReadOnlySpan<int> helpers)
        {
            int awake = 0, sleeping = 0, waiting = 0;
            for (int i = 0; i < Rules.Crew; i++)
            {
                ref Sailor p = ref crew.Mutable(i);
                if (!p.Occupied || p.Life == Condition.Dead) continue;
                if (!p.Online) { waiting++; continue; }
                if (p.Life == Condition.Down && helpers[i] >= 0) StandUp(i, helpers[i], crew[helpers[i]].Position, crew[helpers[i]].Y);
                if (p.Life == Condition.Asleep) sleeping++;
                else if (p.Life == Condition.Awake) awake++;
            }
            bool porter = run.Aid && FindPorter(out int carrier) && run.Foes[carrier].Alive;
            int down = 0;
            for (int i = 0; i < Rules.Crew; i++)
            {
                ref Sailor p = ref crew.Mutable(i);
                if (!p.Occupied || p.Life != Condition.Down) continue;
                bool hope = awake + sleeping > 0 || porter;
                if (hope && --bleed[i] > 0) { down++; continue; }
                p.Life = Condition.Dead;
                p.Moving = false;
                bleed[i] = 0;
                bodies[i] = default;
                Notify(VoyageEventKind.Dead, p.Position, i, y: p.Y);
                RefreshLoads();
            }
            if (!Won && awake + sleeping + down + waiting == 0)
            {
                Wipe = true;
                NotifyBody(VoyageEventKind.Wipe, BodyId.Hunter);
                return;
            }
            bool rested = awake + down == 0 && sleeping > 0;
            if (Clock != 0 && !rested) return;
            crew.Dawn();
            if (run.Day < byte.MaxValue) run.Day++;
            Notify(VoyageEventKind.Dawn, Harbor.Landing);
            if (plan.Edition > 1) NewDay();
            for (int i = 0; i < Rules.Crew; i++)
            {
                ref Sailor p = ref crew.Mutable(i);
                if (p.Life != Condition.Asleep) continue;
                p.Life = Condition.Awake;
                Mend(i, RunRules.RestHealth);
            }
            Rouse();
        }

        // A lit fire keeps the maze out. Somewhere safe has to exist.
        bool Sheltered(Point p, float pad = 0)
        {
            // Current hearths test exposure at the bowl before anyone
            // seeks shelter. Old expeditions tested the sailor instead.
            if (run.LegacyAlarm && plan.Curse == Curse.Drowning && this[BodyId.Tideglass].Position.Distance(p) < Quench) return false;
            for (int i = 0; i < plan.Spots.Count; i++)
            {
                Spot s = plan.Spots[i];
                if (Burning(i) && (s.At - p).Squared < (6.2f + pad) * (6.2f + pad)) return true;
            }
            return false;
        }

        bool CanCamp(int seat)
        {
            Sailor p = crew[seat];
            if (!p.Active || HeldBy(seat) || Holder == seat || run.Awake) return false;
            if (!Near(p, Harbor.Landing) && !AtBerth(seat))
            {
                bool fire = false;
                foreach (int i in plan.Fires)
                {
                    var s = plan.Spots[i];
                    if (!Burning(i)) continue;
                    fire |= Near(p, s.At, plan.EmberY(s));
                }
                if (!fire) return false;
            }
            for (int i = 0; i < run.FoeCount; i++)
                if (run.Foes[i].Alive && run.Foes[i].State >= FoeState.Chase && run.Foes[i].Kind != FoeKind.Porter &&
                    run.Foes[i].At.Distance(p.Position) < 16) return false;
            return true;
        }

        // Solid furniture and fallen walls. The contact solver never sees
        // them, so the wish to walk is trimmed before it is solved.
        Point AroundRun(BodyId id, Body body, Point velocity)
        {
            if (run == null || id >= BodyId.Barrel) return velocity;
            if (plan.Edition > 1) velocity = AroundBuilt(id, body, velocity);
            if (id == BodyId.Tideglass && Grip == Grip.Free) return velocity;
            float girth = id == BodyId.Tideglass ? Harbor.CargoRadius : Mechanics.SailorRadius;
            if (plan.Lookout is TimberLookout tower) velocity = AlongRail(tower, body, velocity, girth);
            for (int i = 0; i < plan.Spots.Count; i++)
            {
                Spot s = plan.Spots[i];
                if (s.Solid <= 0 || MathF.Abs(body.Y - s.Y) > 1.6f) continue;
                Point offset = body.Position - run.Location(s);
                if (offset.Squared > 16) continue;
                velocity = GuardianContacts.Slide(offset, velocity, s.Solid + girth, id < BodyId.Tideglass);
            }
            if (plan.Creel is Fishery set && body.Y < set.Foot + Fishery.Head &&
                body.Y + 1.6f > set.Foot && (body.Position - set.Peg).Squared < 4)
                velocity = GuardianContacts.Slide(body.Position - set.Peg, velocity, Fishery.Girth + girth, id < BodyId.Tideglass);
            foreach (var cart in plan.Carts)
            {
                byte value = run.Spots[cart.Index];
                if (Peddler.Home(value) || !run.Present(cart.Index)) continue;
                Point at = cart.At(value);
                if ((at - body.Position).Squared < 4 && MathF.Abs(body.Y - cart.Floor(at)) < 1.6f)
                    velocity = GuardianContacts.Slide(body.Position - at, velocity, Peddler.Radius + girth, id < BodyId.Tideglass);
            }
            velocity = AroundStones(body, velocity, girth, id < BodyId.Tideglass);
            for (int i = 0; i < plan.Bars.Count; i++)
                if (run.Barred(i)) velocity = Halt(plan.Bars[i].Wall, body, girth, velocity);
            if (run.AwakeTicks < 45) return velocity;
            foreach (var fall in plan.Falls) velocity = Halt(fall, body, girth, velocity);
            return velocity;
        }

        bool Walled(Point a, Point b)
        {
            if (run.AwakeTicks < 45) return false;
            foreach (var fall in plan.Falls) if (Crossed(fall, a, b)) return true;
            return false;
        }
    }
}

using System;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    public sealed partial class Expedition
    {
        // The Hunter keeps the solver's body, so walls, doors and slopes stop
        // it as they stop a sailor. This decides only where it wants to go.
        Body Prowl(Body cat)
        {
            if (plan.Edition > 1) return Track(cat);
            ref Foe f = ref run.Foes[HunterIndex];
            f.At = cat.Position;
            f.Y = cat.Y;
            f.Yaw = cat.Yaw;
            if (f.Timer > 0) f.Timer--;
            var card = Foes.Card(FoeKind.Hunter);
            float chase = (run.Awake ? RunRules.HunterAwake : RunRules.HunterChase) * RunRules.FoePace(run.Threat);
            if (f.Target >= 0 && !Quarry(f.Target)) f.Target = -1;
            Point Ahead(Point goal) => Skirt(cat, Waypoint(cat.Position, goal));
            switch (f.State)
            {
                case FoeState.Flee:
                    f.Target = -1;
                    if (f.Timer == 0) Enter(ref f, FoeState.Prowl, 0);
                    Point den = f.Home >= 0 ? plan.Maze.Bays[f.Home].At : Island.Works.Den;
                    return cat.Position.Distance(den) < 2 ? Seek(cat, den, 0) : Seek(cat, Ahead(den), 5.4f, true);
                case FoeState.Notice:
                    if (f.Timer == 0) Enter(ref f, FoeState.Chase, 200);
                    return Seek(cat, f.Target >= 0 ? crew[f.Target].Position : cat.Position + Point.Forward(cat.Yaw), 0);
                case FoeState.Windup:
                    if (f.Timer == 0)
                    {
                        Enter(ref f, FoeState.Strike, card.Strike);
                        Tell(VoyageEventKind.Growl, f.At, f.Y + 1, target: HunterIndex, value: 80);
                    }
                    return Seek(cat, f.Target >= 0 && f.Timer > 6 ? crew[f.Target].Position : cat.Position + Point.Forward(cat.Yaw), 0);
                case FoeState.Strike:
                    Maul(ref f, card.Radius + Mechanics.SailorRadius + .4f, card.Harm);
                    if (f.Timer == 0) Enter(ref f, FoeState.Recover, card.Recover);
                    Point leap = Point.Forward(cat.Yaw) * (card.Lunge * Rules.Hz / card.Strike);
                    return new Body(cat.Position, cat.Y, cat.Yaw, leap, cat.Vertical, cat.Support);
                case FoeState.Recover:
                case FoeState.Stunned:
                    if (f.Timer == 0) Enter(ref f, FoeState.Chase, 200);
                    return Seek(cat, cat.Position + Point.Forward(cat.Yaw), 0);
                case FoeState.Chase:
                    // Awake, it follows the treasure wherever it goes.
                    if (run.Awake && f.Target < 0) f.Target = (sbyte)Closest(cat.Position);
                    if (f.Target < 0 || f.Timer == 0 && !run.Awake) { f.Target = -1; Enter(ref f, FoeState.Prowl, 0); break; }
                    if (run.Awake && Grip == Grip.Player && Carrier != f.Target && run.Ticks % 90 == 0) f.Target = (sbyte)Carrier;
                    Sailor prey = crew[f.Target];
                    if (Harbor.OnBoat(prey.Position, Phase) || Harbor.OnShip(prey.Position) || Harbor.OnPier(prey.Position))
                    {
                        f.Target = -1;
                        return Seek(cat, prey.Position, 0);
                    }
                    if (!run.Awake && Sheltered(prey.Position)) { f.Target = -1; Enter(ref f, FoeState.Prowl, 300); break; }
                    bool clear = Sees(f, f.Target, 70);
                    if (clear) f.Timer = 200;
                    float gap = prey.Position.Distance(cat.Position);
                    if (clear && gap < card.Reach && MathF.Abs(prey.Y - cat.Y) < 1.6f &&
                        (prey.Position - cat.Position).Unit.Dot(Point.Forward(cat.Yaw)) > .8f)
                    {
                        Enter(ref f, FoeState.Windup, card.Windup);
                        Tell(VoyageEventKind.Tell, f.At, f.Y + 1, target: HunterIndex, value: 75);
                        return Seek(cat, prey.Position, 0);
                    }
                    return Seek(cat, clear && gap < 11 ? Skirt(cat, prey.Position) : Ahead(prey.Position), chase, gap < 5);
            }

            // Prowling. By day it keeps to the stone ring. By night, anywhere.
            if (run.Awake) Enter(ref f, FoeState.Chase, 200);
            else if (run.Ticks % 6 == 0)
            {
                int seat = Notice(f, card.Sight * (Clock >= Rules.Dusk ? 1 : .7f));
                if (seat >= 0 && !Sheltered(crew[seat].Position))
                {
                    f.Target = (sbyte)seat;
                    Enter(ref f, FoeState.Notice, 34);
                    Tell(VoyageEventKind.Growl, f.At, f.Y + 1, target: HunterIndex, value: 90);
                    return Seek(cat, crew[seat].Position, 0);
                }
            }
            var bays = plan.Maze.Bays;
            if (f.Home < 0 || f.Home >= bays.Count || cat.Position.Distance(bays[f.Home].At) < 2.2f || run.Ticks % (50 * Rules.Hz) == 0)
            {
                bool roam = Clock >= Rules.Dusk;
                for (int i = 0; i < 24; i++)
                {
                    int bay = (int)(Rules.Stream(Island.Seed ^ Run, (ulong)(run.Ticks + i)) % (ulong)bays.Count);
                    if (bays[bay].Depth < 0 || !roam && bays[bay].Ring != Ring.Stone || bays[bay].Ring == Ring.Heart) continue;
                    if (NextBay(Math.Max(0, plan.Maze.Find(cat.Position)), bay) < 0) continue;
                    f.Home = (short)bay;
                    break;
                }
            }
            return Seek(cat, f.Home < 0 ? Island.Works.Den : Ahead(bays[f.Home].At), RunRules.HunterProwl);
        }

        // Hurt, it goes where nobody is, and comes back from there.
        void Withdraw(ref Foe f)
        {
            var bays = plan.Maze.Bays;
            int from = Math.Max(0, plan.Maze.Find(f.At));
            float best = -1;
            f.Home = -1;
            for (int i = 0; i < 12; i++)
            {
                int bay = (int)(Rules.Stream(Island.Seed + Run, (ulong)(run.Ticks + i)) % (ulong)bays.Count);
                if (bays[bay].Ring == Ring.Heart || NextBay(from, bay) < 0) continue;
                int near = Closest(bays[bay].At);
                float gap = near < 0 ? 0 : MathF.Min(60, crew[near].Position.Distance(bays[bay].At));
                if (gap > best) { best = gap; f.Home = (short)bay; }
            }
        }

        // The solver slides a body along stone but never steers it.
        Point Skirt(Body cat, Point goal)
        {
            Point d = goal - cat.Position;
            float reach = MathF.Min(1.5f, d.Length);
            if (reach < .3f) return goal;
            foreach (float turn in Turns)
            {
                Point at = cat.Position + Point.Forward(d.Yaw + turn) * reach;
                // Straight on asks for no more room than the way round was
                // found with, or it would turn from the corner it was led past.
                float shoulder = turn == 0 && plan.Edition > 1 ? .28f : .34f;
                if (Walled(cat.Position, at) || Barring(cat.Position, at) || !contacts.Clear(cat.Position, cat.Y + .6f, at, Floor(at) + .6f, shoulder)) continue;
                return turn == 0 ? goal : at;
            }
            return goal;
        }

        int Closest(Point at)
        {
            int best = -1;
            for (int seat = 0; seat < Rules.Crew; seat++)
                if (Quarry(seat) && (best < 0 || crew[seat].Position.Distance(at) < crew[best].Position.Distance(at))) best = seat;
            return best;
        }

        // Stops the Warden where he stands. It takes
        // him a while to be caught by the same thing again.
        void Falter(ref Foe f)
        {
            if (!f.Alive || run.Wary > 0) return;
            run.Wary = RunRules.WardenWary;
            Enter(ref f, FoeState.Exposed, RunRules.WardenStill);
            Tell(VoyageEventKind.Growl, f.At, f.Y + 2.6f, target: WardenIndex, value: 95);
        }

        // What a lesser keeper leaves: the thing the greater one fears, and
        // something for the wounds.
        void Bequeath(in Foe f)
        {
            Point side = Point.Forward(f.Yaw).Right * .6f;
            foreach (var (ware, at) in new[] { (plan.Bane, f.At + side), (Ware.Bandage, f.At - side) })
            {
                if (run.Piles.Count == RunState.MostPiles) run.Piles.RemoveAt(0);
                run.Piles.Add(new Pile { Ware = ware, Count = 1, At = at, Y = Floor(at) });
            }
        }

        int Full(in Foe f) => (int)MathF.Ceiling(RunRules.WardenHealth * RunRules.FoeHealth(run.Threat, plan.Edition < 2 ? 1 : Hands()));

        bool InHeart(Point p)
        {
            int bay = plan.Maze.Find(p);
            return bay >= 0 && plan.Maze.Bays[bay].Ring == Ring.Heart;
        }

        // Hits is a phase mark while he walks, and struck seats while he strikes.
        void Guard(ref Foe f)
        {
            var card = Foes.Card(FoeKind.Warden);
            if (run.Wary > 0) run.Wary--;
            int full = Full(f), phase = f.Health * 3 > full * 2 ? 1 : f.Health * 3 > full ? 2 : 3;
            int seat = -1;
            for (int i = 0; i < Rules.Crew; i++)
                if (Quarry(i) && InHeart(crew[i].Position) &&
                    (seat < 0 || crew[i].Position.Distance(f.At) < crew[seat].Position.Distance(f.At))) seat = i;
            f.Target = (sbyte)seat;
            if (seat < 0)
            {
                // Leaving is allowed. He mends while nobody is watching.
                if (f.State != FoeState.Rest && f.State != FoeState.Prowl) Enter(ref f, FoeState.Prowl, 0);
                if (f.At.Distance(f.Anchor) > 1) Pace(ref f, f.Anchor, 1.6f); else f.State = FoeState.Rest;
                if (run.Ticks % 45 == 0 && f.Health < full) f.Health++;
                return;
            }
            ref Mind mind = ref run.Minds[WardenIndex];
            if (plan.Edition > 1 && (f.State is FoeState.Rest or FoeState.Prowl || phase > mind.Phase && f.State is FoeState.Chase or FoeState.Recover))
            {
                bool angered = mind.Phase > 0 && f.State > FoeState.Prowl;
                mind.Phase = (byte)phase;
                if (angered)
                {
                    // He straightens before he begins to fight differently.
                    Enter(ref f, FoeState.Notice, 44);
                    Tell(VoyageEventKind.Growl, f.At, f.Y + 2.6f, target: WardenIndex, value: 115);
                    return;
                }
            }
            Point prey = crew[seat].Position;
            float gap = prey.Distance(f.At), haste = phase == 1 ? 1 : phase == 2 ? .85f : .72f;
            int Quick(int ticks) => (int)(ticks * haste);
            switch (f.State)
            {
                case FoeState.Rest:
                case FoeState.Prowl:
                    Enter(ref f, FoeState.Notice, 70);
                    Tell(VoyageEventKind.Growl, f.At, f.Y + 2.6f, target: WardenIndex, value: 100);
                    break;
                case FoeState.Notice:
                    Face(ref f, prey, 2.4f);
                    if (f.Timer == 0) Enter(ref f, FoeState.Chase, 70);
                    break;
                case FoeState.Chase:
                    // Three habits, told apart by the arms. Near, he sweeps.
                    // Close and patient, he slams. Far, he puts his head down.
                    bool clear = contacts.Clear(f.At, f.Y + 1.3f, prey, crew[seat].Y + 1.3f);
                    ulong roll = Rules.Stream(Island.Seed, (ulong)run.Ticks) % 100;
                    if (!clear) { if (f.Timer == 0) f.Timer = 20; Pace(ref f, Waypoint(f.At, prey), card.Pace * (2 - haste)); break; }
                    if (gap < 3.9f)
                    {
                        Face(ref f, prey, 3.4f);
                        // He gathers himself between two blows, and so may they.
                        if (plan.Edition > 1 && f.Timer > 44) break;
                        if (phase > 1 && roll < 45 || f.Timer == 0) Begin(ref f, FoeState.Slam, Quick(40));
                        else if ((prey - f.At).Unit.Dot(Point.Forward(f.Yaw)) > .75f) Begin(ref f, FoeState.Sweep, Quick(29));
                        break;
                    }
                    if (gap > 6.2f && f.Timer == 0) { Begin(ref f, FoeState.Charge, Quick(36)); break; }
                    if (phase > 1 && f.Timer == 0 && roll < 40 && Helpers() < 2) { Begin(ref f, FoeState.Summon, 45); break; }
                    Pace(ref f, prey, card.Pace * (2 - haste));
                    break;
                case FoeState.Sweep:
                    if (f.Timer > 9) Face(ref f, prey, 2.2f);
                    if (f.Timer == 3) { Maul(ref f, 4.4f, 3, .05f); Tell(VoyageEventKind.Thrust, f.At, f.Y + 1.5f, target: WardenIndex, value: 90); }
                    if (f.Timer == 0) Enter(ref f, FoeState.Recover, Quick(30));
                    break;
                case FoeState.Slam:
                    if (f.Timer == 3)
                    {
                        Maul(ref f, 5.4f, 5, -2);
                        Tell(VoyageEventKind.Impact, f.At, f.Y, target: WardenIndex, value: 170);
                        // At the last the water he held back comes after it, as
                        // soon as somebody who rolled can roll again.
                        if (phase == 3 && plan.Edition > 1) Leave(PerilKind.Wave, f.Kind, f.At, f.Y, delay: 24);
                    }
                    if (f.Timer == 0) Enter(ref f, FoeState.Recover, Quick(44));
                    break;
                case FoeState.Charge:
                    if (f.Timer > 12) { Face(ref f, prey, 3); if (f.Timer == 13) f.Hits = 0; break; }
                    // The line is set. He does not stop for walls.
                    if (f.Timer > 0) { if (f.Timer == 1) f.Timer = -26; break; }
                    f.Timer++;
                    Maul(ref f, card.Radius + Mechanics.SailorRadius + .55f, 5, .2f);
                    Point to = f.At + Point.Forward(f.Yaw) * 2;
                    if (!InHeart(to) || !Pace(ref f, to, 12.5f, true))
                    {
                        Enter(ref f, FoeState.Exposed, Quick(80));
                        Tell(VoyageEventKind.Impact, f.At, f.Y + 1, target: WardenIndex, value: 170);
                    }
                    else if (f.Timer >= 0) Enter(ref f, FoeState.Recover, Quick(26));
                    break;
                case FoeState.Summon:
                    if (f.Timer == 0) { Drown(); Enter(ref f, FoeState.Recover, 20); }
                    break;
                default:
                    if (f.Timer == 0) Enter(ref f, FoeState.Chase, 60 + (int)(Rules.Stream(Island.Seed, (ulong)run.Ticks) % 60));
                    break;
            }
        }

        void Begin(ref Foe f, FoeState state, int ticks)
        {
            Enter(ref f, state, ticks);
            Tell(VoyageEventKind.Tell, f.At, f.Y + 2.4f, target: WardenIndex, value: 80);
        }

        int Helpers()
        {
            int n = 0;
            for (int i = 2; i < run.FoeCount; i++)
                if (run.Foes[i].Alive && run.Foes[i].Kind == FoeKind.Rat && run.Foes[i].Home == plan.Maze.Heart) n++;
            return n;
        }

        void Drown()
        {
            for (int i = 0; i < 2; i++)
            {
                int slot = Vacant();
                if (slot < 0) return;
                Point at = plan.Arena + Maze.Ways[(run.Ticks + i * 2) % 4] * 3.6f;
                if (!InHeart(at) || !contacts.Clear(at, Floor(at) + .4f, at + new Point(.1f, 0), Floor(at) + .4f, .25f)) at = plan.Arena;
                run.Foes[slot] = new Foe
                {
                    Kind = FoeKind.Rat, At = at, Anchor = at, Y = Floor(at), Home = (short)plan.Maze.Heart, Target = -1,
                    Health = 1, State = FoeState.Notice, Timer = (short)(16 + 8 * i)
                };
            }
        }
    }
}

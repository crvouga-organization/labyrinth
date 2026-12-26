using System;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    // Goods, brambles, planks and errands: whatever the use key and the
    // pockets do that the first edition did not.
    public sealed partial class Expedition
    {
        const float Smoke = 3.2f;

        // The reach of the use key. A pool is offered from its edge.
        float Reach(in Spot s) => s.Kind == SpotKind.Pool && plan.Edition > 1 ? plan.Pools[s.Arg].Radius + 1.4f : s.Solid + 1.75f;

        // Asked before anything a spot would ordinarily offer.
        RunHint IslandOffer(in Spot s, int i, Vital v)
        {
            if (!run.Present(i)) return RunHint.None;
            if (plan.Shut(i) && !run.Has(i, RunState.Cut) && Left(s, i) >= 0)
                return v.Weapon is Ware.Axe or Ware.Billhook ? RunHint.Cut : v.Find(Ware.Firepot) >= 0 ? RunHint.Burn : RunHint.Tear;
            switch (s.Kind)
            {
                case SpotKind.Lore: return RunHint.Read;
                case SpotKind.Pool:
                    return (run.Planked & 1 << s.Arg) != 0 ? RunHint.None : v.Find(Ware.Planks) >= 0 ? RunHint.Bridge : RunHint.NeedPlanks;
                case SpotKind.Blind: return plan.Edition < 3 && run.Awake || run.Has(i, RunState.Opened) ? RunHint.None : RunHint.Pull;
                case SpotKind.Errand:
                    var job = plan.Jobs[s.Arg];
                    if (run.Has(i, RunState.Opened) || run.Knows(Mark.Ready0 + s.Arg)) return RunHint.None;
                    if (job.Card.Kind == QuestKind.Race && run.Clocks[s.Arg] == 0 || job.Card.Kind == QuestKind.Stand && run.Clocks[s.Arg] > 0) return RunHint.None;
                    return job.Card.Needs != Ware.None && v.Find(job.Card.Needs) < 0 ? RunHint.NeedThing : RunHint.Errand;
                default: return RunHint.None;
            }
        }

        static bool Handled(RunHint hint) => hint is RunHint.Errand or RunHint.Cut or RunHint.Burn or RunHint.Tear or RunHint.Bridge or RunHint.Pull;

        void UseIsland(int seat, RunHint hint, int i)
        {
            Vital v = Of(seat);
            Spot s = plan.Spots[i];
            switch (hint)
            {
                case RunHint.Cut:
                    run.Spots[i] |= RunState.Cut;
                    if (v.WeaponWear + 3 < Wares.Card(v.Weapon).Wear) v.WeaponWear += 3;
                    Tell(VoyageEventKind.Broke, s.At, s.Y + .6f, seat);
                    break;
                case RunHint.Burn:
                    run.Spots[i] |= RunState.Cut;
                    v.Spend(v.Find(Ware.Firepot));
                    Tell(VoyageEventKind.Burst, s.At, s.Y + .5f, seat, 2, 85);
                    break;
                case RunHint.Tear:
                    run.Spots[i] |= RunState.Cut;
                    Tell(VoyageEventKind.Broke, s.At, s.Y + .6f, seat);
                    Hurt(seat, 2, (byte)Harm.Thorns, default, pierce: true);
                    break;
                case RunHint.Bridge:
                    v.Spend(v.Find(Ware.Planks));
                    run.Planked |= (byte)(1 << s.Arg);
                    Tell(VoyageEventKind.Moving, s.At, s.Y + .2f, seat);
                    break;
                case RunHint.Pull:
                    run.Spots[i] |= RunState.Opened;
                    Tell(VoyageEventKind.Broke, s.At, s.Y + .5f, seat);
                    if (plan.Edition >= 3) Rustle(seat, s, 10);
                    break;
                case RunHint.Errand: Attend(seat, i, s.Arg); break;
            }
        }

        // Fire opens whatever the hedge has shut.
        void Singe(Point at)
        {
            for (int i = 0; i < plan.Spots.Count; i++)
                if (plan.Shut(i) && plan.Spots[i].At.Distance(at) < 2.6f + plan.Spots[i].Solid) run.Spots[i] |= RunState.Cut;
        }

        // ------------------------------------------------------------ goods

        static bool Special(Ware ware) => ware is Ware.Honey or Ware.Broth or Ware.Rum or Ware.Snare or Ware.Songbird or Ware.Whetstone;

        bool UseSpecial(int seat, Ware ware)
        {
            Vital v = Of(seat);
            Sailor p = crew[seat];
            switch (ware)
            {
                case Ware.Honey:
                    if (v.Health >= v.Most || run.Balm[seat] > 6) return false;
                    run.Balm[seat] += 6;
                    return true;
                case Ware.Broth:
                    if (v.Health >= v.Most && (!Theme.Cold || run.Warmth[seat] > IslandRules.MostWarmth * 3 / 4)) return false;
                    Mend(seat, 2);
                    run.Warmth[seat] = IslandRules.MostWarmth;
                    return true;
                case Ware.Rum:
                    if (run.Numb[seat] > 0) return false;
                    run.Numb[seat] = 2;
                    run.Warmth[seat] = (ushort)Math.Min(IslandRules.MostWarmth, run.Warmth[seat] + IslandRules.MostWarmth / 2);
                    return true;
                case Ware.Whetstone:
                    if (v.WeaponWear < 6) return false;
                    v.WeaponWear /= 2;
                    return true;
                case Ware.Snare:
                    for (int i = 0; i < run.Snares.Length; i++)
                        if (!run.Snares[i].Set)
                        {
                            run.Snares[i] = new Snare { Set = true, At = p.Position, Y = p.Y };
                            return true;
                        }
                    return false;
                case Ware.Songbird:
                    if (run.Bird > 0) return false;
                    run.Bird = IslandRules.Song;
                    if (plan.Edition >= 3)
                    {
                        SetDown(p, out run.BirdAt, out run.BirdY);
                        BirdNote();
                    }
                    else
                    {
                        run.BirdAt = p.Position + Point.Forward(p.Yaw) * .7f;
                        run.BirdY = Floor(run.BirdAt);
                    }
                    return true;
                default: return false;
            }
        }

        void Fume(in Missile m)
        {
            int slot = 0;
            for (int i = 0; i < run.Clouds.Length; i++) if (run.Clouds[i].Life < run.Clouds[slot].Life) slot = i;
            run.Clouds[slot] = new Cloud { At = m.At, Y = Floor(m.At), Life = IslandRules.SmokeLife };
            for (int i = 1; i < run.FoeCount; i++)
            {
                ref Foe f = ref run.Foes[i];
                if (!f.Alive || Foes.Boss(f.Kind) || f.Kind == FoeKind.Porter || f.At.Distance(m.At) > 13) continue;
                if (f.State is FoeState.Notice or FoeState.Chase) { f.Target = -1; Enter(ref f, FoeState.Prowl, 0); }
            }
        }

        // ------------------------------------------------------------- blows

        static bool Dead(FoeKind kind) => kind is FoeKind.Moth or FoeKind.Acolyte or FoeKind.Sentinel or FoeKind.Warden or FoeKind.Tethered or FoeKind.Crier or FoeKind.BlindKing;

        // What an edge adds against this one.
        int Edge(Vital v, FoeKind kind) => plan.Edition < 2 ? v.Edge :
            v.Edge == 1 ? 1 : v.Edge == 3 && Dead(kind) ? 2 : v.Weapon == Ware.Billhook && kind == FoeKind.Briar ? 3 : 0;

        int Force(Ware ware, FoeKind kind)
        {
            int power = Wares.Card(ware).Power;
            if (plan.Edition < 2) return power;
            if (ware == Ware.Salt && plan.Theme == Contracts.Theme.Haunted && Dead(kind) && !Foes.Boss(kind)) return power * 3;
            return ware == Ware.Firepot && Theme.Rain > .5f ? Math.Max(1, power * 3 / 5) : power;
        }

        // Whatever a hunter has between them and a blow. Less than nothing
        // means that it never arrived.
        int Shield(int seat, int harm, byte cause, bool pierce)
        {
            Vital v = Of(seat);
            run.Balm[seat] = 0;
            if (pierce) return harm;
            if (v.Armour == Ware.Buckler && run.Guard[seat] == 0 && harm < 6)
            {
                run.Guard[seat] = IslandRules.GuardRest;
                v.Mercy = RunRules.Mercy;
                Sailor p = crew[seat];
                Tell(VoyageEventKind.Clicked, p.Position, p.Y + 1.2f, seat, cause, 75);
                if (++v.ArmourWear >= Wares.Card(Ware.Buckler).Wear) { v.Armour = Ware.None; v.ArmourWear = 0; }
                return -1;
            }
            if (run.Numb[seat] == 0) return harm;
            run.Numb[seat]--;
            return Math.Max(1, harm - 1);
        }

        bool Spared(int seat)
        {
            Vital v = Of(seat);
            int slot = v.Find(Ware.Charm);
            if (slot < 0) return false;
            v.Spend(slot);
            v.Health = 2;
            v.Mercy = 60;
            Tell(VoyageEventKind.Chimed, crew[seat].Position, crew[seat].Y + 1, seat, 2, 80);
            return true;
        }

        // ------------------------------------------------------------- words

        Talk Opening(int spot)
        {
            var who = (Person)plan.Spots[spot].Arg;
            if (run.Awake && who <= Person.Keeper && (plan.Edition < 3 ||
                Grip == Grip.Player && crew[Carrier].Position.Distance(plan.Spots[spot].PersonAt) < 5 &&
                contacts.Clear(plan.Spots[spot].PersonAt, plan.Spots[spot].Y + 1.5f,
                    crew[Carrier].Position, crew[Carrier].Y + 1.2f)))
            {
                for (int i = 0; i < plan.Jobs.Count; i++)
                    if (plan.Jobs[i].Card.Giver == who && run.Knows(Mark.Paid0 + (byte)i) && !run.Knows(Mark.Parting)) return Talk.Friend;
                return Talk.ShutOut;
            }
            return who switch
            {
                Person.Captain => Talk.Captain, Person.Issa => Talk.Issa, Person.Corin => Talk.Corin, Person.Wren => Talk.Wren,
                Person.Perrin => Talk.Perrin, _ => RunStory.MazeFirst(who)
            };
        }

        static bool Hireling(MateKind kind) => kind >= MateKind.Bram && kind <= MateKind.Wren;

        MateKind Asking(Vital v) => v.Page == Talk.KeeperBram ? MateKind.Bram : (Person)plan.Spots[v.Speaker].Arg switch
        {
            Person.Issa => MateKind.Issa, Person.Corin => MateKind.Corin, Person.Wren => MateKind.Wren, _ => MateKind.Perrin
        };

        // Why a choice that can be paid for still cannot be made.
        RunHint Refusal(Vital v, in Choice c)
        {
            switch (c.Deed)
            {
                case Deed.Enlist when Hireling(Asking(v)) && run.Company() >= Mates.Hired: return RunHint.Crowded;
                case Deed.Farewell when run.Company() == 0: return RunHint.Refused;
                case Deed.Keen when v.Edge == 1: case Deed.Balance when v.Edge == 2: case Deed.Silver when v.Edge == 3: return RunHint.Refused;
                default: return RunHint.Choose;
            }
        }

        // What the healer sells is a mask, and what the mask sells is swill.
        Ware Goods(Vital v, in Choice c)
        {
            if (c.Cost == 0 || !plan.Card.Masked || run.Knows(Mark.Unmasked) || !Wares.Pocketed(c.Give) ||
                plan.Spots[v.Speaker].Arg != (byte)plan.Impostor) return c.Give;
            return v.Fits(Ware.Swill, c.Count) ? Ware.Swill : c.Give;
        }

        void Agree(int seat, Vital v, in Choice c)
        {
            if (c.Coins > 0) { Earn(c.Coins); Tell(VoyageEventKind.Gained, crew[seat].Position, crew[seat].Y + 1, seat, 0); }
            int job = -1;
            for (int i = 0; i < plan.Jobs.Count; i++)
            {
                if (v.Page == Talk.Ask0 + (byte)i || v.Page == Talk.Wait0 + (byte)i) job = i;
                if (c.Set != Mark.Paid0 + (byte)i || c.Deed == Deed.Wrong) continue;
                run.Learn(plan.Jobs[i].Card.Learn);
            }
            switch (c.Deed)
            {
                case Deed.Keen: v.Edge = 1; break;
                case Deed.Balance: v.Edge = 2; break;
                case Deed.Silver: v.Edge = 3; break;
                case Deed.Enlist:
                    var s = plan.Spots[v.Speaker];
                    Enlist(Asking(v), plan.Edition >= 3 ? s.PersonAt : s.At + s.Facing * 1.2f, seat);
                    break;
                case Deed.Farewell:
                    for (int i = run.Party.Length - 1; i >= 0; i--)
                        if (run.Party[i].Here && Hireling(run.Party[i].Kind)) { Part(i); break; }
                    break;
                case Deed.Wager: if (job >= 0) run.Clocks[job] = (short)(plan.Jobs[job].Seconds * Rules.Hz); break;
                case Deed.Wrong: if (job >= 0) run.Learn(Mark.Ready0 + (byte)job); break;
            }
        }

        // ----------------------------------------------------------- errands

        // Breaking cover or striking the brazier gives away the source,
        // not the position of somebody who has already moved on.
        void Rustle(int seat, in Spot s, float range)
        {
            for (int i = 2; i < run.FoeCount; i++)
            {
                ref Foe f = ref run.Foes[i];
                if (!f.Alive || f.State is not (FoeState.Rest or FoeState.Prowl) ||
                    f.Kind is not (FoeKind.Hound or FoeKind.Rival or FoeKind.Acolyte or FoeKind.Briar or FoeKind.Rat) ||
                    Scavenger.Is(f) || Peaceful(f) || Kin(f) || Nesting(f) && !NearNest(f, s.At) ||
                    Carries(f.At, f.Y, s.At, s.Y + .6f, range) <= 0) continue;
                f.Target = (sbyte)seat;
                run.Minds[i].Aim = s.At;
                Enter(ref f, FoeState.Notice, 15);
                Tell(VoyageEventKind.Growl, f.At, f.Y + Foes.Card(f.Kind).AimHeight, target: i, value: 45);
            }
        }

        void Attend(int seat, int i, int slot)
        {
            var job = plan.Jobs[slot];
            Vital v = Of(seat);
            Spot s = plan.Spots[i];
            if (job.Card.Needs != Ware.None) v.Spend(v.Find(job.Card.Needs));
            Tell(VoyageEventKind.Opened, s.At, s.Y + .6f, seat);
            if (job.Card.Kind == QuestKind.Stand)
            {
                run.Clocks[slot] = (short)(job.Card.Seconds * Rules.Hz);
                if (plan.Edition >= 3) Rustle(seat, s, 22);
                return;
            }
            run.Spots[i] |= RunState.Opened;
            foreach (int k in job.Spots) if (!run.Has(k, RunState.Opened)) return;
            Settle(slot, s.At);
        }

        void Settle(int slot, Point at)
        {
            run.Clocks[slot] = 0;
            run.Learn(Mark.Asked0 + (byte)slot);
            run.Learn(Mark.Ready0 + (byte)slot);
            Tell(VoyageEventKind.Chimed, at, Floor(at) + 1, target: 2);
        }

        void StepJobs()
        {
            for (int i = 0; i < plan.Jobs.Count; i++)
            {
                var job = plan.Jobs[i];
                if (job.Card.Kind == QuestKind.Riddle || run.Knows(Mark.Ready0 + (byte)i)) continue;
                switch (job.Card.Kind)
                {
                    case QuestKind.Clear:
                        // The clock counts the fallen, one bit each.
                        for (int k = 0; k < job.Foes; k++)
                            if (job.FirstFoe + k < run.FoeCount && !run.Foes[job.FirstFoe + k].Alive) run.Clocks[i] |= (short)(1 << k);
                        if (run.Clocks[i] == (1 << job.Foes) - 1) Settle(i, run.Foes[job.FirstFoe].At);
                        break;
                    case QuestKind.Race:
                        if (run.Clocks[i] > 0 && --run.Clocks[i] == 0) Tell(VoyageEventKind.Voice, job.Goal, Floor(job.Goal) + 1.5f, value: 80);
                        break;
                    case QuestKind.Stand: if (run.Clocks[i] > 0) Stand(i, job); break;
                    case QuestKind.Lead:
                        for (int k = 0; k < run.Party.Length; k++)
                            if (run.Party[k].Kind == MateKind.Perrin && run.Party[k].Here && run.Foes[run.Party[k].Foe].At.Distance(job.Goal) < 8)
                            {
                                Part(k);
                                Settle(i, job.Goal);
                            }
                        break;
                }
            }
        }

        // Two lots of hounds come to see who has lit it.
        void Stand(int i, QuestPlan job)
        {
            Spot s = plan.Spots[job.Spots[0]];
            int left = --run.Clocks[i], all = job.Card.Seconds * Rules.Hz;
            if (!Watched(s.At, 11)) { run.Clocks[i] = 0; return; }
            if (left == 0) { run.Spots[job.Spots[0]] |= RunState.Opened; Settle(i, s.At); return; }
            if (plan.Edition >= 3 || left != all - 4 * Rules.Hz && left != all / 2) return;
            int sent = 0;
            for (int k = 0; k < 12 && sent < job.Card.Foes; k++)
            {
                Point p = s.At + Point.Forward(k * 2.4f + left) * (20 - k * .5f);
                var ground = Island.Sample(p);
                if (ground.Depth > 0 || MathF.Abs(ground.Y - s.Y) > 6 || Watched(p, 9)) continue;
                int slot = Spawn(job.Card.Foe, p, Walker, false);
                if (slot < 0) return;
                run.Foes[slot].Target = (sbyte)Nearest(s.At);
                Enter(ref run.Foes[slot], FoeState.Chase, 300);
                sent++;
            }
            Tell(VoyageEventKind.Growl, s.At, s.Y + 1, value: 80);
        }
    }
}

using System;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    public sealed partial class Expedition
    {
        void Swing(int seat)
        {
            Vital v = Of(seat);
            if (v.Swing > 0 || v.Ready > 0 || v.Climb > 0 || v.Dodge > 0 || HeldBy(seat) || Holder == seat) return;
            v.Speaker = -1;
            var card = Wares.Card(v.Weapon);
            v.Swing = card.Windup;
            v.Ready = (byte)(card.Windup + card.Recover);
            Sailor p = crew[seat];
            Tell(VoyageEventKind.Thrust, p.Position, p.Y + 1.2f, seat, value: 30);
        }

        // The blow arrives after its wind-up, along wherever the hunter now faces.
        void Land(int seat)
        {
            Vital v = Of(seat);
            Sailor p = crew[seat];
            if (!p.Active) return;
            var card = Wares.Card(v.Weapon);
            Point face = Point.Forward(p.Yaw);
            bool hit = false;
            for (int i = 0; i < run.FoeCount; i++)
            {
                ref Foe f = ref run.Foes[i];
                if (!f.Alive || f.Kind == FoeKind.Porter || Foes.Hidden(f) || f.State == FoeState.Flee && f.Kind == FoeKind.Hunter) continue;
                var it = Foes.Card(f.Kind);
                Point d = f.At - p.Position;
                float gap = d.Length;
                if (gap > card.Reach + it.Radius || MathF.Abs(f.Y - p.Y) > 2.2f ||
                    gap > it.Radius + .4f && d.Dot(face) < card.Arc * gap ||
                    !contacts.Clear(p.Position, p.Y + 1.2f, f.At, f.Y + it.AimHeight)) continue;
                hit = true;
                // Watched, it is stone, and only a maul breaks stone. It is
                // flesh for as long as it takes to swing and to recover.
                if (f.Kind == FoeKind.Sentinel && v.Weapon != Ware.Maul && f.State < FoeState.Strike && Pinned(f))
                {
                    Tell(VoyageEventKind.Clicked, f.At, f.Y + 1.3f, seat, value: 70);
                    continue;
                }
                if (f.Kind == FoeKind.Doorward && Shielded(f, p.Position))
                {
                    Tell(VoyageEventKind.Clicked, f.At, f.Y + 1.2f, seat, value: 80);
                    if (v.Weapon == Ware.Maul) Enter(ref f, FoeState.Stunned, 45);
                    continue;
                }
                Wound(i, card.Power + Edge(v, f.Kind), seat);
            }
            if (hit && v.Edge == 2 && plan.Edition > 1) v.Ready -= (byte)(card.Recover / 4);
            if (!hit || card.Wear == 0) return;
            if (++v.WeaponWear < card.Wear) return;
            v.Weapon = Ware.Knife;
            v.WeaponWear = v.Edge = 0;
            Tell(VoyageEventKind.Broke, p.Position, p.Y + 1, seat);
        }

        void Wound(int i, int harm, int seat, bool burning = false)
        {
            ref Foe f = ref run.Foes[i];
            if (!f.Alive || Foes.Hidden(f)) return;
            if (plan.Edition > 1) Provoke(ref f, seat);
            if (burning && f.Kind is FoeKind.Briar or FoeKind.FalseCoffer) harm *= 3;
            if (f.State == FoeState.Notice && Foes.Boss(f.Kind) && f.Kind != FoeKind.Warden) harm = (harm + 1) / 2;
            if (f.State == FoeState.Exposed) harm *= 2;
            f.Health = (short)Math.Max(0, f.Health - harm);
            if (seat >= 0 && f.Target < 0) f.Target = (sbyte)seat;
            Tell(VoyageEventKind.Hit, f.At, f.Y + 1, seat, i, 45 + 8 * harm);
            if (Scavenger.Is(f)) SetDown(ref f, ref run.Minds[i]);
            if (f.Health == 0) { Fell(i, seat); return; }
            if (Flinch(ref f, i, harm)) return;
            // Only a heavy blow breaks an attack. With a light weapon the
            // hunter has to be somewhere else when it lands.
            if (!Foes.Stubborn(f.Kind) && harm >= 3) Enter(ref f, FoeState.Stunned, 14);
            else if (f.State is FoeState.Rest or FoeState.Prowl or FoeState.Notice && !Foes.Boss(f.Kind))
                Enter(ref f, FoeState.Chase, 150);
        }

        void Fell(int i, int seat)
        {
            ref Foe f = ref run.Foes[i];
            if (f.Kind == FoeKind.Hunter && plan.Edition > 1) { Rebuff(ref f); return; }
            if (f.Kind == FoeKind.Hunter)
            {
                // It cannot be killed. It can be made to think again.
                f.Health = Foes.Card(FoeKind.Hunter).Health;
                Withdraw(ref f);
                Enter(ref f, FoeState.Flee, run.Awake ? RunRules.HunterAwayAwake : RunRules.HunterAway);
                Tell(VoyageEventKind.Growl, f.At, f.Y + 1, target: i, value: 90);
                return;
            }
            if (Unfinished(ref f, i)) return;
            Enter(ref f, FoeState.Dead, 0);
            if (seat >= 0) { Of(seat).Kills++; Earn(Foes.Card(f.Kind).Coins); }
            Tell(VoyageEventKind.Felled, f.At, f.Y + .6f, seat, i, 70);
            if (i != WardenIndex) { if (Foes.Boss(f.Kind)) Bequeath(f); return; }
            run.Learn(Mark.WardenDown);
            Notify(VoyageEventKind.Unsealed, Island.Works.Chest, seat);
            for (int k = 0; k < run.FoeCount; k++)
                if (k > WardenIndex && run.Foes[k].Alive && run.Foes[k].Home == plan.Maze.Heart && run.Foes[k].Kind != FoeKind.Porter)
                    Enter(ref run.Foes[k], FoeState.Dead, 0);
        }

        void Consume(int seat)
        {
            Vital v = Of(seat);
            Sailor p = crew[seat];
            int slot = p.Selected;
            if (v.Count[slot] == 0 || v.Ready > 0 || v.Climb > 0 || HeldBy(seat) || Holder == seat) return;
            Ware ware = v.Pocket[slot];
            var card = Wares.Card(ware);
            if (Special(ware)) { if (!UseSpecial(seat, ware)) return; }
            else switch (card.Use)
            {
                case WareUse.Heal:
                    if (v.Health >= v.Most) return;
                    Mend(seat, card.Power);
                    break;
                case WareUse.Cure:
                    if (v.Health >= v.Most && v.Fever == 0) return;
                    v.Fever = 0;
                    Mend(seat, card.Power);
                    break;
                case WareUse.Oil:
                    if (v.Oil >= RunRules.MostOil - 30 * Rules.Hz) return;
                    v.Oil = (ushort)Math.Min(RunRules.MostOil, v.Oil + RunRules.Flask);
                    break;
                case WareUse.Throw:
                    if (ware == Ware.Handbell) { v.Ready = 40; Toll(seat); return; }
                    if (!Throw(seat, ware)) return;
                    break;
                default: return;
            }
            v.Spend(slot);
            v.Ready = Math.Max(v.Ready, (byte)20);
            Tell(VoyageEventKind.Used, p.Position, p.Y + 1, seat, (int)ware);
        }

        bool Throw(int seat, Ware ware)
        {
            Sailor p = crew[seat];
            Point face = Point.Forward(p.Yaw);
            for (int i = 0; i < run.Missiles.Length; i++)
            {
                if (run.Missiles[i].Kind != 0) continue;
                float tilt = Rules.Clamp(p.Pitch, -.9f, .9f);
                run.Missiles[i] = new Missile
                {
                    Kind = (byte)(ware == Ware.Firepot ? 2 : ware == Ware.Smokepot ? 4 : 3), Owner = (sbyte)seat, Life = 75,
                    At = p.Position + face * .5f, Y = p.Y + 1.5f,
                    Velocity = face * (11.5f * MathF.Cos(tilt)), Rise = 3.2f + 11.5f * MathF.Sin(tilt)
                };
                return true;
            }
            return false;
        }

        // A bell carries. It stops the Warden if that is what he fears,
        // and gives away the place where it rang.
        void Toll(int seat)
        {
            Sailor p = crew[seat];
            Tell(VoyageEventKind.Chimed, p.Position, p.Y + 1.2f, seat, 3, 95);
            ref Foe boss = ref run.Foes[WardenIndex];
            if (plan.Bane == Ware.Handbell && boss.Alive && boss.At.Distance(p.Position) < 14)
                if (boss.Kind == FoeKind.Warden) Falter(ref boss); else Quail(ref boss, WardenIndex);
            for (int i = WardenIndex + 1; i < run.FoeCount; i++)
                if (Foes.Boss(run.Foes[i].Kind) && Foes.Bane(run.Foes[i].Kind) == Ware.Handbell && run.Foes[i].At.Distance(p.Position) < 12) Quail(ref run.Foes[i], i);
            Draw(p.Position, 30, seat);
        }

        void Draw(Point at, float range, int seat)
        {
            for (int i = 0; i < run.FoeCount; i++)
            {
                ref Foe f = ref run.Foes[i];
                if (!f.Alive || f.State > FoeState.Notice || f.At.Distance(at) > range) continue;
                if (plan.Edition >= 3 && (i == HunterIndex || Scavenger.Is(f) || Kin(f) || Peaceful(f) ||
                    Carries(f.At, f.Y, at, Floor(at) + 1.2f, range) <= 0)) continue;
                if (f.Kind == FoeKind.Listener) { Startle(ref f, i, at); continue; }
                if (Foes.Boss(f.Kind) || f.Kind is FoeKind.Porter or FoeKind.Sentinel or FoeKind.Doorward or FoeKind.FalseCoffer or FoeKind.Crier) continue;
                if (plan.Edition >= 3) run.Minds[i].Aim = at;
                f.Target = (sbyte)seat;
                Enter(ref f, FoeState.Chase, 240);
            }
        }

        void StepMissiles()
        {
            for (int i = 0; i < run.Missiles.Length; i++)
            {
                ref Missile m = ref run.Missiles[i];
                if (m.Kind == 0) continue;
                Point to = m.At + m.Velocity * Rules.Seconds;
                if (m.Kind != 1) m.Rise -= 9.8f * Rules.Seconds;
                float y = m.Y + m.Rise * Rules.Seconds;
                bool burst = --m.Life <= 0 || y < Floor(to) + .05f || !contacts.Clear(m.At, m.Y, to, y, .06f) || Walled(m.At, to);
                if (!burst) { m.At = to; m.Y = y; }
                if (m.Kind == 1)
                {
                    for (int seat = 0; seat < Rules.Crew && !burst; seat++)
                    {
                        Sailor p = crew[seat];
                        if (!p.Active || m.Y < p.Y || m.Y > p.Y + 1.9f || p.Position.Distance(m.At) > .55f) continue;
                        if (Of(seat).Dodge > 0) continue;
                        Hurt(seat, Foes.Card(FoeKind.Acolyte).Harm, (byte)FoeKind.Acolyte, m.At - m.Velocity);
                        burst = true;
                    }
                }
                else
                    for (int k = 0; k < run.FoeCount && !burst; k++)
                    {
                        ref Foe f = ref run.Foes[k];
                        var it = Foes.Card(f.Kind);
                        burst = f.Alive && f.Kind != FoeKind.Porter && m.Y < f.Y + it.Height && m.Y > f.Y &&
                                f.At.Distance(m.At) < it.Radius + .25f;
                    }
                if (!burst) continue;
                Tell(VoyageEventKind.Burst, m.At, m.Y, m.Owner, m.Kind, m.Kind == 1 ? 40 : 85);
                Sound(m.At, m.Kind == 1 ? 7 : 16);
                if (m.Kind != 1) Burst(m);
                m = default;
            }
        }

        void Burst(Missile m)
        {
            if (m.Kind == 4) { Fume(m); return; }
            if (m.Kind == 2 && plan.Edition > 1) Singe(m.At);
            var ware = m.Kind == 2 ? Ware.Firepot : Ware.Salt;
            Cleanse(m.At, m.Y, ware);
            for (int k = 0; k < run.FoeCount; k++)
            {
                ref Foe f = ref run.Foes[k];
                if (!f.Alive || f.Kind == FoeKind.Porter || MathF.Abs(f.Y - m.Y) > 3.5f ||
                    f.At.Distance(m.At) > 2.5f + Foes.Card(f.Kind).Radius) continue;
                if (f.Kind == FoeKind.Warden && plan.Bane == ware) Falter(ref f);
                else if (Foes.Boss(f.Kind) && f.Kind != FoeKind.Warden && BaneOf(f, k) == ware) Quail(ref f, k);
                if (f.State == FoeState.Sunk && !Foes.Boss(f.Kind)) Enter(ref f, FoeState.Prowl, 0); // it breaks the surface
                // It has a coat, and it has been burned before.
                if (f.Kind == FoeKind.Hunter && ware == Ware.Firepot && plan.Edition > 1 && f.State != FoeState.Flee) { Rebuff(ref f); continue; }
                Wound(k, Force(ware, f.Kind), m.Owner, m.Kind == 2);
                if (f.Alive && !Foes.Boss(f.Kind) && f.State is not (FoeState.Flee or FoeState.Fallen)) Enter(ref f, FoeState.Stunned, m.Kind == 3 ? 75 : 40);
            }
        }

        void StepSpikes()
        {
            foreach (var spike in plan.Spikes)
            {
                int beat = spike.Beat((ulong)run.Ticks);
                if (beat != Spikes.Period - Spikes.Up && beat != Spikes.Period - Spikes.Up - Spikes.Warn && !spike.Raised((ulong)run.Ticks)) continue;
                bool close = false;
                for (int seat = 0; seat < Rules.Crew; seat++)
                {
                    Sailor p = crew[seat];
                    if (!p.Active || p.Position.Distance(spike.At) > 14) continue;
                    close = true;
                    if (spike.Raised((ulong)run.Ticks) && spike.Contains(p.Position, .1f) && MathF.Abs(p.Y - spike.Y) < .8f)
                        Hurt(seat, 2, (byte)Harm.Spikes, spike.At);
                }
                if (close && beat == Spikes.Period - Spikes.Up) Tell(VoyageEventKind.Spiked, spike.At, spike.Y, value: 55);
                else if (close && beat == Spikes.Period - Spikes.Up - Spikes.Warn) Tell(VoyageEventKind.Clicked, spike.At, spike.Y, value: 25);
            }
        }
    }
}

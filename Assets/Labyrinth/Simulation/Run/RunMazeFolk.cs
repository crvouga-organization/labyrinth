using System;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    // What the people of the maze do about what was agreed with them, and
    // what else gets up once the treasure has moved.
    public sealed partial class Expedition
    {
        void MazeDeed(Deed deed, int seat, int spot)
        {
            Vital v = Of(seat);
            switch (deed)
            {
                case Deed.Shortcut: LadderDown(); break;
                case Deed.Duel:
                    if (plan.Edition >= 3) { Challenge(spot, seat, FoeKind.Rival); break; }
                    run.Spots[spot] |= RunState.Left;
                    Ambush(plan.Spots[spot], FoeKind.Rival, 2, FoeState.Notice);
                    break;
                case Deed.Vow:
                    v.Most = (byte)Math.Max(RunRules.LeastHealth, v.Most - 2);
                    v.Health = Math.Min(v.Health, v.Most);
                    break;
            }
        }

        // Change the speaker's role at their feet. The saved anchor also
        // identifies their clothes and voice after they leave the alcove.
        void Challenge(int spot, int seat, FoeKind kind)
        {
            if (run.Has(spot, RunState.Left)) return;
            var host = plan.Spots[spot];
            Point at = host.PersonAt;
            int slot = Spawn(kind, at, (short)plan.Maze.Find(at), true, FoeState.Notice);
            if (slot < 0) return;
            run.Spots[spot] |= RunState.Left;
            ref Foe f = ref run.Foes[slot];
            f.Yaw = host.Facing.Yaw;
            f.Target = (sbyte)seat;
            f.Timer = 24;
            run.Minds[slot].Aim = crew[seat].Position;
            if (kind == FoeKind.Acolyte)
                Tell(VoyageEventKind.Growl, at, f.Y + 1.5f, target: slot, value: 70);
        }

        // The ladder that saves the most, of those still drawn up.
        void LadderDown()
        {
            for (int i = 0; i < plan.Spots.Count; i++)
            {
                var s = plan.Spots[i];
                if (s.Kind != SpotKind.Ladder || s.Arg != 1 || plan.Spots[s.Link].Arg != 0 || run.Has(i, RunState.Opened)) continue;
                LetDown(s, i, 0);
                return;
            }
        }

        // Somebody steps out from where they were sitting, and does not come alone.
        void Ambush(in Spot host, FoeKind kind, int count, FoeState state)
        {
            float strength = RunRules.FoeHealth(run.Threat, 1);
            for (int i = 0; i < count; i++)
            {
                int slot = Vacant();
                if (slot < 0) return;
                Point at = i == 0 ? host.At : host.At + host.Facing * 1.5f;
                run.Foes[slot] = new Foe
                {
                    Kind = kind, At = at, Anchor = at, Y = Floor(at), Home = (short)plan.Maze.Find(at), Target = -1, Woken = state == FoeState.Prowl,
                    Yaw = host.Facing.Yaw, Health = (short)MathF.Ceiling(Foes.Card(kind).Health * strength), State = state, Timer = (short)(24 + 10 * i)
                };
            }
            Tell(VoyageEventKind.Growl, host.At, host.Y + 1.5f, value: 70);
        }

        // People leave while nobody is looking at them.
        void StepFolk()
        {
            if (run.Ticks % 30 != 0) return;
            for (int i = 0; i < plan.Spots.Count; i++)
                if (run.Leaving(i) && !run.Has(i, RunState.Left) && !Watched(plan.Spots[i].At, 24)) run.Spots[i] |= RunState.Left;
        }

        // Everybody who was promised to, or not paid, has the same news.
        void WakeFolk()
        {
            if (run.Knows(Mark.DaskPaid)) LadderDown();
            for (int i = 0; i < plan.Spots.Count; i++)
            {
                var s = plan.Spots[i];
                if (s.Kind != SpotKind.Person || run.Has(i, RunState.Left) || Watched(s.At, 13)) continue;
                if (s.Arg == (byte)Person.Dask && !run.Knows(Mark.DaskPaid) && !run.Knows(Mark.DaskDefied))
                {
                    run.Spots[i] |= RunState.Left;
                    Ambush(s, FoeKind.Rival, 2, FoeState.Prowl);
                }
                else if (s.Arg == (byte)Person.Maren && run.Knows(Mark.Threaded) && !run.Knows(Mark.MarenDoubts))
                {
                    run.Spots[i] |= RunState.Left;
                    Ambush(s, FoeKind.Acolyte, 2, FoeState.Prowl);
                }
            }
        }

        bool Kin(in Foe f) => f.Kind == FoeKind.Acolyte && run.Knows(Mark.Threaded) &&
            (plan.Edition >= 3 ? !f.Woken : !run.Awake);

        // Now and then on the way out something new gets up ahead of the
        // treasure. What it is depends on where the treasure has got to.
        void StepWaves()
        {
            int since = run.AwakeTicks - RunRules.WaveFirst;
            if (!run.Awake || since < 0 || since % RunRules.WaveEvery != 0 || since / RunRules.WaveEvery >= RunRules.Waves || !Quarry(out Point prey)) return;
            int from = plan.Maze.Find(prey);
            if (from < 0 || plan.Maze.Bays[from].Ring is Ring.None or Ring.Heart) return;
            int near = 0;
            for (int i = 2; i < run.FoeCount; i++)
                if (run.Foes[i].Alive && run.Foes[i].Kind != FoeKind.Porter && run.Foes[i].At.Distance(prey) < 26) near++;
            if (near >= RunRules.WaveCrowd) return;
            int[] home = plan.Route(from, plan.Maze.Entry, fallen: true);
            for (int k = Math.Min(home.Length - 2, 4); k >= 2; k--)
            {
                Point at = plan.Maze.Bays[home[k]].At;
                float y = Floor(at);
                if (Watched(at, 15) || Sheltered(at, 3) || plan.Built.Inside(at, y + .3f, y + 1.6f, .6f, run, run.Ticks) || !contacts.Clear(at, y + 1, at + Maze.Ways[0], y + 1, .4f)) continue;
                var kind = plan.AreaOf(home[k]) switch
                {
                    AreaKind.Hedges => FoeKind.Briar, AreaKind.Garden => FoeKind.Moth, AreaKind.Ruins => FoeKind.Rat, AreaKind.Alleys => FoeKind.Rat,
                    AreaKind.Halls => FoeKind.Sentinel, AreaKind.Clock => FoeKind.Sentinel, AreaKind.Crypt => FoeKind.Acolyte, _ => FoeKind.Moth
                };
                float strength = RunRules.FoeHealth(run.Threat, 1);
                for (int i = 0; i < (kind == FoeKind.Rat ? 3 : kind == FoeKind.Moth ? 2 : 1); i++)
                {
                    int slot = Vacant();
                    if (slot < 0) return;
                    Point stand = at + Maze.Ways[i] * (i == 0 ? 0 : .9f);
                    run.Foes[slot] = new Foe
                    {
                        Kind = kind, At = stand, Anchor = stand, Y = Floor(stand), Home = (short)home[k], Target = -1, Woken = true,
                        State = FoeState.Prowl, Health = (short)MathF.Ceiling(Foes.Card(kind).Health * strength)
                    };
                }
                Tell(VoyageEventKind.Growl, at, y + 1, value: 80);
                return;
            }
        }
    }
}

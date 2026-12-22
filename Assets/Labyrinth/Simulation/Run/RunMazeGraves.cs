using System;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    // The tombs of the Crypt. A lid is slow and loud work, quicker and louder
    // for every pair of hands. Whoever lies under a restless one lets it be
    // known before it is open, and a lid that is left alone stays as it is.
    public sealed partial class Expedition
    {
        void Pry(int seat, int spot)
        {
            int grave = plan.Spots[spot].Arg;
            run.Prying[seat] = (sbyte)grave;
            Tell(VoyageEventKind.Moving, plan.Spots[spot].At, plan.Spots[spot].Y + .8f, seat, value: 45);
        }

        int Hands(int grave)
        {
            int hands = 0;
            foreach (sbyte at in run.Prying) if (at == grave) hands++;
            return hands;
        }

        // How far off somebody at work on a lid is heard, in metres.
        float Scrape(int seat) => run.Prying[seat] < 0 ? 0 : RunRules.PryDin + RunRules.PryMore * (Hands(run.Prying[seat]) - 1);

        void StepGraves()
        {
            for (int seat = 0; seat < Rules.Crew; seat++)
            {
                int grave = run.Prying[seat];
                if (grave < 0) continue;
                // A step, a blow struck or something in their arms, and they have
                // let go. Being jostled is no step.
                Sailor p = crew[seat];
                Spot s = plan.Spots[plan.Graves[grave].Spot];
                Vital v = Of(seat);
                if (!p.Active || crew.Intent(seat).Walk.Squared > .01f || v.Climb > 0 || v.Dodge > 0 || v.Swing > 0 || v.Speaker >= 0 || HeldBy(seat) || run.Has(plan.Graves[grave].Spot, RunState.Opened) ||
                    s.At.Distance(p.Position) > Reach(s) + .3f) run.Prying[seat] = -1;
            }
            for (int i = 0; i < plan.Graves.Count; i++)
            {
                var grave = plan.Graves[i];
                var s = plan.Spots[grave.Spot];
                ref byte lid = ref run.Lids[i];
                if (lid == RunRules.PryTicks) continue;
                int hands = Hands(i);
                if (hands == 0)
                {
                    // Whoever scratched the lid has not stopped.
                    if (grave.Sign == GraveSign.Scratches && (run.Ticks + i * 41) % (7 * Rules.Hz) == 0 && Closest(s.At) is var near && near >= 0 && crew[near].Position.Distance(s.At) < 8)
                        Tell(VoyageEventKind.Clicked, s.At, s.Y + .5f, value: 30);
                    continue;
                }
                bool quiet = !run.Stirring(i);
                if (lid / 30 != (lid + hands) / 30) Tell(VoyageEventKind.Moving, s.At, s.Y + .8f, value: 60 + 10 * hands);
                lid = (byte)Math.Min(RunRules.PryTicks, lid + hands);
                if (quiet && run.Stirring(i)) Tell(VoyageEventKind.Growl, s.At, s.Y + .6f, value: 55);
                if (lid < RunRules.PryTicks) continue;
                run.Spots[grave.Spot] |= RunState.Opened;
                Tell(VoyageEventKind.Unsealed, s.At, s.Y + .8f, value: 85);
                if (grave.Restless) GetUp(i);
                for (int seat = 0; seat < Rules.Crew; seat++) if (run.Prying[seat] == i) run.Prying[seat] = -1;
            }
        }

        // Beside the tomb, on the side with the most room between them and
        // whoever let them out, and it takes them a while to stand.
        void GetUp(int index)
        {
            var grave = plan.Graves[index];
            var box = plan.Built.All[grave.Box];
            int slot = Vacant(), seat = Closest(box.At);
            if (slot < 0 || seat < 0) return;
            Point best = plan.Spots[grave.Spot].At + plan.Spots[grave.Spot].Facing * (MathF.Min(box.Half.X, box.Half.Z) + .9f);
            float far = 0, girth = Foes.Card(grave.Owner).Radius;
            for (int k = 0; k < 16; k++)
            {
                Point way = Point.Forward(k * MathF.PI / 8), at = box.At + new Point(way.X * (box.Half.X + girth + .35f), way.Z * (box.Half.Z + girth + .35f));
                float y = Floor(at), gap = MathF.Min(2.6f, crew[seat].Position.Distance(at));
                if (gap <= far || MathF.Abs(y - plan.Spots[grave.Spot].Y) > .8f || plan.Maze.Find(at) != grave.Bay || plan.Built.Inside(at, y + .2f, y + 1.6f, girth, run, run.Ticks) ||
                    Stones.For(Island, plan).Blocked(at, y, girth) || !contacts.Clear(at, y + .9f, at + way * .1f, y + .9f, girth) || !contacts.Clear(at, y + 1.2f, box.At, y + 1.2f, .1f)) continue;
                far = gap; best = at;
            }
            run.Minds[slot] = default;
            run.Foes[slot] = new Foe
            {
                Kind = grave.Owner, At = best, Anchor = best, Y = Floor(best), Home = grave.Bay, Target = (sbyte)seat, Yaw = (crew[seat].Position - best).Yaw,
                Health = (short)MathF.Ceiling(Foes.Card(grave.Owner).Health * RunRules.FoeHealth(run.Threat, 1)), State = FoeState.Notice, Timer = RunRules.RiseTicks
            };
            Tell(VoyageEventKind.Growl, best, Floor(best) + 1.2f, target: slot, value: 80);
        }
    }
}

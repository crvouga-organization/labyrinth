using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Labyrinth.Contracts;
using Labyrinth.Simulation;

namespace Labyrinth.Checks.Run
{
    // Somebody went down: when, where, to what, and what the rest were doing.
    internal sealed class Fall
    {
        internal int Seat, At, Near, Up = -1, Dead = -1; // ticks, and how many could have helped
        internal string Stage = "", Court = "", Cause = "", Foes = "", Others = "";
        public override string ToString() =>
            $"{At * Rules.Seconds / 60,5:F1} min {Stage}, {Court}: {(Seat == 0 ? "the leader" : "mate " + Seat)} to {Cause}, {Near} near; {Others}; foes {Foes}; " +
            (Up >= 0 ? $"up after {(Up - At) * Rules.Seconds:F0} s" : Dead >= 0 ? $"dead after {(Dead - At) * Rules.Seconds:F0} s" : "still down");
    }

    internal sealed partial class HuntBot
    {
        const float Helping = 8; // metres within which somebody could have done something
        readonly int[] had = new int[Rules.Crew];

        string Court(Point at)
        {
            int bay = plan.Maze.Find(at);
            return bay < 0 ? $"open country at {at.X:F0},{at.Z:F0}" : $"{plan.AreaOf(bay)} court {bay}";
        }

        string Doing(int seat)
        {
            Sailor p = game[seat];
            Vital v = Run.Crew[seat];
            if (p.Life != Condition.Awake) return p.Life.ToString().ToLowerInvariant();
            string what = game.HeldBy(seat) ? "carrying" : v.Swing > 0 ? "swinging" : v.Dodge > 0 ? "rolling" : v.Climb > 0 ? "climbing" :
                v.Speaker >= 0 ? "talking" : p.Moving ? "walking" : "standing";
            int foe = seat == 0 ? engaged : seat <= company.Length ? company[seat - 1].engaged : -1;
            if (foe >= 0 && foe < Run.FoeCount) what += " against " + Foes.Card(Run.Foes[foe].Kind).Name;
            return $"{what} {v.Health}/{v.Most}";
        }

        // Once a tick, after the step.
        void Muster()
        {
            foreach (var e in game.Events)
            {
                if (e.Kind != VoyageEventKind.Struck || e.Seat < 0 || e.Seat >= input.Length) continue;
                int lost = Math.Max(0, had[e.Seat] - Run.Crew[e.Seat].Health);
                string by = Cause((byte)e.Target);
                var toll = e.Seat == 0 ? report.Led : report.Mates;
                toll[by] = toll.GetValueOrDefault(by) + lost;
            }
            int up = 0;
            for (int i = 0; i < input.Length; i++)
            {
                had[i] = Run.Crew[i].Health;
                if (game[i].Life is Condition.Awake or Condition.Asleep) up++;
                Fall last = report.Down.LastOrDefault(f => f.Seat == i);
                bool open = last != null && last.Up < 0 && last.Dead < 0;
                if (open && game[i].Life == Condition.Awake) last.Up = report.Ticks;
                if (open && game[i].Life == Condition.Dead) last.Dead = report.Ticks;
                if (open || game[i].Life != Condition.Down) continue;
                Point at = game[i].Position;
                var others = new StringBuilder();
                int near = 0;
                for (int k = 0; k < input.Length; k++)
                {
                    if (k == i) continue;
                    float gap = game[k].Position.Distance(at);
                    if (game[k].Life == Condition.Awake && gap < Helping) near++;
                    others.Append(others.Length > 0 ? ", " : "").Append(k == 0 ? "leader " : $"mate {k} ").Append(Doing(k));
                    if (game[k].Life != Condition.Dead) others.Append($" {gap:F0} m off");
                }
                var foes = new SortedDictionary<string, int>(StringComparer.Ordinal);
                for (int k = 0; k < Run.FoeCount; k++)
                {
                    Foe f = Run.Foes[k];
                    if (!f.Alive || f.Kind == FoeKind.Porter || f.State is FoeState.Rest or FoeState.Prowl || f.At.Distance(at) > 10) continue;
                    string name = Foes.Card(f.Kind).Name;
                    foes[name] = foes.GetValueOrDefault(name) + 1;
                }
                report.Down.Add(new Fall
                {
                    Seat = i, At = report.Ticks, Near = near, Stage = stage, Court = Court(at), Cause = Cause(Run.Crew[i].Felled),
                    Others = others.Length > 0 ? others.ToString() : "alone", Foes = foes.Count > 0 ? string.Join(", ", foes.Select(f => $"{f.Value} {f.Key}")) : "none"
                });
            }
            report.Standing[up]++;
        }

        // Who is left when the bot stops, and what everybody still has.
        string Muster(string end)
        {
            var all = new List<string>();
            for (int i = 0; i < input.Length; i++)
            {
                Vital v = Run.Crew[i];
                int spare = 0;
                for (int k = 0; k < v.Pocket.Length; k++) if (v.Count[k] > 0 && Wares.Card(v.Pocket[k]).Use is WareUse.Heal or WareUse.Cure) spare += v.Count[k];
                all.Add($"{(i == 0 ? "leader" : "mate " + i)} {Doing(i)}, {Wares.Card(v.Weapon).Name}, {v.Kills} kills, {spare} left to mend with");
            }
            return $"{end}; " + string.Join("; ", all) + $"; {Run.Coins} coins";
        }
    }
}

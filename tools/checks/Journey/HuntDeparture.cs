using System;
using Labyrinth.Checks.Journey;
using Labyrinth.Contracts;
using Labyrinth.Simulation;
using Labyrinth.World;

namespace Labyrinth.Tests.Journey
{
    internal sealed partial class JourneyDriver
    {
        // Both a death and a win allow the next island. Continue the
        // actual ending and bring a second sailor ashore, including
        // the case where only the first one earned the displayed prize.
        internal static void HuntDeparture(Chart chart, byte[] digest, Expedition ending, Expedition next)
        {
            var saved = next.Checkpoint();
            using var walk = new JourneyDriver(chart, digest, _ => new SurveyContacts(yielding: true), null, saved);
            walk.stage = "Return to the ship";
            int eligible = 0;
            for (int seat = 0; seat < Rules.Crew; seat++)
                if (ending[seat].Occupied) eligible |= 1 << seat;
            walk.Check(ending.Run == 0 && ending.Won != ending.Wipe &&
                       ending.PaidMask == (ending.Won ? eligible : 0) && ending.Hold.Count == (ending.Won ? 1u : 0u),
                       "wrong first hunt receipt");
            int voyages = 0;
            foreach (var e in next.Events)
            {
                walk.Check(e.Kind != VoyageEventKind.Banked && e.Kind != VoyageEventKind.Paid,
                           "paid for leaving the island");
                if (e.Kind == VoyageEventKind.Next && e.CommandSequence == next[0].Ack) voyages++;
            }
            walk.Check(voyages == 1 && next.Tick == 0 && saved.AsSpan().SequenceEqual(walk.game.Checkpoint()),
                       "missing departure or deck changed on restore");
            CheckDeck(next);
            CheckDeck(walk.game);
            if (!walk.game[1].Online) walk.Join(1);
            walk.Reload();
            walk.Step(new Command(next[0].Ack, default, 0, 0, Verb.New, 0));
            walk.Check(walk.game.Tick == 1, "repeated departure");
            CheckDeck(walk.game);
            walk.SailAshore();
            walk.Reload();
            CheckDeck(walk.game);
            Console.WriteLine($"seed {walk.Site.Seed} sailed after {(ending.Won ? "bank" : "loss")}, " +
                              $"display {next.Hold.Count}, crew {next[0].Trophies}/{next[1].Trophies}");

            void CheckDeck(Expedition current)
            {
                walk.Check(current.Run == 1 && current.Island.Seed == chart.Second.Seed && current.PaidMask == 0 &&
                           current.Hold.Count == ending.Hold.Count && current.Hold.Visible == ending.Hold.Visible &&
                           (!ending.Won || current.Hold[0] == chart.First.Seed), "new voyage lost or invented a prize");
                for (int i = 0; i < Rules.Crew; i++)
                    walk.Check(current[i].Trophies == ending[i].Trophies &&
                               current[i].Trophies == ((ending.PaidMask >> i) & 1), "account changed on transfer");
            }
        }
    }
}

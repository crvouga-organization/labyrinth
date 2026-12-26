using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Checks.Journey;
using Labyrinth.Checks.Run;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Session;
using Labyrinth.Simulation;
using Labyrinth.World;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Exercise both histories without assigning the winner. Supply
        // further ordinary page pairs if a change in combat leaves just one.
        static void CheckDepartures(IEnumerable<Chart> charts)
        {
            int victories = 0, losses = 0;
            foreach (var chart in charts)
            {
                byte[] digest = new RoomChart(chart.First.Seed, chart.Encode()).Digest.ToArray();
                foreach (var habit in new[] { Players[0], Players[3] })
                {
                    using var bot = new HuntBot(chart, false, habit, 0);
                    var report = bot.Play();
                    var game = bot.Game;
                    Console.WriteLine($"seed {game.Island.Seed} {habit.Name} at tick {game.Tick}, {report.End}");
                    Require(!report.Stuck && (game.Won || game.Wipe), "incomplete first landfall");
                    if (game.Won) victories++; else losses++;

                    byte[] ending = game.Checkpoint();
                    using var next = Expedition.Restore(ending, chart.First, chart.Second, new SurveyContacts(yielding: true),
                        new VillageLife(), chartDigest: digest);
                    Require(ending.AsSpan().SequenceEqual(next.Checkpoint()), "first ending changed on restore");
                    var depart = new[] { new Command(game[0].Ack + 1, default, 0, 0, Verb.New, 0) };
                    Require(next.Step(depart), "next voyage did not start");
                    Tests.Journey.JourneyDriver.HuntDeparture(chart, digest, game, next);
                    Require(game.Step(depart) && game.Checkpoint().AsSpan().SequenceEqual(next.Checkpoint()),
                            "live and restored transfers disagreed");
                }
            }
            Require(victories > 0 && losses > 0, $"only observed {victories} wins and {losses} losses");
        }
    }
}

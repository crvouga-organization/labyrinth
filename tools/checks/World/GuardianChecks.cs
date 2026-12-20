using System;
using System.Linq;
using System.Threading;
using Labyrinth.Contracts;
using Labyrinth.Tests.Journey;
using Labyrinth.World;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        static partial void CheckGuardians(SurveyedIsland island)
        {
            var homes = Guardians.For(island);
            Require(homes.Count == 2 && ReferenceEquals(homes, Guardians.For(island)) &&
                homes.Select(h => h.Kind).Distinct().Count() == 2, $"Missing or repeated refuge on {island.Seed}");
            foreach (var h in homes)
            {
                var s = island.Atlas.Ancients.Sites[h.Site - 1];
                Point center = island.Frame.ToWorld(s.At);
                Point axis = island.Frame.ToWorld(s.At + s.Direction) - center;
                float shift = h.At.Distance(center);
                Surface at = island.Sample(h.At), feet = island.Sample(h.Visitor);
                bool gallery = h.Kind == GuardianKind.Vey;
                int exposure = gallery ? island.Atlas.Ruins[s.Cell].Damp : island.Atlas.Land[s.Cell].Wind;
                Require(s.Kind == Feature.Guardian && s.Subtype == (byte)h.Kind &&
                    Guardians.KindOf(h.Source) == h.Kind && h.Forward.Dot(axis.Unit) > .999f &&
                    s.Height >= h.Height && shift + h.Radius <= s.Radius + .001f && h.Y == at.Y &&
                    at.Depth == 0 && feet.Depth == 0 && MathF.Abs(feet.Y - at.Y) <= .58f &&
                    h.Visitor.Distance(h.At) > h.Radius + Simulation.Mechanics.SailorRadius &&
                    h.Visitor.Distance(h.At) < 1.5f && h.At.Distance(island.Works.Den) > 2,
                    $"Unsupported {h.Kind} on {island.Seed} at {h.At}");
                Console.WriteLine($"Refuge {island.Seed} {h.Kind} #{h.Site} {s.From}/{s.Why} cell {s.Source}, " +
                    $"exposure {exposure}/255, breath {h.BreathTicks} ticks, ration {h.RationSeconds}s, " +
                    $"root {h.At} y {h.Y:F2}m offset {shift:F3}m visitor {h.Visitor} rise {feet.Y - h.Y:F2}m");
            }
            var second = Chronology.Survey(Rules.Successor(island.Seed), null, CancellationToken.None);
            JourneyDriver.VisitRefuges(new Chart(island, second));
        }
    }
}

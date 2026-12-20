using System;
using System.Collections.Generic;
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
                PaymentBounds(h);
                int exposure = gallery ? island.Atlas.Ruins[s.Cell].Damp : island.Atlas.Land[s.Cell].Wind;
                bool grazing = !gallery && island.Atlas.Animals.Map[s.Source].Grazers > 0;
                Require(s.Kind == Feature.Guardian && s.Subtype == (byte)h.Kind &&
                    s.Why == (grazing ? Cause.Hunting : Cause.Shelter) && s.From == (grazing ? Epoch.Animals : Epoch.Land) &&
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
            ChangeDamp(island, homes.Single(h => h.Kind == GuardianKind.Vey), homes.Single(h => h.Kind == GuardianKind.Orro));
            var second = Chronology.Survey(Rules.Successor(island.Seed), null, CancellationToken.None);
            JourneyDriver.VisitRefuges(new Chart(island, second));
        }

        static void PaymentBounds(GuardianHome home)
        {
            var p = new Sailor { Online = true, Life = Condition.Awake, Selected = Outfitter.TalkSlot };
            if (home.Kind == GuardianKind.Vey) p.Gear = Gear.Spear;
            else p.Provisions = home.RationSeconds;
            Require(home.CanTrade(p), "Full payment refused");
            p.StrikeTicks = 1;
            Require(!home.CanTrade(p), "Trade during a thrust");
            p.StrikeTicks = 0;
            if (home.Kind == GuardianKind.Vey)
            {
                p.Provisions = 1;
                Require(!home.CanTrade(p), "Existing pack discarded");
                return;
            }
            p.WorkTicks = 1;
            Require(!home.CanTrade(p), "Partly spent ration accepted as a full second");
            p.Provisions++;
            Require(home.CanTrade(p), "Unspent seconds lost");
        }

        // Hold the real supports, obstacles and history fixed. Only the
        // moisture retained in one gallery after weathering changes.
        static void ChangeDamp(SurveyedIsland island, GuardianHome vey, GuardianHome orro)
        {
            var a = island.Atlas;
            var cells = a.Ruins.Cells.ToArray();
            int i = a.Ancients.Sites[vey.Site - 1].Cell;
            byte original = cells[i].Damp;
            cells[i].Damp ^= 128;
            var ruins = new LayerMap<RuinCell>(cells, a.Ruins.Sites.ToArray());
            var variant = new IslandAtlas(a.Land, a.Plants, a.Animals, a.Ancients, ruins,
                a.Regrowth, a.Wildlife, a.Town);
            var changed = Guardians.For(new RefugeView(island, variant));
            var other = changed.Single(h => h.Kind == GuardianKind.Vey);
            bool wetter = original < cells[i].Damp;
            Require((wetter ? other.BreathTicks > vey.BreathTicks && other.RationSeconds > vey.RationSeconds
                            : other.BreathTicks < vey.BreathTicks && other.RationSeconds < vey.RationSeconds) &&
                other.At.Equals(vey.At) && other.Visitor.Equals(vey.Visitor) && other.Y == vey.Y &&
                other.Site == vey.Site && changed.Contains(orro) && a.Ruins[i].Damp == original &&
                Guardians.For(new RefugeView(island, null)).Count == 0, "Moisture changed an independent fact");
            Console.WriteLine($"  Damp {original} to {cells[i].Damp}, Vey {other.BreathTicks} ticks, " +
                $"{other.RationSeconds}s. Same support and visitor, Orro unchanged.");
        }

        sealed class RefugeView : IIsland, ILayeredIsland, IStonework, IIslandRelief
        {
            readonly SurveyedIsland island;
            public RefugeView(SurveyedIsland island, IslandAtlas atlas) { this.island = island; Atlas = atlas; }
            public IslandAtlas Atlas { get; }
            public ulong Seed => island.Seed;
            public Geography Frame => island.Frame;
            public Port Port => island.Port;
            public Works Works => island.Works;
            public Farm Farm => island.Farm;
            public Climate Climate => island.Climate;
            public IslandRelief Relief => island.Relief;
            public IReadOnlyList<Plot> Plots => island.Plots;
            public IReadOnlyList<Block> Walls => island.Walls;
            public IReadOnlyList<Block> FinishedWalls => island.FinishedWalls;
            public IReadOnlyList<Stem> Trees => island.Trees;
            public IReadOnlyList<Point> Road => island.Road;
            public Surface Sample(Point p) => island.Sample(p);
        }
    }
}

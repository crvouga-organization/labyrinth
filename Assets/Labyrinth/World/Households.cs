using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    internal static class Households
    {
        // Construction order assigns addresses. Vacancies start at the edge
        // of town and repairs fill them before another lot can be built.
        internal static void Settle(Plan plan, List<Point>[] walks, TownSurvey town)
        {
            int occupied = plan.History[plan.History.Count - 1].Occupied;
            SiteRejected.Unless(occupied == 0 || occupied > plan.Farm.Farmer, "No resident to work the holding");
            ulong families = Rules.Stream(plan.Land.Seed, 503);
            for (int id = 0; id < occupied; id++)
            {
                Plot plot = plan.Plots[id];
                var walk = walks[id];
                byte founded = 0;
                int residents = 0, stores = 0, income = 0, shortfall = 0, trips = 0;
                for (int season = 0; season < plan.History.Count; season++)
                {
                    var census = plan.History[season];
                    if (id >= census.Houses) continue;
                    if (founded == 0) founded = (byte)(season + 1);
                    if (id >= census.Occupied) { stores = 0; continue; }
                    // Pairs of neighbouring households share four mouths.
                    // This preserves two sacks of demand per occupied address.
                    bool small = Rules.Unit(families, (ulong)(id / 2)) < 0.5f;
                    residents = (id ^ 1) >= census.Occupied ? 2 : ((id % 2 == 0) == small ? 1 : 3);
                    income = Provisions(plan, census, id, town);
                    int available = income + stores;
                    shortfall = Scalar.Max(0, residents - available);
                    stores = Scalar.Min(2 * residents, Scalar.Max(0, available - residents));
                    trips = Scalar.Min(2, residents) * (2 + income) + shortfall;
                }

                Point outward = Cardinal(plot.Door - plot.Walls.Center);
                Point door = plot.Door - outward, across = outward.Right * 0.5f;
                var room = new RoomSurvey(plan.Land, plan.Site.Frame, plan.Plots, plot, door, outward, plan.Drive.Center);
                Point bed = room.Bed(residents, trips);
                float sill = 0.065f + Scalar.Max(plan.Sample(door).Y,
                    Scalar.Max(plan.Sample(door + across).Y, plan.Sample(door - across).Y));
                float length = 0;
                for (int j = 1; j < walk.Count; j++) length += walk[j - 1].Distance(walk[j]);
                plan.Homes.Add(new Residence(id, walk[0], door, outward, bed, sill, sill + 0.028f, plot.Use,
                    walk[walk.Count - 1], founded, (byte)residents, checked((ushort)Round(length)),
                    (ushort)income, (byte)shortfall, (ushort)stores, (ushort)trips));
                SiteRejected.Unless(RoomSurvey.Clear(plan.Homes[id], plan.Plots, plan.Drive),
                                    "Fittings block the sleeping place or a loaded return");
                SiteRejected.Unless(walk.Count > 1 && length <= 200, "Work beyond a day's return journey");
                town.Walk(walk, TownSurvey.Present, 0.8f + 0.14f * MathF.Sqrt(trips), trips / (trips + 5f));
                town.Resident(plan.Homes[id], walk);
                if (plot.Use == Trade.Market && plan.Port.Supplier != Supplier.TradingBoat)
                {
                    plan.Attendant = id;
                    plan.ToCounter.AddRange(walk);
                }
            }
        }

        // Earlier banks contain one centred mat at every occupied lot.
        // A mixture of the two plans is never a valid town. Recheck the
        // fitted centre against the same ungraded soil and complete plots.
        internal static bool ValidBed(SurveyedIsland island, ISettlement town, Residence h, Plot plot)
        {
            bool issued = Interior.Issued(h);
            if (issued != Interior.Issued(town.Homes[0])) return false;
            if (issued) return plot.Walls.Contains(h.Bed, -.95f);
            if (island.Atlas == null) return false;
            var survey = new RoomSurvey(island.Land, island.Frame, town.Plots, plot, h.Door, h.Outward, town.Drive.Center);
            if (!survey.Bed(h.Residents, h.Trips).Equals(h.Bed)) return false;
            return RoomSurvey.Clear(h, town.Plots, town.Drive);
        }

        // Half the catch, grain and imports pay their producers. The rest
        // passes through the common market. Consecutive integer shares assign
        // every sack once, without tying income to appearance or map order.
        static int Provisions(Plan plan, Census c, int id, TownSurvey town)
        {
            int Goods(int plot)
            {
                // A seaman earns cargo, even though the issued schedule
                // groups him with fishers. Timber and game also pay in trade.
                if (town.Jobs[plot].Job is Livelihood.Sailor or Livelihood.Hunter or Livelihood.Forester)
                    return 2;
                Trade t = plan.Plots[plot].Use;
                return t == Trade.Fish ? 0 : t == Trade.Grain || t == Trade.Garden || t == Trade.Mill ? 1 : 2;
            }
            static int Share(int sacks, int n, int slot) => sacks * (slot + 1) / n - sacks * slot / n;
            int category = Goods(id);
            int producers = 0, rank = 0;
            for (int j = 0; j < c.Occupied; j++)
            {
                if (Goods(j) != category) continue;
                if (j < id) rank++;
                producers++;
            }
            int local = category == 0 ? c.Fish : category == 1 ? c.Grain : c.Imports;
            int common = c.Fish + c.Grain + c.Imports - c.Fish / 2 - c.Grain / 2 - c.Imports / 2;
            return Share(local / 2, producers, rank) + Share(common, c.Occupied, id);
        }
    }
}

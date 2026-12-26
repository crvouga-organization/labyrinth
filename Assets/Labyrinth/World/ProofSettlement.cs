using System;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;
using static Labyrinth.World.SiteRejected;

namespace Labyrinth.World
{
    internal static partial class Proof
    {
        static void Residents(SurveyedIsland island, ISettlement town)
        {
            var census = island.History[island.History.Count - 1];
            var f = town.Farm;
            var p = town.Port;
            var homes = town.Homes;
            Unless(census.Occupied == homes.Count && (p.Abandoned ||
                   ((uint)f.Farmer < homes.Count && homes[f.Farmer].Work == Trade.Grain)),
                   "Displaced household or farmer");
            int income = 0, mouths = 0;
            for (int id = 0; id < homes.Count; id++)
            {
                Residence h = homes[id];
                Plot plot = town.Plots[id];
                Point across = h.Outward.Right * 0.5f;
                float sill = 0.065f + MathF.Max(town.Sample(h.Door).Y, MathF.Max(
                    town.Sample(h.Door + across).Y, town.Sample(h.Door - across).Y));
                Unless(h.Plot == id && h.Work == plot.Use && h.Founded <= island.History.Count &&
                       island.History[h.Founded - 1].Houses > id &&
                       (h.Founded == 1 || island.History[h.Founded - 2].Houses <= id) &&
                       h.Residents <= 3 && h.Stores <= h.Residents * 2 && h.Trips > 0 &&
                       h.WorkMetres <= 512 && h.WorkMetres + 0.51f >= h.Approach.Distance(h.Workplace) &&
                       Rules.Finite(Support(town, h.Workplace)), "Household ledger disagrees with its address");
                Unless(h.Outward.Equals(Cardinal(plot.Door - plot.Walls.Center)) &&
                       (h.Door + h.Outward).Distance(plot.Door) < 0.001f &&
                       (h.Door + h.Outward * 0.78f).Distance(h.Approach) < 0.001f &&
                       Households.ValidBed(island, town, h, plot) && !plot.Walls.Contains(h.Approach, 0.33f) &&
                       MathF.Abs(h.Sill - sill) < 0.001f && MathF.Abs(h.Floor - h.Sill - 0.028f) < 0.001f &&
                       h.Floor + 2.1f < plot.Walls.Top &&
                       MathF.Abs(Support(town, h.Approach) - h.Sill) <= 0.28f,
                       "Unsafe household crossing");
                income += h.Income;
                mouths += h.Residents;
            }
            Unless(mouths == 2 * homes.Count &&
                   (homes.Count == 0 || income == census.Fish + census.Grain + census.Imports),
                   "Provisions missing from the occupied census");
            Unless(town.Grazing.Count == Holding.Flock && Rules.Finite(Support(town, town.FarmTrailhead)) &&
                   town.FarmTrailhead.Distance(p.Landing) < 160, "Lost field track");
            for (int i = 0; i < town.Grazing.Count; i++)
            {
                Point at = town.Grazing[i];
                Unless(at.Distance(f.Pasture) <= 4.61f && at.Distance(f.Shelter) >= 3.59f &&
                       town.Sample(at).Depth == 0 && (island.Atlas == null ||
                           Segment(at, f.Shelter, f.Drink) >= Holding.DroveHalfWidth), "Lost grazing bank");
                for (int j = 0; j < i; j++)
                    Unless(town.Grazing[j].Distance(at) >= 1.59f, "Crowded grazing");
            }
            Duty(town);
            Wheel(town);
            if (island.Atlas != null) Roster(island, town);
        }

        // Issued islands have a census but no epoch bank. For layered
        // charts the recorded route must still be possible on the fitted
        // island, after the last plot, tree and trading stand were added.
        static void Roster(SurveyedIsland island, ISettlement town)
        {
            var atlas = island.Atlas;
            var sites = atlas.Town.Sites;
            // Earlier surveys seat planks at the bank surface. Only a chart
            // with fitted banks promises clearance under every outer plank.
            if (island.Land.ChannelBanks)
            {
                Block span = town.Port.Bridge;
                var high = Settlement.SurveyDeck(span.Center, span.Half, island.Sample);
                Unless(span.Top > high.Bed + 0.02f && span.Top > high.Water + 0.15f &&
                       Settlement.DrySeats(span, island.Sample), "Later grading broke a bridge abutment");
            }
            int beds = 0, doors = 0, walk = -1;
            float length = 0;
            Point at = default;
            void Finish()
            {
                if (beds == 0) return;
                var home = town.Homes[beds - 1];
                Unless(length > 0 && length <= 200.01f && MathF.Abs(length - home.WorkMetres) <= 0.51f &&
                       at.Distance(home.Workplace) < 0.001f, "Unfinished household journey");
            }
            for (int j = 0; j < sites.Count; j++)
            {
                SiteRecord s = sites[j];
                Point p = island.Frame.ToWorld(s.At);
                if (s.Kind == Feature.Colony)
                {
                    var homes = atlas.Wildlife.Map.Sites;
                    Unless(s.Why == Cause.Shelter && s.From == Epoch.Animals && s.Year == TownSurvey.Present &&
                           s.Parent > 0 && s.Parent <= homes.Count && homes[s.Parent - 1].Kind == Feature.Colony &&
                           homes[s.Parent - 1].Subtype == s.Subtype && homes[s.Parent - 1].Cell == s.Source &&
                           !WildlifeRoutes.LostShelter(atlas, s.Cell) && island.Sample(p).Y == s.Y,
                           "Shelter has no occupied ground or historical colony");
                }
                if (s.Kind == Feature.Bridge)
                {
                    Block deck = town.Port.Bridge;
                    Unless(p.Distance(deck.Center) < .001f && deck.Top == s.Y && deck.Half.X == s.Radius &&
                           Round(deck.Half.Z * 20) == s.Subtype, "Bridge dimensions differ from the crossing");
                }
                if (s.From == Epoch.Town && s.Parent != 0)
                    Unless(s.Parent <= j && sites[s.Parent - 1].Year <= s.Year, "Lost parent in the town history");
                if (s.Kind == Feature.Door)
                {
                    Unless(s.From == Epoch.Town && s.Parent > 0 && sites[s.Parent - 1].Kind == Feature.House, "Door without a house");
                    doors++;
                }
                if (s.Kind == Feature.Resident)
                {
                    Finish();
                    Unless(beds < town.Homes.Count && s.From == Epoch.Town && s.Parent > 0 && s.Subtype <= (byte)Livelihood.Merchant,
                           "Extra resident or unknown livelihood");
                    Residence h = town.Homes[beds++];
                    SiteRecord work = sites[s.Parent - 1];
                    var duty = new Calling((Livelihood)s.Subtype, h.Workplace, work.Source, s.Year);
                    Unless(work.Kind == Feature.Workshop && work.Year == s.Year && work.Subtype == s.Subtype &&
                           work.Why == duty.Need && work.From == duty.From && duty.Guild == h.Work &&
                           island.Frame.ToWorld(work.At).Distance(h.Workplace) < 0.001f &&
                           p.Distance(h.Bed) < 0.001f, "Occupation does not match the home");
                    at = h.Approach;
                    length = 0;
                    walk = j + 1;
                }
                if (s.Kind != Feature.Trail || s.Why != Cause.Occupation) continue;
                Unless(beds > 0 && s.From == Epoch.Town && walk == s.Parent && s.Subtype == beds, "Trail without its resident");
                if (at.Distance(p) > 0.001f)
                {
                    Unless(j > walk, "Resident missed the doorstep");
                    length += at.Distance(p);
                    Commuting(town, at, p);
                }
                at = p;
            }
            Finish();
            Unless(doors == island.Plots.Count && beds == town.Homes.Count, "Incomplete settlement register");
        }

        static void Commuting(ISettlement town, Point a, Point b)
        {
            const float pad = 0.315f;
            var stand = new TradeStand(town.Port);
            if (stand.Present)
                Unless(Segment(stand.Post(-1), a, b) >= pad + TradeStand.PostHalf &&
                       Segment(stand.Post(1), a, b) >= pad + TradeStand.PostHalf, "Awning on the walk");
            foreach (var pier in IslandRelief.For(town).Masonry)
                if (pier.Pier)
                    Unless(!pier.Blocks(a, pier.Bottom, b, pier.Bottom, pad, 2), "Pier on the walk");
            int steps = (int)MathF.Ceiling(a.Distance(b) * 8);
            float last = Support(town, a);
            Point stride = (b - a) * (1f / steps);
            var deck = town.Port.Bridge;
            for (int i = 0; i <= steps; i++)
            {
                Point p = a + stride * i;
                float y = Support(town, p);
                Unless(MathF.Abs(y - last) <= 0.28f + 0.85f * stride.Length &&
                       (!stand.Present || !stand.Table.Contains(p, pad)) &&
                       (!deck.Contains(p, pad) || MathF.Abs(MathF.Abs(p.Z - deck.Center.Z) - deck.Half.Z) >= pad),
                       "Walk crosses the table, bridge rail or a wet bank");
                foreach (Plot plot in town.Plots)
                    Unless(!plot.Walls.Contains(p, pad), "Walk crosses a building");
                last = y;
            }
        }

        static void Duty(ISettlement town)
        {
            int id = town.Attendant;
            var path = town.ToCounter;
            var p = town.Port;
            if (p.Supplier == Supplier.TradingBoat || p.Abandoned)
            {
                Unless(id == -1 && path.Count == 0, "Boat assigned an inland household");
                return;
            }
            Unless((uint)id < town.Homes.Count && town.Homes[id].Work == Trade.Market &&
                id != town.Farm.Farmer && path.Count >= 2 && path.Count <= Travel.StreetLimit &&
                path[0].Equals(town.Homes[id].Approach) && path[path.Count - 1].Equals(p.Seller) &&
                p.Seller.Equals(town.Homes[id].Workplace) && p.Seller.X > p.Counter.X &&
                p.Seller.Z == p.Counter.Z, "Counter walk has the wrong owner or endpoints");
            var stall = Travel.Stall(p);
            float distance = 0;
            for (int i = 1; i < path.Count; i++)
            {
                Point a = path[i - 1], b = path[i];
                float length = a.Distance(b);
                distance += length;
                Unless(length > 0 && distance <= 512, "Counter walk out of bounds");
                int steps = (int)MathF.Ceiling(length * 8);
                float previous = Support(town, a);
                for (int j = 1; j <= steps; j++)
                {
                    Point q = a + (b - a) * (j / (float)steps);
                    float y = Support(town, q);
                    Unless(MathF.Abs(y - previous) <= 0.28f + 0.85f * length / steps &&
                           !stall.Contains(q, 0.31f), "Counter walk crosses the table or a wet bank");
                    foreach (var plot in town.Plots)
                        Unless(!plot.Walls.Contains(q, 0.31f), "Counter walk crosses a house");
                    previous = y;
                }
            }
            Unless(Round(distance) == town.Homes[id].WorkMetres, "Wrong length of market duty");
        }

        static void Wheel(ISettlement town)
        {
            var d = town.Drive;
            var reach = town.Sample(d.Center);
            float dip = reach.Water + d.Radius - d.Axle;
            float slip = d.RadiansPerSecond * d.Radius / d.Flow.Z;
            Unless(d.Center.Equals(town.Port.Wheel) && d.Flow.Distance(reach.Flow) < 0.0001f &&
                   d.Paddles == 16 && d.Entry > 0 && d.Exit > 0 && dip >= 0.039f &&
                   dip <= 0.18f * d.Radius + 0.001f && slip > 0 &&
                   MathF.Abs(slip - 0.64f * MathF.Sqrt(dip / (0.18f * d.Radius))) < 0.001f,
                   "Mill does not follow the local current");
            int sign = Math.Sign(d.Flow.Z);
            foreach (float angle in new[] { -sign * d.Entry, sign * d.Exit })
            {
                var s = town.Sample(d.Center + North * (d.Radius * MathF.Sin(angle)));
                Unless(s.Depth > 0 && MathF.Abs(d.Axle - d.Radius * MathF.Cos(angle) - s.Water) < 0.002f,
                       "Paddle misses the water");
            }
            for (int j = -48; j <= 48; j++)
            {
                float z = d.Radius * j / 48;
                float bottom = d.Axle - MathF.Sqrt(MathF.Max(0, d.Radius * d.Radius - z * z));
                for (int k = -12; k <= 12; k++)
                    Unless(bottom - town.Sample(d.Center + new Point(d.HalfSpan * k / 12, z)).Y >= 0.045f,
                           "Wheel fouls the bed");
            }
        }
    }
}

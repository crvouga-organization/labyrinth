using System.Collections.Generic;
using System.IO;
using Labyrinth.Contracts;
using Labyrinth.Tests.Journey;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // The run's smith has a pitch independent of the Voyage trading stand.
        // Include solid run furniture and the unsurveyed trunks on both legs.
        static object HuntMarketCourse(IIsland site, RunPlan plan)
        {
            static object At(Point p) => new { x = p.X, z = p.Z };
            for (int i = 0; i < plan.Spots.Count; i++)
            {
                Spot spot = plan.Spots[i];
                if (spot.Kind != SpotKind.Person || spot.Arg != (byte)Person.Smith) continue;
                var map = Passages.Country(site, plan, .6f, false);
                if (spot.InShop)
                {
                    if (!ServiceBay.TryGet(site, spot.Link, out var bay))
                        throw new InvalidDataException("The smith has lost the lease");
                    var door = map.Route(site.Port.Landing, bay.Approach);
                    door.Insert(0, site.Port.Landing);
                    door.AddRange(new[] { bay.Turn, bay.Aisle, bay.Caller });
                    var exit = new List<Point> { bay.Aisle, bay.Turn, bay.Approach };
                    exit.AddRange(map.Route(bay.Approach, site.Port.Exit));
                    return new { path = door.ConvertAll(At), seller = At(spot.At), spot = i,
                        street = exit.ConvertAll(At), indoor = true };
                }
                // One metre off the stall leaves room for a shoulder and
                // stopping error within the 1.75 m interaction band.
                Point stance = spot.At + spot.Facing * (spot.Solid + 1);
                var path = map.Route(site.Port.Landing, stance);
                path.Insert(0, site.Port.Landing);
                var street = map.Route(stance, site.Port.Exit);
                return new { path = path.ConvertAll(At), seller = At(spot.At), spot = i, street = street.ConvertAll(At) };
            }
            throw new InvalidDataException($"No smith on island {site.Seed}");
        }

        static object HuntMarketState(PlaySnapshot view)
        {
            var run = view.Hunt;
            var v = run.Crew[0];
            var choices = new List<object>();
            for (int slot = 0; v.Page != Talk.None && slot < 4; slot++)
            {
                int index = run.Reply(v.Page, slot);
                if (index < 0) break;
                var c = view.HuntPlan.Read(v.Page).Choices[index];
                choices.Add(new { slot, next = c.Next.ToString(), price = run.Price(c),
                    weapon = Wares.IsWeapon(c.Give) ? c.Give.ToString() : null });
            }
            return new { hint = v.Hint.ToString(), target = v.HintArg, speaker = v.Speaker,
                page = v.Page.ToString(), coins = run.Coins, weapon = v.Weapon.ToString(), choices };
        }
    }
}

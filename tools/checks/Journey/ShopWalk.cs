using System;
using System.Security.Cryptography;
using Labyrinth.Checks.Journey;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Simulation;
using Labyrinth.World;

namespace Labyrinth.Tests.Journey
{
    internal sealed partial class JourneyDriver
    {
        // Walk the same door, turn and counter that were fitted around the
        // household. The pathfinder is only allowed to choose the street.
        internal static void VisitShops(Chart chart)
        {
            var digest = SHA256.HashData(chart.Encode());
            using var walk = new JourneyDriver(chart, digest, _ => new SurveyContacts(), null, hunt: true);
            walk.Join(0);
            walk.Join(1);
            walk.SailAshore();
            walk.CheckServices();
        }

        void CheckServices()
        {
            var plan = game.HuntPlan;
            var street = Passages.Street(Site, plan);
            int indoors = 0, outdoors = 0;
            for (int i = 0; i < plan.Spots.Count; i++)
            {
                var spot = plan.Spots[i];
                if (spot.Kind != SpotKind.Person || spot.Arg > (byte)Person.Keeper) continue;
                Person who = (Person)spot.Arg;
                stage = $"Visit {who} at {spot.At}";
                ServiceBay bay = default;
                Point origin = Here;
                if (spot.InShop)
                {
                    Check(ServiceBay.TryGet(Site, spot.Link, out bay) &&
                        spot.At.Equals(bay.Host) && spot.Y == bay.Floor &&
                        spot.PersonAt.Equals(bay.Host), "host and service lease disagree");
                    Route(bay.Approach, map: street);
                    Go(bay.Turn);
                    Go(bay.Aisle);
                    Go(bay.Caller);
                }
                else Route(spot.At + spot.Facing * (spot.Solid + .75f), map: street);
                Face(spot.At);
                Wait(5);
                var v = game.Hunt.Crew[0];
                Check(v.Hint == RunHint.Talk && v.HintArg == i, $"at counter with hint {v.Hint} {v.HintArg}");
                int health = v.Health;
                Step(Input(0, verb: Verb.Use));
                Check(v.Speaker == i && v.Page != Talk.None, "could not open the menu");
                Wait(4);
                if (v.Speaker != i && v.Health < health)
                {
                    // A real hit breaks conversation. Check the new prompt
                    // from the displaced position before asking again.
                    Console.WriteLine($"Trade interrupted on {Site.Seed} at {who}, health {health} to {v.Health}");
                    Face(spot.At);
                    Check(v.Hint == RunHint.Talk && v.HintArg == i, "lost the seller after a blow");
                    Step(Input(0, verb: Verb.Use));
                }
                Check(v.Speaker == i && v.Page != Talk.None, "lost the conversation");
                int spent = 0;
                if (who == Person.Smith && v.Page == Talk.Smith)
                {
                    int before = game.Hunt.Coins;
                    ChooseService(c => c.Next == Talk.SmithArms && c.Cost == 0);
                    spent = ChooseService(c => Wares.IsWeapon(c.Give) && c.Give != v.Weapon &&
                                               c.Cost > 0 && game.Hunt.Price(c) <= before);
                    Check(game.Hunt.Coins == before - spent && spent > 0, "wrong total at the smith");
                    var blade = v.Weapon;
                    Reload();
                    Check(game.Hunt.Coins == before - spent && game.Hunt.Crew[0].Weapon == blade,
                        "the purchase changed across a reload");
                }
                if (spot.InShop)
                {
                    LeaveShop(bay);
                    ++indoors;
                    Console.WriteLine($"Service {Site.Seed} {who} at home {spot.Link} through {bay.Approach}, " +
                                      $"counter {bay.Caller.Distance(spot.At):F2} m, paid {spent}, walked back out.");
                }
                else
                {
                    Route(origin, map: street);
                    ++outdoors;
                    Console.WriteLine($"Service {Site.Seed} {who} at outdoor pitch {spot.At}, paid {spent}, walked away.");
                }
                Wait(4);
                Check(game.Hunt.Crew[0].Speaker == -1, "the conversation followed the buyer outside");
            }
            Check(indoors + outdoors == 4, "missing trade");
            int available = 0;
            if (Site is ISettlement town)
            {
                var leases = new System.Collections.Generic.HashSet<Trade>();
                for (int i = 0; i < town.Homes.Count; ++i)
                    if (ServiceBay.TryGet(Site, i, out var bay)) leases.Add(bay.Sign);
                available = leases.Count;
            }
            Check(indoors == available, $"only {indoors} of {available} service counters in use");
            Console.WriteLine($"Shops {Site.Seed} {indoors} indoors and {outdoors} outdoor pitches");
        }

        // When a housemate is already on the way home, compare a buyer
        // leaving against one still at the counter. Both are real inputs.
        void LeaveShop(ServiceBay bay)
        {
            int peer = -1;
            foreach (ref readonly var r in life.Village.Residents)
                if (r.Home.Approach.Equals(bay.Approach) && r.Errand is Errand.Return or Errand.Bed &&
                    !r.Home.Inside(r.Position) && r.Position.Distance(bay.Approach) < 2)
                {
                    peer = r.Id;
                    break;
                }
            using var stay = peer < 0 ? null : Fork();
            float moved = 0;
            int replay = -1;
            void Watch()
            {
                if (peer < 0) return;
                var r = life.Village.Residents[peer];
                float flank = MathF.Abs((r.Position - bay.Approach).Dot(r.Home.Outward.Right));
                if (r.Errand != Errand.Bed || r.Home.Inside(r.Position)) return;
                moved = MathF.Max(moved, flank);
                if (replay >= 0 || flank < .23f) return;
                replay = (int)game.Tick;
                Reload();
            }
            Go(bay.Aisle);
            Go(bay.Turn, witness: Watch);
            Go(bay.Approach, witness: Watch);
            if (replay < 0) return;
            int delta = (int)(game.Tick - stay.game.Tick);
            stay.Wait(delta);
            var free = stay.life.Village.Residents[peer];
            var held = life.Village.Residents[peer];
            Check(moved > StreetPassage.Radius(held) && !held.Home.Inside(held.Position),
                "walker never made space at the door");
            Check(held.Position.Distance(game[0].Position) + .001f >= StreetPassage.Radius(held) + Mechanics.SailorRadius,
                "the returning resident overlapped the departing customer");
            Console.WriteLine($"Entry on {Site.Seed} home {held.Home.Plot}, resident {peer}, replay at {replay}, " +
                $"side step {moved:F3} m, depth after {delta} ticks occupied {held.Home.Depth(held.Position):F3} m, " +
                $"clear {free.Home.Depth(free.Position):F3} m.");
        }

        int ChooseService(Func<Choice, bool> want)
        {
            var run = game.Hunt;
            Talk page = run.Crew[0].Page;
            for (byte slot = 0; slot < 4; ++slot)
            {
                int index = run.Reply(page, slot);
                if (index < 0) break;
                var choice = game.HuntPlan.Read(page).Choices[index];
                if (!want(choice)) continue;
                int price = run.Price(choice);
                Step(Input(0, slot: slot));
                Wait(3);
                Check(run.Crew[0].Hint == RunHint.Choose, "could not select the offer");
                Step(Input(0, verb: Verb.Use, slot: slot));
                Wait(4);
                return price;
            }
            throw new InvalidOperationException($"No affordable offer on {page}");
        }
    }
}

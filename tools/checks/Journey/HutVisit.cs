using System;
using System.Linq;
using System.Security.Cryptography;
using Labyrinth.Checks.Journey;
using Labyrinth.Contracts;
using Labyrinth.Simulation;
using Labyrinth.World;

namespace Labyrinth.Simulation
{
    public sealed partial class Expedition
    {
        internal Point CompanionTurn(Point from, Point to) => Guide(from, to);
    }
}

namespace Labyrinth.Tests.Journey
{
    internal sealed partial class JourneyDriver
    {
        internal static void VisitHut(Chart chart)
        {
            var digest = SHA256.HashData(chart.Encode());
            using var walk = new JourneyDriver(chart, digest, _ => new SurveyContacts(), null, hunt: true);
            walk.Join(0);
            walk.Join(1);
            walk.SailAshore();
            walk.TradeAtHut();
        }

        void TradeAtHut()
        {
            var plan = game.HuntPlan;
            var house = plan.Hut;
            var trail = plan.Walks.Single(w => w[^1].Distance(house.Foot) < .01f);
            stage = "Follow the trail to Mother Sedge";
            var map = Passages.Country(Site, plan, Mechanics.SailorRadius + .1f, false);
            Route(trail[0], map: map);
            var old = plan.Trails.Single(w => w[^1].Distance(house.Foot) < .01f);
            if (old.Length == 2 && trail.Length == 3 && old[0].Distance(old[1]) > 18)
            {
                // A saved companion a metre along the former approach
                // still knows the way in and can lead us back out.
                Point from = old[0] + (old[1] - old[0]).Unit;
                Check(game.CompanionTurn(from,old[1]).Equals(trail[1]) &&
                      game.CompanionTurn(old[1],from).Equals(trail[1]),
                      "a companion lost the new turn on an old walk");
            }
            for (int i = 1; i < trail.Length; i++)
            {
                Go(trail[i]);
                if (i + 1 >= trail.Length || plan.Walks == plan.Trails) continue;
                Reload();
                Check(game.HuntPlan.Walks.Any(w => w.SequenceEqual(trail)), "a hut turn moved on reload");
            }
            stage = "Step off the bank and visit the counter";
            Point inside = house.At(0, 1.29f);
            Go(inside);
            Go(house.Caller);
            Face(house.Host);
            Wait(4);
            var v = game.Hunt.Crew[0];
            Check(MathF.Abs(game[0].Y - house.Deck) < .025f, "visitor did not stand on the floorboards");
            if (v.Hint == RunHint.Ring && v.HintArg == house.Index) Step(Input(0, verb: Verb.Use));
            for (int t = 0; game.Hunt.Host.Step > 0 && t <= HutLife.Asleep; t++) Wait(1);
            Check(game.Hunt.Host.Step == 0, $"Sedge stopped at {game.Hunt.Host.At(house)} on her way back");
            Check(v.Hint == RunHint.Talk && plan.Spots[v.HintArg].Arg == (byte)Person.Sedge,
                $"no talk across the counter at {Here}, {v.Hint} {v.HintArg}");
            Step(Input(0, verb: Verb.Use));
            Check(v.Page == Talk.Sedge, "Mother Sedge did not answer");
            bool called = false;
            foreach (ref readonly var e in game.Events)
                if (e.Kind == VoyageEventKind.Voice && RunStory.VoiceOwner(e.Target) == Person.Sedge)
                    called |= e.At.Distance(house.Host) < .01f && MathF.Abs(e.Y - house.Deck - 1.5f) < .01f;
            Check(called, "the voice did not come from Sedge behind her counter");
            ChooseService(c => c.Next == Talk.SedgeShop);
            // The other customer winds a clockwork bird facing a solid
            // bench. It must sit on the planks just short of the bench.
            using (var buyer = Fork())
            {
                buyer.ChooseService(c => c.Give == Ware.Songbird);
                var run = buyer.game.Hunt;
                int slot = run.Crew[0].Find(Ware.Songbird);
                Check(slot >= 0, "no clockwork bird in the bag");
                buyer.Wait(20);
                buyer.Step(buyer.Input(0, verb: Verb.Consume, slot: (byte)slot));
                Check(run.Bird > 0 && run.BirdY == house.Deck &&
                    house.Local(run.BirdAt).Z > WoodlandHut.Counter + WoodlandHut.Lip,
                    $"bird on wrong side of counter or floor at {run.BirdAt}, height {run.BirdY:F3} and {run.Bird} ticks");
                buyer.Reload();
                Check(buyer.game.Hunt.BirdAt.Equals(run.BirdAt) && buyer.game.Hunt.BirdY == house.Deck,
                    "wound bird moved on reload");
            }
            int before = game.Hunt.Coins;
            int cost = ChooseService(c => c.Give == Ware.Handbell);
            Check(v.Find(Ware.Handbell) >= 0 && cost > 0 && game.Hunt.Coins == before - cost, "wrong purchase");
            Reload();
            Check(game.Hunt.Crew[0].Find(Ware.Handbell) >= 0 && game.Hunt.Coins == before - cost,
                "bell or price changed on reload");
            stage = "Leave the house and rejoin the road";
            Go(inside);
            for (int i = trail.Length - 1; i >= 0; i--) Go(trail[i]);
            Console.WriteLine($"seed {Site.Seed} walked {house.Steps} steps, paid {cost} for a bell, " +
                $"reloaded indoors and returned to the road by tick {game.Tick}");
        }
    }
}

using System;
using System.Linq;
using System.Security.Cryptography;
using Labyrinth.Checks.Journey;
using Labyrinth.Contracts;
using Labyrinth.Player;
using Labyrinth.Session;
using Labyrinth.Simulation;
using Labyrinth.World;

namespace Labyrinth.Tests.Journey
{
    internal sealed partial class JourneyDriver
    {
        // Take the launch, find the actual lease, climb the stairs and
        // approach one pallet from two positions. No test-set body poses.
        internal static void VisitInn(Chart chart)
        {
            var town = (ISettlement)chart.First;
            for (int id = 0; id < town.Homes.Count; id++)
            {
                if (!Interior.TryGet(town, id, out var room) || !room.Loft.Built) continue;
                byte[] bytes = chart.Encode();
                var pair = RoomCharts.Read(town.Seed, bytes);
                foreach (bool hunt in new[] { false, true })
                {
                    using var walk = new JourneyDriver(chart, SHA256.HashData(bytes), _ => new SurveyContacts(), null, hunt: hunt);
                    walk.Join(0);
                    walk.Join(1);
                    walk.SailAshore();
                    walk.CheckGuests(pair, town.Homes[id], room);
                }
                return;
            }
            Console.WriteLine($"Island {town.Seed} has no guest gallery, {town.Homes.Count} households");
        }

        void CheckGuests(RoomCharts pair, Residence home, Interior room)
        {
            var map = Passages.Port(Site, game.HuntPlan);
            var loft = room.Loft;
            var berth = new GuestBed(loft, 0);
            for (int seat = 0; seat < 2; seat++)
            {
                stage = $"To the inn door with seat {seat}";
                if (seat == 1)
                {
                    LeaveTender(seat);
                    Go(Harbor.Landing, seat);
                }
                Route(home.Approach, seat, map);
                Go(room.Turn, seat);
                Go(room.Caller, seat);
                Check(!game.CanSleep(seat), "a bar customer could sleep through the ceiling");
                stage = $"Up the inn stair with seat {seat}";
                Go(loft.Turn, seat);
                Go(loft.Apron, seat);
                Go(loft.Landing, seat);
                Go(loft.Bend, seat);
                Go(loft.Aisle, seat);
                Go(loft.View, seat);
                stage = $"To a free bed with seat {seat}";
                Go(berth.Center + loft.Across * (seat == 0 ? .32f : 1.65f), seat);
                Wait(6);
                Check(game.CanSleep(seat) && GuestBed.Beside(Site, game[seat], out var bed) &&
                    bed.Center.Equals(berth.Center), "missed the pallet");
            }

            stage = "Two guests ask for one bed";
            VoyageGame Open(byte[] checkpoint) =>
                new VoyageGame(pair, digest, checkpoint, _ => new SurveyContacts(), shared: true);
            PlaySnapshot ObserveGuest(VoyageGame host, bool free)
            {
                var offers = new PlayOffer[Rules.Crew][];
                var frame = new RoomFrame(host.Tick, host.Player(1).Ack, host.Run, host.Snapshot());
                var view = SnapshotCodec.Read(frame, pair, offers);
                view.Seat = 1;
                view.Offers = offers[1];
                Check(view.Offers.Any(o => o.Kind == OfferKind.Sleep) == free &&
                    (view.Hunt == null ? Prompts.Status(view) : HuntWords.Status(view)) == (free ? "Free inn bed" : "Inn bed in use"),
                    "served the wrong place to a guest");
                return view;
            }

            using var both = Open(game.Checkpoint());
            var before = ObserveGuest(both, true);
            var request = new[] { Input(0, verb: Verb.Sleep), Input(1, verb: Verb.Sleep) };
            both.Step(request);
            var after = ObserveGuest(both, false);
            Check(after.Crew[0].Life == Condition.Asleep && after.Crew[1].Active && after.Clock != 0 &&
                  before.Crew[0].Purse == after.Crew[0].Purse && before.Crew[1].Purse == after.Crew[1].Purse,
                  "shared a pallet, forced dawn or paid an unadvertised fee");
            if (game.Hunt != null) Labyrinth.Checks.Program.GuestSleep(before, after);
            both.Leave(0);
            using var restored = Open(both.Checkpoint());
            var absent = ObserveGuest(restored, false);
            Check(!absent.Crew[0].Online && absent.Crew[0].Life == Condition.Asleep,
                  "lost the absent guest's reservation");
            restored.Join(0);
            var back = ObserveGuest(restored, false);
            Check(GuestBed.Beside(back.Island, back.Crew[0], out var same) && same.Center.Equals(berth.Center),
                  "changed beds on reconnect");
            restored.Leave(1);
            restored.Step(Array.Empty<Command>());
            var wake = restored.Player(0);
            Check(wake.Active && wake.Position.Distance(game[0].Position) < .06f &&
                  MathF.Abs(wake.Y - berth.MatY) < .08f, "lost the upstairs floor at dawn");

            // Change only the first command and preserve the other player,
            // wallet and ship. The second guest gets the same bed instead.
            using var single = Open(game.Checkpoint());
            single.Step(new[] { default, request[1] });
            Check(single.Player(0).Active && single.Player(1).Life == Condition.Asleep &&
                  single.Player(0).Purse == before.Crew[0].Purse &&
                  single.Player(1).Purse == before.Crew[1].Purse && game.Hold.Count == 0,
                  "a sailor claimed a pallet without choosing sleep");
            Console.WriteLine($"Inn {(game.Hunt == null ? "voyage" : "hunt")} {Site.Seed} at {room.Door}, {loft.Berths} guest beds, " +
                $"two trips upstairs, competing sleep offers, disconnect, reload and dawn");
        }
    }
}

using System.Collections.Generic;
using Labyrinth.Contracts;
using Labyrinth.Simulation;
using Labyrinth.Tests.Journey;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // All coordinates remain in the observer. Use the existing walker
        // and carry clearances. Cross each opening separately so the test
        // must wait for the body in the doorway to move in the real room.
        static object ReturnCourse(IIsland island)
        {
            static object At(Point p) => new { x = p.X, z = p.Z };
            var harbor = island.Port.Harbor;
            var w = island.Works;
            var foot = Passages.District(island, .5f, Mechanics.SailorRadius + .35f);
            var loaded = Passages.District(island, .5f, JourneyDriver.LoadedClearance);
            Point axis = (w.Pan - w.Ballast).Unit;
            Point from = w.Pan - axis * (Mechanics.SailorRadius + Mechanics.BallastHalf);
            Point side = (w.Plate - w.Barrel).Unit;
            Point front = JourneyDriver.ChestApproach(island);
            Point lip = w.Chest + front * 1.25f;
            Point withdraw = w.Chest + front * JourneyDriver.WithdrawMetres;
            float half = front.Dot(w.Sluice.Outward) < -.5f ? Chest.Half.Z : Chest.Half.X;
            var road = new List<object>();
            for (int i = island.Road.Count - 2; i >= 0; --i) road.Add(At(island.Road[i]));
            return new
            {
                lockWalk = foot.Around(from, w.Lock.Along(-3), w.Pan, Mechanics.BallastHalf).ConvertAll(At),
                lockExit = At(w.Lock.Along(3)),
                barrelWalk = foot.Around(w.Lock.Along(3), w.Barrel - side * 1.3f, w.Barrel, Passages.BarrelRadius).ConvertAll(At),
                barrel = At(w.Barrel), plate = At(w.Plate),
                place = At(w.Plate - side * 1.4f),
                sluiceWalk = foot.Around(w.Plate - side * 1.4f, w.Sluice.Along(-3), w.Plate, Passages.BarrelRadius).ConvertAll(At),
                sluiceExit = At(w.Sluice.Along(3)), lever = At(w.Latch),
                chestWalk = foot.Route(w.Sluice.Along(3), lip).ConvertAll(At),
                chest = At(w.Chest), reach = At(w.Chest + front * (half + Mechanics.SailorRadius + .04f)),
                withdraw = At(withdraw),
                inner = loaded.Route(withdraw, w.Sluice.Along(3)).ConvertAll(At),
                returnSluice = At(w.Sluice.Along(-3)),
                middle = loaded.Around(w.Sluice.Along(-3), w.Shortcut.Along(3), w.Plate, Passages.BarrelRadius).ConvertAll(At),
                shortcut = At(w.Shortcut.Along(-3)),
                outer = loaded.Around(w.Shortcut.Along(-3), w.Entrance.Along(3), w.Pan, Mechanics.BallastHalf).ConvertAll(At),
                outside = At(w.Entrance.Along(-3)), road, berth = At(harbor.Berth),
                clearance = Rules.FreightRadius + Mechanics.SailorRadius,
                ship = At(harbor.Ship + new Point(.58f, 4)), cradle = At(harbor.Cradle),
                through = harbor.Davits ? new[] { At(harbor.Ship + new Point(-1.79f, Tender.Station)),
                    At(harbor.Ship + new Point(-1.39f, 2.42f)) } : null,
                passage = harbor.Crossing, reward = Outfitter.BankCredit
            };
        }

        static object ReturnObservations(PlaySnapshot view)
        {
            ulong leverTick = 0;
            foreach (var contact in view.Contacts)
                if (contact.Kind == ContactKind.Mechanism && contact.At.Equals(view.Island.Works.Latch))
                    leverTick = contact.Tick;
            var players = new List<object>();
            foreach (var p in view.Crew)
                if (p.Online) players.Add(new { x = p.Position.X, z = p.Position.Z, life = p.Life.ToString(),
                    trophies = p.Trophies, credit = p.Credit });
            var vital = view.Hunt?.Crew[0];
            var hit = vital != null && vital.Health == 0 ? Run.HuntBot.Cause(vital.Felled) : null;
            return new
            {
                players, leverTick, clock = view.Clock, life = view.Crew[0].Life.ToString(),
                health = vital?.Health, fever = vital?.Fever, hit,
                weight = view.BarrelHolder, plate = view.Barrel.At.Distance(view.Island.Works.Plate),
                sluice = view.Sluice >= Mechanics.SluiceTravel - Mechanics.Bevel,
                lid = view.LidTicks == Harbor.Open, held = view.Grip == Grip.Player && view.Holder == 0,
                carrying = view.Grip.ToString(), won = view.Won, cargoX = view.Cargo.At.X, cargoZ = view.Cargo.At.Z
            };
        }
    }
}

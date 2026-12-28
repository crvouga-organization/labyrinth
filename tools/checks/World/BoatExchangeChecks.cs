using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Simulation;
using Labyrinth.World;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        static partial void CheckBoatExchange(SurveyedIsland island)
        {
            Port port = island.Port;
            var stand = TradeStand.Fit(island);
            Require(stand.Exchange == (port.Supplier == Supplier.TradingBoat), "Wrong supplier at the landing");
            if (!stand.Exchange)
            {
                var original = new TradeStand(port);
                Require(stand.Table.Equals(original.Table) && stand.Post(1).Equals(original.Post(1)),
                        "A boat moved the staffed counter");
                return;
            }

            var ground = new Ground(island, false);
            var village = new Village(island);
            Point n = stand.Forward;
            float top = stand.SlotY(island);
            void Check(bool ok, string why) => Require(ok, $"Boat exchange {island.Seed} {why}");
            Check(!ground.Blocked(port.Landing, port.Counter, Mechanics.SailorRadius), "blocked approach");
            if (stand.Present)
            {
                Check(ground.Blocked(stand.Center, stand.Center, .01f) &&
                      ground.Blocked(stand.Post(-1), stand.Post(-1), .01f, top + .4f), "missing support");
                for (int side = -1; side <= 1; side++)
                {
                    Point at = stand.Slot + n * .74f + n.Right * (side * .43f);
                    var buyer = new Sailor { Occupied = true, Online = true, Purse = port.Price,
                        Position = at, Y = ground.Height(at), Yaw = (stand.Slot - at).Yaw };
                    Check(!ground.Blocked(at, at, Mechanics.SailorRadius) && village.CanBuy(buyer),
                          $"inaccessible face {side}");
                    buyer.Yaw += MathF.PI;
                    Check(!village.CanBuy(buyer), "back turned");
                    buyer.Yaw -= MathF.PI;
                    buyer.Y += 2;
                    Check(!village.CanBuy(buyer), "through the roof");
                }
                CheckLockerContact(island, stand);
                // Measure the swept lane independently against the nearest
                // point on the locker, including between road vertices.
                for (int k = 1; k < island.Road.Count; k++)
                {
                    Point a = island.Road[k-1], leg = island.Road[k] - a;
                    if (a.Distance(stand.Center) > leg.Length + 2) continue;
                    int steps = Math.Max(1, (int)MathF.Ceiling(leg.Length * 20));
                    for (int j = 0; j <= steps; j++)
                    {
                        Point d = a + leg * ((float)j / steps) - stand.Center;
                        Point edge = new Point(MathF.Max(0, MathF.Abs(d.X) - stand.Table.Half.X),
                                               MathF.Max(0, MathF.Abs(d.Z) - stand.Table.Half.Z));
                        Check(edge.Length >= Travel.Load - .001f, "narrowed a loaded turn");
                    }
                }
            }

            Chunk Mesh(IIsland chart, TradeStand fit)
            {
                var art = new Workshop(chart);
                int pauses = 0;
                foreach (var part in art.ExchangeSteps(fit))
                {
                    Check(part == null, "partial trading berth escaped before the village was ready");
                    pauses++;
                }
                Check(pauses >= 1, "trading berth did not yield");
                Chunk body = art.Take();
                Check(body.Indices.Length / 3 <= 6000 && body.Group == 0 &&
                      body.Vertices.Any(v => new Point(v.X,v.Z).Distance(fit.Slot) < .09f &&
                          MathF.Abs(v.Y - fit.SlotY(chart)) < .08f), "missing slot or over budget");
                Check(body.Vertices.Any(v =>
                {
                    Point at = new Point(v.X, v.Z);
                    if (at.Distance(port.Seller) >= .34f) return false;
                    float above = v.Y - chart.Sample(at).Y;
                    return above > .055f && above < .09f;
                }), "missing landed packet");
                var harbor = chart.Port.Harbor;
                foreach (var v in body.Vertices)
                {
                    Point p = new Point(v.X, v.Z) - harbor.Landing;
                    Check(p.Z > -port.Harbor.PierLength, "inside launch sweep");
                    if (p.Z < -1)
                        Check(MathF.Abs(p.X) >= Harbor.PierHalfWidth || v.Y < Harbor.Deck, "intruding into gangway");
                }
                Check(body.Vertices.Any(v =>
                {
                    Point d = new Point(v.X, v.Z) - harbor.Landing;
                    return d.Z < -port.Harbor.PierLength + 2 && MathF.Abs(d.X) > Harbor.PierHalfWidth &&
                           v.Y > Harbor.Deck + .5f;
                }), "missing mooring");
                return body;
            }
            var mesh = Mesh(island, stand);

            // Change only the freight route. A crossing covering both
            // shoulders calls for a flush case at the historical address.
            var crossing = new AcrossLanding(island);
            var flat = TradeStand.Fit(crossing);
            Check(flat.Exchange && !flat.Present && flat.Center.Equals(port.Seller) &&
                  flat.SlotY(crossing) < crossing.Sample(flat.Slot).Y + .06f, "obstructed freight lane");
            Mesh(crossing, flat);
            var visitor = new Sailor { Occupied = true, Online = true, Purse = port.Price,
                Position = port.Counter, Y = crossing.Sample(port.Counter).Y, Yaw = (flat.Slot - port.Counter).Yaw };
            var crowded = new Village(crossing);
            var beside = visitor;
            beside.Position = flat.Slot - flat.Forward * .62f;
            beside.Y = crossing.Sample(beside.Position).Y;
            beside.Yaw = flat.Forward.Yaw;
            Check(!flat.AtCounter(port, beside) && crowded.CanBuy(beside), "walkable hatch out of reach");
            Check(crowded.TryBuy(0, ref visitor) && crowded.Stock == port.Stock - 1 &&
                  crowded.Events[0].Position.Equals(flat.Slot), "unusable flush case");
            Console.WriteLine($"Exchange {island.Seed} slot {stand.Slot} at {top:F2} m, " +
                $"{(stand.Present ? "raised" : "flush")}, {mesh.Indices.Length/3} triangles");
        }

        static void CheckLockerContact(IIsland site, TradeStand stand)
        {
            var frame = new MotionFrame();
            frame.Boat = frame.BoatTo = site.Port.Harbor.Berth;
            for (int i = 0; i < (int)DoorId.Count; ++i)
                frame.Guides[i] = Mechanics.Drive((DoorId)i, site.Works, default, false, false, false);
            using var contacts = new Journey.SurveyContacts();
            var report = new ContactReport();
            void Sailor(Point start, Point speed = default)
            {
                var body = new Body(start, site.Sample(start).Y, support: Support.Ground);
                frame.Bodies[0] = new BodyDrive(body, Mechanics.SailorKg, Mechanics.SailorRadius,
                    Mechanics.SailorHeight, speed, 0);
            }

            Point Drive(Point start, Point end)
            {
                Sailor(start, (end - start) * Rules.Hz);
                report.Begin();
                contacts.Solve(frame, report);
                return report.Read(BodyId.Seat0, frame.Bodies[0]).Position;
            }

            Point edge = stand.Center + stand.Forward * .86f;
            float hand = stand.Level(site) + .6f;
            int cargo = (int)BodyId.Tideglass;
            Sailor(edge);
            foreach (float height in new[] { .61f, 0f })
            {
                var load = new Body(stand.Center, site.Sample(stand.Center).Y + height);
                frame.Bodies[cargo] = new BodyDrive(load, Harbor.CargoKg, Harbor.CargoRadius,
                    Harbor.CargoHalfHeight * 2, default, 0);
                for (int i = 0; i < 2; ++i)
                {
                    contacts.Bind(site, frame);
                    Drive(edge, edge);
                    Require(contacts.Clear(edge, hand, stand.Center, hand),
                            $"Blocked a saved grip or loose load on {site.Seed}");
                }
            }
            frame.Bodies[cargo] = default;
            Sailor(stand.Center);
            contacts.Bind(site, frame);

            // A sailor can reload at the former bare shoulder and walk out.
            // The same steps from outside must stop against the chest.
            Point at = stand.Center, step = stand.Forward * .08f;
            for (int j = 0; j < 8; ++j) at = Drive(at, at + step);
            Require(at.Distance(stand.Center) > .63f && Drive(at, at - step).Equals(at),
                    $"Trapped a returning sailor or walked through the chest on {site.Seed}");
            Require(!contacts.Clear(at, hand, stand.Center, hand) &&
                    contacts.Clear(at, site.Sample(at).Y + 1.5f, stand.Slot, stand.SlotY(site)),
                    $"Hand or eye passed through the wrong side of the chest on {site.Seed}");
        }

        sealed class AcrossLanding : IIsland
        {
            readonly IIsland site;
            public AcrossLanding(IIsland island)
            {
                site = island;
                var p = site.Port.Seller;
                Road = new[] { p + new Point(-4,-1), p + new Point(4,-1),
                               p + new Point(4,1), p + new Point(-4,1) };
            }
            public ulong Seed => site.Seed;
            public Geography Frame => site.Frame;
            public Port Port => site.Port;
            public Works Works => site.Works;
            public Farm Farm => site.Farm;
            public Climate Climate => site.Climate;
            public IReadOnlyList<Plot> Plots => site.Plots;
            public IReadOnlyList<Block> Walls => site.Walls;
            public IReadOnlyList<Stem> Trees => site.Trees;
            public IReadOnlyList<Point> Road { get; }
            public Surface Sample(Point p) => site.Sample(p);
        }
    }
}

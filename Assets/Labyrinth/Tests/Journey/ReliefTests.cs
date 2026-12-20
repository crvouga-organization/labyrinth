using System.Collections.Generic;
using System.Threading;
using Labyrinth.Contracts;
using Labyrinth.Session;
using Labyrinth.Simulation;
using Labyrinth.World;
using NUnit.Framework;

namespace Labyrinth.Tests.Journey
{
    public sealed class ReliefTests
    {
        // Bind the real terrain at an outlying feature without adding any
        // test controls to the streaming or physics code. Only the origin
        // of the hunter's 25 m active window is moved in this fixture.
        sealed class Window : ISettlement, IIslandRelief, IStonework, ILayeredIsland
        {
            readonly ISettlement source;
            public Works Works { get; }
            public Window(ISettlement source, Point center)
            {
                this.source = source;
                var w = source.Works;
                Works = new Works(w.Entrance, w.Lock, w.Shortcut, w.Pan, w.Ballast, w.Sluice,
                    w.Plate, w.Barrel, w.Fruit, w.Pen, center, w.Latch, w.Chest);
            }
            public ulong Seed => source.Seed;
            public Port Port => source.Port;
            public Geography Frame => source.Frame;
            public Farm Farm => source.Farm;
            public Climate Climate => source.Climate;
            public IReadOnlyList<Block> Walls => source.Walls;
            public IReadOnlyList<Block> FinishedWalls => source.FittedWalls();
            public IReadOnlyList<Stem> Trees => source.Trees;
            public IReadOnlyList<Plot> Plots => source.Plots;
            public IReadOnlyList<Point> Road => source.Road;
            public Surface Sample(Point point) => source.Sample(point);
            public IslandRelief Relief => IslandRelief.For(source);
            public IslandAtlas Atlas => ((ILayeredIsland)source).Atlas;
            public IReadOnlyList<Residence> Homes => source.Homes;
            public int Attendant => source.Attendant;
            public MillDrive Drive => source.Drive;
            public IReadOnlyList<Point> ToCounter => source.ToCounter;
            public Point FarmTrailhead => source.FarmTrailhead;
            public IReadOnlyList<Point> Grazing => source.Grazing;
        }

        [Test]
        public void RoofAndFloorEncloseThePassageButLeaveTheLipOpen()
        {
            var chart = Surveyor.Create(13, null, CancellationToken.None);
            int seen = 0;
            foreach (ISettlement island in new[] { chart.First, chart.Second })
            {
                IIsland other = island.Seed == chart.First.Seed ? chart.Second : chart.First;
                foreach (var c in IslandRelief.For(island).Caves)
                {
                    var window = new Window(island, c.Mouth);
                    using var contacts = new UnityContacts();
                    using var game = new Expedition(window, other, contacts, new VillageLife());
                    Point at = c.Rear - c.Inward * .54f;
                    float roof = c.Roof(at);
                    Assert.Greater(island.Sample(at).Y, roof + .1f);
                    foreach (float h in new[] { .34f, 1.1f, Mechanics.SailorHeight - .29f })
                    {
                        Assert.True(contacts.Clear(c.Mouth, c.Floor + h, at, c.Floor + h, Mechanics.SailorRadius),
                            $"Blocked at {c.Mouth}, {h} m above the lip on {island.Seed}");
                    }
                    float y = c.Floor + 1;
                    Assert.False(contacts.Clear(at, y, at, c.Floor - .08f), "No floor");
                    Assert.False(contacts.Clear(at, y, at, roof + .08f), "No ceiling");
                    Assert.False(contacts.Clear(at, y, c.Rear + c.Inward * .1f, y), "No back wall");
                    Assert.True(contacts.Clear(at, c.Floor + .04f, at, roof - .04f), "Intrusion");
                    seen++;
                }
                var counter = new TradeStand(island.Port);
                if (!counter.Present) continue;
                using var market = new UnityContacts();
                using var visit = new Expedition(new Window(island, counter.Center), other, market, new VillageLife());
                var port = island.Port;
                Assert.True(market.Clear(port.Counter, island.Sample(port.Counter).Y + 1.55f,
                    port.Seller, island.Sample(port.Seller).Y + 1.55f, .12f), "Counter blocks the buyer's view");
                Point board = counter.Table.Center;
                float top = island.Sample(board).Y + counter.Table.Top;
                Assert.False(market.Clear(board, top + .1f, board, top - .1f), "Missing tabletop");
                for (int side = -1; side <= 1; side += 2)
                {
                    Point post = counter.Post(side);
                    Assert.False(market.Clear(post - counter.Forward * .4f, top,
                        post + counter.Forward * .4f, top), "Missing rear support");
                }
            }
            Assert.Greater(seen, 0, "These two charts no longer exercise a limestone roof");
            TestContext.WriteLine($"Tested {seen} cavern lips with the active physics tiles");
        }
    }
}

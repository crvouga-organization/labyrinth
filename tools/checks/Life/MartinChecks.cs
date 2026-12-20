using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using Labyrinth.Life;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        sealed class MartinSite : IIsland, ILayeredIsland
        {
            readonly IIsland site;
            public ulong Seed => site.Seed;
            public Geography Frame => site.Frame;
            public Port Port => site.Port;
            public IReadOnlyList<Plot> Plots => site.Plots;
            public IReadOnlyList<Block> Walls => site.Walls;
            public IReadOnlyList<Stem> Trees => site.Trees;
            public IReadOnlyList<Point> Road => site.Road;
            public Works Works => site.Works;
            public Farm Farm => site.Farm;
            public Climate Climate => site.Climate;
            public Surface Sample(Point p) => site.Sample(p);
            public IslandAtlas Atlas { get; }

            public MartinSite(IIsland site, byte cultivation, byte delivered)
            {
                this.site = site;
                var town = new TownCell[SurveyGrid.Count];
                var rows = new SiteRecord { Kind = Feature.Field, Why = Cause.Soil,
                    At = Frame.ToGeographic(Farm.Crop), Radius = 8 };
                town[rows.Cell].Cultivation = cultivation;
                var records = new[] { rows,
                    new SiteRecord { Kind = Feature.Workshop, Why = Cause.Shelter, At = Frame.ToGeographic(Farm.Shelter) },
                    new SiteRecord { Kind = Feature.Mill, Why = Cause.Power, At = Frame.ToGeographic(Port.Wheel) },
                    new SiteRecord { Kind = Feature.Stock, Why = Cause.Trade, At = Frame.ToGeographic(Port.Seller),
                                     Subtype = delivered } };
                Atlas = new IslandAtlas(new LayerMap<LandCell>(new LandCell[SurveyGrid.Count]), null, null,
                    new LayerMap<AncientCell>(new AncientCell[SurveyGrid.Count]), null, null, null,
                    new LayerMap<TownCell>(town, records));
            }
        }

        static void CheckMartinGrounds(IIsland site)
        {
            var map = new MartinSite(site, 255, 3);
            var live = new Village(map);
            var untilled = new Village(new MartinSite(site, 0, 3));
            var unmilled = new Village(new MartinSite(site, 255, 0));
            var archived = new Village(site);
            Require(live.Birds.Length == 6 && untilled.Birds.Length == 0 && unmilled.Birds.Length == 4 &&
                    archived.Birds.Length == 7 && live.Save().Length == archived.Save().Length &&
                    untilled.Save().Length == live.Save().Length, "grain or trade did not govern occupied martin roosts");
            for (int i = 0; i < unmilled.Birds.Length; ++i)
            {
                Point a = live.Birds[i].Position;
                Require(a.Equals(unmilled.Birds[i].Position) && a.Distance(site.Farm.Shelter) < 11.1f,
                        "merchant stock moved a field roost");
            }
            var stand = new TradeStand(site.Port);
            var post = new[] { LifeWitness(site, live.Birds[0].Position + new Point(.94f, 0)) };
            // Place the witness without moving the birds first. A person
            // can join inside the clearance of a neighbouring ground bird.
            // That bird must increase the gap immediately, not pop away.
            var gaps = new float[live.Birds.Length];
            for (int j = 0; j < gaps.Length; ++j)
                gaps[j] = live.Birds[j].Position.Distance(post[0].Position);
            Point behind = stand.Center - stand.Forward * 3;
            Point ahead = stand.Center + stand.Forward * 3;
            Point side = stand.Forward.Right * (TradeStand.HalfWidth + .2f);
            Require(stand.Crosses(behind, ahead, .2f) && stand.Crosses(behind + side, ahead + side, .29f) &&
                    !stand.Crosses(behind + side, ahead + side, .15f), "stand swept wing clearance");
            var fork = Village.Restore(map, live.Save());
            int takeOff = 0, flying = 0;
            float nearest = float.MaxValue;
            for (int tick = 1; tick <= 2400; ++tick)
            {
                int clock = tick + Rules.Dusk / 2;
                live.Step((ulong)tick, clock, post);
                fork.Step((ulong)tick, clock, post);
                if (tick == 600) fork = Village.Restore(map, live.Save());
                for (int j = 0; j < live.Birds.Length; ++j)
                {
                    var b = live.Birds[j];
                    if (!b.Airborne) continue;
                    if (tick == 1 && j == 0) ++takeOff;
                    ++flying;
                    float gap = b.Position.Distance(post[0].Position);
                    if (gaps[j] < .64f && tick <= 8)
                        Require(gap > gaps[j] && gap - gaps[j] < .17f, "a martin failed to flee an initial overlap");
                    else if (b.Y < post[0].Y + 2.22f && b.Y > post[0].Y - .3f)
                        nearest = MathF.Min(nearest, gap);
                    gaps[j] = gap;
                    foreach (var person in live.Residents)
                    {
                        if (b.Y > person.Y + person.Identity.Height + .30f || b.Y < person.Y - .3f) continue;
                        nearest = MathF.Min(nearest, b.Position.Distance(person.Position));
                    }
                    Point d = b.Position - stand.Center;
                    Require(MathF.Abs(d.Dot(stand.Forward.Right)) > TradeStand.HalfWidth + .28f ||
                            MathF.Abs(d.Dot(stand.Forward)) > TradeStand.HalfDepth + .28f ||
                            b.Y > site.Sample(stand.Center).Y + TradeStand.Ridge + .28f,
                            "a martin crossed the occupied tent");
                }
            }
            Console.WriteLine($"Martin slots {archived.Birds.Length} legacy, {live.Birds.Length} supplied, " +
                              $"{unmilled.Birds.Length} untraded, {untilled.Birds.Length} untilled, {takeOff} alarm, " +
                              $"{flying} airborne observations, closest person {nearest:F3} m");
            Require(takeOff > 0 && flying > 100 && nearest > .48f &&
                    live.Save().AsSpan().SequenceEqual(fork.Save()), "martin contact or checkpoint replay");
        }
    }
}

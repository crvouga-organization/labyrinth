using System;
using System.Collections.Generic;
using System.Text.Json;
using Labyrinth.Contracts;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Reconstruct only the facts the reference measured. Streets, relief,
        // ridge, stream, buildings, crops' soil and mill race are synthetic.
        // No fixture data or route from this assembly enters production.
        sealed class FieldIsland : IIsland
        {
            public ulong Seed { get; }
            public Geography Frame { get; } = new Geography(default, new Point(0, 1));
            public Port Port { get; }
            public IReadOnlyList<Plot> Plots { get; }
            public IReadOnlyList<Block> Walls { get; }
            public IReadOnlyList<Stem> Trees { get; }
            public IReadOnlyList<Point> Road { get; }
            public Works Works => default;
            public Farm Farm { get; }
            public Climate Climate { get; }
            public int Samples { get; private set; }
            readonly float flow;
            readonly Func<Point, bool> channel;
            readonly Point? terrace;

            public static Point Read(JsonElement p) => new Point(p.GetProperty("x").GetSingle(), p.GetProperty("z").GetSingle());

            public FieldIsland(JsonElement reference, Supplier supplier = Supplier.Shop, bool deserted = false,
                               float flow = 0.65f, float rain = 142, ulong? seed = null, Trade? firstTrade = null,
                               Point[] road = null, Func<Point, bool> channel = null, Point? terrace = null)
            {
                this.flow = flow;
                this.channel = channel;
                this.terrace = terrace;
                Seed = seed ?? Rules.ParseSeed(reference.GetProperty("seed").GetString());
                var rows = reference.GetProperty("rows_m");
                Point pasture = Read(reference.GetProperty("pasture_m"));
                Point shelter = Read(reference.GetProperty("shelter_m"));
                Point drink = Read(reference.GetProperty("drink_m"));
                Farm = new Farm(reference.GetProperty("farmer").GetInt32(), Read(rows[0]) - new Point(0, 7),
                    Read(rows[0]), Read(rows[1]), Read(rows[2]), pasture, shelter, drink,
                    drink - new Point(0.75f, 0), (pasture - shelter).Unit);

                // Infer a constant daylight fraction from the captured dawn.
                int cycle = reference.GetProperty("ordinary").GetProperty("next_dawn_tick").GetInt32();
                float daylight = 24f * (Rules.Dusk / 2) / (cycle - Rules.Dusk / 2);
                Climate = new Climate(rain, 0.62f, daylight, 0.76f, 18);
                var landing = new Point(74, -420);
                var bridge = new Point(62, -379);
                Point counter = supplier == Supplier.TradingBoat ? landing - new Point(0, 6) : new Point(75, -376);
                Port = new Port(new Point(70, -377), landing, new Point(94, -416), new Point(62, -386),
                    new Point(70, -384), new Point(72, -377), new Point(69, -344),
                    new Block(bridge, new Point(3, 2.2f), Level(bridge) + 0.06f),
                    counter, counter + new Point(1.65f, 0), supplier, 2, 4, deserted);
                Trade[] uses = { Trade.Garden, Trade.Fish, Trade.Mill, Trade.Inn, Trade.Garden, Trade.Market,
                                 Trade.Fish, Trade.Inn, Trade.Market, Trade.Fish, Trade.Grain, Trade.Garden };
                if (firstTrade.HasValue) uses[0] = firstTrade.Value;
                var plots = new Plot[uses.Length];
                var walls = new List<Block>();
                for (int i = 0; i < plots.Length; i++)
                {
                    Point c = new Point(i < 6 ? 52 : 87, -399 + (i % 6) * 8.4f);
                    Block house = new Block(c, new Point(2.45f, 2.6f), Level(c) + 3.7f);
                    plots[i] = new Plot(house, c + new Point(i < 6 ? 2.45f : -2.45f, 0), uses[i]);
                    walls.Add(house);
                }
                // A long spur separates the drills from the grazing side.
                // The lane must bend around its northern nose to reach pasture.
                walls.Add(new Block(new Point(38, -312), new Point(10.1f, 18.8f), 22));
                walls.Add(new Block(new Point(76, -365), new Point(2, 4.6f), 6));
                walls.Add(new Block(new Point(14, -282), new Point(1.8f, 2.8f), 16));
                Plots = plots;
                Walls = walls.ToArray();
                Trees = new[] { new Stem(new Point(68, -369), 11, 70), new Stem(new Point(74, -395), 7, 71),
                                new Stem(new Point(36, -286), 8, 72) };
                Road = road ?? new[] { landing, Port.Center, Port.Exit, Farm.Gate, Farm.Near };
            }

            // Match the measured landing grade and the first inland opening
            // (13.45 m at z = -166.02 m). Relief between them is an estimate.
            static float Level(Point p) => Harbor.Deck + (p.Z + 420) * 0.0744f +
                MathF.Sin(p.X * 0.28f) * MathF.Sin((p.Z + 420) * 0.085f) * 0.26f;

            public Surface Sample(Point p)
            {
                Samples++;
                float y = Level(p);
                if (terrace is Point centre) y += 1.4f * MathF.Max(0, 1 - centre.Distance(p));
                bool stream = MathF.Abs(p.X - 62) < 1.62f && p.Z > -412 && p.Z < -346;
                bool pool = p.Distance(Farm.Drink - new Point(3.5f, 0)) < 3.1f;
                float water = stream || pool ? y - 0.08f : Harbor.Sea;
                if (stream || pool) y -= stream ? 0.53f : 0.29f;
                float wear = MathF.Abs(p.X - 70) < 1.6f || MathF.Abs(p.Z + 379) < 2 ? 0.83f : 0.12f;
                if (channel != null && channel(p)) water = y + 0.45f;
                return new Surface(y, water, 0.63f, 0.84f, 0, 0.34f, wear,
                                   stream ? new Point(0, -flow) : default);
            }
        }
    }
}

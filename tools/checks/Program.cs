using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Labyrinth.Contracts;
using Labyrinth.Simulation;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        public static void Require(bool ok, string what)
        {
            if (!ok) throw new InvalidDataException(what);
        }

        public static void Reject(Action operation, string what)
        {
            try { operation(); }
            catch (Exception e) when (e is ArgumentException || e is FormatException ||
                                      e is InvalidDataException || e is EndOfStreamException) { return; }
            throw new InvalidDataException("Accepted " + what);
        }

        internal static Command ReadCommand(JsonElement c)
        {
            var p = c.GetProperty("walk");
            return new Command(c.GetProperty("seq").GetUInt64(),
                new Point(p.GetProperty("x").GetSingle(), p.GetProperty("z").GetSingle()),
                c.GetProperty("yaw").GetSingle(), c.GetProperty("pitch").GetSingle(),
                Enum.Parse<Verb>(c.GetProperty("action").GetString()), c.GetProperty("slot").GetByte(),
                c.GetProperty("loud").GetByte());
        }

        static void CheckContracts()
        {
            CheckJourneyShards();
            CheckClearance();
            foreach (var seed in new ulong[] { 0UL, 1, 7, 32, 33, 16660471779588583038UL, ulong.MaxValue })
                Require(Rules.ParseSeed(seed.ToString()) == seed, "seed identity");
            Require(Rules.Successor(ulong.MaxValue) == 0, "seed wrap");
            foreach (string invalid in new[] { "", "1.5", "-1", "+5", " 5", "2e1", "1\0", "18446744073709551616" })
                Reject(() => Rules.ParseSeed(invalid), "seed " + invalid);
            var frame = new Geography(new Point(20, 40), new Point(-0.6f, 0.8f));
            var p = new Point(13.5f, 150);
            Require(frame.ToGeographic(frame.ToWorld(p)).Distance(p) < 0.0001f, "geographic frame");
            Require(Point.Forward(MathF.PI / 2).Distance(new Point(1, 0)) < 0.00001f, "yaw sign");
            Require(MathF.Abs(Command.WorldWalk(1, 1, 0).Length - 1) < 0.00001f, "diagonal movement");
            Require(new Command(1, new Point(0, Walking.Sprint), 0).Valid, "run pace");
            Require(!new Command(1, new Point(0, Walking.Sprint + 0.2f), 0).Valid &&
                    !new Command(1, default, float.NaN).Valid &&
                    !new Command(1, default, 0, 1.56f).Valid &&
                    !new Command(1, default, 0, slot: 4).Valid &&
                    !new Command(1, default, 0, action: Verb.Lamp + 1).Valid, "invalid input");
            Require(Outfitter.Earn(8, Outfitter.BankCredit) == Rules.MaxCredit &&
                    Outfitter.Earn(0, Outfitter.JobCredit) == 2, "equipment credit bounds");
            for (byte price = 1; price <= 5; price++)
            {
                int spear = Outfitter.Price(Outfitter.SpearSlot, price);
                int wraps = Outfitter.Price(Outfitter.WrapsSlot, price);
                Require(wraps > 0 && spear > wraps && spear <= 5, "local equipment prices");
            }
            var harbor = new Harbor(new Point(74, -420));
            for (int i = 0; i < Rules.Crew; i++)
                Require(harbor.OnShip(harbor.Seat(i)) && !harbor.OnBoat(harbor.Seat(i), 0), "ship start");
            Require(harbor.Boat(Harbor.Journey).Equals(harbor.Berth), "berth");
            for (int i = 1; i < Harbor.Journey; i++)
                Require(harbor.Boat(i).Equals(harbor.Boat(2 * Harbor.Journey - i)), "launch retrace");
            Console.WriteLine("Contracts v1 passed: decimal seeds, frame, input bounds and hull stations");
        }

        // The measurements travel with this executable, independent of the caller's working directory.
        static Stream OpenFixture(string name) =>
            typeof(Program).Assembly.GetManifestResourceStream("Fixtures/" + name)
            ?? throw new InvalidDataException("Missing fixture " + name);

        static JsonDocument ReadFixture(string name)
        {
            using var stream = OpenFixture(name);
            return JsonDocument.Parse(stream);
        }

        static void AdmissionChecks()
        {
            using var document = ReadFixture("admission-v1.json");
            var fixture = document.RootElement;
            Require(fixture.GetProperty("schema").GetInt32() == 1 && fixture.GetProperty("steps").GetArrayLength() == 5 &&
                    fixture.GetProperty("hz").GetInt32() == Rules.Hz && fixture.GetProperty("seed").GetString() == "7",
                    "wrong fixture");
            var crew = new Crew(new Harbor(new Point(74, -420)));
            crew.Join(0);
            void Check(JsonElement expected)
            {
                var p = crew[0];
                Require(p.Ack == expected.GetProperty("ack").GetUInt64() &&
                        p.Yaw == expected.GetProperty("yaw").GetSingle() &&
                        p.Pitch == expected.GetProperty("pitch").GetSingle() &&
                        p.Selected == expected.GetProperty("slot").GetByte() &&
                        p.Voice == expected.GetProperty("voice").GetByte() &&
                        crew.Tick == expected.GetProperty("tick").GetUInt64() &&
                        crew.Clock == expected.GetProperty("clock").GetInt32() &&
                        p.Position.Distance(new Point(expected.GetProperty("x").GetSingle(),
                                                     expected.GetProperty("z").GetSingle())) < 0.001f &&
                        MathF.Abs(p.Y - expected.GetProperty("y").GetSingle()) < 0.025f,
                        $"admission mismatch at tick {crew.Tick}");
            }
            Check(fixture.GetProperty("initial"));
            foreach (var step in fixture.GetProperty("steps").EnumerateArray())
            {
                var command = ReadCommand(step.GetProperty("input"));
                bool fresh = command.Sequence > crew[0].Ack;
                Require(crew.Observe(new[] { command }), "empty crew");
                Require((crew.Intent(0).Sequence != 0) == fresh, "stale action replay");
                crew.Sail(false, 12);
                crew.Contact(0, crew[0].Position, Harbor.Deck, default);
                Check(step.GetProperty("expected"));
            }
            crew.Leave(0);
            Require(!crew.Observe(Array.Empty<Command>()) && crew.Tick == fixture.GetProperty("empty_room_tick").GetUInt64(),
                    "empty session advanced");
            Console.WriteLine($"Reference admission passed: {crew.Tick} ticks, 1 mm planar and 25 mm vertical " +
                              "tolerance on a level deck. No Unity physics in this check.");
        }

        static readonly Dictionary<string, Action<string[]>> Commands = new Dictionary<string, Action<string[]>>
        {
            ["contracts"] = _ => { CheckContracts(); AdmissionChecks(); CheckVertexLists(); },
            ["world"] = WorldChecks,
            ["water"] = WaterChecks,
            ["life"] = LifeChecks,
            ["presentation"] = PresentationChecks,
            ["controls"] = ControlChecks,
            ["room"] = RoomChecks,
            ["bridge"] = BridgeChecks,
            ["browser-frames"] = BrowserFrames,
            ["foundations"] = FoundationChecks,
            ["voyage"] = VoyageChecks,
            ["journey"] = JourneyChecks,
            ["cover"] = CoverChecks,
            ["weather"] = WeatherSurvey,
            ["props"] = PropChecks,
            ["scans"] = ScanChecks,
            ["surfaces"] = SurfaceChecks,
            ["animals"] = AnimalChecks,
            ["hunt"] = HuntChecks,
            ["island"] = IslandChecks,
            ["run"] = RunChecks,
            ["puzzles"] = PuzzleChecks,
            ["foes"] = FoeChecks,
            ["maze"] = MazeChecks,
            ["ingredients"] = IngredientChecks,
            ["scene"] = SceneCensus
        };

        public static int Main(string[] args)
        {
            if (args.Length == 0 || !Commands.TryGetValue(args[0], out var action))
            {
                Console.Error.WriteLine("Expected " + string.Join(", ", Commands.Keys));
                return 2;
            }
            // Bodies are grown where nobody brought the content.
            Rendering.FoesForms.Afresh();
            try { action(args); return 0; }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
    }
}

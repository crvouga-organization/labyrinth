using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Labyrinth.Contracts;
using Labyrinth.Session;
using Labyrinth.Simulation;
using Labyrinth.Tests.Journey;
using Labyrinth.World;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks.Journey
{
    // The two-sailor trial supplies the expedition's ordinary steering only.
    // Its disconnects, retries, comparison branches and reloads cannot command
    // this authority. All four seats stay connected from deck to deck.
    internal sealed class FourSeatJourney : IDisposable
    {
        readonly Chart chart;
        readonly byte[] hash;
        readonly Expedition game;
        readonly Command[] commands = new Command[Rules.Crew];
        readonly ulong[] admitted = new ulong[2];
        int steps, banks;
        ulong bankTick;

        FourSeatJourney(byte[] bytes, ulong seed)
        {
            chart = Surveyor.Read(bytes, seed);
            hash = SHA256.HashData(bytes);
            game = JourneyReplay.Open(chart, hash);
            for (int seat = 0; seat < Rules.Crew; ++seat) game.Join(seat);
        }

        public void Dispose() => game.Dispose();

        // Clear the gangway on opposite sides, watch the launch and turn
        // towards the cradle when the carrier steps back aboard.
        Command DeckWatch(int seat)
        {
            Sailor p = game[seat];
            Harbor ship = game.Harbor;
            float z = ship.Seat(seat).Z - ship.Ship.Z;
            float side = seat == 2 ? -1 : 1;
            Point station = ship.Ship + new Point(side * (Harbor.Beam(z) - 0.9f), z);
            Point delta = station - p.Position;
            Point walk = delta.Length < 0.04f ? default : delta.Unit * MathF.Min(0.65f, delta.Length * 6);
            Point look = game.Found && ship.OnShip(game[0].Position) ? ship.Cradle : ship.Boat(game.Phase);
            float turn = (look - p.Position).Yaw - p.Yaw;
            float limit = 4.2f * Rules.Seconds;
            float yaw = p.Yaw + Rules.Clamp(MathF.Atan2(MathF.Sin(turn), MathF.Cos(turn)), -limit, limit);
            return new Command(p.Ack + 1, walk, yaw, -0.08f);
        }

        void Steer(ReadOnlySpan<Command> source, Expedition route)
        {
            for (int i = 0; i < admitted.Length; ++i)
            {
                Command c = source[i];
                Sailor p = game[i];
                // A repeated stale button in the recovery test must never
                // become a fresh use or departure in the review.
                if (c.Sequence > admitted[i])
                {
                    Require(route[i].Online && route[i].Ack == c.Sequence, "Unadmitted steering command");
                    admitted[i] = c.Sequence;
                    commands[i] = new Command(p.Ack + 1, c.Walk, c.Yaw, c.Pitch, c.Action, c.Slot, c.Loud);
                }
                else commands[i] = new Command(p.Ack + 1, default, p.Yaw, p.Pitch, Verb.None, p.Selected);
            }
            for (int i = admitted.Length; i < Rules.Crew; ++i) commands[i] = DeckWatch(i);
        }

        void Advance(Command[] inputs)
        {
            Require(steps < Rules.Hz * 3600, "Review exceeds the one-hour input limit");
            ulong sequence = (ulong)steps + 1;
            for (int i = 0; i < Rules.Crew; ++i)
                Require(game[i].Active && inputs[i].Valid && inputs[i].Sequence == sequence,
                    "Missing or stale four-seat input");
            bool won = game.Won;
            Require(game.Step(inputs) && !game.Wipe && game.Run <= 1, "Four-seat voyage stopped");
            steps++;
            int grants = 0, secured = 0;
            foreach (var e in game.Events)
            {
                if (e.Kind == VoyageEventKind.Banked) secured++;
                if (e.Kind != VoyageEventKind.Paid) continue;
                Require((uint)e.Seat < Rules.Crew && (grants & (1 << e.Seat)) == 0, "Duplicate four-seat grant");
                grants |= 1 << e.Seat;
            }
            bool bank = !won && game.Won;
            const int all = (1 << Rules.Crew) - 1;
            Require(secured == (bank ? 1 : 0) && grants == (bank ? all : 0) &&
                game.PaidMask == (game.Won ? all : 0), "Missing or repeated award");
            if (bank)
            {
                Require(game.Caught && game.Latched && game[BodyId.Tideglass].On(Support.Cradle) &&
                    game.Phase == 0 && banks == game.Run, "Four-seat award outside the cradle");
                bankTick = game.Tick;
                banks++;
            }
            for (int i = 0; i < Rules.Crew; ++i)
            {
                Sailor p = game[i];
                Require(p.Active && p.Ack == sequence && p.Trophies == banks, "Crew, input or payment lost");
                if (i >= 2)
                    Require(game.Harbor.OnShip(p.Position) && (!bank ||
                        (game.Seat(i).Body.On(Support.Ship) && p.Position.Distance(game.Harbor.Seat(i)) > 1)),
                        "Deck watch did not reach its station");
            }
        }

        byte[] Saved(int voyages)
        {
            Require(game.Won && banks == voyages && game.Tick >= bankTick + 6 * Rules.Hz &&
                game.Hold.Count == voyages && game.Hold.Visible == voyages &&
                game.Hold[0] == chart.First.Seed && (voyages == 1 || game.Hold[1] == chart.Second.Seed),
                "Missing voyage, trophy display or quiet tail");
            byte[] checkpoint = game.Checkpoint();
            using var reopened = JourneyReplay.Open(chart, hash, checkpoint);
            Require(checkpoint.AsSpan().SequenceEqual(reopened.Checkpoint()), "Four-seat restore changed the checkpoint");
            for (int i = 0; i < Rules.Crew; ++i)
                Require(reopened[i].Active && reopened[i].Ack == (ulong)steps && reopened[i].Trophies == voyages,
                    "Restored account lost its seat, sequence or trophies");
            return checkpoint;
        }

        static void Replay(byte[] bytes, ulong seed, string path, int length, int voyages, byte[] expected)
        {
            using var fresh = new FourSeatJourney(bytes, seed);
            JourneyReplay.ReadActions(path, seed, Rules.Crew, length, fresh.Advance);
            Require(fresh.Saved(voyages).AsSpan().SequenceEqual(expected), "CSV changed the four-seat checkpoint");
            Console.WriteLine($"Replayed {length} steps, {Rules.Crew * length} admitted commands, " +
                $"banked at tick {fresh.bankTick}, {fresh.game.Tick - fresh.bankTick} ticks after banking. " +
                $"Each sailor has {voyages} {(voyages == 1 ? "trophy" : "trophies")}. " +
                $"Restored checkpoint SHA-256 {Convert.ToHexStringLower(SHA256.HashData(expected))}");
        }

        internal static void Run(Chart chart, bool overnight, bool replay, bool room)
        {
            byte[] bytes = chart.Encode();
            ulong seed = chart.First.Seed;
            using var crew = new FourSeatJourney(bytes, seed);
            string prefix = $".local/review/journey-{seed}-crew4";
            string review = prefix + "-v1.csv", pair = prefix + "-pair-v1.csv";
            Directory.CreateDirectory(".local/review");
            string pending = "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                int firstSteps = 0;
                byte[] first = null;
                using (var single = new StreamWriter(review + pending, false, new UTF8Encoding(false)))
                using (var both = new StreamWriter(pair + pending, false, new UTF8Encoding(false)))
                {
                    // VoyageReview observes one seed. Its file must end after
                    // banking, before the separate two-voyage transfer command.
                    string header = $"Labyrinth,1,{seed},{Rules.Crew}\ntick,seat,x,z,yaw,pitch,verb,slot,loud";
                    single.WriteLine(header);
                    both.WriteLine(header);
                    void Record(JourneyOperation op, int seat, ReadOnlySpan<Command> source, Expedition route,
                                VillageLife life, string stage)
                    {
                        if (op != JourneyOperation.Step) return;
                        crew.Steer(source, route);
                        if (crew.commands[0].Action == Verb.New)
                        {
                            Require(first == null, "Repeated transfer");
                            first = crew.Saved(1);
                            firstSteps = crew.steps;
                        }
                        crew.Advance(crew.commands);
                        Require(route.Run == crew.game.Run && route.Tick == crew.game.Tick && route.Won == crew.game.Won,
                            $"Four-seat voyage diverged during {stage} at step {crew.steps}");
                        for (int i = 0; i < crew.commands.Length; ++i)
                        {
                            Command c = crew.commands[i];
                            string row = FormattableString.Invariant(
                                $"{crew.steps - 1},{i},{c.Walk.X:R},{c.Walk.Z:R},{c.Yaw:R},{c.Pitch:R},{c.Action},{c.Slot},{c.Loud}");
                            if (first == null) single.WriteLine(row);
                            both.WriteLine(row);
                        }
                    }
                    JourneyDriver.Run(chart, _ => new SurveyContacts(), Record, overnight);
                }
                byte[] final = crew.Saved(2);
                Require(first != null, "Missing transfer");
                if (replay)
                {
                    Replay(bytes, seed, review + pending, firstSteps, 1, first);
                    Replay(bytes, seed, pair + pending, crew.steps, 2, final);
                    if (room) BridgeSuite.FourSeatRoom(bytes, seed, pair + pending, firstSteps, crew.steps, first, final);
                }
                File.Move(pair + pending, pair, true);
                File.Move(review + pending, review, true);
                Console.WriteLine($"Four-seat review input {review} ({firstSteps} steps)");
                Console.WriteLine($"Two-voyage replay input {pair} ({crew.steps} steps)");
            }
            finally
            {
                File.Delete(review + pending);
                File.Delete(pair + pending);
            }
        }
    }
}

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
        internal static Command LandingCommand(JsonElement input) => ReadCommand(input);
    }

    public static class Landing
    {
        internal readonly struct Observation
        {
            public readonly Sailor Seat;
            public readonly Command Intent;
            public readonly int Phase, Clock;
            public readonly ulong Tick;
            public readonly Point Drift;

            public Observation(Crew crew, Point drift)
            {
                Seat = crew[0]; Intent = crew.Intent(0); Phase = crew.Phase;
                Clock = crew.Clock; Tick = crew.Tick; Drift = drift;
            }
        }

        // The release sets a 4 m/s horizontal target each tick. A zero-friction
        // capsule on the standard 0.5-friction deck averages to 0.25. Resolve
        // tangential drag at the four solver substeps in the platform frame.
        static Point DeckStep(Point position, Point walk, Point drift)
        {
            const float dt = Rules.Seconds / 4;
            Point direction = walk.Unit;
            float speed = 4f * walk.Length;
            for (int i = 0; i < 4; ++i)
            {
                speed = MathF.Max(0, speed - 0.25f * 9.81f * dt);
                position += direction * (speed * dt) + drift * 0.25f;
            }
            return position;
        }

        // Flat supports only, in metres. No dynamics or corrections from the reference poses.
        public static void Write(string path) => Write(path, null);

        // A study may observe the resolved seat and drift after each accepted
        // input. It receives no mutable crew or reference telemetry.
        internal static void Write(string path, Action<IIsland, Observation> observe, int watchTicks = 0,
                                   IIsland survey = null)
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes("migration/reference/landing-v1.json"));
            JsonElement trace = doc.RootElement;
            Program.Require(trace.GetProperty("base").GetString() == Program.Base &&
                trace.GetProperty("hz").GetInt32() == Rules.Hz && trace.GetProperty("schema").GetInt32() == 1,
                "Landing trace revision");
            ulong seed = Rules.ParseSeed(trace.GetProperty("seed").GetString());
            IIsland island = survey ?? LegacyIsland.Study(seed);
            Harbor harbor = new Harbor(island.Port.Landing);
            Crew crew = new Crew(harbor);
            crew.Join(0);
            // Compare deck travel relative to the starting seat on a fresh chart.
            // This displacement is used by the check alone. It never moves the seat.
            JsonElement initial = trace.GetProperty("initial");
            Point delta = survey == null ? default : crew[0].Position -
                new Point(initial.GetProperty("x").GetSingle(), initial.GetProperty("z").GetSingle());
            var frames = new List<object>();
            float worst = 0, vertical = 0, boatError = 0;
            ulong departure = 0, arrival = 0;
            bool pier = false;
            void Record(Point drift)
            {
                Sailor person = crew[0];
                Point boat = harbor.Boat(crew.Phase);
                frames.Add(new { tick = crew.Tick, x = person.Position.X, y = person.Y + 1.6f, z = person.Position.Z,
                    yaw = person.Yaw, pitch = person.Pitch, boat_x = boat.X, boat_z = boat.Z });
                observe?.Invoke(island, new Observation(crew, drift));
            }
            void Frame(JsonElement reference, Point drift = default)
            {
                Sailor person = crew[0];
                Point boat = harbor.Boat(crew.Phase);
                float Read(string key) => reference.GetProperty(key).GetSingle();
                Program.Require(crew.Tick == reference.GetProperty("tick").GetUInt64()
                    && crew.Clock == reference.GetProperty("clock").GetInt32()
                    && crew.Phase == reference.GetProperty("phase").GetInt32()
                    && person.Ack == reference.GetProperty("ack").GetUInt64()
                    && person.Yaw == Read("yaw") && person.Pitch == Read("pitch"),
                    $"Landing sequence or launch mismatch at {crew.Tick}");
                Point p = person.Position;
                worst = MathF.Max(worst, p.Distance(new Point(Read("x"), Read("z")) + delta));
                if (survey == null || p.Z < harbor.Landing.Z)
                    vertical = MathF.Max(vertical, MathF.Abs(person.Y - Read("y")));
                boatError = MathF.Max(boatError, boat.Distance(new Point(Read("boat_x"), Read("boat_z")) + delta));
                Record(drift);
            }
            Frame(initial);
            var input = new Command[1];
            foreach (var step in trace.GetProperty("steps").EnumerateArray())
            {
                input[0] = Program.LandingCommand(step.GetProperty("input"));
                Program.Require(crew.Observe(input) && crew.Intent(0).Sequence == input[0].Sequence,
                    "Unadmitted landing command");
                var me = crew[0];
                bool aboard = harbor.OnBoat(me.Position, crew.Phase);
                bool cast = input[0].Action == Verb.Use && crew.CanCastOff(0);
                var drift = crew.Sail(cast, island.Climate.DaylightHours);
                if (!aboard) drift = default;
                Point at = DeckStep(me.Position, input[0].Walk, drift);
                if (cast) departure = crew.Tick;
                if (crew.Phase == Harbor.Journey && arrival == 0) arrival = crew.Tick;
                pier |= harbor.OnPier(at);
                bool dry = at.Z >= harbor.Landing.Z;
                Program.Require(harbor.OnBoat(at, crew.Phase) || harbor.OnShip(at)
                    || harbor.OnPier(at) || dry, $"Unsupported crossing at {crew.Tick}");
                crew.Contact(0, at, dry ? island.Sample(at).Y : Harbor.Deck, drift);
                Frame(step.GetProperty("expected"), drift);
            }
            Console.WriteLine($"C# level-deck replay, {frames.Count} poses, depart {departure}, berth {arrival}, " +
                $"max planar {worst:F5} m, vertical {vertical:F5} m, boat {boatError:F5} m");
            Program.Require(departure > 0 && arrival + 1 - departure == Harbor.Journey && pier &&
                worst < 0.15f && vertical < 0.04f && boatError < 0.001f, "Landing mismatch");
            Program.Require(crew[0].Position.Z >= harbor.Landing.Z &&
                island.Sample(crew[0].Position).Depth == 0, "Crossing did not reach a dry bank");
            for (int i = 0; i < watchTicks; ++i)
            {
                Program.Require(crew.Observe(Array.Empty<Command>()) && !crew.Sailing, "Missing dock observer");
                crew.Sail(false, island.Climate.DaylightHours);
                crew.Contact(0, crew[0].Position, crew[0].Y, default);
                Record(default);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            File.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(frames));
        }
    }
}

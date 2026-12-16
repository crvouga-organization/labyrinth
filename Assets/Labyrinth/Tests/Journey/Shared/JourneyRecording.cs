using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Labyrinth.Contracts;
using Labyrinth.Session;
using Labyrinth.Simulation;
using Labyrinth.World;

namespace Labyrinth.Tests.Journey
{
    // Stream one post-operation witness at a time. Both runners serialize
    // the same fields. All island identities remain decimal text in JSON.
    internal sealed class JourneyRecording : IDisposable
    {
        [Serializable]
        struct Walk
        {
            public float x, z;
        }

        [Serializable]
        struct View
        {
            public float x, y, z, yaw, pitch;
        }

        [Serializable]
        struct ActionRow
        {
            public int seat;
            public ulong seq;
            public Walk walk;
            public float yaw, pitch;
            public string action;
            public int slot, loud;
        }

        [Serializable]
        sealed class Frame
        {
            public string op, stage, seed, grip;
            public int seat, clock, phase, lid, carrier, stock, online, paidMask;
            public uint run;
            public ulong tick;
            public View eye, cargo;
            public float entrance, gate, shortcut, sluice, panKg, plateKg, rain;
            public bool found, won;
            public ActionRow[] commands;
            public string[] events, display;
        }

        [Serializable]
        sealed class Leg
        {
            public string seed, supplier;
            public bool cooperative;
            public ulong bankTick, endTick;
            public int floorSquareMetres, reloads, lockTicks, shortcutTicks, reverseTicks, nextDayTicks;
            public float walkedMetres, countryMetres, lockMetres, shortcutMetres;
        }

        readonly Func<object, string> serialize;
        readonly StreamWriter json, csv;
        readonly Frame frame = new Frame();
        readonly ActionRow[][] rows = { Array.Empty<ActionRow>(), new ActionRow[1], new ActionRow[2] };
        int elapsed;
        bool first = true;
        string checkpoint, measurements;

        internal string PathToTrace { get; }
        internal string PathToActions { get; }

        static string Digest(byte[] data)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
        }

        internal JourneyRecording(string directory, Chart chart, bool unity, bool actions, Func<object, string> serialize)
        {
            this.serialize = serialize;
            Directory.CreateDirectory(directory);
            string seed = chart.First.Seed.ToString(CultureInfo.InvariantCulture);
            string second = chart.Second.Seed.ToString(CultureInfo.InvariantCulture);
            string prefix = Path.Combine(directory, $"journey-{seed}" + (unity ? "-unity" : "") + "-v1");
            string source = unity ? "UnityContacts" : "portable";
            string hash = Digest(chart.Encode());
            PathToTrace = prefix + ".json";
            var utf8 = new UTF8Encoding(false);
            json = new StreamWriter(PathToTrace, false, utf8);
            try
            {
                json.WriteLine($"{{\"schema\":1,\"seed\":\"{seed}\",\"successor\":\"{second}\"," +
                    $"\"generator\":{Rules.Generator},\"hz\":{Rules.Hz},\"contacts\":\"{source}\"," +
                    $"\"chartSha256\":\"{hash}\",\"input\":\"bot\",\"eyeHeight\":1.6,\"frames\":[");
                if (!actions) return;
                PathToActions = prefix + ".csv";
                csv = new StreamWriter(PathToActions, false, utf8);
                csv.WriteLine($"Labyrinth,1,{seed},2");
                csv.WriteLine("tick,seat,x,z,yaw,pitch,verb,slot,loud");
            }
            catch
            {
                csv?.Dispose();
                json.Dispose();
                throw;
            }
        }

        internal void Observe(JourneyOperation operation, int seat, ReadOnlySpan<Command> inputs,
                              Expedition game, VillageLife life, string stage)
        {
            frame.op = operation.ToString().ToLowerInvariant();
            frame.stage = stage;
            frame.seat = seat;
            frame.seed = game.Island.Seed.ToString(CultureInfo.InvariantCulture);
            frame.tick = game.Tick;
            frame.run = game.Run;
            frame.clock = game.Clock;
            frame.phase = game.Phase;
            frame.lid = game.Lid;
            frame.stock = life.Stock;
            frame.rain = game.Weather.Rain;
            frame.online = (game[0].Online ? 1 : 0) | (game[1].Online ? 2 : 0);
            frame.entrance = game[DoorId.Entrance].Lift;
            frame.gate = game[DoorId.Lock].Lift;
            frame.shortcut = game[DoorId.Shortcut].Lift;
            frame.sluice = game[DoorId.Sluice].Lift;
            frame.panKg = game[DoorId.Lock].Load;
            frame.plateKg = game[DoorId.Sluice].Load;
            Sailor p = game[0];
            frame.eye = new View
            {
                x = p.Position.X, y = p.Y + 1.6f, z = p.Position.Z, yaw = p.Yaw, pitch = p.Pitch
            };
            Body cargo = game[BodyId.Tideglass];
            frame.cargo = new View { x = cargo.Position.X, y = cargo.Y, z = cargo.Position.Z, yaw = cargo.Yaw };
            frame.grip = game.Grip.ToString();
            frame.carrier = game.Carrier;
            frame.found = game.Found;
            frame.won = game.Won;
            frame.paidMask = game.PaidMask;
            if (frame.display == null || frame.display.Length != game.Hold.Visible)
            {
                frame.display = new string[game.Hold.Visible];
                for (int i = 0; i < frame.display.Length; i++)
                    frame.display[i] = game.Hold[i].ToString(CultureInfo.InvariantCulture);
            }

            var events = game.Events;
            frame.events = events.Length == 0 ? Array.Empty<string>() : new string[events.Length];
            for (int i = 0; i < events.Length; i++) frame.events[i] = events[i].Kind.ToString();
            int count = 0;
            foreach (var input in inputs) if (input.Sequence != 0) count++;
            frame.commands = rows[count];
            int row = 0;
            for (int i = 0; i < inputs.Length; i++)
            {
                Command c = inputs[i];
                if (c.Sequence == 0) continue;
                frame.commands[row++] = new ActionRow
                {
                    seat = i, seq = c.Sequence, walk = new Walk { x = c.Walk.X, z = c.Walk.Z },
                    yaw = c.Yaw, pitch = c.Pitch, action = c.Action.ToString(), slot = c.Slot, loud = c.Loud
                };
                csv?.WriteLine(FormattableString.Invariant(
                    $"{elapsed},{i},{c.Walk.X:R},{c.Walk.Z:R},{c.Yaw:R},{c.Pitch:R},{c.Action},{c.Slot},{c.Loud}"));
            }
            if (operation == JourneyOperation.Step) elapsed++;
            if (!first) json.WriteLine(",");
            first = false;
            json.Write(serialize(frame));
            if (operation == JourneyOperation.Reload) checkpoint = Digest(game.Checkpoint());
        }

        internal void Complete(JourneyReport[] reports)
        {
            string Measure(JourneyReport r) => serialize(new Leg
            {
                seed = r.Seed.ToString(CultureInfo.InvariantCulture), supplier = r.Supplier.ToString(),
                cooperative = r.Cooperative, bankTick = r.BankTick, endTick = r.EndTick,
                floorSquareMetres = r.Floor, reloads = r.Reloads, lockTicks = r.LongTicks,
                shortcutTicks = r.ShortTicks, reverseTicks = r.ReverseTicks, nextDayTicks = r.NextDayTicks,
                walkedMetres = r.WalkedMetres, countryMetres = r.CountryMetres,
                lockMetres = r.LongMetres, shortcutMetres = r.ShortMetres
            });
            measurements = string.Join(",", Array.ConvertAll(reports, Measure));
        }

        public void Dispose()
        {
            using (json)
            using (csv)
                json.WriteLine($"],\"steps\":{elapsed},\"lastCheckpointSha256\":\"{checkpoint}\"," +
                    $"\"legs\":[{measurements}],\"complete\":{(measurements != null ? "true" : "false")}}}");
        }
    }
}

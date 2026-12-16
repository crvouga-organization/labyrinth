#if LABYRINTH_VALIDATION && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Labyrinth.Contracts;

namespace Labyrinth.Player.Review
{
    // A review can submit only the same commands as a live player. The desktop
    // keeps ownership of sequence numbers and the authority still resolves them.
    internal sealed class ReviewInput
    {
        readonly Dictionary<int, Command> actions = new Dictionary<int, Command>();
        readonly bool manual;
        float yaw, pitch;
        byte slot;
        public int Count { get; private set; }
        public int LastTick { get; private set; } = -1;

        internal static string Digest(byte[] bytes)
        {
            using var hash = SHA256.Create();
            return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }

        static int Number(string value) => int.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture);
        static float Scalar(string value) => float.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture);

        internal ReviewInput(string path, string digest, string seed, int crew, int seat, bool interactive = true)
        {
            if (crew < 1 || crew > Rules.Crew || seat < 0 || seat >= crew)
                throw new InvalidDataException("Invalid review crew.");
            if (string.IsNullOrEmpty(digest))
            {
                manual = interactive && seat == 0;
                return;
            }

            if (new FileInfo(path).Length > 64 * 1024 * 1024) throw new InvalidDataException("Input file too large.");
            byte[] bytes = File.ReadAllBytes(path);
            if (Digest(bytes) != digest) throw new InvalidDataException("Review inputs changed.");
            using var lines = new StringReader(new UTF8Encoding(false, true).GetString(bytes));
            if (lines.ReadLine() != FormattableString.Invariant($"Labyrinth,1,{seed},{crew}") ||
                lines.ReadLine() != "tick,seat,x,z,yaw,pitch,verb,slot,loud")
                throw new InvalidDataException("Expected a matching input recording.");
            int previous = -1;
            string line;
            while ((line = lines.ReadLine()) != null)
            {
                string[] fields = line.Split(',');
                if (fields.Length != 9) throw new InvalidDataException("Invalid input row.");
                int tick = Number(fields[0]), owner = Number(fields[1]);
                if (tick >= 3600 * Rules.Hz || owner >= crew || tick * crew + owner <= previous)
                    throw new InvalidDataException("Input tick or seat out of order.");
                previous = tick * crew + owner;
                LastTick = tick;
                var walk = new Point(Scalar(fields[2]), Scalar(fields[3]));
                if (!Enum.TryParse(fields[6], out Verb verb) || fields[6] != verb.ToString())
                    throw new InvalidDataException("Unknown input verb.");
                var input = new Command(0, walk, Scalar(fields[4]), Scalar(fields[5]), verb,
                                        checked((byte)Number(fields[7])), checked((byte)Number(fields[8])));
                if (!input.Valid) throw new InvalidDataException("Invalid player input.");
                if (owner == seat) actions.Add(tick, input);
            }
            if (previous < 0) throw new InvalidDataException("Empty input recording.");
        }

        internal Command Next(Sailor sailor, Command live)
        {
            int tick = Count++;
            if (manual) return live;
            if (tick == 0)
            {
                yaw = sailor.Yaw;
                pitch = sailor.Pitch;
                slot = sailor.Selected;
            }
            if (!actions.TryGetValue(tick, out var action))
                return new Command(live.Sequence, default, yaw, pitch, Verb.None, slot);
            yaw = action.Yaw;
            pitch = action.Pitch;
            slot = action.Slot;
            return new Command(live.Sequence, action.Walk, yaw, pitch, action.Action, slot, action.Loud);
        }
    }
}
#endif

#nullable enable
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace Labyrinth.Migration.Delivery
{
    // Read from a private copy while the old app is stopped. Never open a real
    // installation, request a ticket or make network calls in the fixture runner.
    internal static class LegacyProfiles
    {
        internal sealed record Slot(ulong Build, ulong Profile);
        internal sealed record State(Slot? Active, Slot? Previous, Slot? Testing,
            ulong? Staged, ulong? Blocked, ulong High, string Digest, ulong Sequence)
        {
            // The old launcher's crash recovery runs before it selects a driver.
            // Only inspect the result here. Preserve the original pointers too.
            internal Slot? Resume(ReadOnlySpan<byte> ready) =>
                Testing != null && ready.SequenceEqual(Encoding.ASCII.GetBytes("ready")) ? Testing : Active;
        }

        private static JsonElement Object(ReadOnlyMemory<byte> bytes, int maximum, params string[] names)
        {
            if (bytes.Length > maximum)
                throw new InvalidDataException("Oversize legacy record.");
            try
            {
                using var doc = JsonDocument.Parse(bytes, new JsonDocumentOptions
                {
                    MaxDepth = 3, AllowDuplicateProperties = false
                });
                Fields(doc.RootElement, names);
                return doc.RootElement.Clone();
            }
            catch (JsonException)
            {
                throw new InvalidDataException("Malformed legacy record.");
            }
        }

        private static void Fields(JsonElement value, params string[] names)
        {
            if (value.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Missing legacy object.");
            var expected = new HashSet<string>(names, StringComparer.Ordinal);
            foreach (var field in value.EnumerateObject())
                if (!expected.Remove(field.Name))
                    throw new InvalidDataException("Unknown legacy field.");
            if (expected.Count != 0)
                throw new InvalidDataException("Missing legacy field.");
        }

        private static ulong Number(JsonElement field)
        {
            if (field.ValueKind != JsonValueKind.Number || !field.TryGetUInt64(out ulong value))
                throw new InvalidDataException("Invalid legacy counter.");
            return value;
        }

        internal static State ReadState(ReadOnlyMemory<byte> bytes)
        {
            var entry = Object(bytes, 4096, "active", "previous", "testing", "staged",
                "blocked", "high", "digest", "sequence");
            ulong high = Number(entry.GetProperty("high"));
            ulong sequence = Number(entry.GetProperty("sequence"));
            var digest = entry.GetProperty("digest");
            if (digest.ValueKind != JsonValueKind.String)
                throw new InvalidDataException("Missing installer digest.");
            string fingerprint = digest.GetString()!;
            if (fingerprint.Length != (high == 0 ? 0 : 64) || !Array.TrueForAll(fingerprint.ToCharArray(), Uri.IsHexDigit))
                throw new InvalidDataException("Invalid installer digest.");

            ulong Build(JsonElement field)
            {
                ulong id = Number(field);
                if (id == 0 || id > high)
                    throw new InvalidDataException("Build exceeds the recorded release history.");
                return id;
            }

            ulong? OptionalBuild(string name)
            {
                var field = entry.GetProperty(name);
                return field.ValueKind == JsonValueKind.Null ? null : Build(field);
            }

            var profiles = new HashSet<ulong>();
            Slot? ReadSlot(string name)
            {
                var slot = entry.GetProperty(name);
                if (slot.ValueKind == JsonValueKind.Null) return null;
                Fields(slot, "build", "profile");
                ulong profile = Number(slot.GetProperty("profile"));
                if (profile == 0 || profile > sequence || !profiles.Add(profile))
                    throw new InvalidDataException("Ambiguous profile pointer.");
                return new Slot(Build(slot.GetProperty("build")), profile);
            }

            return new State(ReadSlot("active"), ReadSlot("previous"), ReadSlot("testing"),
                OptionalBuild("staged"), OptionalBuild("blocked"), high, fingerprint, sequence);
        }

        private static UInt128 ReadTicket(string? digits)
        {
            if (string.IsNullOrEmpty(digits) || digits.Length > 39 || digits[0] == '0' ||
                !UInt128.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out UInt128 ticket) ||
                ticket.ToString(CultureInfo.InvariantCulture) != digits)
                throw new InvalidDataException("Invalid return ticket.");
            return ticket;
        }

        internal static UInt128 ReadSoloTicket(ReadOnlySpan<byte> bytes)
        {
            if (bytes.Length > 256) throw new InvalidDataException("Oversize solo ticket.");
            return ReadTicket(Encoding.ASCII.GetString(bytes).Trim());
        }

        // The browser export contains no cookie or owner authority. Preserve the
        // decimal u128 exactly, independently of the invitation transport.
        internal static UInt128 ReadBrowserTicket(ReadOnlyMemory<byte> bytes, out string room)
        {
            var seat = Object(bytes, 256, "room", "ticket");
            var id = seat.GetProperty("room");
            var ticket = seat.GetProperty("ticket");
            if (id.ValueKind != JsonValueKind.String || ticket.ValueKind != JsonValueKind.String)
                throw new InvalidDataException("Malformed browser seat.");
            room = id.GetString()!;
            if (room.Length < 1 || room.Length > 32 ||
                !Array.TrueForAll(room.ToCharArray(), ch => char.IsAsciiLetterLower(ch) ||
                    char.IsAsciiDigit(ch) || ch == '_' || ch == '-'))
                throw new InvalidDataException("Invalid room identifier.");
            return ReadTicket(ticket.GetString());
        }

        // The caller supplies the 32-byte BLAKE3 key for the *intended* canonical
        // host, port, room path and profile. A filename alone cannot establish it.
        internal static UInt128 ReadRemoteTicket(ReadOnlySpan<byte> bytes, ReadOnlySpan<byte> key)
        {
            if (key.Length != 32 || bytes.Length != 48 || !bytes.Slice(0, 32).SequenceEqual(key))
                throw new InvalidDataException("Remote seat does not match this profile.");
            var ticket = BinaryPrimitives.ReadUInt128LittleEndian(bytes.Slice(32));
            if (ticket == 0) throw new InvalidDataException("Invalid remote seat.");
            return ticket;
        }
    }
}

using System;
using System.IO;
using System.Text;
using Labyrinth.Contracts;
using Labyrinth.Migration.Checkpoints;
using Labyrinth.Migration.Delivery;
using Labyrinth.Session;

namespace Labyrinth.Migration.Import
{
    public enum InstallRole { Active, Previous, Testing, Dormant }

    // These IDs come from the frozen crosswalk, never directory order or seed.
    public sealed record ProfileBinding(AuthorityBinding Authority, OriginalReceipt Installer,
        OriginalReceipt SoloTicket, string ReadySha256, ulong Build, ulong Slot, Guid Destination);

    public sealed record ProfileReceipt(ProfileBinding Source, AuthorityReceipt Authority,
        InstallRole Role, bool Resume, int Seat, string TicketKey, string TicketSha256);

    public sealed partial class CheckpointImport
    {
        // Return the current private seat bytes only after finding this exact
        // profile's prior identity in its validated, unopened room. Publication
        // of whole profile trees belongs to the signed transition.
        public byte[] PrepareSoloTicket(ProfileBinding binding, ReadOnlyMemory<byte> installer,
            ReadOnlyMemory<byte> ready, ReadOnlyMemory<byte> soloTicket, AuthorityReceipt receipt,
            byte[] candidate, out ProfileReceipt profile, ReadOnlyMemory<byte> oldChart = default,
            ReadOnlyMemory<byte> chartStamp = default)
        {
            Require(binding != null && binding.Destination != Guid.Empty && receipt?.Source != null &&
                    binding.Authority == receipt.Source && receipt.Source.RoomSha256 == RoomSha256 &&
                    candidate != null && candidate.Length == receipt.Bytes && candidate.Length <= Rules.SaveLimit &&
                    CheckpointConverter.Digest(candidate) == receipt.Sha256, "wrong solo authority");
            Require(installer.Length is > 0 and <= 4096 && soloTicket.Length is > 0 and <= 256 &&
                    ready.Length <= 256 && binding.Installer == Pin(installer) && binding.SoloTicket == Pin(soloTicket) &&
                    binding.ReadySha256 == CheckpointConverter.Digest(ready.Span), "wrong profile source");

            var original = LegacyProfiles.ReadState(installer);
            var slot = new LegacyProfiles.Slot(binding.Build, binding.Slot);
            bool dormant = binding.Build == 0 && binding.Slot > 0 && binding.Slot <= original.Sequence &&
                           original.Active?.Profile != binding.Slot && original.Previous?.Profile != binding.Slot &&
                           original.Testing?.Profile != binding.Slot;
            InstallRole role = original.Active == slot ? InstallRole.Active :
                               original.Previous == slot ? InstallRole.Previous :
                               original.Testing == slot ? InstallRole.Testing :
                               dormant ? InstallRole.Dormant :
                               throw new InvalidDataException("Unlisted installation slot.");
            var room = RoomSave.Decode(candidate);
            Require(room.Generation == receipt.Generation && room.Generation == binding.Authority.Generation + 1 &&
                    room.History == binding.Authority.History && room.Seed == pair.First.Seed &&
                    room.Seeded == binding.Authority.RequestedSeed.HasValue &&
                    (!room.Seeded || room.Seed == binding.Authority.RequestedSeed.Value) &&
                    room.Digest.AsSpan().SequenceEqual(digest) && receipt.Claims == 0 && room.Pending.Count == 0,
                    "unmatched desktop expedition");

            // A seeded desktop save pins the BLAKE3 footer of the old pack.
            // The caller already authenticated that complete pack at chart
            // conversion. Compare both its SHA-256 and the independent stamp.
            if (room.Seeded)
                Require(oldChart.Length > 32 && oldChart.Length <= Rules.ChartLimit && chartStamp.Length == 32 &&
                        CheckpointConverter.Digest(oldChart.Span) == chart &&
                        chartStamp.Span.SequenceEqual(oldChart.Span[^32..]), "unmatched saved chart");
            else Require(oldChart.IsEmpty && chartStamp.IsEmpty, "unexpected chart on collection save");

            Guid ticket = ReturnTicket(LegacyProfiles.ReadSoloTicket(soloTicket.Span));
            int seat = Array.FindIndex(room.Accounts, a => a.Ticket == ticket);
            Require(seat >= 0, "unmatched solo ticket");
            string id = binding.Destination.ToString("D");
            string scope = "local/" + room.History.ToString("N") + "\n" + id;
            byte[] key = RoomBytes.Hash(Encoding.UTF8.GetBytes(scope));
            byte[] bytes = new byte[97];
            key.CopyTo(bytes, 0);
            room.History.ToByteArray().CopyTo(bytes, 32);
            ticket.ToByteArray().CopyTo(bytes, 48);
            // Byte 64 is zero. The seat already exists in the authority.
            RoomBytes.Hash(bytes, 65).CopyTo(bytes, 65);
            string name = RoomBytes.Key(key);
            var guest = new RoomGuest((_, _) => { }, _ => { }, profile: id,
                loadTicket: requested => requested == name ? bytes : null,
                saveTicket: (_, _) => throw new InvalidDataException("Changed solo ticket."));
            using var admission = new RoomGuest.Admission(guest, null, room.History);
            Require(admission.Ticket == ticket && !admission.Pending, "unreadable solo seat");
            profile = new ProfileReceipt(binding, receipt, role, original.Resume(ready.Span) == slot,
                                         seat, name, CheckpointConverter.Digest(bytes));
            return bytes;
        }

        static OriginalReceipt Pin(ReadOnlyMemory<byte> bytes) =>
            new OriginalReceipt(bytes.Length, CheckpointConverter.Digest(bytes.Span));
    }
}

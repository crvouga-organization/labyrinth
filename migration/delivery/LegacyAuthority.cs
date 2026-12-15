using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace Labyrinth.Migration.Delivery
{
    // One-shot converter input. This assembly never enters a shipping player.
    // server/src/store.rs wraps the simulation checkpoint in a fixed-width
    // little-endian record. The simulation converter owns every byte inside it.
    internal sealed class LegacyAuthority
    {
        internal const int HostedLimit = 1 << 20;
        internal const ulong LastGeneration = (1UL << 53) - 1;

        internal readonly struct Account
        {
            internal readonly UInt128 Ticket;
            internal readonly ulong LeftUnixSeconds;

            internal Account(UInt128 ticket, ulong left)
            {
                Ticket = ticket;
                LeftUnixSeconds = left;
            }
        }

        internal readonly struct Claim
        {
            internal readonly uint Run;
            internal readonly UInt128 Ticket;

            internal Claim(uint run, UInt128 ticket)
            {
                Run = run;
                Ticket = ticket;
            }
        }

        internal ulong Generation { get; }
        internal IReadOnlyList<Account> Accounts { get; }
        internal ReadOnlyMemory<byte> Checkpoint { get; }
        internal IReadOnlyList<Claim> Pending { get; }

        private LegacyAuthority(ulong generation, Account[] accounts, byte[] checkpoint, Claim[] pending)
        {
            Generation = generation;
            Accounts = accounts;
            Checkpoint = checkpoint;
            Pending = pending;
        }

        // Local saves have no historical byte ceiling. The offline caller must
        // supply an explicit read budget before allocating for a local file.
        internal static LegacyAuthority Read(ReadOnlySpan<byte> source, int limit = HostedLimit)
        {
            if (source.Length > limit)
                throw new InvalidDataException("Checkpoint exceeds the import budget.");
            ulong generation = BinaryPrimitives.ReadUInt64LittleEndian(Take(ref source, 8));
            if (generation == 0 || generation > LastGeneration)
                throw new InvalidDataException("Invalid checkpoint generation.");

            var accounts = new Account[4];
            for (int i = 0; i < accounts.Length; i++)
            {
                UInt128 ticket = BinaryPrimitives.ReadUInt128LittleEndian(Take(ref source, 16));
                ulong left = BinaryPrimitives.ReadUInt64LittleEndian(Take(ref source, 8));
                for (int j = 0; j < i; j++)
                    if (ticket != 0 && accounts[j].Ticket == ticket)
                        throw new InvalidDataException("Two seats have the same return ticket.");
                accounts[i] = new Account(ticket, left);
            }

            ulong length = BinaryPrimitives.ReadUInt64LittleEndian(Take(ref source, 8));
            if (length == 0 || length > (ulong)source.Length)
                throw new InvalidDataException("Invalid simulation checkpoint length.");
            var checkpoint = Take(ref source, (int)length);
            var pending = Array.Empty<Claim>();
            if (!source.IsEmpty)
            {
                if (!Take(ref source, 4).SequenceEqual(new byte[] { 67, 76, 77, 49 })) // CLM1
                    throw new InvalidDataException("Unknown authority extension.");
                ulong count = BinaryPrimitives.ReadUInt64LittleEndian(Take(ref source, 8));
                const int width = 4 + 16;
                if (count != (ulong)source.Length / width || source.Length % width != 0)
                    throw new InvalidDataException("Invalid pending claim length.");
                pending = new Claim[(int)count];
                for (int i = 0; i < pending.Length; i++)
                {
                    uint run = BinaryPrimitives.ReadUInt32LittleEndian(Take(ref source, 4));
                    UInt128 winner = BinaryPrimitives.ReadUInt128LittleEndian(Take(ref source, 16));
                    if (winner == 0) throw new InvalidDataException("Empty trophy recipient.");
                    // A disconnected winner may already have relinquished their seat.
                    // Never reassign a pending award to the current occupant.
                    pending[i] = new Claim(run, winner);
                }
            }
            return new LegacyAuthority(generation, accounts, checkpoint.ToArray(), pending);
        }

        // Call only with the run read from the enclosed simulation checkpoint.
        internal void ValidateClaimRuns(uint run)
        {
            foreach (var claim in Pending)
                if (claim.Run > run)
                    throw new InvalidDataException("Pending award belongs to a future voyage.");
        }

        private static ReadOnlySpan<byte> Take(ref ReadOnlySpan<byte> source, int count)
        {
            if (source.Length < count)
                throw new InvalidDataException("Truncated authority record.");
            var result = source.Slice(0, count);
            source = source.Slice(count);
            return result;
        }
    }
}

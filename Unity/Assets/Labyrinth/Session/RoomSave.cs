using System;
using System.Collections.Generic;
using System.IO;
using Labyrinth.Contracts;

namespace Labyrinth.Session
{
    // The Worker reads only the first eight bytes. The rest is the v1 authority
    // envelope. Check it before handing the opaque payload to the simulation.
    internal sealed class RoomSave
    {
        const uint Magic = 0x314d524c; // LRM1
        const int ClaimBytes = 4 + 16;
        internal struct Account
        {
            internal Guid Ticket;
            internal ulong Left;
        }

        internal ulong Generation, Seed;
        internal Guid History;
        internal bool Seeded;
        internal byte[] Digest, Payload;
        internal readonly Account[] Accounts = new Account[Rules.Crew];
        internal readonly List<(uint Run, Guid Ticket)> Pending = new List<(uint, Guid)>();

        internal byte[] Encode(byte[] checkpoint)
        {
            if (Generation >= RoomLimits.LastGeneration) throw new InvalidDataException("Generation exhausted.");
            if (checkpoint == null || checkpoint.Length == 0 || checkpoint.Length > Rules.SaveLimit)
                throw new InvalidDataException("Invalid simulation checkpoint.");
            using var stream = new MemoryStream();
            using var w = new BinaryWriter(stream);
            w.Write(Generation + 1);
            w.Write(Magic);
            w.Write(Rules.Schema);
            w.Write(Rules.Generator);
            w.Write(History.ToByteArray());
            w.Write(Seeded);
            w.Write(Seed);
            w.Write(Digest);
            foreach (var account in Accounts)
            {
                w.Write(account.Ticket.ToByteArray());
                w.Write(account.Left);
            }
            w.Write(Pending.Count);
            if (stream.Length + Pending.Count * (long)ClaimBytes + 4 + checkpoint.Length + 32 > Rules.SaveLimit)
                throw new InvalidDataException("Room checkpoint exceeds 1 MiB.");
            foreach (var claim in Pending)
            {
                w.Write(claim.Run);
                w.Write(claim.Ticket.ToByteArray());
            }
            w.Write(checkpoint.Length);
            w.Write(checkpoint);
            w.Write(RoomBytes.Hash(stream.GetBuffer(), (int)stream.Length));
            return stream.ToArray();
        }

        internal static RoomSave Decode(byte[] bytes)
        {
            if (bytes.Length <= 32 || bytes.Length > Rules.SaveLimit ||
                !bytes.AsSpan(bytes.Length - 32).SequenceEqual(RoomBytes.Hash(bytes, bytes.Length - 32)))
                throw new InvalidDataException("Damaged room checkpoint.");
            using var r = new BinaryReader(new MemoryStream(bytes, 0, bytes.Length - 32, false));
            var save = new RoomSave { Generation = r.ReadUInt64() };
            if (save.Generation == 0 || save.Generation > RoomLimits.LastGeneration ||
                r.ReadUInt32() != Magic || r.ReadUInt16() != Rules.Schema || r.ReadUInt32() != Rules.Generator)
                throw new InvalidDataException("Unsupported room checkpoint.");
            save.History = new Guid(r.Take(16));
            byte seeded = r.ReadByte();
            if (save.History == Guid.Empty || seeded > 1) throw new InvalidDataException("Invalid room identity.");
            save.Seeded = seeded == 1;
            save.Seed = r.ReadUInt64();
            save.Digest = r.Take(32);
            var tickets = new HashSet<Guid>();
            for (int i = 0; i < Rules.Crew; ++i)
            {
                var ticket = new Guid(r.Take(16));
                ulong left = r.ReadUInt64();
                if (ticket == Guid.Empty ? left != 0 : !tickets.Add(ticket))
                    throw new InvalidDataException("Invalid room accounts.");
                save.Accounts[i] = new Account { Ticket = ticket, Left = left };
            }
            int count = r.ReadInt32();
            if (count < 0 || count > (r.BaseStream.Length - r.BaseStream.Position) / ClaimBytes)
                throw new InvalidDataException("Invalid claim count.");
            var claims = new HashSet<(uint, Guid)>();
            for (int i = 0; i < count; ++i)
            {
                var claim = (r.ReadUInt32(), new Guid(r.Take(16)));
                if (claim.Item2 == Guid.Empty || !claims.Add(claim))
                    throw new InvalidDataException("Invalid pending claim.");
                save.Pending.Add(claim);
            }
            save.Payload = r.Take(r.ReadInt32());
            if (save.Payload.Length == 0) throw new InvalidDataException("Missing simulation checkpoint.");
            r.End();
            return save;
        }
    }
}

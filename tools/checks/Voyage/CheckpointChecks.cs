using System;
using System.Buffers.Binary;
using System.Security.Cryptography;
using Labyrinth.Contracts;
using Labyrinth.Simulation;
using Labyrinth.Checks.Voyage;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Compare a pending lift with the same inputs minus Use. Both clocks,
        // command acks, cargo, witnesses and village must still agree.
        static void PendingCheckpoint(Walk w, Walk idle)
        {
            byte[] saved = w.Game.Checkpoint(), original = idle.Game.Checkpoint();
            const int extension = 15, digest = 32;
            int at = original.Length - digest - idle.Village.Save().Length - sizeof(int);
            Require(BinaryPrimitives.ReadUInt32LittleEndian(original) == 0x31505956 &&
                    BinaryPrimitives.ReadUInt32LittleEndian(saved) == 0x32505956 &&
                    saved.Length == original.Length + extension &&
                    saved.AsSpan(4, at - 4).SequenceEqual(original.AsSpan(4, at - 4)) &&
                    saved.AsSpan(at + extension, original.Length - at - digest)
                         .SequenceEqual(original.AsSpan(at, original.Length - at - digest)),
                    "pending grip changed the old voyage record");

            int rejected = 0;
            void Fail(string reason, Action<byte[]> edit, byte[] source = null, bool reseal = true)
            {
                var candidate = (byte[])(source ?? saved).Clone();
                edit(candidate);
                int length = candidate.Length - digest;
                if (reseal) SHA256.HashData(candidate.AsSpan(0, length)).CopyTo(candidate, length);
                Reject(() => { using var invalid = new Walk(w.First, w.Second, saved: candidate); }, reason);
                rejected++;
            }
            Fail("changed phase without checksum", b => b[at + 2]++, reseal: false);
            Fail("missing reach", b => b[3] = (byte)'2', original);
            Fail("empty reach", b => b.AsSpan(at, extension).Clear());
            Fail("reach in VYP1", b => b[3] = (byte)'1');
            Fail("unknown reach", b => b[at] = 255);
            Fail("reclaim without resident", b => b[at] = (byte)UseAction.Reclaim);
            Fail("pass without sender", b => b[at] = (byte)UseAction.Pass);
            Fail("absent recipient", b => b[at + 1] = 1);
            Fail("fifth recipient", b => b[at + 1] = Rules.Crew);
            Fail("inactive phase", b => b[at + 2] = 0);
            Fail("completed phase", b => b[at + 2] = Harbor.ReachDuration);
            Fail("different source", b => BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(at + 3), 0));
            Fail("no command", b => b.AsSpan(at + 7, sizeof(ulong)).Clear());
            Fail("future command", b => b.AsSpan(at + 7, sizeof(ulong)).Fill(255));
            int body = at - 16 * (int)DoorId.Count - 31 * (int)BodyId.Count;
            Fail("rail behind sailor", b => BinaryPrimitives.WriteSingleLittleEndian(
                b.AsSpan(body + 12), w.Game[0].Yaw + MathF.PI));
            Require(w.Game.Checkpoint().AsSpan().SequenceEqual(saved), "damaged pending source");
            Console.WriteLine($"Pending reach adds {extension} bytes to VYP1, rejected {rejected} invalid saves");
        }

        static void CheckpointChecks()
        {
            using var w = new Walk(seed: 32);
            Require(!w.Game.Step(Array.Empty<Command>()) && w.Game.Tick == 0, "empty session advanced");
            Reject(() => w.Game.Join(-1), "negative player");
            Reject(() => w.Game.Join(Rules.Crew), "fifth player");
            for (int i = 0; i < Rules.Crew; i++) w.Game.Join(i);
            Reject(() => w.Game.Step(new Command[Rules.Crew + 1]), "oversized input");
            foreach (var bad in new[]
            {
                new Command(1, new Point(0, Walking.Sprint + 0.2f), 1),
                new Command(1, new Point(float.NaN, 0), 1),
                new Command(1, default, float.PositiveInfinity),
                new Command(1, default, 0, -1.56f),
                new Command(1, default, 0, slot: Rules.Slots),
                new Command(1, default, 0, action: (Verb)255),
                new Command(0, default, 1, action: Verb.Call)
            })
            {
                w.Step(bad);
                Require(w.Game[0].Ack == 0 && w.Game[0].Yaw == 0.125f, "invalid input admitted");
            }
            var call = new Command(19, new Point(0, 0.7f), -0.1f, 0.5f, Verb.Call, 3, byte.MaxValue);
            w.Step(call);
            var s = w.Game.Snapshot();
            Require(s[0].Ack == call.Sequence && s[0].Selected == 3 && s[0].Voice == 100 && s[0].Moving,
                    "admitted input");
            w.Reload(); w.Step(call);
            foreach (var e in w.Game.Events)
                Require(e.Kind != VoyageEventKind.Call && e.Kind != VoyageEventKind.Voice, "repeated call");
            Require(!w.Game[0].Moving && s[0].Moving && s.Tick + 1 == w.Game.Tick, "borrowed mutable snapshot");

            byte[] saved = w.Game.Checkpoint();
            int rejected = 0;
            void Fail(byte[] data, string reason, IIsland first = null, IIsland second = null,
                      VoyageTuning? mass = null, byte[] digest = null)
            {
                var contacts = new BenchContacts();
                var village = new BenchVillage();
                Reject(() =>
                {
                    using var game = Expedition.Restore(data, first ?? w.First, second ?? w.Second,
                                                        contacts, village, mass, digest);
                }, reason);
                Require(contacts.Disposed && village.Disposed, "failed restore leaked the world");
                rejected++;
            }

            Fail(null, "missing save");
            Fail(Array.Empty<byte>(), "empty save");
            Fail(new byte[Rules.SaveLimit + 1], "oversized save");
            Fail(saved.AsSpan(0, saved.Length - 1).ToArray(), "truncated save");
            byte[] flipped = (byte[])saved.Clone();
            flipped[54] ^= 0x40;
            Fail(flipped, "checksum");
            Fail(saved, "swapped landfalls", w.Second, w.First);
            Fail(saved, "same seed, different anchors", new MeasuredIsland(w.First.Seed, default, Supplier.Shop));
            Fail(saved, "duplicate island", second: w.First);
            Fail(saved, "different load", mass: new VoyageTuning(20, 58));
            Fail(saved, "invalid digest length", digest: new byte[31]);
            var chart = new byte[32];
            using var original = new Expedition(w.First, w.Second, new BenchContacts(), new BenchVillage(),
                                                chartDigest: chart);
            original.Join(0);
            byte[] bound = original.Checkpoint();
            chart[14] = 1;
            Fail(bound, "other chart digest", digest: chart);
            using var mounted = Expedition.Restore(bound, w.First, w.Second, new BenchContacts(),
                                                     new BenchVillage(), chartDigest: new byte[32]);
            Require(mounted.Checkpoint().AsSpan().SequenceEqual(bound), "chart boundary");

            // Test the record invariants independently of the checksum. The offsets
            // below describe the initial manifest with one loose fruit and no trophies.
            using var sha = SHA256.Create();
            byte[] Seal(byte[] data)
            {
                sha.ComputeHash(data, 0, data.Length - 32).CopyTo(data, data.Length - 32);
                return data;
            }
            void Change(string reason, int offset, params byte[] replacement)
            {
                var candidate = (byte[])saved.Clone();
                replacement.CopyTo(candidate, offset);
                Fail(Seal(candidate), reason);
            }
            void Number(string reason, int offset, int value)
            {
                var word = new byte[4];
                BinaryPrimitives.WriteInt32LittleEndian(word, value);
                Change(reason, offset, word);
            }
            byte[] extended = new byte[saved.Length + 1];
            saved.CopyTo(extended, 0);
            Fail(Seal(extended), "trailing field");
            Change("wrong format", 0, 0);
            Number("clock", 64, Rules.Day);
            Number("phase", 68, 2 * Harbor.Journey);
            Number("lid", 80, Harbor.Open + 1);
            Change("disagreement with village stock", 84, 0);
            Number("barrel holder", 85, Rules.Crew);
            Number("cargo holder", 89, 1);
            Change("grip", 93, 255);
            Change("non-canonical flag", 94, 2);
            Change("premature payout", 111, 1);
            Number("invented trophy", 112, 1);
            const int seat = 116, body = seat + 34 * Rules.Crew;
            Change("absent owner", seat, 0);
            Change("inventory slot", seat + 16, Rules.Slots);
            Change("second fruit", seat + 18, 1);
            Change("zero provisions with partial work", seat + 21, 1);
            Number("non-finite foot", body + 8, BitConverter.SingleToInt32Bits(float.NaN));
            Change("unmatched load", body + 28, (byte)Support.Pan);
            Change("disabled player", body + 30, 0);
            int doors = body + 31 * (int)BodyId.Count;
            byte[] remote = (byte[])saved.Clone();
            remote[body + 28] = (byte)Support.Pan;
            BinaryPrimitives.WriteSingleLittleEndian(remote.AsSpan(doors + 16 * (int)DoorId.Lock + 12),
                                                     Mechanics.SailorKg);
            Fail(Seal(remote), "remote load with matching mass");
            Number("unearned shortcut", doors + 16 * (int)DoorId.Shortcut, BitConverter.SingleToInt32Bits(2));
            Number("negative village size", doors + 16 * (int)DoorId.Count, -1);
            Require(w.Game.Checkpoint().AsSpan().SequenceEqual(saved), "restore failure mutated source");
            Console.WriteLine($"Four seats and command bounds passed, rejected {rejected} invalid saves, " +
                              $"measured checkpoint {saved.Length} bytes");
        }
    }
}

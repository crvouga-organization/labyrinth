using System;
using System.Security.Cryptography;
using Labyrinth.Checks.Voyage;
using Labyrinth.Contracts;
using Labyrinth.Simulation;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void ProgressCheckpoints()
        {
            using var w = new Walk(seed: 7);
            w.Game.Join(0);
            w.Wait(Rules.Hz);
            w.Reload();
            byte[] old = w.Game.Checkpoint();
            Require(old[3] == '1' && w.Game.HunterHealth == Rules.HunterHealth && w.Game.HunterStun == 0 &&
                    w.Game[0].Gear == Gear.None && w.Game[0].Commission == Commission.None &&
                    w.Game[0].Credit == 0 && w.Game[0].StrikeTicks == 0, "legacy progress defaults");

            // Independently encode the VYP3 addition on these two measured
            // voyages. Both have one loose apple, four seats and no trophies.
            const int at = 116 + 34 * Rules.Crew, extra = 3 + 4 * Rules.Crew, digest = 32;
            static byte[] Seal(byte[] bytes)
            {
                int n = bytes.Length - digest;
                SHA256.HashData(bytes.AsSpan(0, n)).CopyTo(bytes, n);
                return bytes;
            }
            static byte[] Upgrade(byte[] original)
            {
                var upgraded = new byte[original.Length + extra];
                original.AsSpan(0, at).CopyTo(upgraded);
                original.AsSpan(at).CopyTo(upgraded.AsSpan(at + extra));
                upgraded[3] = (byte)'3';
                upgraded[at] = (byte)(original[3] == '2' ? 1 : 0);
                upgraded[at + 1] = Rules.HunterHealth;
                return upgraded;
            }

            byte[] saved = Upgrade(old);
            saved[at + 1] = 1;
            saved[at + 2] = Rules.HunterStun;
            saved[at + 3] = (byte)(Gear.Spear | Gear.Wraps);
            saved[at + 4] = (byte)Commission.Accepted;
            saved[at + 5] = Rules.MaxCredit;
            saved[at + 6] = Rules.StrikeDuration;
            using var armed = new Walk(w.First, w.Second, saved: Seal(saved));
            var p = armed.Game[0];
            Require(p.Gear == (Gear.Spear | Gear.Wraps) && p.Commission == Commission.Accepted &&
                    p.Credit == Rules.MaxCredit && p.StrikeTicks == Rules.StrikeDuration &&
                    armed.Game.HunterHealth == 1 && armed.Game.HunterStun == Rules.HunterStun &&
                    armed.Game.Checkpoint().AsSpan().SequenceEqual(saved), "lost hunter or sailor progress");
            armed.Game.Leave(0);
            armed.Reload();
            armed.Game.Join(0);
            Require(armed.Game[0].Gear == p.Gear && armed.Game[0].Credit == p.Credit &&
                    armed.Game[0].Commission == p.Commission && armed.Game[0].Ack == p.Ack,
                    "joining reset the account");

            void Bad(string what, int index, byte value, byte[] source = null)
            {
                var copy = (byte[])(source ?? saved).Clone();
                copy[index] = value;
                Reject(() => { using var invalid = new Walk(w.First, w.Second, saved: Seal(copy)); }, what);
            }
            // The revision alone must never put a surface apple under a
            // ceiling. Here the chart has no cave at the provision stand.
            Bad("invented underground provision", 3, (byte)'4');
            Bad("unexpected pending reach", at, 1);
            Bad("non-boolean reach", at, 2);
            Bad("excess health", at + 1, Rules.HunterHealth + 1);
            Bad("uninjured stun", at + 1, Rules.HunterHealth);
            Bad("excess stun", at + 2, Rules.HunterStun + 1);
            Bad("unknown kit", at + 3, 255);
            Bad("strike without spear", at + 3, (byte)Gear.Wraps);
            Bad("unknown commission", at + 4, 255);
            Bad("commission before catch", at + 4, (byte)Commission.Reported);
            Bad("excess credit", at + 5, Rules.MaxCredit + 1);
            Bad("excess strike", at + 6, Rules.StrikeDuration + 1);
            Bad("absent gear owner", at + 7, (byte)Gear.Wraps);
            Bad("absent commission owner", at + 8, (byte)Commission.Accepted);
            Bad("empty extension", at, 0, Upgrade(old));
            byte[] dead = Upgrade(old);
            dead[at + 1] = 0;
            Bad("active body after defeat", at + 1, 0, dead);
            dead.AsSpan(at + extra + 31 * (int)BodyId.Hunter, 31).Clear();
            Bad("absent living hunter", at + 1, 1, dead);
            Bad("stunned dead hunter", at + 2, 1, dead);
            using var quiet = new Walk(w.First, w.Second, saved: Seal(dead));
            quiet.Reload();
            Require(!quiet.Game[BodyId.Hunter].Active && quiet.Game.HunterHealth == 0 &&
                    quiet.Game[0].Equals(w.Game[0]) && quiet.Game[BodyId.Tideglass].Equals(w.Game[BodyId.Tideglass]) &&
                    w.Game.Checkpoint().AsSpan().SequenceEqual(old), "defeat changed the crew, cargo or old save");

            w.Yard();
            w.MoveBarrel();
            w.Chest();
            w.Press(Verb.Use);
            w.Reload();
            byte[] pending = w.Game.Checkpoint();
            Require(pending[3] == '2' && w.Game.ReachingSeat == 0, "legacy lift record");
            byte[] earned = Upgrade(pending);
            earned[at + 4] = (byte)Commission.Reported;
            earned[at + 5] = Outfitter.JobCredit;
            Bad("lost pending flag", at, 0, earned);
            using var hand = new Walk(w.First, w.Second, saved: Seal(earned));
            Require(hand.Game.Checkpoint().AsSpan().SequenceEqual(earned), "progress changed the pending reach");
            hand.FinishReach(0);
            w.FinishReach(0);
            hand.Reload();
            Require(hand.Game[0].Commission == Commission.Reported && hand.Game[0].Credit == Outfitter.JobCredit &&
                    hand.Game[BodyId.Tideglass].Equals(w.Game[BodyId.Tideglass]) && hand.Game.Tick == w.Game.Tick &&
                    hand.Game.PaidMask == 0, "a reported commission altered lift timing, cargo or payout");
        }
    }
}

using System;
using System.IO;
using System.Security.Cryptography;
using Labyrinth.Contracts;
using Labyrinth.Session;
using Labyrinth.Simulation;
using Labyrinth.World;

namespace Labyrinth.Tests.Journey
{
    internal enum JourneyOperation { Join, Leave, Step, Reload }

    // The primary input stream excludes comparison runs from checkpoints.
    // Observers borrow the command buffer and see the result of this operation.
    internal delegate void JourneyObserver(JourneyOperation operation, int seat, ReadOnlySpan<Command> commands,
                                           Expedition game, VillageLife life, string stage);

    internal sealed class JourneyReport
    {
        internal ulong Seed, BankTick, EndTick;
        internal int Floor, Reloads, LongTicks, ShortTicks, ReverseTicks, NextDayTicks, ResidentWaitTicks, AnimalDetours;
        internal float LongMetres, ShortMetres, CountryMetres, WalkedMetres;
        internal Supplier Supplier;
        internal bool Cooperative;
    }

    internal sealed partial class JourneyDriver : IDisposable
    {
        readonly Chart chart;
        readonly byte[] digest;
        readonly Func<VillageLife, IVoyageContacts> contacts;
        readonly JourneyObserver observer;
        readonly Command[] inputs = new Command[2];
        Expedition game;
        VillageLife life;
        string stage = "Deck";
        JourneyReport report = new JourneyReport();
        Passages foot, loaded;
        float walked;
        int banks, paid;
        IIsland Site => game.Island;
        Harbor Harbor => game.Harbor;
        Works Works => Site.Works;
        Body Cargo => game[BodyId.Tideglass];
        Point Here => game[0].Position;

        JourneyDriver(Chart chart, byte[] digest, Func<VillageLife, IVoyageContacts> contacts,
                      JourneyObserver observer, byte[] saved = null, bool hunt = false)
        {
            this.chart = chart;
            this.digest = digest;
            this.contacts = contacts;
            this.observer = observer;
            Load(saved, hunt);
        }

        internal static JourneyReport[] Run(Chart chart, Func<VillageLife, IVoyageContacts> contacts,
                                            JourneyObserver observe = null, bool overnight = false)
        {
            byte[] bytes = chart.Encode();
            using var hash = SHA256.Create();
            var mounted = Surveyor.Read(bytes, chart.First.Seed);
            using var walk = new JourneyDriver(mounted, hash.ComputeHash(bytes), contacts, observe);
            walk.Join(0);
            walk.Join(1);
            JourneyReport first = walk.Sail(false, overnight);
            walk.stage = "Transfer";
            walk.Reload();
            Command next = walk.Input(0, verb: Verb.New);
            walk.Step(next);
            walk.Check(walk.game.Run == 1 && walk.game.Tick == 0 &&
                walk.Site.Seed == Rules.Successor(first.Seed), "wrong next island");
            // The first checkpoint after transfer belongs to the new landfall.
            walk.report = new JourneyReport();
            walk.Reload();
            walk.Step(next);
            walk.Check(walk.game.Run == 1 && walk.game.Tick == 1 && !walk.game.Won, "replayed departure");
            JourneyReport second = walk.Sail(true, overnight);
            walk.Check(walk.game.Hold.Count == 2 && walk.game.Hold[0] == first.Seed &&
                walk.game.Hold[1] == second.Seed, "lost trophy display");
            return new[] { first, second };
        }

        void Load(byte[] saved, bool hunt = false)
        {
            life = new VillageLife();
            game = saved == null
                ? new Expedition(chart.First, chart.Second, contacts(life), life, chartDigest: digest, hunt: hunt)
                : Expedition.Restore(saved, chart.First, chart.Second, contacts(life), life, chartDigest: digest);
        }

        void Check(bool ok, string detail)
        {
            if (ok) return;
            throw new InvalidDataException($"Island {Site.Seed} {stage}, tick {game.Tick}, seat 0 {Here} " +
                $"seat 1 {game[1].Position}, {game.Grip} at {Cargo.Position}: {detail}");
        }

        void Observe(JourneyOperation operation, int seat = -1)
        {
            observer?.Invoke(operation, seat, operation == JourneyOperation.Step ? inputs : ReadOnlySpan<Command>.Empty,
                             game, life, stage);
        }

        void Join(int seat)
        {
            game.Join(seat);
            Observe(JourneyOperation.Join, seat);
        }

        void Leave(int seat)
        {
            game.Leave(seat);
            Observe(JourneyOperation.Leave, seat);
        }

        void Reload()
        {
            byte[] saved = game.Checkpoint();
            game.Dispose();
            Load(saved);
            Check(saved.AsSpan().SequenceEqual(game.Checkpoint()), "checkpoint changed on restore");
            Check(life.Village.Tick == game.Tick && life.Village.Clock == game.Clock, "lost settlement time");
            report.Reloads++;
            Observe(JourneyOperation.Reload);
        }

        JourneyDriver Fork() => new JourneyDriver(chart, digest, contacts, null, game.Checkpoint())
        {
            loaded = loaded, foot = foot, stage = stage
        };

        Command Input(int seat, Point move = default, Point? look = null, Verb verb = Verb.None, float? tilt = null, byte? slot = null)
        {
            Sailor s = game[seat];
            var command = new Command(s.Ack + 1, move, look?.Yaw ?? s.Yaw, tilt ?? s.Pitch, verb, slot ?? s.Selected);
            Check(s.Active && command.Valid, "invalid player input");
            return command;
        }

        void Step(Command first = default, Command second = default)
        {
            inputs[0] = first;
            inputs[1] = second;
            uint prior = game.Run;
            ulong tick = game.Tick;
            Point from = Here;
            Point recoil = game.Hunt == null ? default : game.Hunt.Crew[0].Push * (1f / Rules.Hz);
            Body before = Cargo;
            bool carrying = game.Grip == Grip.Player;
            bool banked = game.Won;
            var display = game.Hold;
            uint firstAccount = game[0].Trophies, secondAccount = game[1].Trophies;
            byte receipt = game.PaidMask;
            int phase = game.Phase;
            Check(game.Step(inputs), "authority stopped");
            Observe(JourneyOperation.Step);
            Check(!game.Wipe && game[0].Active && game.Tick < 3 * Rules.Day, "lost player or exceeded time budget");
            Check(game.Tick == life.Village.Tick && game.Clock == life.Village.Clock, "village clock diverged");
            Check(game[0].Ack >= first.Sequence && game[1].Ack >= second.Sequence, "input not admitted");
            if (game.Run == prior)
            {
                if (carrying && game.Grip == Grip.Free)
                    Check(false, $"dropped cargo moving from {from}, item {before.Position} at {before.Y:F3} m, " +
                        $"feet {game[0].Y:F3} m, coffer rim {Site.Sample(Works.Chest).Y + Chest.Rim:F3} m");
                Check(game.Tick == tick + 1, "skipped fixed step");
                // A blow on the last tick can carry the sailor farther in
                // that direction. A wall can arrest some or all of it.
                Point moved = Here - from;
                float used = recoil.Squared > 0 ? Rules.Clamp(moved.Dot(recoil) / recoil.Squared, 0, 1) : 0;
                float stride = (moved - recoil * used).Length;
                float drift = Harbor.Boat(phase).Distance(Harbor.Boat(game.Phase));
                Check(stride <= 0.17f + drift && before.Position.Distance(Cargo.Position) < 0.32f,
                    "unbounded displacement");
                Body grazer = game[BodyId.Grazer];
                if (grazer.Active && MathF.Abs(grazer.Y - game[0].Y) < 0.2f)
                    Check(Here.Distance(grazer.Position) >= Mechanics.SailorRadius + Passages.GrazerRadius - 0.02f,
                        "walk intersects a moving grazer");
                if (drift == 0) walked += moved.Length;
            }

            int grants = 0, secured = 0;
            foreach (var e in game.Events)
            {
                if (e.Kind == VoyageEventKind.Paid)
                {
                    Check(e.Seat >= 0 && e.Seat < 2 && (grants & (1 << e.Seat)) == 0, "invalid payout");
                    grants |= 1 << e.Seat;
                }
                if (e.Kind == VoyageEventKind.Banked) secured++;
                Check(e.Kind != VoyageEventKind.Recovered, "cargo escaped the survey");
            }
            bool award = !banked && game.Won;
            Check(secured == (award ? 1 : 0) && grants == (award ? 3 : 0), "premature or repeated award");
            banks += secured;
            paid |= grants;
            if (game.Hunt == null)
            {
                uint count = game.Run + (game.Won ? 1u : 0u);
                Check(game.PaidMask == (game.Won ? 3 : 0) && game.Hold.Count == count && game.Hold.Visible == count &&
                    game[0].Trophies == count && game[1].Trophies == count, "crew account or display mismatch");
                if (count > 0) Check(game.Hold[0] == chart.First.Seed, "lost first trophy");
            }
            else
            {
                // A new hand can board a ship with another crew's prizes.
                // Count this seat's actual awards and keep every mount
                // until a new trophy displaces the oldest of the five.
                static uint Earn(uint n, bool won) => won && n < uint.MaxValue ? n + 1 : n;
                Check(game.Hold.Count == Earn(display.Count, award) &&
                      game.PaidMask == (game.Run == prior ? receipt | grants : 0) &&
                      game[0].Trophies == Earn(firstAccount, (grants & 1) != 0) &&
                      game[1].Trophies == Earn(secondAccount, (grants & 2) != 0),
                      "wrong payment or hunt display");
                int skip = display.Visible + secured - game.Hold.Visible;
                Check(skip == (award && display.Visible == 5 ? 1 : 0), "wrong number of mounts");
                for (int i = 0; i < game.Hold.Visible; i++)
                    Check(game.Hold[i] == (i + skip < display.Visible ? display[i + skip] : Site.Seed),
                          "a mounted trophy changed islands");
            }
            if (game.Won) Check(Cargo.On(Support.Cradle) && game.Phase == 0 &&
                Cargo.Position.Distance(Harbor.Cradle) < Mechanics.SeatTolerance &&
                MathF.Abs(Cargo.Y - Harbor.Deck - Harbor.Lip) < 0.025f, "banked without cradle contact");
        }

        void Wait(int ticks)
        {
            for (int i = 0; i < ticks; i++) Step();
        }

        void Until(Func<bool> condition, int budget, string detail)
        {
            for (int i = 0; i < budget && !condition(); i++) Step();
            Check(condition(), detail);
        }

        Command Use(UseAction expected, int seat = 0)
        {
            Interaction hint = game.Hint(seat);
            Check(hint.Action == expected, $"seat {seat} expected {expected}, offered {hint.Action}");
            int source = game.Carrier;
            Grip grip = game.Grip;
            Command use = Input(seat, verb: Verb.Use);
            if (seat == 0) Step(use); else Step(default, use);
            if (expected == UseAction.Lift || expected == UseAction.Reclaim || expected == UseAction.Pass)
            {
                int receiving = expected == UseAction.Pass ? hint.Target : seat;
                for (int tick = 1; tick < Harbor.ReachDuration; tick++)
                {
                    Check(game.ReachingSeat == receiving && game.ReachTicks == tick &&
                          game.Carrier == source && game.Grip == grip && !game.Won,
                          $"lost reach or changed ownership at {expected} tick {tick}");
                    if (tick == Harbor.ReachDuration / 2) Reload();
                    Step();
                }
                Check(game.ReachingSeat == -1 && game.ReachTicks == 0 && game.HeldBy(receiving),
                      $"missing contact after {expected}");
            }
            return use;
        }

        public void Dispose() => game.Dispose();
    }
}

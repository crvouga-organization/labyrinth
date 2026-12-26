using System;
using System.IO;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Simulation;

namespace Labyrinth.Session
{
    internal sealed class VoyageGame : IDedicatedRoomGame, IDisposable
    {
        readonly Expedition game;
        readonly VillageLife life = new VillageLife();
        readonly ContactHistory contacts = new ContactHistory();
        readonly MemoryStream buffer = new MemoryStream(4096);
        readonly BinaryWriter writer;
        readonly ActorSamples samples;
        ulong sequence;

        internal VoyageGame(RoomCharts charts, byte[] digest, byte[] saved, Func<VillageLife, IVoyageContacts> contacts,
                            bool shared = false, bool hunt = false)
        {
            game = saved == null
                ? new Expedition(charts.First, charts.Second, contacts(life), life, chartDigest: digest,
                                 hunt: hunt && RunPlan.For(charts.First) != null && RunPlan.For(charts.Second) != null)
                : Expedition.Restore(saved, charts.First, charts.Second, contacts(life), life, chartDigest: digest);
            writer = new BinaryWriter(buffer);
            if (shared) samples = new ActorSamples();
        }

        public ulong Tick => game.Tick;
        public uint Run => game.Run;
        public bool Won => game.Won;
        public bool Wipe => game.Wipe;
        public Sailor Player(int seat) => game[seat];
        public bool Participated(int seat) => game.Participated(seat);
        public void Join(int seat) => game.Join(seat);
        public void Leave(int seat) { var prior = game[DoorId.Lock]; game.Leave(seat); Capture(prior); }
        public void Forget(int seat) { var prior = game[DoorId.Lock]; game.Forget(seat); Capture(prior); }

        // An already stowing load can settle with no input. The carrier's
        // Use can also start and finish stowing in a single physics step.
        bool IDedicatedRoomGame.RequiresDurability(ReadOnlySpan<Command> inputs) =>
            Won || Wipe || game.Grip == Grip.Stowing ||
            (game.Grip == Grip.Player && inputs[game.Carrier].Action == Verb.Use);

        public void Step(ReadOnlySpan<Command> inputs)
        {
            uint run = Run;
            var prior = game[DoorId.Lock];
            if (!game.Step(inputs)) return;
            if (Run != run) { contacts.Clear(); sequence = 0; }
            Capture(prior);
            foreach (ref readonly var e in life.Village.Events)
            {
                if (samples != null && e.Cue == LifeCue.Step && !AudibleFootfall(e.Position)) continue;
                ContactKind? kind = e.Cue switch
                {
                    LifeCue.Step => ContactKind.Foot,
                    LifeCue.NetWater => ContactKind.Splash,
                    LifeCue.Greet or LifeCue.Startle or LifeCue.Bleat or LifeCue.Sing => ContactKind.Voice,
                    LifeCue.Collect => ContactKind.Grip,
                    LifeCue.Deliver or LifeCue.Rack or LifeCue.Spill => ContactKind.Release,
                    LifeCue.Grind => ContactKind.Mechanism,
                    LifeCue.Cut or LifeCue.Land or LifeCue.Peck or LifeCue.Work => ContactKind.Impact,
                    _ => null
                };
                if (kind.HasValue)
                    Add(e.Tick, kind.Value, SnapshotCodec.SourceId(e.Source, e.Id), e.Position, e.Y, e.Strength);
            }
        }

        // Audio's unscreened foot gain falls below 0.005 at 48 metres
        // (3.4 m reference distance). Preserve a step near any online sailor.
        bool AudibleFootfall(Point at)
        {
            const float range = 48;
            for (int i = 0; i < Rules.Crew; i++)
            {
                var sailor = game[i];
                if (sailor.Online && (sailor.Position - at).Squared <= range * range) return true;
            }
            return false;
        }

        // Snapshot requests can be several ticks apart. Keep a short window
        // of confirmed sounds and impulses, including a release on disconnect.
        void Capture(in Shutter prior)
        {
            contacts.Expire(Tick);
            foreach (ref readonly var e in game.Events)
            {
                ContactKind? kind = e.Kind switch
                {
                    VoyageEventKind.Foot => ContactKind.Foot,
                    VoyageEventKind.Splash => ContactKind.Splash,
                    VoyageEventKind.Impact or VoyageEventKind.Down => ContactKind.Impact,
                    VoyageEventKind.Voice or VoyageEventKind.Call or VoyageEventKind.Startled => ContactKind.Voice,
                    VoyageEventKind.CastOff or VoyageEventKind.Docked or VoyageEventKind.Dusk or
                        VoyageEventKind.Dawn => ContactKind.Bell,
                    VoyageEventKind.Bought => ContactKind.Trade,
                    VoyageEventKind.Thrust => ContactKind.Thrust,
                    VoyageEventKind.Rescued => ContactKind.Rescue,
                    VoyageEventKind.Unsealed or VoyageEventKind.Opened => ContactKind.Chest,
                    VoyageEventKind.Banked => ContactKind.Secure,
                    VoyageEventKind.Lifted or VoyageEventKind.Passed or VoyageEventKind.Claimed or
                        VoyageEventKind.BarrelHeld or VoyageEventKind.FruitTaken => ContactKind.Grip,
                    VoyageEventKind.Dropped or VoyageEventKind.BarrelReleased or
                        VoyageEventKind.FruitDropped => ContactKind.Release,
                    VoyageEventKind.PanChanged or VoyageEventKind.PlateChanged or VoyageEventKind.Caught or
                        VoyageEventKind.Pawl or VoyageEventKind.Pump or VoyageEventKind.Moving or
                        VoyageEventKind.Stopped or VoyageEventKind.Stowing or VoyageEventKind.WeightReset =>
                        ContactKind.Mechanism,
                    VoyageEventKind.Hit => ContactKind.Hit,
                    VoyageEventKind.Struck => ContactKind.Struck,
                    VoyageEventKind.Felled => ContactKind.Felled,
                    VoyageEventKind.Growl => ContactKind.Growl,
                    VoyageEventKind.Tell => ContactKind.Tell,
                    VoyageEventKind.Burst => ContactKind.Burst,
                    VoyageEventKind.Chimed => ContactKind.Chime,
                    VoyageEventKind.Gained or VoyageEventKind.Used => ContactKind.Gain,
                    VoyageEventKind.Broke => ContactKind.Break,
                    VoyageEventKind.Spiked => ContactKind.Spikes,
                    VoyageEventKind.Clicked => ContactKind.Click,
                    VoyageEventKind.Woke => ContactKind.Wake,
                    _ => null
                };
                if (!kind.HasValue) continue;
                // Footsteps use speed in m/s attenuated by wraps, impacts N s, voice percent. Fixed levels
                // are for discrete actions that do not measure sound pressure.
                float level = e.Kind switch
                {
                    VoyageEventKind.Foot => e.Value / 5,
                    VoyageEventKind.Splash => 0.25f + e.Value / 6,
                    VoyageEventKind.Voice or VoyageEventKind.Call => e.Value / 100,
                    VoyageEventKind.Impact => e.Value / 180,
                    VoyageEventKind.Thrust => e.Value / 100,
                    VoyageEventKind.PanChanged or VoyageEventKind.Moving or VoyageEventKind.Stopped or
                        VoyageEventKind.Caught when e.Target == (int)DoorId.Lock && e.Seat < 0 =>
                        LockLevel(e, game.Island.Works, prior, game[DoorId.Lock]),
                    VoyageEventKind.Hit or VoyageEventKind.Struck or VoyageEventKind.Felled or VoyageEventKind.Growl or
                        VoyageEventKind.Tell or VoyageEventKind.Burst or VoyageEventKind.Chimed or VoyageEventKind.Broke or
                        VoyageEventKind.Spiked or VoyageEventKind.Clicked => e.Value / 100,
                    VoyageEventKind.Banked or VoyageEventKind.Woke => 1,
                    _ => 0.7f
                };
                bool resident = e.Kind == VoyageEventKind.Claimed ||
                                (e.Kind == VoyageEventKind.Voice && e.Target >= 0);
                // Foes and bells say which one. Anything else names a seat.
                bool other = kind is ContactKind.Growl or ContactKind.Tell or ContactKind.Chime;
                int source = resident || other ? e.Target : e.Seat;
                Add(e.Tick, kind.Value, source, e.At, e.Y, level);
            }
        }

        // The solver has already measured support in kg and resolved the leaf
        // in m/s. Give the listener its two bearings, leaving hearing in the
        // world and the number and identity of confirmed strikes unchanged.
        internal static float LockLevel(in VoyageEvent e, in Works works, in Shutter before, in Shutter after)
        {
            if (e.Kind == VoyageEventKind.PanChanged && e.At.Equals(works.Pan))
            {
                // A released bed recoils more quietly than it takes weight.
                // Approximate the blow by the change of support and how
                // tightly the remaining load seats the deck against the iron.
                float delta = e.Value - before.Load;
                float blow = MathF.Sqrt(MathF.Min(1, MathF.Abs(delta) / Mechanics.SailorKg));
                float seated = MathF.Min(1, e.Value / (Mechanics.SailorKg + Mechanics.BallastKg));
                return blow * (delta > 0 ? .30f + .70f * seated : .25f + .12f * seated);
            }
            if (!e.At.Equals(works.Lock.Center)) return .7f;
            if (e.Kind == VoyageEventKind.Caught) return 1;
            if (e.Kind == VoyageEventKind.Moving)
            {
                float impulse = MathF.Abs(after.Speed - before.Speed) / (Rules.Seconds * Mechanics.Gravity);
                return .20f + .70f * MathF.Sqrt(MathF.Min(1, impulse));
            }
            if (e.Kind != VoyageEventKind.Stopped) return .7f;
            // Full impact at 1 m/s. The spring can settle short without
            // striking the sill. A falling leaf may also meet a body first.
            float impact = MathF.Min(1, MathF.Abs(before.Speed));
            if (after.Lift > Mechanics.Bevel && after.Stop < Mechanics.LockTravel)
                return before.Speed < 0 ? .24f + .42f * impact : .24f;
            return .64f + .36f * impact;
        }

        void Add(ulong tick, ContactKind kind, int source, Point at, float y, float strength)
        {
            // Merge both producers in the authority's fixed order. Reserve
            // enough sequence numbers for every simultaneous village and crew event.
            sequence = Math.Max(sequence + 1, tick << 10);
            if ((sequence >> 10) != tick) throw new InvalidDataException("Contact sequence exhausted.");
            contacts.Add(new PlayContact(tick, sequence, kind, source, at, y, Rules.Clamp(strength, 0, 1)));
        }

        public byte[] Snapshot()
        {
            // The room retains the previous frame for each delta baseline.
            // Reuse the scratch buffer, then publish a separate immutable copy.
            buffer.SetLength(0);
            SnapshotCodec.Write(writer, game, life.Village, contacts, samples);
            return buffer.ToArray();
        }

        public byte[] Checkpoint() => game.Checkpoint();
        public void Dispose()
        {
            try { game.Dispose(); }
            finally { writer.Dispose(); }
        }
    }
}

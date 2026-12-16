using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Simulation;

namespace Labyrinth.Session
{
    internal sealed class VoyageGame : IRoomGame, IDisposable
    {
        readonly Expedition game;
        readonly VillageLife life = new VillageLife();
        readonly List<PlayContact> contacts = new List<PlayContact>();
        ulong sequence;
        internal const int ContactLimit = 512, ContactTicks = 6;

        internal VoyageGame(RoomCharts charts, byte[] digest, byte[] saved, Func<VillageLife, IVoyageContacts> contacts)
        {
            game = saved == null
                ? new Expedition(charts.First, charts.Second, contacts(life), life, chartDigest: digest)
                : Expedition.Restore(saved, charts.First, charts.Second, contacts(life), life, chartDigest: digest);
        }

        public ulong Tick => game.Tick;
        public uint Run => game.Run;
        public bool Won => game.Won;
        public bool Wipe => game.Wipe;
        public Sailor Player(int seat) => game[seat];
        public bool Participated(int seat) => game.Participated(seat);
        public void Join(int seat) => game.Join(seat);
        public void Leave(int seat) { game.Leave(seat); Capture(); }
        public void Forget(int seat) { game.Forget(seat); Capture(); }

        public void Step(ReadOnlySpan<Command> inputs)
        {
            uint run = Run;
            if (!game.Step(inputs)) return;
            if (Run != run) { contacts.Clear(); sequence = 0; }
            Capture();
            foreach (ref readonly var e in life.Village.Events)
            {
                ContactKind? kind = e.Cue switch
                {
                    LifeCue.Step => ContactKind.Foot,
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

        // Snapshot requests can be several ticks apart. Keep a short window
        // of confirmed sounds and impulses, including a release on disconnect.
        void Capture()
        {
            int expired = 0;
            while (expired < contacts.Count && Tick - contacts[expired].Tick >= ContactTicks) expired++;
            if (expired > 0) contacts.RemoveRange(0, expired);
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
                    _ => null
                };
                if (!kind.HasValue) continue;
                // Speeds in m/s, impact in N s, voice in percent. Fixed levels
                // are for discrete actions that do not measure sound pressure.
                float level = e.Kind switch
                {
                    VoyageEventKind.Foot => e.Value / 5,
                    VoyageEventKind.Splash => 0.25f + e.Value / 6,
                    VoyageEventKind.Voice or VoyageEventKind.Call => e.Value / 100,
                    VoyageEventKind.Impact => e.Value / 180,
                    VoyageEventKind.Banked => 1,
                    _ => 0.7f
                };
                int source = e.Kind == VoyageEventKind.Claimed ? e.Target : e.Seat;
                Add(e.Tick, kind.Value, source, e.At, e.Y, level);
            }
        }

        void Add(ulong tick, ContactKind kind, int source, Point at, float y, float strength)
        {
            if (contacts.Count == ContactLimit) contacts.RemoveAt(0);
            // Merge both producers in the authority's fixed order. Reserve
            // enough sequence numbers for every simultaneous village and crew event.
            sequence = Math.Max(sequence + 1, tick << 10);
            contacts.Add(new PlayContact(tick, sequence, kind, source, at, y, Rules.Clamp(strength, 0, 1)));
        }

        public byte[] Snapshot() => SnapshotCodec.Write(game, life.Village, contacts);
        public byte[] Checkpoint() => game.Checkpoint();
        public void Dispose() => game.Dispose();
    }
}

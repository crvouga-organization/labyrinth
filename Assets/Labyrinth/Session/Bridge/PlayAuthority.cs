using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Labyrinth.Contracts;
using Labyrinth.Simulation;
using Labyrinth.World;

namespace Labyrinth.Session
{
    // Bound once at Unity startup, before any launcher requests. The transport
    // must check content even in a validation build with no release number.
    internal sealed class SessionRuntime
    {
        internal readonly Func<VillageLife, IVoyageContacts> Contacts;
        internal readonly string Collection, IndexSha256;
        internal readonly byte[] Content;
        internal readonly PlayBuild Build;
        internal readonly bool AllowLoopback;

        internal SessionRuntime(PlayBuild identity, string collection, string indexSha256,
                                Func<VillageLife, IVoyageContacts> contacts, bool allowLoopback)
        {
            if (identity.Id < 0 || identity.Protocol != Rules.Protocol || identity.Generator != Rules.Generator ||
                identity.Schema != Rules.Schema || identity.Content?.Length != 64 || identity.Revision?.Length != 40 ||
                indexSha256?.Length != 64)
                throw new InvalidDataException("Incompatible game build.");
            foreach (char c in identity.Revision + identity.Content + indexSha256)
                if (!(c >= '0' && c <= '9' || c >= 'a' && c <= 'f'))
                    throw new InvalidDataException("Invalid game identity.");
            Content = new byte[32];
            for (int i = 0; i < Content.Length; i++)
                Content[i] = byte.Parse(identity.Content.Substring(2 * i, 2), NumberStyles.HexNumber,
                                        CultureInfo.InvariantCulture);
            Build = identity.Id == 0 ? default : identity;
            Collection = collection;
            IndexSha256 = indexSha256;
            Contacts = contacts ?? throw new ArgumentNullException(nameof(contacts));
            AllowLoopback = allowLoopback;
        }

        internal void VerifyAuthority(PlayBuild observed)
        {
            if (Build.Id > 0 && (Build.Id != observed.Id ||
                !string.Equals(Build.Revision, observed.Revision, StringComparison.Ordinal)))
                throw new RoomDeniedException(RoomDenial.Update);
            RoomWire.ValidateBuild(observed, Content);
        }
    }

#if !UNITY_WEBGL || UNITY_EDITOR
    // Each trial owns one in-memory checkpoint. A bundled room must never
    // publish a new survey or share a save with the next launch.
    internal sealed class TrialStore : IRoomStore
    {
        byte[] checkpoint;
        public byte[] ReadCheckpoint() => checkpoint;
        public void WriteCheckpoint(byte[] bytes) => checkpoint = bytes;
        public byte[] ReadChart() => null;
        public void PublishChart(byte[] bytes) => throw new InvalidOperationException("A trial uses installed islands.");
    }

    internal sealed class PlayAuthority : IDisposable
    {
        readonly VoyageGame game;
        internal readonly RoomAuthority Room;
        internal ulong Tick => game.Tick;
        internal readonly RoomCharts Charts;

        // Read one immutable starting point on the creation worker. Subsequent
        // publications go straight to the original store and retain its fencing.
        class Admission : IRoomStore
        {
            protected readonly IRoomStore store;
            byte[] checkpoint, original;
            internal Admission(IRoomStore store) => this.store = store;

            internal (RoomCharts charts, RoomChart installed, byte[] bytes) Prepare(
                ulong? seed, SessionRuntime runtime, IProgress<PlayProgress> progress, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                checkpoint = store.ReadCheckpoint();
                RoomChart installed = null;
                byte[] bytes;
                if (seed.HasValue)
                {
                    original = store.ReadChart();
                    if (original == null && checkpoint != null)
                        throw new InvalidDataException("Missing saved room chart.");
                    int stage = 0;
                    void Phase(string phase) => progress?.Report(new PlayProgress(phase, Math.Min(0.74f, 0.1f + ++stage * 0.02f)));
                    bytes = original ?? Surveyor.Create(seed.Value, Phase, token).Encode();
                }
                else
                {
                    ulong? prior = checkpoint == null ? null : RoomSave.Decode(checkpoint).Seed;
                    installed = RoomCharts.Installed(runtime.Collection, prior, runtime.IndexSha256);
                    bytes = installed.Data;
                }
                token.ThrowIfCancellationRequested();
                progress?.Report(new PlayProgress("Checking both landfalls", 0.78f));
                var charts = RoomCharts.Read(seed ?? installed.Seed, bytes, !seed.HasValue);
                return (charts, installed, bytes);
            }

            public byte[] ReadCheckpoint() => Interlocked.Exchange(ref checkpoint, null);
            public byte[] ReadChart() => Interlocked.Exchange(ref original, null);
            public void PublishChart(byte[] bytes) => store.PublishChart(bytes);
            public void WriteCheckpoint(byte[] bytes) => store.WriteCheckpoint(bytes);
        }

        sealed class HostedAdmission : Admission, IRoomClaims
        {
            internal HostedAdmission(IRoomStore store) : base(store) { }
            public bool Claim(uint run, byte[] ticket) => ((IRoomClaims)store).Claim(run, ticket);
        }

        internal static async Task<PlayAuthority> OpenAsync(SessionRuntime runtime, IRoomStore store, ulong? seed,
            IProgress<PlayProgress> progress, CancellationToken token)
        {
            Admission data = store is IRoomClaims ? new HostedAdmission(store) : new Admission(store);
            var prepared = await Task.Run(() => data.Prepare(seed, runtime, progress, token), token);
            token.ThrowIfCancellationRequested();
            progress?.Report(new PlayProgress("Preparing the expedition", 0.86f));
            // Resume on the caller's Unity synchronization context. Every ECS
            // world operation, including recovery and disposal, stays here.
            return new PlayAuthority(runtime, data, seed, prepared.charts, prepared.installed, prepared.bytes,
                                     !(store is SoloProfile || store is TrialStore));
        }

        PlayAuthority(SessionRuntime runtime, IRoomStore store, ulong? seed, RoomCharts charts,
                      RoomChart installed, byte[] bytes, bool shared)
        {
            Charts = charts;
            VoyageGame mounted = null;
            void Verify(ulong id, byte[] data)
            {
                if (id != charts.First.Seed || !data.AsSpan().SequenceEqual(bytes))
                    throw new InvalidDataException("The mounted island differs from the room.");
            }

            try
            {
                Room = RoomAuthority.Open(store, seed, _ => bytes, Verify,
                    (chart, saved) => mounted = new VoyageGame(charts, chart.Digest.ToArray(), saved, runtime.Contacts, shared, hunt: true),
                    _ => installed, runtime.Content, build: runtime.Build);
                game = mounted;
            }
            catch { mounted?.Dispose(); throw; }
        }

        public void Dispose()
        {
            try { Room.Dispose(); }
            finally { game.Dispose(); }
        }
    }
#endif
}

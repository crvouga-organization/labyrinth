using System;

namespace Labyrinth.Contracts
{
    public enum PlayMode : byte { Create, Continue, Join }

    // Identity observed in the authority exchange. Id zero is an unversioned
    // development session and cannot acknowledge an installed trial.
    public readonly struct PlayBuild
    {
        public readonly long Id;
        public readonly string Revision, Content;
        public readonly int Protocol, Generator, Schema;
        public PlayBuild(long id, string revision, int protocol, string content, int generator, int schema)
        {
            Id = id; Revision = revision; Protocol = protocol; Content = content;
            Generator = generator; Schema = schema;
        }
    }

    // The profile ID is an opaque key returned by the session, never a path or a seed.
    // A second Create with the same seed starts a separate history.
    public sealed class PlayRequest
    {
        public readonly PlayMode Mode;
        public readonly ulong Seed;
        public readonly string ProfileId, Room;
        // Only from a private file. Never include in a URL, command line, receipt or log.
        public readonly string Ticket;

        PlayRequest(PlayMode mode, ulong seed, string profileId, string room, string ticket)
        {
            Mode = mode; Seed = seed; ProfileId = profileId; Room = room; Ticket = ticket;
        }

        public static PlayRequest Create(ulong seed) => new PlayRequest(PlayMode.Create, seed, null, null, null);
        public static PlayRequest Continue(string profileId) =>
            new PlayRequest(PlayMode.Continue, 0, profileId ?? throw new ArgumentNullException(nameof(profileId)), null, null);
        public static PlayRequest Join(string room, string ticket = null) =>
            new PlayRequest(PlayMode.Join, 0, null, room ?? throw new ArgumentNullException(nameof(room)), ticket);
    }

    public readonly struct PlayProfile
    {
        public readonly string Id, Name;
        public readonly ulong? Seed; // null for a returning crew on the original collection
        public PlayProfile(string id, string name, ulong? seed)
        {
            Id = id; Name = name; Seed = seed;
        }
    }

    public readonly struct PlayProgress
    {
        public readonly string Phase; // Short, safe to display. No paths, endpoints or credentials.
        public readonly float Fraction; // 0..1 over the whole operation
        public PlayProgress(string phase, float fraction) { Phase = phase; Fraction = fraction; }
    }

    // Use this exception only for messages suitable for the player. Other failures
    // are reported generically to keep transport and filesystem details private.
    public sealed class PlayException : Exception
    {
        public PlayException(string message) : base(message) { }
    }

    // Main thread. Open returns a seated snapshot. Each 30 Hz input tick presents
    // one command, even when unfocused (neutral). A remote session may repeat
    // its last snapshot until a newer one arrives. Never block on a round trip.
    // Dispose relinquishes the seat and closes the local checkpoint.
    public interface IPlaySession : IDisposable
    {
        PlaySnapshot Snapshot { get; }
        void Advance(Command input);
    }

    // Local only. The profile key is never part of the shared snapshot.
    public interface IProfileSession : IPlaySession
    {
        string ProfileId { get; }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Labyrinth.Contracts;

namespace Labyrinth.Session
{
    // One decoder per connection. RoomGuest reads the welcome before returning
    // the admitted client, so select the private seat only after that exchange.
    internal sealed class SessionViews
    {
        readonly PlayOffer[][] offers = new PlayOffer[Rules.Crew][];
        readonly ActorMotion motion = new ActorMotion();
        readonly List<PlayContact> pending = new List<PlayContact>();
        PlaySnapshot decoded, latest, presented;
        ulong heard;
        internal RoomCharts Charts;

        internal void Read(RoomFrame frame) => decoded = SnapshotCodec.Read(frame, Charts, offers, motion);

        internal async Task ReadWelcome(RoomFrame frame, CancellationToken token) =>
            decoded = await SnapshotCodec.ReadWelcome(frame, Charts, offers, motion, token);

        internal PlaySnapshot Take(RoomClient client)
        {
            PlaySnapshot view = decoded;
            decoded = null;
            int seat = client.Seat;
            if (view == null || (uint)seat >= Rules.Crew || !view.Crew[seat].Online ||
                view.Crew[seat].Ack != client.Frame.Ack)
                throw new InvalidDataException("The room did not confirm this seat.");
            view.Seat = seat;
            view.Authority = client.Authority;
            view.Offers = Array.AsReadOnly(offers[seat]);
            return view;
        }

        internal void Publish(PlaySnapshot view)
        {
            // A line of replies can arrive between two display frames. Keep
            // all new cues, including those outside the last reply's window.
            lock (pending)
            {
                bool joining = latest == null;
                if (joining || latest.Run != view.Run)
                {
                    heard = 0;
                    pending.Clear();
                }
                for (int i = 0; i < view.Contacts.Count; i++)
                {
                    var cue = view.Contacts[i];
                    if (cue.Sequence <= heard) continue;
                    heard = cue.Sequence;
                    if (joining && cue.Tick < view.Tick) continue;
                    if (pending.Count == ContactHistory.Limit) pending.RemoveAt(0);
                    pending.Add(cue);
                }
                Volatile.Write(ref latest, view);
            }
        }

        // Only the game thread presents. Suppress duplicate contacts from the
        // sliding window without mutating either previously displayed frame.
        internal PlaySnapshot Current
        {
            get
            {
                PlaySnapshot view = Volatile.Read(ref latest);
                if (ReferenceEquals(view, presented)) return presented;
                lock (pending)
                {
                    view = latest;
                    view.Contacts = pending.Count == 0 ? Array.Empty<PlayContact>() : Array.AsReadOnly(pending.ToArray());
                    pending.Clear();
                    return presented = view;
                }
            }
        }
    }
}

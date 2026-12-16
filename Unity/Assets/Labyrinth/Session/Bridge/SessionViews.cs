using System;
using System.IO;
using System.Threading;
using Labyrinth.Contracts;

namespace Labyrinth.Session
{
    // One decoder per connection. RoomGuest reads the welcome before returning
    // the admitted client, so select the private seat only after that exchange.
    internal sealed class SessionViews
    {
        readonly PlayOffer[][] offers = new PlayOffer[Rules.Crew][];
        PlaySnapshot decoded, latest, presented;
        ulong heard;
        internal RoomCharts Charts;

        internal void Read(RoomFrame frame) => decoded = SnapshotCodec.Read(frame, Charts, offers);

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

        internal void Publish(PlaySnapshot view) => Volatile.Write(ref latest, view);

        // Only the game thread presents. Suppress duplicate contacts from the
        // sliding window without mutating either previously displayed frame.
        internal PlaySnapshot Current
        {
            get
            {
                PlaySnapshot view = Volatile.Read(ref latest);
                if (ReferenceEquals(view, presented)) return presented;
                bool fresh = presented == null || presented.Run != view.Run;
                if (fresh) heard = 0;
                var contacts = view.Contacts;
                int first = 0;
                while (first < contacts.Count && (contacts[first].Sequence <= heard ||
                       (presented == null && contacts[first].Tick < view.Tick))) first++;
                if (contacts.Count != 0) heard = Math.Max(heard, contacts[contacts.Count - 1].Sequence);
                if (first == contacts.Count) view.Contacts = Array.Empty<PlayContact>();
                else if (first != 0)
                {
                    var unseen = new PlayContact[contacts.Count - first];
                    for (int i = 0; i < unseen.Length; i++) unseen[i] = contacts[i + first];
                    view.Contacts = Array.AsReadOnly(unseen);
                }
                return presented = view;
            }
        }
    }
}

using System;
using Labyrinth.Contracts;

namespace Labyrinth.Life
{
    public sealed partial class Village
    {
        // The aisle holds the feet. Look, listen and speak from the
        // corresponding place further back on the bench.
        bool Guest(in Resident r, out DiningPlace place)
        {
            if (hall != null && r.Errand == Errand.Pastime && r.Job is Job.Sit or Job.Drink &&
                r.LoadKg == 0 && !r.Moving)
                foreach (var seat in hall.Places)
                    if (r.Destination.Equals(seat.At) && r.Position.Distance(seat.At) < .05f &&
                        Point.Forward(r.Yaw).Dot(seat.Facing) > .995f)
                    {
                        place = seat;
                        return true;
                    }
            place = default;
            return false;
        }

        static float Eyes(in Resident guest, in DiningPlace place) =>
            TableSetting.Eyes(place, guest.Y, guest.Identity.Height);

        int Company(in Resident r, in DiningPlace seat, out DiningPlace place)
        {
            float eyes = Eyes(r, seat);
            for (int i = households; i < before.Length; ++i)
            {
                ref readonly var other = ref before[i];
                if (i == r.Id || !Guest(other, out place) || place.At.Equals(seat.At)) continue;
                if (ground.Visible(seat.Seat, eyes, place.Seat, Eyes(other, place))) return i;
            }
            place = default;
            return -1;
        }

        // The innkeeper sees litres in the kitchen. A visiting member
        // of the family sees the helpings at their own place. One is
        // theirs. A second can go to a neighbour once. No water set
        // aside for cooked meals goes into the common jug.
        const int Inn = (int)Errand.Inn;
        static int Helpings(Mind guest)
        {
            // An earlier jug recorded only the spare. Hand it over
            // once, even if the neighbour takes their turn first.
            if (guest.Visit)
            {
                guest.Visit = false;
                guest.Seen[Inn] = 2;
            }
            return guest.Seen[Inn];
        }

        bool DrawWater(in Resident r, Mind m, int neighbour)
        {
            if (neighbour >= 0 && Helpings(minds[neighbour]) == 2)
            {
                minds[neighbour].Seen[Inn] = m.Seen[Inn] = 1;
                return true;
            }
            int portions = Inventory(Errand.Inn, Goods.Fish) + Inventory(Errand.Inn, Goods.Meal);
            if (Inventory(Errand.Inn, Goods.Water) <= Math.Max(2, portions)) return false;
            --stores[Inn, (int)Goods.Water];
            m.Seen[Inn] = 2;
            Cue(Source.Resident, r.Id, LifeCue.Drink, r.Motion, .23f, 1, Goods.Water);
            return true;
        }

        bool Hears(in DiningPlace place, in Resident r, in Sailor s)
        {
            if (!s.Active || Beside(place.Seat, place.At, s.Position) < .62f) return false;
            Point delta = place.Seat - s.Position;
            float h = s.Y - r.Y;
            if (delta.Squared + h * h >= Harbor.Reach * Harbor.Reach ||
                Point.Forward(s.Yaw).Dot(delta) <= .5f * delta.Length) return false;
            return ground.Visible(place.Seat, Eyes(r, place),
                                  s.Position, s.Y + 1.4f);
        }

        void TableVoice(in Resident r, Mind m, in DiningPlace place, int listener, Point toward)
        {
            bool familiar = Greet(m, listener);
            m.Attention = toward;
            m.Glance = Math.Max(m.Glance, Hz + 6);
            Sound(Source.Resident, r.Id, LifeCue.Greet, place.Seat,
                  r.Y + TableSetting.Voice(place, r.Identity.Height), familiar ? .26f : .39f);
        }

        void Listen(Mind m, int speaker, Point toward)
        {
            m.Alarm = true;
            m.Partner = speaker;
            m.Attention = toward;
            m.LastAlarm = Tick;
            m.Glance = Hz + 1;
        }

        static void LeaveTable(Mind m)
        {
            m.Seen[Inn] = 0;
            m.Visit = m.Alarm = false;
            m.Glance = 0;
        }

        // A keeper can acknowledge an empty cup from the bar. Follow the
        // actual returning hand, not a meal time or a customer's arrival.
        bool AcrossBar(in Resident host, in Resident guest, in DiningPlace place)
        {
            if (host.Errand != Errand.Inn || host.LoadKg > 0 || host.Job is not (Job.Tend or Job.Greet) ||
                host.Position.Distance(hall.Room.Host) > .05f) return false;
            Point to = place.Seat - host.Position;
            float gap = to.Length;
            if (gap > 9 - Weather.Rain || to.Dot(Point.Forward(host.Yaw)) < -.1f * gap ||
                to.Dot(place.Facing) > .1f * gap) return false;
            return ground.Visible(host.Position, TableSetting.StandingEyes(host.Y, host.Identity.Height),
                                  place.Seat, Eyes(guest, place));
        }

        // Leave the conversation to a visitor the keeper can see at
        // the table, even if they are between a question and a reply.
        bool InCompany(in Resident host, in DiningPlace place)
        {
            foreach (var sailor in visitors)
            {
                if (!sailor.Active || place.Seat.Distance(sailor.Position) > Harbor.Reach ||
                    MathF.Abs(sailor.Y - host.Y) > 1.4f) continue;
                if (ground.Visible(host.Position, host.Y + .86f * host.Identity.Height,
                                   sailor.Position, sailor.Y + 1.4f)) return true;
            }
            return false;
        }

        bool EmptyCup(ref Resident host, Mind m)
        {
            if (host.Job != Job.Tend || m.Work < 2 * Hz || m.Glance > 0 ||
                host.LoadKg > 0 || host.Moving || Tick < m.Cooldown) return false;
            for (int i = households; i < before.Length; ++i)
            {
                ref readonly var guest = ref before[i];
                if (guest.Job != Job.Drink || guest.Phase < .94f || !Guest(guest, out var place)) continue;
                var listener = minds[i];
                if (listener.Glance > 0 || listener.Work < 3 * Hz ||
                    Homeward(guest, listener, guest.Position, 17) ||
                    !AcrossBar(host, guest, place) || InCompany(host, place)) continue;
                bool familiar = Greet(m, i);
                m.Glance = 2 * Hz - 1;
                m.Attention = place.Seat;
                Pause(ref host, m, Job.Greet, m.Attention);
                Sound(Source.Resident, host.Id, LifeCue.Greet, host.Position,
                      host.Y + .86f * host.Identity.Height, familiar ? .34f : .42f);
                Listen(listener, host.Id, host.Position);
                return true;
            }
            return false;
        }

        // Look first, finish swallowing and give the other person a full
        // second to speak. If they leave or turn away the invitation ends.
        void TableTalk(in Resident r, Mind m, in DiningPlace place, int other, in DiningPlace beside)
        {
            if (m.Work < Hz * 2 || Homeward(r, m, r.Position, 16))
            {
                m.Alarm = false;
                m.Glance = 0;
                return;
            }
            for (int i = 0; i < visitors.Length; ++i)
            {
                ref readonly var s = ref visitors[i];
                if (!calls[i] || !Hears(place, r, s)) continue;
                if (other >= 0 && Hears(beside, before[other], s))
                {
                    float gap = s.Position.Distance(place.Seat) - s.Position.Distance(beside.Seat);
                    if (gap > 0 || gap == 0 && other < r.Id) continue;
                }
                // The other table guest might already be getting ready
                // to answer us. The caller has the floor now.
                if (other >= 0 && minds[other].Partner == r.Id && minds[other].Alarm)
                {
                    minds[other].Alarm = false;
                    minds[other].Glance = 0;
                }
                Listen(m, people.Length + i, s.Position);
                break;
            }
            if (m.Glance > 0)
            {
                int crew = m.Partner - people.Length;
                if ((uint)crew < visitors.Length && Hears(place, r, visitors[crew]))
                    m.Attention = visitors[crew].Position;
                else if (other >= 0 && other == m.Partner) m.Attention = beside.Seat;
                else if (m.Partner == hall.Keeper && people[hall.Keeper].Job == Job.Greet &&
                         minds[hall.Keeper].Partner == r.Id && AcrossBar(people[hall.Keeper], r, place))
                    m.Attention = people[hall.Keeper].Position;
                else
                {
                    m.Glance = 0;
                    m.Alarm = false;
                    return;
                }
                if (m.Alarm && Tick - m.LastAlarm >= Hz)
                {
                    // A raised cup has to clear the lips first.
                    if (r.Phase > 0 && r.Phase < .86f) { m.Glance = 1; return; }
                    TableVoice(r, m, place, m.Partner, m.Attention);
                }
                --m.Glance;
                return;
            }
            if (other < 0 || r.Phase > 0 || Tick < m.Cooldown ||
                Rules.Stream(m.Random, Tick) % (ulong)(4 * Hz) != 0) return;
            Mind guest = minds[other];
            if (guest.Glance > 0 || guest.Work < 3 * Hz || guest.Work >= Spell(Pastime.Tavern, guest) - Hz ||
                before[other].Phase > 0 || people[other].Phase > 0 ||
                Homeward(before[other], guest, before[other].Position, 17)) return;
            TableVoice(r, m, place, other, beside.Seat);
            m.Glance = 2 * Hz; // stay turned for the answer
            Listen(guest, r.Id, place.Seat);
        }

        void AtSupper(ref Resident r, Mind m, in DiningPlace place)
        {
            // Older visits used Drink both for idle motion and for a
            // finished cup. Without a known portion leave the cup down
            // and close that order. Never pour or debit it a second time.
            bool drinking = r.Job == Job.Drink;
            float sip = drinking && Helpings(m) > 0 ? r.Phase : 0;
            if (drinking && m.Seen[Inn] == 0) m.Seen[Inn] = 1;
            bool ready = Guest(r, out _) && m.Work < Spell(Pastime.Tavern, m) - Hz;
            int other = Company(r, place, out var beside);
            bool time = m.Work > 5 * Hz && !Homeward(r, m, r.Position, 19);
            bool first = m.Seen[Inn] == 0 && ready && time && m.Glance == 0 && (Tick + (ulong)r.Id) % Hz == 0 &&
                         DrawWater(r, m, other);
            if (sip > 0)
            {
                sip += 1f / (4 * Hz);
                if (sip >= 1) sip = 0;
            }
            // One measured helping, one reach, one empty cup back.
            // The guest can keep their place and talk after the last sip.
            Pause(ref r, m, first || sip > 0 ? Job.Drink : Job.Sit, place.At + place.Facing);
            r.Motion.Phase = first ? 1f / (4 * Hz) : sip;
            if (!ready) return;
            TableTalk(r, m, place, other, beside);
            if (m.Glance > 0) r.Motion.Gaze = m.Attention;
        }
    }
}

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

        int Company(in Resident r, in DiningPlace seat, out DiningPlace place)
        {
            float eyes = r.Y + TableSetting.Voice(seat, r.Identity.Height) + .06f;
            for (int i = households; i < before.Length; ++i)
            {
                ref readonly var other = ref before[i];
                if (i == r.Id || !Guest(other, out place) || place.At.Equals(seat.At)) continue;
                if (ground.Visible(seat.Seat, eyes, place.Seat,
                                   other.Y + TableSetting.Voice(place, other.Identity.Height) + .06f)) return i;
            }
            place = default;
            return -1;
        }

        // One litre from the common kitchen serves a guest and at
        // most one companion. Visit remembers the spare portion across
        // a save. Never tap the water already needed for cooked meals.
        bool DrawWater(ref Resident r, Mind m, int neighbour)
        {
            if (neighbour >= 0 && people[neighbour].Job == Job.Drink && minds[neighbour].Visit)
            {
                minds[neighbour].Visit = false;
                return true;
            }
            int portions = Inventory(Errand.Inn, Goods.Fish) + Inventory(Errand.Inn, Goods.Meal);
            if (Inventory(Errand.Inn, Goods.Water) <= Math.Max(2, portions)) return false;
            --stores[(int)Errand.Inn, (int)Goods.Water];
            m.Visit = true;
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
            return ground.Visible(place.Seat, r.Y + TableSetting.Voice(place, r.Identity.Height) + .06f,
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
            m.Visit = m.Alarm = false;
            m.Glance = 0;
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
            bool served = r.Job == Job.Drink;
            float sip = served ? r.Phase : 0;
            bool ready = Guest(r, out _) && m.Work < Spell(Pastime.Tavern, m) - Hz;
            int other = Company(r, place, out var beside);
            bool time = m.Work > 5 * Hz && !Homeward(r, m, r.Position, 19);
            bool first = !served && ready && time && m.Glance == 0 && (Tick + (ulong)r.Id) % Hz == 0 &&
                         DrawWater(ref r, m, other);
            Pause(ref r, m, served || first ? Job.Drink : Job.Sit, place.At + place.Facing);
            if (sip > 0)
            {
                sip += 1f / (4 * Hz);
                if (sip >= 1) sip = 0;
            }
            // One measured helping, one reach, one empty cup back.
            // The guest can keep their place and talk after the last sip.
            r.Motion.Phase = first ? 1f / (4 * Hz) : sip;
            if (!ready) return;
            TableTalk(r, m, place, other, beside);
            if (m.Glance > 0) r.Motion.Gaze = m.Attention;
        }
    }
}

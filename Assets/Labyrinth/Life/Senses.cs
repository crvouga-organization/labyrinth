using System;
using Labyrinth.Contracts;

namespace Labyrinth.Life
{
    public sealed partial class Village
    {
        bool Seen(Resident r, Point at, float y, float range)
        {
            Point delta = at - r.Position;
            float d = delta.Length;
            return d < range && (d < 1.28f || delta.Dot(Point.Forward(r.Yaw)) > d * 0.16f) &&
                   ground.Visible(r.Position, r.Y + 1.45f, at, y);
        }

        // Nearby calls interrupt even a full basket. Turning one's back on a
        // glance ends an exchange. A wall or crest blocks new observations.
        bool React(ref Resident r, Mind m)
        {
            if (m.LastAlarm == 0 || Tick - m.LastAlarm >= 2 * Hz)
            {
                for (int i = 0; i < visitors.Length; i++)
                {
                    Sailor s = visitors[i];
                    if (!s.Active || !(calls[i] || s.Voice >= 68) ||
                        s.Position.Distance(r.Position) >= 9 - Weather.Rain ||
                        !ground.Visible(r.Position, r.Y + 1.4f, s.Position, s.Y + 1.4f)) continue;
                    m.Partner = people.Length + i;
                    m.Attention = s.Position;
                    m.Alarm = true;
                    m.Glance = 34 + (int)(m.Random % 19);
                    m.LastAlarm = Tick;
                    m.Cooldown = Tick + 10 * Hz;
                    m.Unload = 0;
                    if (r.Job == Job.Tend && !m.Interrupted)
                    {
                        m.Interrupted = true;
                        m.Spot = r.Position;
                    }
                    Cue(Source.Resident, r.Id, LifeCue.Startle, r.Motion, 0.82f, r.LoadKg, r.Load);
                    break;
                }
            }
            if (m.Glance == 0 && m.Interrupted)
            {
                if (m.Path.Stalled < Hz && !Walk(ref r, m, m.Spot, 0.042f)) return true;
                m.Interrupted = false;
                m.Path.Reset();
                Cue(Source.Resident, r.Id, LifeCue.Resume, r.Motion, 0.35f, r.LoadKg, r.Load);
            }
            if (m.Glance == 0 && !m.Pursuing && Tick >= m.Cooldown && (Tick + (ulong)r.Id * 3) % 7 == 0)
                Notice(ref r, m);
            if ((m.Glance == 0 || !m.Alarm) && GiveWay(ref r, m))
            {
                if (m.Glance > 0) m.Glance--;
                return true;
            }
            if (m.Glance == 0) return false;
            bool crew = m.Partner >= people.Length;
            Point q = crew ? visitors[m.Partner - people.Length].Position : before[m.Partner].Position;
            float y = crew ? visitors[m.Partner - people.Length].Y : before[m.Partner].Y;
            float eyes = y + 1.4f;
            if (!crew && hall != null && r.Id == hall.Keeper && Guest(before[m.Partner], out var seat))
            {
                q = seat.Seat;
                eyes = Eyes(before[m.Partner], seat);
            }
            bool present = !crew || visitors[m.Partner - people.Length].Active;
            if (present && q.Distance(m.Attention) < 0.25f && ground.Visible(r.Position, r.Y + 1.4f, q, eyes))
                m.Attention = q;
            else if (!m.Alarm) m.Glance = Math.Min(m.Glance, 5);

            Point prior = r.Velocity;
            float speed = prior.Length;
            Point shift = prior.Unit * (MathF.Max(0, speed - 3.5f * Dt) * Dt);
            if (m.Interrupted && m.Glance > 6)
            {
                Point away = m.Spot - m.Attention;
                float comfort = Rules.Clamp(2.9f - away.Length, 0, 0.56f);
                float available = MathF.Max(0, comfort - r.Position.Distance(m.Spot));
                shift = away.Unit * MathF.Min(0.82f * Dt, available);
            }
            Pause(ref r, m, m.Alarm ? Job.Startled : Job.Greet, m.Attention);
            if (shift.Squared > 0.000001f)
            {
                float radius = Shoulder + (r.LoadKg > 0 ? Basket : 0);
                var crowd = Nearby(Source.Resident, r.Id, r.Motion, radius);
                Point next = r.Position + Neighbour.Room(crowd, r.Position, shift);
                if (ground.Clear(r.Position, next, radius))
                    Move(Source.Resident, r.Id, ref r.Motion, m.Path, next, m.Stride, r.LoadKg, default);
            }
            m.Glance--;
            return true;
        }

        public bool CanAnswer(int id, Sailor visitor)
        {
            if ((uint)id >= people.Length || !visitor.Active) return false;
            ref readonly Resident r = ref people[id];
            if (r.Job == Job.Sleep || r.Job == Job.Startled || r.Load == Goods.Tideglass || minds[id].Pursuing) return false;
            if (r.Errand == Errand.Bed) return CanAnswerAtBench(r, minds[id], visitor);
            if (Guest(r, out var place))
                return minds[id].Work >= Hz && r.Phase == 0 && Hears(place, r, visitor);
            return r.Errand != Errand.Leave &&
                   ground.Visible(r.Position, r.Y + 1.4f, visitor.Position, visitor.Y + 1.4f);
        }

        // The expedition already emits the reply at the speaker's position.
        // Remember the visitor and turn as for an unprompted greeting.
        public void Answer(int id, int seat, Point at)
        {
            if ((uint)seat >= Rules.Crew || !at.Finite) throw new ArgumentOutOfRangeException();
            minds[id].Attention = at;
            Greet(minds[id], people.Length + seat);
        }

        void Notice(ref Resident r, Mind m)
        {
            // Finish crossing a doorstep before stopping for a chat.
            // Calls, collisions and a deliberate conversation still count.
            if (settlement != null)
                for (int i = 0; i < settlement.Homes.Count; ++i)
                    if ((settlement.Homes[i].Approach - r.Position).Squared < .90f) return;
            // A neighbour we are talking with is not a new passer-by.
            // Let them greet someone else when we see them turn away.
            int opposite = -1;
            if (m.Haunt >= 0 && haunts[m.Haunt].Kind == Pastime.Talk && Waiting(r, haunts[m.Haunt].At))
            {
                opposite = Companion(r, haunts[m.Haunt]);
                if (opposite >= 0 && before[opposite].Job == Job.Greet && !Attends(before[opposite], r)) return;
            }
            bool busy = r.Job == Job.Tend || r.LoadKg > 0;
            float best = MathF.Min(3.75f, 2.1f + 0.15f * r.Curiosity);
            int partner = -1;
            for (int i = 0; i < before.Length + visitors.Length; i++)
            {
                if (i == r.Id || i == opposite) continue;
                bool crew = i >= before.Length;
                int seat = i - before.Length;
                if (crew ? !visitors[seat].Active :
                    before[i].Job == Job.Startled || before[i].Job == Job.Sleep) continue;
                bool reply = !crew && before[i].Job == Job.Greet;
                if (busy && !reply) continue;
                Point at = crew ? visitors[seat].Position : before[i].Position;
                Point delta = at - r.Position;
                float d = delta.Length;
                if (d < 0.62f || d >= best || delta.Dot(Point.Forward(r.Yaw)) < d * 0.24f) continue;
                float yaw = crew ? visitors[seat].Yaw : before[i].Yaw;
                if (-Point.Forward(yaw).Dot(delta) < (reply ? 0.85f : 0.38f) * d) continue;
                float y = crew ? visitors[seat].Y : before[i].Y;
                if (!Seen(r, at, y + 1.45f, best)) continue;
                partner = i;
                best = d;
                m.Attention = at;
            }
            if (partner < 0) return;
            bool familiar = Greet(m, partner);
            Cue(Source.Resident, r.Id, LifeCue.Greet, r.Motion, familiar ? 0.42f : 0.57f);
        }

        bool Greet(Mind m, int partner)
        {
            bool familiar = m.Familiar == partner;
            m.Familiar = m.Partner = partner;
            m.Alarm = false;
            m.Glance = (familiar ? 18 : 28) + (int)(m.Random % 22);
            m.Cooldown = Tick + Hz * (12 + Rules.Stream(m.Random, 77) % 29);
            return familiar;
        }

        bool Pursue(ref Resident r, Mind m, CargoObservation cargo)
        {
            if (cargo.Present && cargo.Grip == Grip.Resident && cargo.Holder == r.Id)
            {
                m.Pursuing = false;
                m.Caution = Tick + 45 * Hz;
                r.Load = Goods.Tideglass;
                r.LoadKg = (int)Harbor.CargoKg;
                if (Walk(ref r, m, r.Home.Approach, 0.42f)) Pause(ref r, m, Job.Rest, cargo.Position);
                return true;
            }
            if (r.Load == Goods.Tideglass) { r.Load = Goods.None; r.LoadKg = 0; }
            if (Clock >= Rules.Dusk || r.LoadKg != 0 || r.Errand >= Errand.ToFarm ||
                Skills[r.Id % Skills.Length].appetite < 4 || Tick < m.Caution) return false;
            if (cargo.Present && cargo.Grip == Grip.Free && (Tick + (ulong)r.Id * 3) % 7 == 0 &&
                Seen(r, cargo.Position, cargo.Y, r.Curiosity) && ground.Dry(cargo.Position, Shoulder))
            {
                m.Treasure = cargo.Position;
                m.Pursuing = true;
                m.LastSeen = Tick;
            }
            if (!m.Pursuing) return false;
            if (Tick - m.LastSeen > 4 * Hz || (r.Position.Distance(m.Treasure) < 0.82f &&
                (!cargo.Present || cargo.Grip != Grip.Free || m.Treasure.Distance(cargo.Position) > 0.24f)))
            {
                m.Pursuing = false;
                return false;
            }
            if (ApproachWork(ref r, m, m.Treasure, 0.56f, true))
            {
                Pause(ref r, m, Job.Rest, m.Treasure);
                float rise = cargo.Y - r.Y - Harbor.GripHeight;
                float range = r.Position.Distance(cargo.Position);
                if (Tick - m.LastSeen <= 7 && range * range + rise * rise < 0.98f * 0.98f &&
                    Point.Forward(r.Yaw).Dot(cargo.Position - r.Position) >= -0.1f &&
                    ground.Visible(r.Position, r.Y + Harbor.GripHeight, cargo.Position, cargo.Y) &&
                    (Claimant < 0 || range < people[Claimant].Position.Distance(cargo.Position)))
                    Claimant = r.Id;
                else if (MathF.Abs(rise) > 0.98f) { m.Pursuing = false; m.Caution = Tick + Hz; }
            }
            return true;
        }
    }
}

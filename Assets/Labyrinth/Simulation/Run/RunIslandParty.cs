using System;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    // Whoever walks with the crew. They have bodies, wages and reasons.
    public sealed partial class Expedition
    {
        int CompanionVoice(MateKind kind) =>
            plan.Edition < 3 ? -1 : RunStory.VoiceSource(Mates.Card(kind).Who);

        void Enlist(MateKind kind, Point at, int seat, int standing = -1)
        {
            int place = -1;
            for (int i = 0; i < run.Party.Length && place < 0; i++) if (!run.Party[i].Here) place = i;
            int slot = place < 0 ? -1 : standing >= 0 ? standing : Vacant();
            if (slot < 0) return;
            if (standing >= 0) run.Foes[slot].Target = (sbyte)seat;
            else run.Foes[slot] = new Foe
            {
                Kind = FoeKind.Porter, At = at, Anchor = at, Y = Floor(at), Home = kind == MateKind.Friend ? Paid : (short)-1, Target = (sbyte)seat,
                Health = Mates.Card(kind).Health, State = FoeState.Chase
            };
            int source = CompanionVoice(kind);
            if (source >= 0) Tell(VoyageEventKind.Voice, at, run.Foes[slot].Y + 1.5f, target: source, value: 55);
            run.Party[place] = new Mate { Kind = kind, Foe = (short)slot, Left = Mates.Satchel, Rest = Mates.MendBeat };
        }

        void Part(int i)
        {
            ref Foe f = ref run.Foes[run.Party[i].Foe];
            Tell(VoyageEventKind.Voice, f.At, f.Y + 1.5f, target: CompanionVoice(run.Party[i].Kind), value: 55);
            Vanish(ref f);
            run.Party[i].Mood = Mate.Gone;
        }

        // Every dawn somebody has to be paid, and somebody packs a fresh satchel.
        void PayParty()
        {
            for (int i = 0; i < run.Party.Length; i++)
            {
                ref Mate m = ref run.Party[i];
                if (!m.Here) continue;
                int wage = run.Wage(m.Kind);
                m.Left = Mates.Satchel;
                if (wage > run.Coins) { Part(i); continue; }
                run.Coins -= (ushort)wage;
                ref Foe f = ref run.Foes[m.Foe];
                f.Health = Math.Max(f.Health, (short)(Mates.Card(m.Kind).Health * 3 / 4));
            }
        }

        void StepParty()
        {
            for (int i = 0; i < run.Party.Length; i++)
            {
                ref Mate m = ref run.Party[i];
                if (!m.Here) continue;
                ref Foe f = ref run.Foes[m.Foe];
                if (m.Rest > 0) m.Rest--;
                if (m.Kind != MateKind.Perrin) Bruise(ref f, i);
                if (!f.Alive) { m.Mood = Mate.Gone; continue; }
                // Honour a warning already issued in a saved encounter.
                // A false alibi alone cannot start a fight over the glass.
                if (m.Kind == plan.FalseMate && (plan.Edition < 3 || m.Mood == Mate.Turning))
                {
                    Waver(ref m, ref f);
                    continue;
                }
                if (m.Kind == MateKind.Corin && m.Rest == 0 && Warn(f)) m.Rest = 8 * Rules.Hz;
            }
        }

        // A blow meant for the crew lands on whoever stands beside them.
        void Bruise(ref Foe f, int index)
        {
            for (int i = 1; i < run.FoeCount; i++)
            {
                ref Foe foe = ref run.Foes[i];
                byte bit = (byte)(16 << Math.Min(index, 3));
                if (!foe.Alive || foe.Kind == FoeKind.Porter || foe.State is not (FoeState.Strike or FoeState.Slam or FoeState.Sweep) || (foe.Hits & bit) != 0) continue;
                var card = Foes.Card(foe.Kind);
                float reach = card.Radius + .35f + (Foes.Boss(foe.Kind) ? 2.6f : .45f);
                if (Foes.Boss(foe.Kind) && foe.Timer > 5 || foe.At.Distance(f.At) > reach || MathF.Abs(foe.Y - f.Y) > 2) continue;
                if (!contacts.Clear(foe.At, foe.Y + card.AimHeight, f.At, f.Y + 1)) continue;
                foe.Hits |= bit;
                f.Health = (short)Math.Max(0, f.Health - card.Harm);
                Tell(VoyageEventKind.Hit, f.At, f.Y + 1, -1, index, 55);
                if (f.Health > 0) continue;
                Enter(ref f, FoeState.Dead, 0);
                Tell(VoyageEventKind.Felled, f.At, f.Y + .6f, value: 80);
                return;
            }
        }

        // One of them was only ever going to see you get there.
        void Waver(ref Mate m, ref Foe f)
        {
            if (m.Mood == Mate.Turning)
            {
                if (m.Rest > 0) return;
                m.Mood = Mate.Turned;
                f.Kind = FoeKind.Rival;
                f.Woken = true;
                f.Health = (short)Math.Max((int)f.Health, Foes.Card(FoeKind.Rival).Health);
                f.Target = -1;
                Enter(ref f, FoeState.Prowl, 0);
                return;
            }
            if (!run.Awake || run.AwakeTicks < 20 * Rules.Hz) return;
            Point glass = this[BodyId.Tideglass].Position;
            if (f.At.Distance(glass) > 12 || Harbor.OnBoat(glass, Phase) || Harbor.OnShip(glass)) return;
            // They stop, and say so. There is time to turn round.
            run.Minds[m.Foe] = default;
            m.Mood = Mate.Turning;
            m.Rest = 50;
            Tell(VoyageEventKind.Voice, f.At, f.Y + 1.5f, target: CompanionVoice(m.Kind), value: 70);
        }

        bool Warn(in Foe guide)
        {
            Point from = guide.At;
            for (int i = 1; i < run.FoeCount; i++)
            {
                ref Foe f = ref run.Foes[i];
                if (!f.Alive || f.Home != Hiding || f.State != FoeState.Rest || f.At.Distance(from) > 28) continue;
                float mouth = (plan.Edition < 3 ? Floor(from) : guide.Y) + 1.5f;
                if (plan.Edition >= 3 && !contacts.Clear(from, mouth, f.At, f.Y + Foes.Card(f.Kind).AimHeight)) continue;
                Tell(VoyageEventKind.Voice, from, mouth, target: CompanionVoice(MateKind.Corin), value: 60);
                return true;
            }
            return false;
        }

        // A favour buys help from the watch already on duty. The sailor
        // must get close enough to be recognised or call from the road.
        void WatchQuay(ref Foe guard, int index)
        {
            for (int seat = 0; seat < Rules.Crew; seat++)
            {
                var p = crew[seat];
                if (!p.Active || !p.Online) continue;
                bool call = crew.Intent(seat).Action == Verb.Call && Carries(guard.At, guard.Y, seat, 1) > 0;
                if (!call && ((run.Ticks + index) % 5 != 0 || guard.At.Distance(p.Position) > 6 ||
                    !contacts.Clear(guard.At, guard.Y + 1.45f, p.Position, p.Y + 1.3f))) continue;
                Face(ref guard, p.Position, 6);
                for (int j = 0; j < plan.Jobs.Count; j++)
                    if (plan.Jobs[j].Card.Friend && run.Knows(Mark.Paid0 + (byte)j))
                    {
                        Enlist(MateKind.Friend, guard.At, seat, index);
                        return;
                    }
                return;
            }
        }

        // Each keeps close in their own way.
        void Attend(ref Foe f, int index)
        {
            int at = run.Mated(index);
            if (at < 0 && f.Home == RunPlan.QuayWatch)
            {
                WatchQuay(ref f, index);
                return;
            }
            if (at < 0) { Vanish(ref f); return; }
            ref Mate m = ref run.Party[at];
            if (m.Mood == Mate.Turning) { Face(ref f, this[BodyId.Tideglass].Position, 5); return; }
            if (m.Kind == MateKind.Bram) { Follow(ref f); return; }
            var card = Mates.Card(m.Kind);
            ref var focus = ref run.Minds[index];
            int lead = -1;
            for (int seat = 0; seat < Rules.Crew; seat++)
                if (crew[seat].Online && crew[seat].Active && (lead < 0 || seat == f.Target)) lead = seat;
            if (f.State is FoeState.Windup or FoeState.Recover or FoeState.Stunned)
            {
                // Finish the blow at the opponent who prompted it. Losing
                // sight during wind-up cannot turn it into a free hit on
                // somebody nearby, even after restoring mid-stride.
                if (f.State == FoeState.Windup)
                {
                    int aimed = focus.Step;
                    if (aimed > 0 && aimed < run.FoeCount && SeesThreat(f, run.Foes[aimed]))
                    {
                        focus.Aim = run.Foes[aimed].At;
                        if (f.Timer > card.Windup / 3) Face(ref f, focus.Aim, 6);
                    }
                    else focus = default;
                    if (f.Timer > 0) return;
                    if (focus.Step != 0 && CanStrike(f, run.Foes[aimed], card))
                        Wound(aimed, card.Harm, lead);
                    else if (m.Kind == MateKind.Issa && focus.Step != 0) focus.Phase = Mates.Withheld;
                    Enter(ref f, FoeState.Recover, card.Recover);
                }
                else if (f.Timer == 0)
                {
                    focus = default;
                    Enter(ref f, FoeState.Chase, 0);
                }
                return;
            }
            focus = default;
            if (lead < 0) return;
            Point ahead = crew[lead].Position;
            if (m.Kind == MateKind.Friend)
            {
                Point post = f.Anchor;
                int comer = Threat(f, post, 13);
                if (comer > 0) Strike(ref f, ref focus, comer, card);
                else if (f.At.Distance(post) > 1) Pace(ref f, Guide(f.At, post), card.Pace);
                else if (f.At.Distance(ahead) < 12 && contacts.Clear(f.At, f.Y + 1.45f, ahead, crew[lead].Y + 1.3f))
                    Face(ref f, ahead, 3);
                return;
            }
            float gap = f.At.Distance(ahead);
            int prey = Threat(f, f.At, m.Kind == MateKind.Issa ? 9 : 5);
            // Somebody small, or somebody hurt, gets behind you instead.
            bool shy = m.Kind == MateKind.Perrin || m.Kind == MateKind.Wren || f.Health * 2 < card.Health;
            if (prey > 0 && shy)
            {
                Notice(ref focus, prey);
                if (m.Kind == MateKind.Perrin && gap > 3) return;
                Point away = ahead + (ahead - run.Foes[prey].At).Unit * 2.2f;
                if (f.At.Distance(away) > .6f) Pace(ref f, away, card.Pace);
                return;
            }
            if (prey > 0 && gap < 14) { Strike(ref f, ref focus, prey, card); return; }
            if (m.Kind == MateKind.Wren && m.Rest == 0 && m.Left > 0 && prey < 0)
                for (int seat = 0; seat < Rules.Crew; seat++)
                {
                    Vital v = Of(seat);
                    if (!crew[seat].Active || v.Health >= v.Most - 1 || crew[seat].Position.Distance(f.At) > 4) continue;
                    m.Rest = Mates.MendBeat; m.Left--;
                    Mend(seat, 1);
                    Tell(VoyageEventKind.Used, crew[seat].Position, crew[seat].Y + 1, seat, (int)Ware.Bandage);
                    break;
                }
            if (m.Kind == MateKind.Perrin && (gap > 22 || f.At.Distance(Homeward(f.At)) < 14))
            {
                // Seven is old enough to know the way back from here.
                Pace(ref f, Guide(f.At, Homeward(f.At)), card.Pace);
                return;
            }
            if (Harbor.OnBoat(ahead, Phase) || Harbor.OnShip(ahead)) return;
            float keep = 2.2f + .7f * at;
            if (gap > keep)
                Pace(ref f, gap < 9 && contacts.Clear(f.At, f.Y + .7f, ahead, crew[lead].Y + .7f, .3f) ? ahead : Guide(f.At, ahead),
                     gap > 7 && m.Kind != MateKind.Perrin ? 6.6f : card.Pace);
        }

        Point Homeward(Point from)
        {
            foreach (var job in plan.Jobs) if (job.Card.Kind == QuestKind.Lead) return job.Goal;
            return from;
        }

        // The way somebody who knows the island would walk it: by the trail
        // down to the road, along the road, and up the next trail.
        Point Guide(Point from, Point goal)
        {
            if (plan.Maze.Find(from) >= 0) return Waypoint(from, goal);
            if (plan.Maze.Find(goal) >= 0 && plan.Maze.Entry >= 0)
            {
                // The leader can cross into the works while a companion
                // is still far down the road. Follow the same road by
                // length until close enough to cross the threshold.
                Portal door = Island.Works.Entrance;
                float across = MathF.Abs((from - door.Center).Dot(door.Outward.Right));
                if (from.Distance(door.Center) < 14 && across < door.HalfWidth - .35f &&
                    contacts.Clear(from, Floor(from) + .7f, door.Center, door.Base + .7f, .35f))
                    return plan.Maze.Bays[plan.Maze.Entry].At;
                goal = door.Center;
            }
            float gap = from.Distance(goal);
            if (gap < 16 && contacts.Clear(from, Floor(from) + .7f, goal, Floor(goal) + .7f, .35f)) return goal;
            int a = Track(from, out int here), b = Track(goal, out int there);
            if (a >= 0 && a == b)
            {
                // Somebody standing on a corner is walking to the one after it.
                int way = here < there ? 1 : -1, corner = here < there ? here + 1 : here, last = here < there ? there : there + 1;
                if (here != there && plan.Walks[a][corner].Distance(from) < .6f) corner += way;
                return here == there || (last - corner) * way < 0 ? goal : plan.Walks[a][corner];
            }
            float to = OnRoad(b >= 0 ? plan.Walks[b][0] : goal, out _), at = OnRoad(from, out float off, to);
            if (off > 2)
            {
                if (a < 0) return RoadAt(at);
                Point turn = plan.Walks[a][here];
                return here > 0 && turn.Distance(from) < 1.2f ? plan.Walks[a][here - 1] : turn;
            }
            if (MathF.Abs(to - at) < 1.5f) return b >= 0 ? plan.Walks[b][1] : goal;
            Point next = RoadAt(at + Rules.Clamp(to - at, -3, 3));
            // Round whatever stands at the edge of it, by the middle.
            return off > .5f && !contacts.Clear(from, Floor(from) + .7f, next, Floor(next) + .7f, .35f) ? RoadAt(at) : next;
        }

        // How far along the road somebody is, and how far to the side of it.
        // Where it doubles back on itself, the turn nearer to the goal counts.
        float OnRoad(Point p, out float off, float to = -1)
        {
            var road = Island.Road;
            float near = float.MaxValue, best = 0;
            off = float.MaxValue;
            for (int pass = 0; pass < (to < 0 ? 1 : 2); pass++)
            {
                float sum = 0;
                for (int i = 1; i < road.Count; i++)
                {
                    Point leg = road[i] - road[i - 1];
                    float length = leg.Length, t = Rules.Clamp((p - road[i - 1]).Dot(leg) / MathF.Max(.01f, leg.Squared), 0, 1);
                    float d = p.Distance(road[i - 1] + leg * t), s = sum + length * t;
                    sum += length;
                    if (pass == 0 ? d >= near : d > near + 1.3f || MathF.Abs(s - to) >= MathF.Abs(best - to)) continue;
                    if (pass == 0) near = d;
                    off = d; best = s;
                }
            }
            return best;
        }

        Point RoadAt(float along)
        {
            var road = Island.Road;
            for (int i = 1; i < road.Count; i++)
            {
                float length = road[i].Distance(road[i - 1]);
                if (along <= length) return road[i - 1] + (road[i] - road[i - 1]) * MathF.Max(0, along / MathF.Max(.01f, length));
                along -= length;
            }
            return road[road.Count - 1];
        }

        // Which trail somebody is standing on, and the last corner before them.
        int Track(Point at, out int corner)
        {
            int found = -1;
            float best = RunPlan.TrailReach;
            corner = 0;
            for (int i = 0; i < plan.Walks.Count; i++)
            {
                var way = plan.Walks[i];
                for (int k = 1; way != null && k < way.Length; k++)
                {
                    Point leg = way[k] - way[k - 1];
                    float t = Rules.Clamp((at - way[k - 1]).Dot(leg) / MathF.Max(.01f, leg.Squared), 0, 1);
                    float off = at.Distance(way[k - 1] + leg * t);
                    if (off >= best) continue;
                    best = off; found = i; corner = k - 1;
                }
            }
            return found;
        }

        // A hired hand can pass around the party or back away from
        // somebody who has walked up against them.
        bool CrowdsCrew(in Foe f, Point to, float y, float radius)
        {
            float clear = radius + Mechanics.SailorRadius;
            for (int seat = 0; seat < Rules.Crew; seat++)
            {
                var p = crew[seat];
                if (!p.Online || !p.Active || MathF.Abs(p.Y - y) >= Mechanics.SailorHeight) continue;
                float gap = (to - p.Position).Squared;
                if (gap < clear * clear && gap < (f.At - p.Position).Squared) return true;
            }
            return false;
        }

        // A watch post limits the ground to defend. It is the person
        // standing there who has to see the threat.
        int Threat(in Foe observer, Point post, float range)
        {
            int best = -1;
            for (int i = 1; i < run.FoeCount; i++)
            {
                ref var other = ref run.Foes[i];
                if (!other.Alive || other.Kind == FoeKind.Porter) continue;
                float gap = other.At.Distance(post) - Foes.Card(other.Kind).Radius;
                if (gap >= range || !SeesThreat(observer, other)) continue;
                range = gap;
                best = i;
            }
            return best;
        }

        bool SeesThreat(in Foe observer, in Foe other)
        {
            if (!other.Alive || other.Kind is FoeKind.Porter or FoeKind.Hunter ||
                other.State is FoeState.Rest or FoeState.Prowl || Scavenger.Is(other) || Foes.Hidden(other)) return false;
            Point d = other.At - observer.At;
            if (d.Squared > 2 * 2 && d.Dot(Point.Forward(observer.Yaw)) < 0) return false;
            return contacts.Clear(observer.At, observer.Y + 1.45f, other.At, other.Y + Foes.Card(other.Kind).AimHeight);
        }

        bool CanStrike(in Foe guard, in Foe other, in MateCard card)
        {
            Point d = other.At - guard.At, face = Point.Forward(guard.Yaw);
            var body = Foes.Card(other.Kind);
            float distance = d.Length, radius = body.Radius;
            if (distance > card.Reach + radius || d.Dot(face) < .82f * distance) return false;
            float target = other.Y + body.AimHeight;
            Point shoulder = guard.At;
            float y = guard.Y + 1.2f, reach = card.Reach + radius;
            if (card.Who == Person.Issa)
            {
                var arm = new CrewReach(Mates.IssaFace);
                shoulder = arm.StandingShoulder(guard.At, guard.Y, face, 1, out y);
                // The navigation radius includes elbows and loose gear.
                // Her point must reach the torso from the loaded shoulder.
                reach = arm.ArmReach + Outfitter.SpearLength;
            }
            float rise = target - y;
            Point path = other.At - shoulder;
            const float shaft = .025f;
            if (path.Squared + rise * rise > reach * reach ||
                !contacts.Clear(shoulder, y, other.At, target, shaft)) return false;
            // Clear() measures scenery. A crew member can step between
            // the guard and the target during a wind-up, too.
            for (int seat = 0; seat < Rules.Crew; seat++)
            {
                var p = crew[seat];
                if (!p.Online || !p.Active) continue;
                float along = Rules.Clamp((p.Position - shoulder).Dot(path) / MathF.Max(.001f, path.Squared), 0, 1);
                float high = y + along * rise - p.Y;
                if (high >= -shaft && high <= Mechanics.SailorHeight + shaft &&
                    p.Position.Distance(shoulder + path * along) < Mechanics.SailorRadius + shaft) return false;
            }
            return true;
        }

        // A companion keeps the foe slot in Step (zero is the Hunter,
        // never a target) and only the last observed position in Aim.
        void Notice(ref Mind focus, int prey)
        {
            focus.Step = (byte)prey;
            focus.Aim = run.Foes[prey].At;
        }

        void Strike(ref Foe f, ref Mind focus, int prey, in MateCard card)
        {
            Notice(ref focus, prey);
            ref var other = ref run.Foes[prey];
            Face(ref f, other.At, 9);
            if (CanStrike(f, other, card)) Enter(ref f, FoeState.Windup, card.Windup);
            else if (f.At.Distance(other.At) > Foes.Card(other.Kind).Radius + .4f)
                Pace(ref f, other.At, card.Pace);
        }
    }
}

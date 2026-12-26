using System;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    public sealed partial class Expedition
    {
        // A spare lot for the field camp. Only the person at the store
        // gets to learn what's left on the shelf.
        void Provision(ref Foe f, ref Mind mind, int index)
        {
            var way = plan.Supply;
            // Positive while walking (packed cycle), negative for ticks
            // unable to take a step. A stop releases the trailing boot.
            short previous = mind.Clock;
            mind.Clock = 0;
            if (!f.Alive)
            {
                SetDown(ref f, ref mind);
                if (!mind.Laden && f.Timer < 300) f.Timer++;
                return;
            }
            if (f.Timer > 0) f.Timer--;
            if (mind.Step >= way.Turns.Count) return;
            var turn = way.Turns[mind.Step];
            f.Target = -1;
            if (f.State is FoeState.Stunned or FoeState.Chase)
            {
                if (f.State == FoeState.Stunned && f.Timer > 0) return;
                if (mind.Phase == Scavenger.Rest) { Enter(ref f, FoeState.Rest, Rules.Hz); return; }
                if (mind.Phase != Scavenger.Home) GoHome(ref f, ref mind, turn.Back);
                Enter(ref f, FoeState.Flee, 0);
                return;
            }
            if (mind.Phase == Scavenger.Rest)
            {
                if (mind.Laden) SetDown(ref f, ref mind, true);
                int visitor = WaryOf(f);
                if (visitor >= 0)
                {
                    f.Target = (sbyte)visitor;
                    Face(ref f, crew[visitor].Position, 6);
                    return;
                }
                if (mind.Laden || f.Timer > 0) return;
                // Leave what has actually made it back to the fire alone.
                foreach (var pile in run.Piles)
                    if (Scavenger.Food(pile.Ware) && f.At.Distance(pile.At) < 2 &&
                        contacts.Clear(f.At, f.Y + 1.5f, pile.At, pile.Y + .18f, .03f)) { f.Timer = Rules.Hz; return; }
                // Remember one depleted store until a different one is seen.
                mind = new Mind { Step = 1, Aim = mind.Aim };
                Enter(ref f, FoeState.Prowl, 0);
                return;
            }
            if (f.State == FoeState.Notice && !Scavenger.OnGuard(f, mind))
            {
                if (mind.Phase == Scavenger.Seek)
                {
                    int heard = WaryOf(f);
                    if (heard >= 0) mind.Aim = crew[heard].Position;
                    if (f.At.Distance(mind.Aim) <= OpenSight || turn.Back < 0)
                    {
                        TurnBack(ref mind, turn.Back);
                        turn = way.Turns[mind.Step];
                    }
                }
                Face(ref f, mind.Aim, 8);
                if (f.Timer == 12)
                    Tell(VoyageEventKind.Voice, f.At, f.Y + 1.52f, target: RunStory.FirstRival + index % 2, value: 62);
                if (f.Timer > 0) return;
                Enter(ref f, FoeState.Flee, mind.Phase == Scavenger.Seek ? Scavenger.Withdraw + Scavenger.Listen : 0);
            }
            if (Scavenger.LookingBack(f, mind))
            {
                CheckBehind(ref f, ref mind, index, previous, turn.Back);
                return;
            }
            if (mind.Phase != Scavenger.Home || mind.Laden && f.State == FoeState.Prowl)
            {
                int danger = WaryOf(f);
                if (danger >= 0)
                {
                    // A passing sound beyond a clear day's sight gives
                    // no proof of pursuit. Keep the outward turn in mind.
                    // At a store, on the way home or with the goods in
                    // hand there is no unfinished search to resume here.
                    bool distant = mind.Phase == Scavenger.Seek && !mind.Laden && turn.Back >= 0 &&
                        f.At.Distance(crew[danger].Position) > OpenSight;
                    if (!distant && mind.Phase != Scavenger.Home) GoHome(ref f, ref mind, turn.Back);
                    mind.Aim = crew[danger].Position;
                    Enter(ref f, FoeState.Notice, 18);
                    return;
                }
                if (mind.Phase == Scavenger.Seek) FindStore(f, ref mind, way);
            }
            if (f.At.Distance(turn.At) > .024f)
            {
                float room = float.MaxValue;
                if (mind.Phase == Scavenger.Seen && !mind.Laden)
                {
                    room = ToGuard(f, turn, out Point animal);
                    if (room <= .024f)
                    {
                        // He already knows which store to approach. Watch
                        // quietly, leaving that place in memory if it clears.
                        if (!Scavenger.OnGuard(f, mind)) Enter(ref f, FoeState.Notice, Scavenger.Patience);
                        Face(ref f, animal, 7);
                        if (f.Timer <= 0)
                        {
                            // He saw a hound, not an empty shelf. The
                            // same store is still worth a later visit.
                            mind.Aim = animal;
                            GoHome(ref f, ref mind, turn.Back);
                        }
                        return;
                    }
                    if (Scavenger.OnGuard(f, mind)) Enter(ref f, FoeState.Prowl, 0);
                }
                FollowSpur(ref f, ref mind, index, previous, turn, room);
                return;
            }
            if (mind.Phase == Scavenger.Home)
            {
                if (turn.Back >= 0) { mind.Step = (byte)turn.Back; return; }
                Point fire = plan.Spots[way.Fire].At;
                Face(ref f, fire, 6);
                if (mind.Laden && f.State != FoeState.Rest) Enter(ref f, FoeState.Rest, Scavenger.Stow);
                if (mind.Laden && f.Timer <= Scavenger.Release) SetDown(ref f, ref mind, true);
                if (mind.Laden || f.Timer > 0) return;
                mind.Phase = Scavenger.Rest;
                Enter(ref f, FoeState.Rest, 90 * Rules.Hz);
                return;
            }
            int site = turn.Store;
            if (site >= 0)
            {
                var s = plan.Spots[site];
                Face(ref f, Scavenger.Counter(s), 6);
                if (f.State != FoeState.Rest)
                {
                    Enter(ref f, FoeState.Rest, Scavenger.Search);
                    return;
                }
                if (f.Timer == Scavenger.Lift && f.At.Distance(s.At) < Reach(s) &&
                    MathF.Abs(s.Y - f.Y) < 1.8f && Scavenger.Exposed(plan, run, site) &&
                    contacts.Clear(f.At, f.Y + 1.5f, Scavenger.Counter(s), s.Y + Scavenger.TableY, .03f))
                {
                    mind.Loot = s.A.Ware;
                    mind.Count = s.A.Count;
                    run.Spots[site] |= RunState.Opened | 1;
                    Tell(VoyageEventKind.Opened, Scavenger.Counter(s), s.Y + Scavenger.TableY);
                }
                if (f.Timer > 0) return;
            }
            if (mind.Phase == Scavenger.Seen)
                foreach (var path in way.Paths)
                    if (path.Turn == mind.Step && path.At.Equals(mind.Aim)) { mind.Step = (byte)path.First; return; }
            if (turn.Next < 0) GoHome(ref f, ref mind, turn.Back);
            else mind.Step = (byte)turn.Next;
        }

        const float OpenSight = 11;

        void CheckBehind(ref Foe f, ref Mind mind, int index, short previous, int back)
        {
            int cue = WaryOf(f);
            if (cue >= 0)
            {
                // Compare two heard positions from the same footing.
                // His own movement does not make a pursuer fall behind.
                Point signal = crew[cue].Position;
                float distance = f.At.Distance(signal);
                bool closer = distance <= f.At.Distance(mind.Aim);
                mind.Aim = signal;
                if (distance <= OpenSight || f.Timer <= Scavenger.Listen && (closer || f.Timer == 0))
                {
                    TurnBack(ref mind, back);
                    Enter(ref f, FoeState.Flee, 0);
                    return;
                }
            }

            // Stay on the same surveyed leg. At a bend listen here
            // instead of losing the way back to the unfinished work.
            if (f.Timer > Scavenger.Listen && back >= 0)
            {
                var edge = plan.Supply.Turns[back];
                // No first step towards the noise. Once committed he
                // checks over his shoulder instead of zigzagging after it.
                bool starting = f.Timer == Scavenger.Withdraw + Scavenger.Listen;
                if (f.At.Distance(edge.At) > .024f && (!starting || (edge.At - f.At).Dot(mind.Aim - f.At) <= 0))
                {
                    FollowSpur(ref f, ref mind, index, previous, edge);
                    return;
                }
                f.Timer = Scavenger.Listen;
            }
            Face(ref f, mind.Aim, 7);
            if (f.Timer <= 0) Enter(ref f, FoeState.Prowl, 0);
        }

        float StoreSight(in Foe f)
        {
            float range = Foes.Card(f.Kind).Sight * Theme.Sight * (Clock >= Rules.Night ? .36f : 1);
            return run.Since(Dawn.Fog) ? range * .75f : range;
        }

        void FindStore(in Foe f, ref Mind mind, Scavenger way)
        {
            foreach (var path in way.Paths)
            {
                if (path.Turn < mind.Step || path.At.Equals(mind.Aim)) continue;
                var s = plan.Spots[path.Index];
                Point d = s.At - f.At;
                float range = StoreSight(f);
                if (d.Squared > range * range || d.Dot(Point.Forward(f.Yaw)) < -.1f * d.Length ||
                    SmokeBetween(f.At, s.At) || !contacts.Clear(f.At, f.Y + 1.5f, s.At, s.Y + .86f, .03f)) continue;
                mind.Phase = Scavenger.Seen;
                mind.Aim = path.At;
                break;
            }
        }

        // Only a live hound seen within pouncing distance of the
        // approach can hold up a visit. Brake along the surveyed leg.
        float ToGuard(in Foe f, Scavenger.Turn leg, out Point animal)
        {
            animal = default;
            Point segment = leg.At - f.At;
            float nearest = float.MaxValue;
            for (int i = 0; i < run.FoeCount; ++i)
            {
                ref var dog = ref run.Foes[i];
                if (dog.Kind != FoeKind.Hound || !dog.Alive) continue;
                float stop = DogAhead(f, segment, dog);
                if (stop >= nearest) continue;
                nearest = stop;
                animal = dog.At;
            }
            return nearest;
        }

        float DogAhead(in Foe f, Point segment, in Foe dog)
        {
            Point d = dog.At - f.At;
            float limit = Scavenger.StandOff;
            float along = d.Dot(segment);
            float visible = MathF.Min(StoreSight(f), limit + SearchPace * SearchPace / 4 + SearchPace * Rules.Seconds);
            if (along <= 0 || d.Squared > visible * visible || d.Dot(Point.Forward(f.Yaw)) < 0) return float.MaxValue;
            Point closest = segment * MathF.Min(1, along / segment.Squared);
            if ((d - closest).Squared > limit * limit || Walled(f.At, dog.At) || SmokeBetween(f.At, dog.At) ||
                !contacts.Clear(f.At, f.Y + 1.5f, dog.At, dog.Y + Foes.Card(dog.Kind).AimHeight, .03f)) return float.MaxValue;
            return d.Length - limit;
        }

        const float SearchPace = 1.64f;
        void FollowSpur(ref Foe f, ref Mind mind, int index, short previous, Scavenger.Turn turn,
                        float room = float.MaxValue)
        {
            var card = Foes.Card(f.Kind);
            if (f.State != FoeState.Flee) f.State = FoeState.Prowl;
            float pace = f.State == FoeState.Flee ? (mind.Laden ? 2.05f : 2.82f) : (mind.Laden ? 1.43f : SearchPace);
            if (Scavenger.LookingBack(f, mind))
                pace = MathF.Min(pace, 4 * Rules.Seconds * (f.Timer - Scavenger.Listen));
            Point wayTo = (turn.At - f.At).Unit;
            if (mind.Phase == Scavenger.Home && PassShoulder(f, turn, index, ref wayTo))
            {
                mind.Step = (byte)turn.Back;
                return;
            }
            if (Point.Forward(f.Yaw).Dot(wayTo) < .92f) { Face(ref f, f.At + wayTo, 7); return; }
            // Slow for the grade under the next boot, then brake at
            // 2 m/s² over the last stride into the surveyed turn.
            float gap = f.At.Distance(turn.At);
            float ahead = MathF.Min(.55f, gap);
            float rise = MathF.Abs(Floor(f.At + wayTo * ahead) - f.Y);
            pace /= 1 + MathF.Max(0, rise / ahead - .12f);
            pace = MathF.Min(pace, MathF.Sqrt(4 * MathF.Min(gap, room)));
            float step = MathF.Min(pace * Rules.Seconds, gap);
            Point to = f.At + wayTo * step;
            float before = f.Y;
            if (RoomToWalk(f, to, index) && Tread(ref f, card, wayTo, step, card.Radius, false, 0))
            {
                float length = Walking.StepLength(card.Height, pace, mind.Laden ? .1f : 0, Weather.Rain, (f.Y - before) / step);
                float cycle = previous > 0 ? Walking.Unpack((byte)previous) : .25f;
                float next = cycle + step / (2 * length);
                if (cycle < .5f && next >= .5f || next >= 1)
                    Tell(VoyageEventKind.Foot, f.At, f.Y, value: pace);
                mind.Clock = Walking.Pack(next % 1);
            }
            else
            {
                mind.Clock = (short)(Math.Min(0, (int)previous) - 1);
                if (mind.Clock <= -Scavenger.Patience)
                {
                    mind.Clock = 0;
                    if (Scavenger.LookingBack(f, mind)) f.Timer = Scavenger.Listen;
                    else if (mind.Phase != Scavenger.Home) GoHome(ref f, ref mind, turn.Back);
                }
            }
        }

        static void TurnBack(ref Mind mind, int back)
        {
            mind.Phase = Scavenger.Home;
            mind.Step = (byte)Math.Max(0, back);
            mind.Clock = 0;
        }

        static void GoHome(ref Foe f, ref Mind mind, int back)
        {
            TurnBack(ref mind, back);
            f.State = FoeState.Prowl;
            f.Timer = 0;
        }

        // A returning traveller can pass a resting body. Follow the
        // near tangent of its shoulder circle, crossing a bend when
        // alongside an occupied turn. Tread still checks every step.
        bool PassShoulder(in Foe f, Scavenger.Turn turn, int index, ref Point heading)
        {
            float nearest = 1.65f;
            Point goal = heading;
            for (int i = 0; i < run.FoeCount; ++i)
            {
                ref Foe other = ref run.Foes[i];
                if (i == index || !other.Alive || MathF.Abs(other.Y - f.Y) > 1.6f) continue;
                Point d = other.At - f.At;
                if (d.Squared >= nearest * nearest || d.Dot(heading) <= 0) continue;
                float clear = Foes.Card(other.Kind).Radius + Scavenger.Radius + .09f;
                float distance = d.Length;
                Point ahead = d * (1 / distance);
                float side = ahead.Right.Dot(heading);
                if (MathF.Abs(side) * distance >= clear ||
                    !contacts.Clear(f.At, f.Y + 1.35f, other.At, other.Y + .4f, .04f)) continue;
                if (turn.Back >= 0 && other.At.Distance(turn.At) < clear &&
                    f.At.Distance(turn.At) <= clear + .08f) return true;
                float spread = MathF.Min(1, clear / distance);
                goal = ahead * MathF.Sqrt(1 - spread * spread) + ahead.Right * (side < 0 ? -spread : spread);
                nearest = distance;
            }
            heading = goal;
            return false;
        }

        bool RoomToWalk(in Foe f, Point to, int index)
        {
            if (CrowdsCrew(f, to, f.Y, Scavenger.Radius)) return false;
            for (int i = 0; i < run.FoeCount; ++i)
            {
                if (i == index) continue;
                ref Foe other = ref run.Foes[i];
                if (!other.Alive || MathF.Abs(other.Y - f.Y) > 1.6f) continue;
                float r = Foes.Card(other.Kind).Radius + Scavenger.Radius;
                float gap = (to - other.At).Squared;
                if (gap < r * r && gap < (f.At - other.At).Squared) return false;
            }
            return true;
        }

        // Same measured din as the listener, the same screened visual line
        // as the other lookouts. An observer can watch quietly from behind.
        int WaryOf(in Foe f)
        {
            // A distant runner cannot mask someone closer to the store.
            int seat = -1;
            float nearest = float.MaxValue;
            for (int i = 0; i < Rules.Crew; ++i)
            {
                if (!Quarry(i)) continue;
                Point d = crew[i].Position - f.At;
                float gap = d.Length;
                if (gap >= nearest) continue;
                bool heard = gap < din[i] && MathF.Abs(crew[i].Y - f.Y) < 5 &&
                    (gap < din[i] * .5f || Reaches(f, i, 1.6f));
                if (!heard && (d.Dot(Point.Forward(f.Yaw)) < 0 || !Sees(f, i, Clock >= Rules.Night ? 5 : OpenSight))) continue;
                seat = i;
                nearest = gap;
            }
            return seat;
        }

        // A full loose inventory leaves this load in the carrier's hands.
        // Even a fallen courier keeps ownership until there's space.
        void SetDown(ref Foe f, ref Mind mind, bool beside = false)
        {
            if (!mind.Laden || run.Piles.Count == RunState.MostPiles) return;
            Point at = beside ? f.At + Point.Forward(f.Yaw) * Scavenger.Drop : f.At;
            float y = Floor(at);
            run.Piles.Add(new Pile { Ware = mind.Loot, Count = mind.Count, At = at, Y = y });
            mind.Count = 0;
            mind.Loot = Ware.None;
            Tell(VoyageEventKind.Dropped, at, y + .1f);
        }
    }
}

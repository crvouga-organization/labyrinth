using System;
using Labyrinth.Contracts;
using Labyrinth.Simulation;

namespace Labyrinth.Checks.Run
{
    internal sealed partial class HuntTrials
    {
        // A single call around a corner must survive the creature's
        // slower visual scan. What the caller does silently afterwards
        // must not steer the approach to the remembered place.
        internal void Pursuit()
        {
            if (game.HuntPlan.Edition < 3) return;
            OneSunset();
            CrossRoots();
            using var g = Hunted(2, out Point here, out Point beyond);
            g.Calm();
            var run = g.Hunt;
            int slot = run.FoeCount - 1;
            Point from = beyond + (here - beyond).Unit * 1.8f;
            Program.Require(g.Room(from) && !g.Glimpse(from, here), "The listening trial needs a blind corner");
            run.Foes[slot] = new Foe
            {
                Kind = FoeKind.Briar, Health = Foes.Card(FoeKind.Briar).Health,
                At = from, Anchor = from, Home = (short)g.HuntPlan.Maze.Find(from), Target = -1,
                Y = chart.First.Sample(from).Y, State = FoeState.Rest
            };
            run.Minds[slot] = default;
            using var silent = Mount(g.Checkpoint());
            Tick(silent);
            Tick(g, verb: Verb.Call);
            ref Foe awake = ref run.Foes[slot];
            Program.Require(silent.Hunt.Foes[slot].State == FoeState.Rest &&
                awake.State == FoeState.Notice && run.Minds[slot].Aim.Distance(here) < .1f,
                $"The call around an open corner made no difference at {from}, {awake.State}, {run.Minds[slot].Aim}");
            using var shifted = Mount(g.Checkpoint());
            using var replay = Mount(g.Checkpoint());
            Point moved = default;
            bool found = false;
            foreach (var bay in g.HuntPlan.Maze.Bays)
            {
                if (bay.At.Distance(here) < 8 || bay.At.Distance(from) > RunRules.NearFoes - 6 ||
                    (bay.At - from).Unit.Dot((here - from).Unit) > .4f ||
                    shifted.Glimpse(from, bay.At) || !shifted.Room(bay.At)) continue;
                moved = bay.At;
                found = true;
                Put(shifted, 0, bay.At, bay.Y + .02f);
                break;
            }
            Program.Require(found, "The trial needs a second hiding place");
            for (int i = 0; i < Rules.Hz; i++)
            {
                Tick(g);
                Tick(shifted);
                Tick(replay);
                ref Foe other = ref shifted.Hunt.Foes[slot];
                Program.Require(!g.Glimpse(awake.At, here) && !shifted.Glimpse(other.At, moved),
                    "The corner no longer screens both positions");
                Program.Require(awake.At.Equals(other.At) && awake.Yaw == other.Yaw && awake.State == other.State &&
                    run.Minds[slot].Aim.Equals(shifted.Hunt.Minds[slot].Aim),
                    $"A silent sailor redirected the search at tick {i}");
            }
            Program.Require(awake.At.Distance(from) > .25f && awake.At.Distance(here) < from.Distance(here),
                "The Briar did not approach the call");
            Program.Require(g.Checkpoint().AsSpan().SequenceEqual(replay.Checkpoint()),
                "The sound was forgotten after reload");
            ThroughStone();
        }

        // An older build really did send the settlement home while it
        // was still light. Its checkpoint should survive a second save.
        void OneSunset()
        {
            using var day = Mount(start);
            using var old = Mount(start);
            day.Hunt.Awake = old.Hunt.Awake = true;
            day.Hunt.AwakeTicks = old.Hunt.AwakeTicks = 1;
            old.EarlierEvening();
            Tick(old);
            Tick(day);
            Program.Require(day.Clock < Rules.Dusk && day.VillageHour == day.Clock &&
                old.VillageHour == Rules.Dusk && day.Clock == old.Clock,
                "Lifting the glass changed the hour of work");
            byte[] past = old.Checkpoint();
            using var replay = Mount(past);
            Program.Require(past.AsSpan().SequenceEqual(replay.Checkpoint()), "Lost an early evening on reload");
            int number = day.Hunt.Day;
            foreach (var visit in new[] { old, replay, day })
            {
                Tick(visit);
                Program.Require(visit.VillageHour == (visit == day ? visit.Clock : Rules.Dusk),
                    "The old village went back to work before the sun caught up");
                visit.Hour(Rules.Dusk - 1);
                Tick(visit);
                Tick(visit);
                Program.Require(visit.Clock == Rules.Dusk + 1 && visit.VillageHour == visit.Clock &&
                    visit.Hunt.Day == number, "Evening was counted twice");
                visit.Hour(Rules.Day - 1);
                Tick(visit);
                Tick(visit);
                Program.Require(visit.Clock == 1 && visit.VillageHour == 1 && visit.Hunt.Day == number + 1,
                    "The town missed dawn with the glass out");
            }
            Program.Require(old.Checkpoint().AsSpan().SequenceEqual(replay.Checkpoint()),
                "The old evening changed after a night and a reload");
        }

        // The same patch and the same footfall have the same effect on
        // both legs. Change only the stride on the saved patch.
        void CrossRoots()
        {
            using var before = Mount(start);
            before.Calm();
            foreach (var h in before.HuntPlan.Hazards)
            {
                if (h.Kind != HazardKind.Roots || !before.Room(h.At)) continue;
                Put(before, 0, h.At, h.Y + .02f);
                foreach (bool awake in new[] { false, true })
                {
                    before.Hunt.Awake = awake;
                    before.Hunt.AwakeTicks = awake ? 1 : 0;
                    var checkpoint = before.Checkpoint();
                    using var walk = Mount(checkpoint);
                    using var rush = Mount(checkpoint);
                    Point stride = new Point(1, 0);
                    Tick(walk, stride);
                    Tick(rush, stride * Walking.Sprint);
                    Program.Require(walk[0].Moving && !walk.Hunt.Snared(0) && rush.Hunt.Snared(0),
                        $"The roots at {h.At} ignored the stride (awake {awake})");
                }
                return;
            }
            throw new InvalidOperationException("The walking trial needs a reachable root patch");
        }

        // Adjacent courts are closer in a straight line. A wall forces
        // the sound around at least three openings, out of earshot.
        void ThroughStone()
        {
            using var g = Mount(start);
            g.Calm();
            var maze = g.HuntPlan.Maze;
            for (int bay = 0; bay < maze.Bays.Count; bay++)
            for (int side = 0; side < 4; side++)
            {
                int other = maze.Beside(bay, side);
                if (other < 0 || maze.Open(bay, side)) continue;
                Point source = maze.Bays[bay].At, ear = maze.Bays[other].At;
                if (!g.Room(source) || !g.Room(ear) || g.Glimpse(ear, source)) continue;
                Put(g, 0, source, chart.First.Sample(source).Y + .02f);
                int slot = g.Hunt.FoeCount - 1;
                ref Foe animal = ref g.Hunt.Foes[slot];
                animal = new Foe
                {
                    Kind = FoeKind.Briar, Health = Foes.Card(FoeKind.Briar).Health,
                    At = ear, Anchor = ear, Home = (short)other, Target = -1,
                    Y = chart.First.Sample(ear).Y, State = FoeState.Rest
                };
                g.Hunt.Minds[slot] = default;
                for (int i = 0; i < 6; i++) Tick(g, verb: i == 0 ? Verb.Call : Verb.None);
                Program.Require(animal.At.Equals(ear) && animal.State == FoeState.Rest &&
                    animal.Target < 0 && g.Hunt.Minds[slot].Aim.Squared == 0,
                    "A call through solid stone alerted the next court");
                return;
            }
            throw new InvalidOperationException("No screened adjacent courts for the listening trial");
        }
    }
}

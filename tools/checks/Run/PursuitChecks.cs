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
            foreach (var bay in g.HuntPlan.Maze.Bays)
            {
                if (bay.At.Distance(here) < 8 || bay.At.Distance(from) > RunRules.NearFoes - 6 ||
                    (bay.At - from).Unit.Dot((here - from).Unit) > .4f ||
                    shifted.Glimpse(from, bay.At) || !shifted.Room(bay.At)) continue;
                moved = bay.At;
                Put(shifted, 0, bay.At, bay.Y + .02f);
                break;
            }
            Program.Require(moved.Squared > 0, "The trial needs a second hiding place");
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

using System;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.Simulation;

namespace Labyrinth.Checks.Run
{
    internal sealed partial class HuntTrials
    {
        // On the same island a lift can be witnessed, but only by the
        // people there. The hour, injured Hunter and population persist.
        internal void Departure()
        {
            if (game.HuntPlan.Edition < 3) return;
            using var g = Mount(start);
            var plan = g.HuntPlan;
            var r = g.Hunt;
            int threat = r.Threat, n = r.FoeCount;
            var before = r.Foes.Take(n).ToArray();
            var present = Enumerable.Range(0, plan.Spots.Count).Where(r.Present).ToArray();
            r.Foes[0].Health = 2;
            g.Give(0);
            Tick(g);
            Program.Require(r.Awake && r.Threat == threat && r.Foes[0].Health == 2 &&
                g.VillageHour == g.Clock, "A lift healed the Hunter, changed the danger or sent the village home");
            for (int j = 0; j <= RunRules.WaveFirst + 2; j++)
            {
                Program.Require(r.FoeCount == n, "A new group arrived on the treasure clock");
                for (int i = 1; i < n; i++)
                {
                    var a = before[i];
                    var b = r.Foes[i];
                    if (a.Kind != b.Kind || !a.Alive && b.Alive || a.At.Distance(b.At) >= 1)
                        throw new InvalidOperationException($"A {a.Kind} appeared, shifted or rose unexpectedly on the return at {g.Tick}");
                    before[i] = b;
                }
                Tick(g);
            }
            Program.Require(present.All(r.Present), "Distant speakers vanished after a lift");
            Witnesses();
            KeepWatch();
            QuayHelp();
        }

        // A favour cannot summon somebody across the island. The same
        // person must be there first, recognise us and stay after reload.
        void QuayHelp()
        {
            using var local = Mount(start);
            var r = local.Hunt;
            int count = r.FoeCount;
            int i = Array.FindIndex(r.Foes, 0, count, f => f.Home == RunPlan.QuayWatch);
            if (i < 0) return;
            Point post = r.Foes[i].Anchor;
            var jobs = local.HuntPlan.Jobs;
            int job = Enumerable.Range(0, jobs.Count).First(k => jobs[k].Card.Friend);
            var favour = Mark.Paid0 + (byte)job;
            Point at = Enumerable.Range(0, 24).Select(k => post + Point.Forward(k * MathF.PI / 12) * 3)
                .First(p => local.Room(p) && local.Glimpse(post, p));
            local.StandAt(0, at, chart.First.Sample(at).Y);
            for (int j = 0; j < 6; j++) Tick(local);
            Program.Require(r.Mated(i) < 0 && r.Foes[i].Alive, "A stranger joined without a favour");
            using var distant = Mount(local.Checkpoint());
            Point ship = distant.Harbor.Seat(0);
            distant.StandAt(0, ship, Harbor.Deck);
            distant.Hunt.Learn(favour);
            r.Learn(favour);
            for (int j = 0; j < 6; j++) { Tick(distant); Tick(local); }
            Program.Require(distant.Hunt.Mated(i) < 0 && distant.Hunt.Foes[i].At.Equals(post),
                "The quay watch noticed a sailor aboard the ship");
            using var again = Mount(local.Checkpoint());
            int place = again.Hunt.Mated(i);
            Program.Require(place >= 0 && again.Hunt.Party[place].Kind == MateKind.Friend &&
                again.Hunt.FoeCount == count && again.Hunt.Foes[i].Anchor.Equals(post),
                "A favour did not recruit the original watch at the quay");
        }

        // A worn red thread and a carrier behind a turn. Step into the
        // same court with and without the glass, then break sight again.
        void Witnesses()
        {
            using var hidden = Hunted(2, out Point here, out Point beyond);
            hidden.Calm();
            var r = hidden.Hunt;
            r.Learn(Mark.Threaded);
            int actor = r.FoeCount - 1;
            r.Foes[actor] = new Foe
            {
                At = beyond, Anchor = beyond, Y = chart.First.Sample(beyond).Y,
                Home = (short)hidden.HuntPlan.Maze.Find(beyond), Yaw = (here - beyond).Yaw,
                Kind = FoeKind.Acolyte, Target = -1, Health = Foes.Card(FoeKind.Acolyte).Health
            };
            r.Minds[actor] = default;
            hidden.Give(0);
            for (int i = 0; i < 8; i++) Tick(hidden);
            Program.Require(hidden.HeldBy(0), "The test carrier lost the glass behind the corner");
            Program.Require(r.Awake && !r.Foes[actor].Woken, "The acolyte saw the glass through stone");
            Point stand = beyond + (here - beyond).Unit * 2.4f;
            Program.Require(hidden.Room(stand) && hidden.Glimpse(beyond, stand), "Missing clear witness position");
            using var empty = Mount(hidden.Checkpoint());
            foreach (var visit in new[] { hidden, empty })
            {
                visit.StandAt(0, stand, chart.First.Sample(stand).Y, beyond - stand);
                visit.Give(visit == hidden ? 0 : -1);
                for (int i = 0; i < 8; i++) Tick(visit);
            }
            Program.Require(hidden.HeldBy(0), "The test carrier dropped the glass in the court");
            Program.Require(r.Foes[actor].Alive && empty.Hunt.Foes[actor].Alive &&
                r.Foes[actor].Woken && !empty.Hunt.Foes[actor].Woken,
                "The acolyte ignored what the crew actually carried");
            using var after = Mount(hidden.Checkpoint());
            Program.Require(after.Hunt.Foes[actor].Woken, "A witness forgot on reload");
        }

        void KeepWatch()
        {
            // A sailor on the road can draw the watch off its route.
            using var watch = Mount(null);
            watch.Join(0);
            var r = watch.Hunt;
            var plan = watch.HuntPlan;
            int n = r.FoeCount;
            var posts = Enumerable.Range(0, n).Where(i => r.Foes[i].Home == RunPlan.WatchHome).ToArray();
            Program.Require(posts.Length == plan.Dens.Count(d => d.Bay == RunPlan.WatchHome), "Watch missing at launch");
            watch.Hour(Rules.Dusk - 1);
            Tick(watch);
            using var again = Mount(watch.Checkpoint());
            foreach (var visit in new[] { watch, again })
            {
                visit.Hour(Rules.Night);
                for (int i = 0; i < 13 * Rules.Hz; i++) Tick(visit);
                Program.Require(visit.Hunt.FoeCount == n, "Dusk made a new watch");
                foreach (int i in posts)
                {
                    var f = visit.Hunt.Foes[i];
                    Program.Require(f.Alive && plan.WatchPost(f.Anchor, visit.Clock, out Point post) &&
                        f.At.Distance(post) < .8f, $"A {f.Kind} never reached the road from {f.Anchor}");
                }
                visit.Hour(Rules.Day - 1);
                for (int i = 0; i < 13 * Rules.Hz; i++) Tick(visit);
                foreach (int i in posts)
                {
                    var f = visit.Hunt.Foes[i];
                    Program.Require(f.Alive && f.At.Distance(f.Anchor) < .8f,
                        $"A {f.Kind} never walked home from the road to {f.Anchor}");
                }
            }
            Program.Require(watch.Checkpoint().AsSpan().SequenceEqual(again.Checkpoint()), "Night patrol changed on reload");
        }
    }
}

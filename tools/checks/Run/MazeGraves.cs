using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Contracts;

namespace Labyrinth.Checks.Run
{
    // The tombs of the Crypt, as a player goes about them and as a trial of
    // what they promise.
    internal sealed partial class HuntBot
    {
        internal int Unearthed, Risen, Passed;

        // Read the lid first. The careful leave the uneasy ones alone, unless
        // they are fit for whoever gets up, and let go of one that stirs
        // when they are not.
        bool Unearth(int i)
        {
            if (Run.Has(i, RunState.Opened)) return true;
            var grave = plan.Graves[plan.Spots[i].Arg];
            int odds = Grave.Odds(grave.Sign);
            bool fit = Me.Health * 4 >= Me.Most * 3, wary = habit.Nerve > .9f;
            if (Run.Awake || odds > (wary ? fit ? 50 : 0 : fit ? 80 : 30)) { Passed++; return false; }
            if (!Approach(i) || Me.Hint != RunHint.Pry) return false;
            Tick(verb: Verb.Use);
            for (int n = 0; n < 2 * RunRules.PryTicks && Run.Prying[seat] >= 0; n++)
            {
                if (Run.Stirring(plan.Spots[i].Arg) && wary && Me.Health * 2 < Me.Most) { Say($"left a tomb alone that stirred ({grave.Sign})"); Go(plan.Maze.Bays[grave.Bay].At, .8f); return false; }
                if (!Defend()) Tick();
            }
            if (!Run.Has(i, RunState.Opened)) return false;
            Unearthed++;
            bool up = Run.Foes.Take(Run.FoeCount).Any(f => f.Alive && f.Kind == grave.Owner && f.State == FoeState.Notice && f.At.Distance(plan.Spots[i].At) < 4);
            if (up) Risen++;
            Say($"opened a tomb ({grave.Sign}){(up ? $" and the {grave.Owner} in it got up" : "")}");
            for (int n = 0; up && n < 40 * Rules.Hz && Run.Foes.Take(Run.FoeCount).Any(f => f.Alive && f.Target == seat && f.At.Distance(Here) < 9); n++) if (!Defend()) Tick();
            return true;
        }

        internal IEnumerable<(string What, bool Good, string Note)> TryGraves()
        {
            for (int k = 0; k < plan.Graves.Count; k++)
            {
                var grave = plan.Graves[k];
                var s = plan.Spots[grave.Spot];
                string where = $"{grave.Sign} at {s.At}{(grave.Restless ? $" with a {grave.Owner}" : "")}";
                Point stand = s.At + s.Facing * (s.Solid + .75f);
                game.Place(0, stand, site.Sample(stand).Y);
                // On their feet again, whatever the last one did to them.
                for (int n = 0; n < 45; n++) Tick();
                game.Place(0, stand, site.Sample(stand).Y);
                Tick();
                Turnface(s.At);
                bool offered = Me.Hint == RunHint.Pry && Me.HintArg == grave.Spot;
                yield return ("tomb offered", offered, $"{where}: offered {Me.Hint} {Me.HintArg} at {Here}");
                if (!offered) continue;
                // Half way, let go, and go on. What was done stays done.
                Tick(verb: Verb.Use);
                int ticks = 0;
                float loud = 0;
                for (; ticks < RunRules.PryTicks / 3; ticks++) { game.Hush(); Tick(); loud = MathF.Max(loud, game.Din(0)); }
                int had = Run.Lids[k];
                for (int n = 0; n < 8; n++) Tick(s.Facing);
                bool kept = Run.Prying[0] < 0 && Run.Lids[k] >= had && Run.Lids[k] < had + 4;
                for (int n = 0; n < 60; n++) Tick();
                kept &= Run.Lids[k] < had + 4;
                game.Place(0, stand, site.Sample(stand).Y);
                Tick();
                Turnface(s.At);
                yield return ("tomb let go", kept && loud == RunRules.PryDin, $"{where}: {had} of {RunRules.PryTicks} became {Run.Lids[k]}, heard at {loud} m");
                Tick(verb: Verb.Use);
                bool stirred = false;
                for (ticks = Run.Lids[k]; Run.Prying[0] >= 0 && ticks < 3 * RunRules.PryTicks; ticks++) { stirred |= Run.Stirring(k); game.Hush(); Tick(); if (ticks == RunRules.PryTicks / 2) Reload(); }
                var up = Run.Foes.Take(Run.FoeCount).Where(f => f.Alive && f.At.Distance(s.At) < 4).ToList();
                bool right = Run.Has(grave.Spot, RunState.Opened) && Math.Abs(ticks - RunRules.PryTicks) < 5 && stirred == grave.Restless &&
                             (grave.Restless ? up.Count == 1 && up[0].Kind == grave.Owner && game.Room(up[0].At) : up.Count == 0);
                yield return ("tomb opened", right, $"{where}: opened {Run.Has(grave.Spot, RunState.Opened)} after {ticks} ticks, stirred {stirred}, {up.Count} up{(up.Count > 0 ? $", a {up[0].Kind} at {up[0].At}" : "")}");
                if (grave.Restless)
                {
                    // Nobody is struck before they have had time to look round.
                    int until = 0;
                    byte was = Me.Health;
                    while (until < 6 * Rules.Hz && Me.Health == was) { game.Hush(); Tick(); until++; }
                    yield return ("fair warning", until >= RunRules.RiseTicks, $"{where}: struck after {until} ticks");
                }
                game.Place(0, stand, site.Sample(stand).Y);
                Array.Clear(Me.Pocket, 0, Me.Pocket.Length); Array.Clear(Me.Count, 0, Me.Count.Length);
                Tick();
                Turnface(s.At);
                for (int n = 0; n < 3 && Me.Hint == RunHint.Search; n++) { Tick(verb: Verb.Use); for (int t = 0; t < 6; t++) Tick(); }
                yield return ("tomb emptied", Run.Has(grave.Spot, 1) && (s.B.Empty || Run.Has(grave.Spot, 2)), $"{where}: offered {Me.Hint} {Me.HintArg}");
            }
        }

        // Two at one lid: twice as fast, and heard from further off.
        internal IEnumerable<(string What, bool Good, string Note)> TryGravesTogether()
        {
            if (plan.Graves.Count == 0 || input.Length < 2) yield break;
            var grave = plan.Graves[0];
            var s = plan.Spots[grave.Spot];
            int ticks = 0;
            float loud = 0;
            // Side by side, wherever there is room for the second.
            foreach (float aside in new[] { .45f, -.45f, .95f, -.95f })
            {
                for (int seat = 0; seat < 2; seat++)
                {
                    Point stand = s.At + s.Facing * (s.Solid + .75f) + s.Facing.Right * (MathF.Abs(aside) < .5f ? (seat * 2 - 1) * aside : seat * aside);
                    game.Place(seat, stand, site.Sample(stand).Y);
                }
                helpers = true;
                for (int n = 0; n < 10; n++) Tick();
                Run.Lids[0] = 0;
                Run.Prying[0] = Run.Prying[1] = 0;
                loud = 0;
                for (ticks = 0; Run.Prying[0] >= 0 && Run.Prying[1] >= 0 && ticks < 300; ticks++) { game.Hush(); Tick(); loud = MathF.Max(loud, game.Din(0)); }
                if (Run.Has(grave.Spot, RunState.Opened)) break;
            }
            helpers = false;
            yield return ("tomb together", Run.Has(grave.Spot, RunState.Opened) && ticks <= RunRules.PryTicks / 2 + 3 && loud == RunRules.PryDin + RunRules.PryMore, $"{grave.Sign} at {s.At}: {ticks} ticks, heard at {loud} m");
        }
        bool helpers; // the mates stand still and work
    }
}

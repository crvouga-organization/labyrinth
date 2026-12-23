using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.Simulation;

namespace Labyrinth.Checks.Run
{
    // How a player spent their time in one area.
    internal sealed class Spell
    {
        internal int Ticks, Blows, Lost, Climbs, Finds, Talks, Still;
        internal readonly HashSet<int> Seen = new HashSet<int>();
    }

    // What a player learns about the maze: watch before stepping, tread
    // softly where it says so, get up when it roars, and take the stairs.
    internal sealed partial class HuntBot
    {
        int bags, climbing;
        Talk page;

        void Dwell(int lost)
        {
            var kind = plan.AreaAt(Here);
            int now = Run.Coins + Enumerable.Range(0, Me.Pocket.Length).Sum(i => Me.Count[i] * 100);
            if (kind != AreaKind.None)
            {
                if (!report.Areas.TryGetValue(kind, out var spell)) report.Areas.Add(kind, spell = new Spell());
                spell.Ticks++;
                spell.Seen.Add(plan.Maze.Find(Here));
                spell.Lost += lost;
                foreach (var e in game.Events) if (e.Kind == VoyageEventKind.Hit && e.Seat == 0) spell.Blows++;
                if (Me.Climb > 0 && climbing == 0) spell.Climbs++;
                if (now > bags) spell.Finds++;
                if (Me.Page != Talk.None && page == Talk.None) spell.Talks++;
                if (!Self.Moving) spell.Still++;
            }
            bags = now; climbing = Me.Climb; page = Me.Page;
        }

        internal int Shelters, Waits, Lofts, Laddered, Turns;
        bool Held => Run.Snared(seat) || Me.Climb > 0;
        AreaKind AreaHere => plan.AreaAt(Here);

        // Whether the next second of this walk meets something that swings,
        // falls or breathes, when standing still would not.
        bool Beware(Point walk)
        {
            if (plan.Hazards.Count == 0) return false;
            if (AreaHere == AreaKind.Library && (Run.Flying(out bool rustle) || rustle)) { Waits++; return true; }
            // A load is slower across, and so is a coat of rings.
            float speed = (Loaded ? 3.45f : 4) * (Me.Armour == Ware.Mail ? .95f : 1) * (Loaded && plan.Curse == Curse.Leaden ? RunRules.HeavyPace : 1);
            foreach (var h in plan.Hazards)
            {
                if (h.At.Distance(Here) > 8 || Run.Still(h.Kind) || h.Kind is HazardKind.Roots or HazardKind.Chimney) continue;
                bool ahead = false, here = false;
                for (int k = 1; k <= 30; k++)
                {
                    ahead |= h.Strikes(Here + walk * (speed * k * Rules.Seconds), Self.Y, .42f, Run.Ticks + k, Run.Awake) ||
                             h.Strikes(Here + walk * (speed * .8f * k * Rules.Seconds), Self.Y, .42f, Run.Ticks + k, Run.Awake);
                    here |= h.Strikes(Here, Self.Y, .4f, Run.Ticks + k, Run.Awake);
                }
                if (ahead && !here) return Dither();
            }
            return false;
        }

        // Nobody waits for somebody behind a wall where something is about to
        // come down on them.
        bool Under(out Point aside)
        {
            aside = default;
            foreach (var h in plan.Hazards)
            {
                if (h.At.Distance(Here) > 4 || Run.Still(h.Kind) || h.Kind is HazardKind.Roots or HazardKind.Chimney) continue;
                for (int k = 1; k <= 45; k++)
                    if (h.Strikes(Here, Self.Y, .5f, Run.Ticks + k, Run.Awake)) { aside = (Here - h.At).Unit; return true; }
            }
            return false;
        }

        // Where the gaps never line up with somebody's pace there is no
        // right moment. After a while anybody takes a blow and runs.
        int dithered, dared;
        Point dithering;
        bool Dither()
        {
            if (Run.Ticks < dared) return false;
            if (dithering.Distance(Here) > .4f) { dithering = Here; dithered = 0; }
            if (++dithered > 15 * Rules.Hz)
            {
                Say($"waited long enough at {Here} in the {AreaHere} and goes");
                dared = Run.Ticks + 2 * Rules.Hz;
                dithered = 0;
                return false;
            }
            Waits++;
            return true;
        }

        // While the books are up nothing in there moves, and neither does this.
        bool Statue()
        {
            if (AreaHere != AreaKind.Library || !(Run.Flying(out bool rustle) || rustle)) return false;
            Point look = default;
            float near = Wares.Card(Me.Weapon).Reach + .4f;
            for (int i = 0; i < Run.FoeCount; i++)
            {
                Foe f = Run.Foes[i];
                if (!f.Alive || f.Kind == FoeKind.Porter || Foes.Hidden(f) || f.At.Distance(Here) >= near) continue;
                near = f.At.Distance(Here);
                look = f.At - Here;
            }
            Tick(look: look, verb: look.Squared > 0 && !Loaded && Me.Ready == 0 ? Verb.Attack : Verb.None);
            Waits++;
            return true;
        }

        // What the people of the maze have that is worth a detour.
        void Barter(Ring ring)
        {
            bool Near(Person who) { int i = Find(SpotKind.Person, (int)who); return i >= 0 && plan.Spots[i].Ring == ring && Run.Present(i); }
            void With(Person who, int coins, Func<Choice, bool> wanted, string what)
            {
                if (Run.Coins < coins || !Near(who)) return;
                try { if (Meet(who) && Reply(wanted)) Say(what); Leave(); }
                catch (Blocked e) { Say($"no way to {who}: {e.Message}"); }
            }
            if (Me.Find(Ware.Bread) >= 0 && !Run.Knows(Mark.HalvardFed)) With(Person.Halvard, 0, c => c.Take == Ware.Bread, "fed the surveyor");
            if (Me.Health <= Me.Most - 4) With(Person.Una, 4, c => c.Deed == Deed.Meal, "ate with the gardener");
            if (!Run.Knows(Mark.DaskPaid)) With(Person.Dask, 10, c => c.Set == Mark.DaskPaid, "paid the rival off");
            if (!Run.Knows(Mark.WorksHeld)) With(Person.Esker, 12, c => c.Set == Mark.WorksHeld, "had the works stopped");
            if (Me.Health <= Me.Most - 4) With(Person.Ibb, 8, c => c.Deed == Deed.Heal, "was bound up in the library");
        }

        // Sit by a fire until it stops helping, if it is worth the walk.
        void Breathe(Ring ring)
        {
            int fire = Find(SpotKind.Hearth, ring: ring);
            if (fire < 0 || !Run.Burning(fire) || !Worn()) return;
            byte was = Me.Health;
            try { Go(plan.Spots[fire].At + plan.Spots[fire].Facing * 1.9f, .4f); }
            catch (Blocked) { return; }
            for (int i = 0; i < 120 * Rules.Hz && Worn(); i++) if (!Defend()) Tick();
            Say($"rested by the fire from {was} to {Me.Health}");
        }

        // Hurt, with nothing left to put on it. Nobody goes looking for the
        // next coffer like that while they have money and know of a fire.
        int recovered;
        void Recover(Ring ring)
        {
            if (!habit.Explore || Me.Health > Me.Most / 2 || Run.Ticks < recovered || Run.Awake) return;
            if (Me.Find(Ware.Bread) >= 0 || Me.Find(Ware.Bandage) >= 0 || Me.Find(Ware.Tonic) >= 0) return;
            recovered = Run.Ticks + 180 * Rules.Hz;
            Say("is hurt and has nothing left for it");
            try { Barter(ring); if (ring == Ring.Stone) Spend(true); }
            catch (Blocked) { }
            if (Me.Health <= Me.Most / 2) Breathe(ring);
        }

        // Where running costs more than it saves.
        bool Softly()
        {
            if (AreaHere == AreaKind.Library && !Run.Awake && Run.Hush > RunRules.HushMost * 6 / 10) return true;
            foreach (var h in plan.Hazards)
                if (h.Kind == HazardKind.Roots && h.At.Distance(Here) < h.Reach + 1.2f) return true;
            return false;
        }

        // Awake, the roots feel a walker too. They lie to one side of the
        // lane, and there is room to pass on the other.
        void Rooted(List<(Point, float)> seen)
        {
            foreach (var h in plan.Hazards)
            {
                float gap = h.At.Distance(Here);
                if (h.Kind == HazardKind.Hand && gap < 30 && !Run.Still(h.Kind)) seen.Add((h.At, MathF.Min(Hazard.HandLength + .35f, gap - .4f)));
                if (h.Kind == HazardKind.Roots && Run.Awake && gap < 30) seen.Add((h.At, MathF.Min(h.Reach + .12f, gap - .4f)));
            }
            seen.RemoveAll(x => x.Item2 <= .1f);
        }

        bool sheltering;
        // Off the floor before the water comes, and down again behind it.
        bool Shelter()
        {
            if (sheltering || AreaHere != AreaKind.Flood || Run.Surge == 0 || Run.Surge > RunRules.SurgeLength - 40) return false;
            int bay = plan.Maze.Find(Here);
            Built stair = default, bank = default;
            float near = 7;
            foreach (var b in plan.Built.All)
            {
                if (b.Kind != BuiltKind.Stairs || b.Bay != bay) continue;
                Point foot = Foot(b);
                if (foot.Distance(Here) >= near) continue;
                foreach (var c in plan.Built.All)
                    if (c.Kind == BuiltKind.Plinth && c.Bay == bay && c.Gap(b.At) < b.Half.Length + .1f && MathF.Abs(c.Top - b.Top - b.Rise.Length) < .3f) { stair = b; bank = c; near = foot.Distance(Here); }
            }
            if (near == 7) return false;
            sheltering = true;
            Shelters++;
            try
            {
                Point up = stair.Rise.Unit;
                if (Walk(Foot(stair), 60) && Walk(stair.At + up * (stair.Rise.X != 0 ? stair.Half.X : stair.Half.Z) * .8f, 60)) Walk(bank.At, 40);
                for (int i = 0; i < RunRules.SurgeRoar + RunRules.SurgeLength && Run.Surge != 0; i++) if (!Defend()) Tick();
                Walk(Foot(stair), 60);
            }
            finally { sheltering = false; }
            return true;
        }

        // Off a bank or its steps by the way that leads down, if that is where
        // somebody was left standing.
        bool StepDown()
        {
            int bay = plan.Maze.Find(Here);
            foreach (var b in plan.Built.All)
            {
                if (b.Bay != bay || b.Kind is not (BuiltKind.Plinth or BuiltKind.Stairs) || b.Gap(Here) > .1f || Self.Y < b.Bottom + .3f) continue;
                foreach (var stair in plan.Built.All)
                {
                    if (stair.Kind != BuiltKind.Stairs || stair.Bay != bay || stair.At.Distance(b.At) > 3.4f || plan.Lofts.Any(l => l.Bay == bay)) continue;
                    float half = stair.Rise.X != 0 ? stair.Half.X : stair.Half.Z;
                    if (b.Kind == BuiltKind.Plinth) Walk(stair.At + stair.Rise.Unit * half * .9f, 60);
                    if (Walk(stair.At, 60) && Walk(Foot(stair), 90)) return true;
                }
            }
            return false;
        }

        // The treasure let go on a bank while the water went by. Only the steps
        // lead up to it, and down again with it. It may lie on the steps
        // themselves, where no way ends either. Whoever stands on them already
        // only has to bend down, so that is tried first.
        bool Fetch(Body item)
        {
            foreach (var stair in plan.Built.All)
            {
                if (slips % 4 != 1) break;
                if (stair.Kind != BuiltKind.Stairs || stair.Gap(item.Position) > .1f || MathF.Abs(stair.TopAt(item.Position - stair.At) - item.Y) > .5f) continue;
                if (stair.Gap(Here) <= 0 && MathF.Abs(stair.TopAt(Here - stair.At) - Self.Y) < .5f) continue;
                try { Go(Foot(stair), .2f); } catch (Blocked) { continue; }
                Walk(item.Position + (Here - item.Position).Unit * .85f, 90);
                Face(item.Position, -.7f);
                if (game.Hint(seat).Action != UseAction.Lift || !Lift()) continue;
                Say($"went up a stair for it at {item.Position}");
                Walk(Foot(stair), 150);
                return Loaded;
            }
            if (item.Y < Self.Y + .5f) return false;
            foreach (var bank in plan.Built.All)
            {
                if (bank.Kind != BuiltKind.Plinth || bank.Gap(item.Position) > .1f || MathF.Abs(bank.Top - item.Y) > .4f) continue;
                foreach (var stair in plan.Built.All)
                {
                    if (stair.Kind != BuiltKind.Stairs || stair.Bay != bank.Bay || bank.Gap(stair.At) > stair.Half.Length + .1f || MathF.Abs(bank.Top - stair.Top - stair.Rise.Length) > .3f) continue;
                    Point top = stair.At + stair.Rise.Unit * ((stair.Rise.X != 0 ? stair.Half.X : stair.Half.Z) * .8f);
                    Go(Foot(stair), .2f);
                    if (!Walk(top, 90)) continue;
                    Walk(item.Position + (Here - item.Position).Unit * .85f, 90);
                    Face(item.Position, -.7f);
                    if (game.Hint(seat).Action != UseAction.Lift || !Lift()) continue;
                    Say($"went up on a bank for it at {item.Position}");
                    if (Walk(top, 120)) Walk(Foot(stair), 150);
                    return Loaded;
                }
            }
            return false;
        }

        static Point Foot(in Built stair) => stair.At - stair.Rise.Unit * ((stair.Rise.X != 0 ? stair.Half.X : stair.Half.Z) + .45f);

        // Straight there, for as long as it takes and no longer.
        bool Walk(Point to, int ticks, float near = .16f, bool run = false)
        {
            for (int i = 0; i < ticks && Here.Distance(to) > near; i++)
            {
                if (Held) { Tick(); continue; }
                if (Self.Life != Condition.Awake || Defend()) continue;
                Point d = to - Here;
                Tick(d.Unit * MathF.Min(run ? Walking.Sprint : 1, MathF.Max(.15f, d.Length * 6)), d);
            }
            return Here.Distance(to) <= near + .1f;
        }

        // Up the stairs, over whatever is missing, and down by the ladder.
        // One goes and the others wait below, and nobody walks in those steps.
        internal bool Ascend(in Loft loft)
        {
            aloft = loft;
            try { return Rob(loft); }
            finally { aloft = null; Forget(); }
        }

        bool Rob(in Loft loft)
        {
            Built raft = default;
            foreach (var b in plan.Built.All) if (b.Kind == BuiltKind.Raft && b.Bay == loft.Bay) raft = b;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                Go(loft.Foot, .2f);
                if (!Walk(loft.Head, 150) || Self.Y < loft.Deck - .5f || !Walk(loft.Near, 40)) { Say($"no way up at {Here} y {Self.Y:F2} deck {loft.Deck:F2}{Beside()}"); continue; }
                Point over = (loft.Far - loft.Near).Unit;
                switch (loft.Gap)
                {
                    case GapKind.Boards:
                        Turnface(loft.Far);
                        Walk(loft.Far, 60, run: true);
                        break;
                    case GapKind.Rope:
                        Turnface(loft.Far);
                        if (Me.Hint == RunHint.SwingOver) Tick(verb: Verb.Use);
                        for (int i = 0; i < 90 && Me.Climb > 0; i++) Tick();
                        break;
                    case GapKind.Raft:
                        float edge = raft.Travel.Length;
                        for (int i = 0; i < 2 * raft.Period && raft.Shift(Run.Ticks + 4).Dot(over) > -edge * .97f; i++) if (!Defend()) Tick();
                        for (int i = 0; i < 40 && Here.Distance(raft.At + raft.Shift(Run.Ticks)) > .2f; i++) { Point d = raft.At + raft.Shift(Run.Ticks) - Here; Tick(d.Unit * MathF.Min(1, d.Length * 6), over); }
                        for (int i = 0; i < 2 * raft.Period && raft.Shift(Run.Ticks + 2).Dot(over) < edge * .97f; i++) Tick(look: over);
                        break;
                }
                if (Walk(loft.Far, 60) && Self.Y > loft.Deck - .5f) break;
                Say($"fell off the {loft.Gap} in the {loft.Area}, now {Here} y {Self.Y:F2} deck {loft.Deck:F2}");
                Wait(60 * Rules.Hz);
                if (attempt == 2) return false;
            }
            if (Self.Y < loft.Deck - .5f) return false;
            var chest = plan.Spots[loft.Chest];
            Walk(chest.At + chest.Facing * 1.05f, 60);
            for (int n = 0; n < 6; n++)
            {
                Turnface(chest.At);
                if (Me.HintArg != loft.Chest || Me.Hint != RunHint.Search) break;
                Tick(verb: Verb.Use);
                for (int i = 0; i < 6; i++) Tick();
            }
            bool emptied = Run.Has(loft.Chest, RunState.Opened);
            Lofts++;
            Say(emptied ? $"robbed the loft in the {loft.Area} over the {loft.Gap}" : $"could not open the loft in the {loft.Area}, offered {Me.Hint} {Me.HintArg} at {Here} for {chest.At}");
            Descend(loft.Ladder);
            return emptied;
        }

        void Turnface(Point at)
        {
            for (int i = 0; i < 45; i++)
            {
                Point d = at - Here;
                if (d.Length < .05f || MathF.Abs(Arc(d.Yaw - Self.Yaw)) < .02f) return;
                Tick(look: d);
            }
        }

        // Kick it down if it is not down already, and climb.
        internal bool Descend(int top)
        {
            var s = plan.Spots[top];
            var to = plan.Spots[s.Link];
            if (!Walk(s.At, 90, .2f)) return false;
            Turnface(to.At);
            if (Me.Hint == RunHint.LetDown && Me.HintArg == top) { Tick(verb: Verb.Use); Tick(look: to.At - Here); }
            for (int i = 0; i < 10 && !(Me.Hint == RunHint.Climb && Me.HintArg == top); i++) Tick(look: to.At - Here);
            if (Me.Hint != RunHint.Climb) { Say($"no ladder at {Here} y {Self.Y:F2}, offered {Me.Hint} {Me.HintArg} for {top} at {s.At} {s.Y:F2}"); return false; }
            Tick(verb: Verb.Use);
            for (int i = 0; i < 260 && Me.Climb > 0; i++) Tick();
            if (Here.Distance(to.At) > .6f || MathF.Abs(Self.Y - to.Y) > .5f) { Say($"climbed to {Here} y {Self.Y:F2} instead of {to.At} {to.Y:F2}"); return false; }
            Laddered++;
            return true;
        }

        // A ladder let down on the way in spares whoever carries the treasure
        // the walk round on the way out. Taken where it saves a court or more.
        internal int Hauled;
        internal float Saved;
        readonly HashSet<int> climbed = new HashSet<int>();
        bool OverWall(Point target)
        {
            var map = Map(Loaded ? .9f : .42f);
            float open = Loaded ? 2.3f : Open, plain = map.Length(game, Here, target, open), least = plain - 14;
            int best = -1;
            for (int i = 0; i < plan.Spots.Count; i++)
            {
                var s = plan.Spots[i];
                if (s.Kind != SpotKind.Ladder || !Run.Has(i, RunState.Opened) || climbed.Contains(i) || s.Arg > 1 || plan.Spots[s.Link].Arg > 1) continue;
                float by = map.Length(game, Here, s.At, open) + map.Length(game, plan.Spots[s.Link].At, target, open) + 8;
                if (by < least) { least = by; best = i; }
            }
            if (best < 0) return false;
            climbed.Add(best);
            climbed.Add(plan.Spots[best].Link);
            bool had = Loaded;
            Go(plan.Spots[best].At, .3f, () => Loaded != had);
            if (Loaded != had) return false;
            if (!Descend(best)) { Say("could not get over the ladder with it"); return false; }
            if (Loaded) { Hauled++; Saved += plain - least; }
            Say($"went over a ladder {(Loaded ? "with the treasure" : "with nothing")} and saved {plain - least:F0} m of {plain:F0}");
            return true;
        }

        // Round the great pillar, the way the stone says.
        internal bool Circle()
        {
            Point c = plan.TurningAt;
            int stone = -1;
            for (int i = 0; i < plan.Spots.Count; i++) if (plan.Spots[i].Kind == SpotKind.Tablet && plan.Spots[i].Arg >= RunStory.MazeStones && plan.Spots[i].At.Distance(c) < 9) stone = i;
            if (stone >= 0) Read(stone);
            var corners = new[] { new Point(3.1f, 3.1f), new Point(3.1f, -3.1f), new Point(-3.1f, -3.1f), new Point(-3.1f, 3.1f) };
            int at = Enumerable.Range(0, 4).OrderBy(i => (c + corners[i]).Distance(Here)).First();
            Go(c + corners[at], .3f);
            for (int n = 0; n < 24 && !Run.Turned; n++)
            {
                at = (at + Math.Sign(plan.Laps) + 4) % 4;
                Go(c + corners[at], .3f);
            }
            Say(Run.Turned ? "the painted door opened" : $"nothing opened after {Run.Round} quarters of {plan.Laps}");
            if (!Run.Turned) return false;
            Turns++;
            Wait(70);
            Search(plan.Turning);
            return Run.Has(plan.Turning, RunState.Opened);
        }

        // Whatever a ring keeps out of the ordinary walk.
        void Wander(Ring ring)
        {
            foreach (var loft in plan.Lofts.Where(l => plan.Maze.Bays[l.Bay].Ring == ring).ToList())
            {
                if (Run.Has(loft.Chest, RunState.Opened)) continue;
                Recover(ring);
                try { Ascend(loft); }
                catch (Blocked e) { Say("no loft: " + e.Message); }
            }
            if (plan.Turning >= 0 && plan.Spots[plan.Turning].Ring == ring && !Run.Has(plan.Turning, RunState.Opened)) Circle();
            for (int i = 0; i < plan.Spots.Count; i++)
            {
                var s = plan.Spots[i];
                if (s.Kind != SpotKind.Ladder || s.Arg != 1 || plan.Spots[s.Link].Arg != 0 || s.Ring != ring || Run.Has(i, RunState.Opened)) continue;
                try { Go(s.At, .3f); }
                catch (Blocked e) { Say("no way to a ladder: " + e.Message); continue; }
                Turnface(plan.Spots[s.Link].At);
                if (Me.Hint == RunHint.LetDown) { Tick(verb: Verb.Use); Laddered++; Say("let a ladder down"); }
                else Say($"no ladder to let down at {s.At}, offered {Me.Hint} {Me.HintArg}");
            }
        }
    }
}

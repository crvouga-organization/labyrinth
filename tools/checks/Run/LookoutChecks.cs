using System;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.Motion;
using System.Numerics;
using Labyrinth.Rendering;
using Labyrinth.Session;
using Labyrinth.Checks.Journey;
using Labyrinth.Simulation;
using static Labyrinth.Checks.Program;
using static System.MathF;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Compare the sightlines, footholds and the things actually
        // available to steal, without needing to run the whole expedition.
        static void CheckLookout(RunPlan plan, IIsland island)
        {
            if (plan.Lookout is not TimberLookout t) return;
            string where = $"seed {island.Seed}: timber lookout at {t.Center}";
            Spot s = plan.Spots[t.Index];
            Require(plan.Place(t.Index) == PlaceKind.Tower && t.Center.Equals(s.At) && t.Forward.Equals(s.Facing) &&
                plan.Spots.Count(p => p.Kind == SpotKind.Place && p.Arg == (int)PlaceKind.Tower) == 1, where + " has two addresses");
            Require(t.Toe.Distance(t.Center) > s.Solid + Mechanics.SailorRadius && Abs(island.Sample(t.Toe).Y - t.Floor) < .001f &&
                t.Rungs >= 4 && t.Ticks < 255, where + " lands off the bank");
            Require(t.Crosses(t.Head, t.Floor + 1, t.Head, t.Deck + 1) &&
                !t.Crosses(t.Head, t.Deck + 1.56f, t.Desk, t.Deck + TimberLookout.Work + .08f, .03f), where + " hidden desk or open floor");
            for (int k = 0; k <= t.Ticks; k++)
            {
                t.Climb(k / (float)t.Ticks, out var at, out float y);
                Require(!t.Crosses(at, y + .018f, at, y + Mechanics.SailorHeight - .018f, .014f),
                    $"{where} hits a joist at {at}, {y:F2}");
            }
            Require(t.OnTimber(t.Head, t.Deck) && !t.OnTimber(t.Toe, t.Floor), where + " has no change of footfall at the ladder");
            var held = IslandPieces.For(plan, island).Where(p => p.Key.StartsWith("Watch ", StringComparison.Ordinal)).ToArray();
            var live = new RunState(plan);
            CheckRungPose(plan, t.Index, t.Index, live);
            CheckRungPose(plan, t.Index, t.Index, live, true);
            int visible = held.Length;
            for (int i = 0; i < 3; i++)
            {
                if (s.Lot(i).Empty) continue;
                Require(held.Count(p => p.When(live)) == visible, where + " shows an extra item");
                live.Spots[t.Index] |= (byte)(RunState.Opened | 1 << i);
                Require(held.Count(p => p.When(live)) == --visible, where + " did not clear an item");
            }
            Require(visible == 0, where + " still shows an empty slot");
        }
    }
}

namespace Labyrinth.Checks.Run
{
    internal sealed partial class HuntBot
    {
        // Following the leader's last footprints would leave a mate
        // standing underneath them at the ladder foot. Walk back far
        // enough to let them down, with the same inputs as any player.
        Command WaitByLadder(int mate, Command next)
        {
            if (plan.Lookout is not TimberLookout t || next.Action != Verb.None ||
                !(t.OccupiedBy(Me) || t.Above(Self.Y) && t.Over(Here))) return next;
            var p = game[mate];
            if (!p.Active || t.Above(p.Y) || p.Position.Distance(t.Toe) > 1.6f) return next;
            float distance = TimberLookout.Foot + 2 * Mechanics.SailorRadius + .28f - t.Local(p.Position).Z;
            Point walk = t.Forward * Rules.Clamp(distance * 4, 0, 1);
            return new Command(next.Sequence, walk, next.Yaw, next.Pitch, slot: next.Slot);
        }

        // A regular search and the dedicated check use the same commands.
        // The latter also leans on both rails and rejoins during the climb.
        void SearchLookout(TimberLookout t, bool proof = false)
        {
            bool At(RunHint hint) => Me.HintArg == t.Index && Me.Hint == hint;
            string Where() => $"seed {site.Seed} t={game.Tick}: lookout {t.Local(Here)}, y {Self.Y:F2}, {Me.Hint} {Me.HintArg}";

            void Cross(bool up)
            {
                Face(up ? t.Center : t.Toe);
                Tick();
                for (int n = 0; n < 2 * Rules.Hz && At(RunHint.Crowded); n++) Tick();
                if (!At(RunHint.Climb)) throw new Blocked(Where() + " cannot take the ladder");
                Tick(verb: Verb.Use);
                int start = Me.Climb, impacts = 0, ends = 0, hands = 0;
                Require(start > 0 && t.OccupiedBy(Me), Where() + " did not take the ladder");
                if (proof)
                    foreach (var e in game.Events)
                        Require(e.Seat != seat || e.Kind != VoyageEventKind.Foot, Where() + " heard a step before mounting");
                for (int k = 0; k <= start && Me.Climb > 0; k++)
                {
                    Point before = Here;
                    float y = Self.Y;
                    Tick();
                    if (!proof) continue;
                    foreach (var e in game.Events)
                    {
                        if (e.Seat != seat || e.Kind != VoyageEventKind.Foot) continue;
                        if (e.Value < 1)
                        {
                            var feet = new FootSupport(Here, Self.Y);
                            var input = BodyInput.Crew(Self, default, feet, feet);
                            BodyMotion.OnLadder(ref input, plan, Run, seat);
                            var pose = new BodyMotion(BodyShape.For((ulong)seat)).Step(input, Rules.Seconds);
                            var at = new Vector3(e.At.X, up ? e.Y - t.Ladder.Radius : e.Y, e.At.Z);
                            float gap = Min(Vector3.Distance(at, pose.LeftArm.Hand), Vector3.Distance(at, pose.RightArm.Hand));
                            Require(t.OnTimber(e.At, e.Y) && gap < .003f && pose.Grip >= .999f,
                                Where() + $" missed first grip at {k+2}, gap {gap:F3} m");
                            hands++;
                        }
                        else if (Me.Climb > 0)
                        {
                            Require(t.OnTimber(e.At, e.Y) && e.Y < t.Deck - .1f, Where() + " heard a footstep in midair");
                            impacts++;
                        }
                        else
                        {
                            Require(e.At.Distance(up ? t.Head : t.Toe) < .001f && t.OnTimber(e.At, e.Y) == up,
                                Where() + " step missed the landing");
                            ends++;
                        }
                    }
                    Require(before.Distance(Here) < .155f && Abs(Self.Y - y) < .16f, Where() + " skipped a rung");
                    if (Me.Climb != 0)
                        Require(!At(RunHint.Search) && !game.CanLay(seat) && t.OccupiedBy(Me), Where() + " used occupied hands");
                    if (k == 3 || k == start / 2 || k == start - 4) Reload();
                }
                Tick();
                if (proof) Require(hands == 1 && ends == 1 && impacts == (t.Ladder.Count + 1) / 2,
                    Where() + $" heard {hands} grips, {impacts} ladder steps and {ends} landings");
                Require(!t.OccupiedBy(Me) && t.Above(Self.Y) == up && Here.Distance(up ? t.Head : t.Toe) < .1f &&
                    game.Seat(seat).Body.On(up ? Support.Other : Support.Ground), Where() + " missed the landing");
            }

            Go(t.Toe, .13f);
            if (proof)
            {
                Face(t.Toe + t.Forward.Right);
                Tick(verb: Verb.Use);
                Require(!At(RunHint.Climb) && !At(RunHint.Search) && Run.Spots[t.Index] == 0, Where() + " reached from the side");
                Reload();
            }
            Cross(true);
            if (proof)
            {
                for (int k = 0; k < 15; k++) Tick(t.Forward.Right);
                for (int k = 0; k < 15; k++) Tick(t.Forward);
                Point rail = t.Local(Here);
                float limit = TimberLookout.Rail - TimberLookout.RailRadius - Mechanics.SailorRadius;
                Require(rail.X > .4f && rail.X <= limit + .01f && rail.Z <= limit + .01f && Abs(Self.Y - t.Deck) < .01f,
                    Where() + " stepped out through a guard rail");
                Straight(t.Head);
                for (int k = 0; k < 14; k++) Tick(-t.Forward);
                Require(t.Local(Here).Z >= TimberLookout.TableLip + Mechanics.SailorRadius - .01f, Where() + " walked through the desk");
            }
            Face(t.Desk);
            for (int k = 0; k < 5 && At(RunHint.Search); k++)
            {
                Tick(verb: Verb.Use);
                Wait(6);
                Face(t.Desk);
            }
            if (proof)
            {
                Reload();
                Spot s = plan.Spots[t.Index];
                for (int k = 0; k < 3; k++)
                    if (!s.Lot(k).Empty)
                    {
                        Ware ware = s.Lot(k).Ware;
                        Require(Run.Has(t.Index, (byte)(1 << k)) && (ware != Ware.Chart || Me.Find(ware) >= 0) &&
                            (ware != Ware.Spear || Me.Weapon == ware), Where() + " left " + ware);
                    }
                Require(!At(RunHint.Search), Where() + " offered the same goods twice");
                int chart = Me.Find(Ware.Chart);
                if (chart >= 0)
                {
                    // Put the chart near the opening. A player below can
                    // come within horizontal reach without touching it.
                    Straight(t.Head);
                    Face(t.Toe);
                    Tick(slot: chart);
                    Tick(verb: Verb.Drop);
                    Wait(Rules.Hz);
                    Require(Run.Piles.Count > 0, Where() + " lost the chart on the floor");
                    Pile paper = Run.Piles[Run.Piles.Count - 1];
                    Require(paper.Ware == Ware.Chart && t.Over(paper.At) && Abs(paper.Y - t.Deck) < .01f,
                        Where() + $" dropped {paper.Ware} at {paper.Y:F2} through the boards");
                    Reload();
                    Cross(false);
                    Reload();
                    Straight(t.At(.74f, TimberLookout.Foot));
                    Face(paper.At);
                    Require(Here.Distance(paper.At) < Harbor.Reach && Me.Hint != RunHint.Take && Me.Hint != RunHint.Climb,
                        Where() + " offered the chart through the floor");
                    Tick(verb: Verb.Use);
                    Require(Me.Find(Ware.Chart) < 0, Where() + " picked up a chart from below");
                    Reload();
                    Straight(t.Toe);
                    Cross(true);
                    Face(paper.At, -1.06f);
                    Require(Me.Hint == RunHint.Take, Where() + " did not see the chart at the landing");
                    Tick(verb: Verb.Use, pitch: -1.06f);
                    Tick();
                    Require(Me.Find(Ware.Chart) >= 0 && !At(RunHint.Search), Where() + " could not recover the chart");
                    Console.WriteLine($"seed {site.Seed}: left {paper.Ware} at {paper.At} on {paper.Y:F2}m deck, denied from below, recovered above");
                }
            }
            Straight(t.Head);
            if (proof) MissLadder(t);
            Cross(false);
            if (proof) Reload();
        }

        // Repeat the same approach to the lip from the same checkpoint.
        // Walk out without taking the ladder. There is no invisible floor,
        // automatic descent, or search offer while falling past the desk.
        void MissLadder(TimberLookout t)
        {
            using var fall = Expedition.Restore(game.Checkpoint(), chart.First, chart.Second,
                new SurveyContacts(yielding: true), new VillageLife(), chartDigest: digest);
            int health = Me.Health;
            float speed = 0;
            var commands = new Command[1];
            for (int k = 0; k < 3 * Rules.Hz; k++)
            {
                var b = fall.Seat(seat).Body;
                if (b.On(Support.Ground)) break;
                var p = fall[seat];
                var direction = t.Local(b.Position).Z < 1.82f ? t.Forward * .68f : default;
                commands[0] = new Command(p.Ack + 1, direction, p.Yaw, p.Pitch);
                Require(fall.Step(commands), "the fall stopped the expedition");
                var v = fall.Hunt.Crew[seat];
                speed = Min(speed, b.Vertical);
                Require(v.Climb == 0 && (b.On(Support.Other) || v.Hint != RunHint.Search), "searched or took a ladder in midair");
            }
            float drop = speed * speed / (2 * 9.81f);
            var result = fall.Seat(seat).Body;
            Require(result.On(Support.Ground) && speed < -4 && (drop < RunRules.SafeDrop || fall.Hunt.Crew[seat].Health < health),
                $"seed {site.Seed}: walked off the lookout at {t.Head}, fell {drop:F2}m and ended on {result.Support}");
            Console.WriteLine($"seed {site.Seed}: free fall {drop:F2}m, {health - fall.Hunt.Crew[seat].Health} damage");
        }

        internal void VisitLookout()
        {
            var t = plan.Lookout;
            Enter("Crossing");
            Embark(); Gather(); Press(UseAction.Ashore);
            Until(() => game.Phase == Harbor.Crossing, 2 * Harbor.Crossing, "launch");
            Straight(Harbor.Landing);
            if (Harbor.Davits) Until(() => landed == (1 << input.Length) - 1, 6 * Rules.Hz, "step on pier");
            Enter("Lookout");
            SearchLookout(t, true);
            Console.WriteLine($"seed {site.Seed}: lookout at {t.Center}, {t.Rungs} rises, {t.Deck - t.Floor:F2}m, " +
                $"{plan.Spots[t.Index].A.Ware}/{plan.Spots[t.Index].B.Ware}, back at {Here}, {game.Tick} ticks, {report.Reloads} reloads");
        }
    }
}

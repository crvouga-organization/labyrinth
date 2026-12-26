using System;
using System.IO;
using System.Numerics;
using Labyrinth.Art;
using Labyrinth.Rendering;
using Labyrinth.Checks.Journey;
using Labyrinth.Contracts;
using Labyrinth.Session;
using Labyrinth.Simulation;
using static Labyrinth.Checks.Program;
using static System.MathF;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Keep the address fixed and change only the release height. A
        // step has a horizontal face even where walking follows its pitch.
        static void CheckGearFloors(IIsland island, RunPlan plan)
        {
            var harbor = island.Port.Harbor;
            void Rest(Point q, float feet, float expected, int phase = 0)
            {
                float y = Expedition.GearSupport(island, plan.Lookout, phase, q, feet, out var landed, setting: true);
                float later = Expedition.GearSupport(island, plan.Lookout, phase, landed, expected, out _);
                if (Abs(y - expected) > .001f || Abs(later - expected) > .001f)
                    throw new InvalidDataException($"seed {island.Seed}: gear at {q} from {feet:F3} m landed at " +
                        $"{y:F3}, settled on {later:F3}, expected {expected:F3}");
            }

            Point both = harbor.Ship + new Point(-.75f, 2.86f);
            Rest(both, Harbor.Deck, Harbor.Deck);
            Rest(both, ShipLayout.Floor, ShipLayout.Floor);
            for (int i = 0; i < ShipLayout.Steps; i++)
            {
                Point local = new Point(ShipLayout.Mid, ShipLayout.Head - (i + .5f) * ShipLayout.Tread);
                Rest(harbor.Ship + local, ShipLayout.Bearing(local, Harbor.Deck), Harbor.Deck - (i + 1) * ShipLayout.Rise);
            }
            for (int i = 0; i <= 8; i++)
            {
                int phase = i * harbor.Crossing / 8;
                var pose = harbor.Passage(phase);
                Rest(pose.Center, pose.Sole, pose.Sole, phase);
                CheckLooseGear(harbor, new Pile { At = pose.Center, Y = pose.Sole, Ware = Ware.Chart, Count = 1 }, phase);
                if (!pose.Davits) continue;
                Point slope = pose.World(new Point(0, (pose.Heel + Tender.Head) * .5f));
                Rest(slope, pose.Floor(slope), pose.Floor(slope), phase);
                CheckLooseGear(harbor, new Pile { At = slope, Y = pose.Floor(slope), Ware = Ware.Handbell, Count = 1 }, phase);
                Require(Expedition.GearSupport(island, plan.Lookout, phase, pose.Center, pose.Sole + .12f, out _) < pose.Sole,
                    $"seed {island.Seed}: a passing launch claimed something afloat at phase {phase}");
            }
            var light = QuayFitting.Light(island);
            if (light.Winding)
            {
                float store = light.Datum + LightStation.Floor;
                Rest(light.Center, store, store);
                for (int i = 0; i < LightStation.Steps + LightStation.Landing; ++i)
                {
                    Point q = light.Center + LightStation.Radial(i + .5f) * LightStation.Pace;
                    float pitch = light.Datum + Min(LightStation.Watch, LightStation.Floor + (i + .5f) * LightStation.Rise);
                    Rest(q, pitch, light.Datum + LightStation.Nosing(i));
                }
            }
            if (!(island is ISettlement town)) return;
            for (int i = 0; i < town.Homes.Count; ++i)
            {
                if (!Interior.TryGet(island, i, out var room)) continue;
                Rest(room.Door, room.Sill, room.Sill);
                Rest(room.Bed, room.Floor, room.MatY);
                var l = room.Loft;
                if (!l.Built) continue;
                Rest(l.View, room.Floor, room.Floor);
                Rest(l.View, l.Level, l.Level);
                for (int n = 0; n < InnLoft.Steps; n++)
                {
                    var step = l.Step(n);
                    Rest(step.Center, room.Floor + (n + .5f) * InnLoft.Riser, step.Top);
                }
            }
        }

        // A pickup can change every higher index. Even on its first
        // frame the new item follows this hull and this bit of the brow.
        internal static void CheckLooseGear(Harbor harbor, in Pile pile, int phase)
        {
            var solved = harbor.Passage(phase);
            Point at = solved.Local(pile.At);
            Require(pile.OnLaunch(harbor, solved), $"phase {phase} gear at {pile.At} missed launch");
            var ride = new Ride(.104f, .078f, -.067f);
            var shown = harbor.Passage(phase == 0 ? 0 : phase - .5f);
            var pose = IslandPieces.LooseGear(pile, harbor, solved, shown, ride);
            bool ramp = shown.Davits && at.Z > shown.Heel && at.Z < Tender.Head;
            var part = TenderRig.Frame(ramp ? TenderPart.Brow : TenderPart.Cutter, harbor, shown, ride);
            Vector3 station = ramp ? new Vector3(at.X, 0, (at.Z - Tender.Head) / Cos(shown.BrowAngle)) :
                new Vector3(at.X, shown.Davits && at.Z >= Tender.Head ? Tender.Drop : 0, at.Z);
            Require(Vector3.Distance(pose.Translation, part.Position(station)) < .001f &&
                Vector3.Distance(Vector3.TransformNormal(Vector3.UnitY, pose), part.Normal(Vector3.UnitY)) < .001f &&
                Vector3.Distance(Vector3.TransformNormal(Vector3.UnitZ, pose), part.Normal(Vector3.UnitZ)) < .001f,
                $"phase {phase} bundle at {at} left its planks between ticks");
        }
    }
}

namespace Labyrinth.Checks.Run
{
    internal sealed partial class HuntBot
    {
        // Use the chart actually recovered at the lookout. Keep the
        // same pocket, wallet, authority and input path all the way home.
        internal void CarryChart()
        {
            if (Me.Find(Ware.Chart) < 0)
            {
                Console.WriteLine($"seed {site.Seed}: no recovered chart to carry home");
                return;
            }
            int stops = 0, coins = Run.Coins;
            string Where() => $"seed {site.Seed} {stage} at {Here}, {Self.Y:F3} m";
            Pile Drop(Point aim)
            {
                Face(aim, -.94f);
                Tick(slot: Me.Find(Ware.Chart), pitch: -.94f);
                int before = Run.Piles.Count;
                Tick(verb: Verb.Drop, pitch: -.94f);
                Require(Run.Piles.Count == before + 1 && Run.Piles[before].Ware == Ware.Chart &&
                    Me.Find(Ware.Chart) < 0, Where() + " did not put down the chart");
                return Run.Piles[before];
            }
            void Take()
            {
                int count = Run.Piles.Count;
                Face(Run.Piles[^1].At, -1.03f);
                Tick(pitch: -1.03f);
                Require(Me.Hint == RunHint.Take && Me.HintArg == Run.Piles.Count - 1, Where() + " could not reach the chart");
                Tick(verb: Verb.Use, pitch: -1.03f);
                Tick();
                Require(Me.Find(Ware.Chart) >= 0 && Run.Piles.Count == count - 1 && Run.Coins == coins,
                    Where() + " lost or doubled the chart or changed the purse");
                ++stops;
            }
            void Rest(Point aim, float level, bool stair = false)
            {
                var p = Drop(aim);
                Wait(Rules.Hz);
                Reload();
                Wait(Rules.Hz);
                Pile q = Run.Piles[^1];
                Require(q.At.Equals(p.At) && q.Y == p.Y && Abs(q.Y - level) < (stair ? .65f : .01f),
                    Where() + $" chart fell from {p.Y:F3} to {q.Y:F3}");
                Take();
            }

            void VisitGallery()
            {
                if (!(site is ISettlement town)) return;
                for (int i = 0; i < town.Homes.Count; ++i)
                {
                    if (!Interior.TryGet(site, i, out var room) || !room.Loft.Built) continue;
                    Enter("Gallery");
                    var loft = room.Loft;
                    Go(town.Homes[i].Approach);
                    Straight(room.Turn); Straight(room.Caller);
                    Rest(room.Turn, room.Floor);
                    Straight(loft.Turn); Straight(loft.Apron);
                    Straight(loft.Foot + loft.Inward * (InnLoft.Run * .5f));
                    Rest(loft.Landing, Self.Y, true);
                    Straight(loft.Landing); Straight(loft.Bend); Straight(loft.Aisle);
                    Rest(loft.Bend, loft.Level);
                    Straight(loft.View);
                    Rest(loft.Aisle, loft.Level);
                    Straight(loft.Aisle); Straight(loft.Bend); Straight(loft.Landing); Straight(loft.Apron);
                    Straight(loft.Turn); Straight(room.Caller); Straight(room.Turn); Straight(town.Homes[i].Approach);
                    break;
                }
            }

            VisitGallery();
            var light = QuayFitting.Light(site);
            if (light.Winding)
            {
                Enter("Watch landing");
                Point approach = light.Center - new Point(3, 0);
                Point Step(int n) => light.Center + LightStation.Radial(n) * LightStation.Pace;
                Go(approach); Straight(light.Center);
                Rest(approach, light.Datum + LightStation.Floor);
                for (int n = 0; n <= LightStation.Steps + 2; n++)
                {
                    Straight(Step(n));
                    if (n == LightStation.PerTurn + 11) Rest(Step(n + 1), Self.Y, true);
                }
                Rest(Step(LightStation.Steps + 1), light.Datum + LightStation.Watch);
                for (int n = LightStation.Steps + 2; n >= 0; n--) Straight(Step(n));
                Straight(light.Center); Straight(approach);
            }

            Enter("Launch");
            Go(Harbor.Landing, .21f);
            Straight(Harbor.Berth);
            Pile cargo = Drop(Here + new Point(0, .8f));
            Point local = Harbor.Passage(game.Phase).Local(cargo.At);
            CheckLooseGear(Harbor, cargo, game.Phase);
            Require(Press(UseAction.Home), Where() + " loose gear blocked the helm");
            float miss = 0;
            for (int i = 0; i < 2 * Harbor.Crossing && game.Phase != 0; i++)
            {
                Tick();
                if (game.Phase == Harbor.Crossing * 3 / 2)
                {
                    Reload();
                    RecoverUnderway();
                }
                var pose = Harbor.Passage(game.Phase);
                var aboard = Run.Piles[^1];
                CheckLooseGear(Harbor, aboard, game.Phase);
                miss = Max(miss, pose.Local(aboard.At).Distance(local));
                Require(Abs(pose.Floor(aboard.At) - aboard.Y) < .001f, Where() + " bundle missed the moving sole");
            }
            Require(game.Phase == 0 && miss < .01f, Where() + $" loose chart drifted {miss:F4} m");
            Take();
            Enter("Companionway");
            BackOnDeck();
            Point At(float x, float z) => Harbor.Ship + new Point(x, z);
            Rest(At(0, 3), Harbor.Deck);
            Straight(At(0, 1.94f)); Straight(At(ShipLayout.Mid, 1.94f));
            Straight(At(ShipLayout.Mid, (ShipLayout.Toe + ShipLayout.Head) * .5f));
            Rest(At(ShipLayout.Mid, 1.94f), Self.Y, true);
            Straight(At(ShipLayout.Mid, -4.04f)); Straight(At(1.62f, -5.76f)); Straight(At(-.75f, -5.76f));
            Rest(At(-.75f, -4.83f), ShipLayout.Floor);
            Console.WriteLine($"seed {site.Seed}: retrieved chart at {stops} stations and while sailing, " +
                $"drift {1000 * miss:F2} mm, {coins} coins, {game.Tick} ticks, {report.Reloads} reloads");
        }

        // From the middle of the same crossing, instead of leaving the
        // chart on the boards, turn and take it. Reload both outcomes.
        void RecoverUnderway()
        {
            Expedition Open(byte[] saved) => Expedition.Restore(saved, chart.First, chart.Second,
                new SurveyContacts(yielding: true), new VillageLife(), chartDigest: digest);
            using var trial = Open(game.Checkpoint());
            int count = Run.Piles.Count;
            var input = new Command[1];
            for (int k = 0; k < Rules.Hz * 2 && trial.Hunt.Crew[seat].Find(Ware.Chart) < 0; k++)
            {
                var p = trial[seat];
                Point to = trial.Hunt.Piles[^1].At - p.Position;
                float yaw = p.Yaw + Rules.Clamp(Arc(to.Yaw - p.Yaw), -Turn, Turn);
                float pitch = p.Pitch + Rules.Clamp(-1.06f - p.Pitch, -Turn, Turn);
                var action = trial.Hunt.Crew[seat].Hint == RunHint.Take ? Verb.Use : Verb.None;
                input[0] = new Command(p.Ack + 1, default, yaw, pitch, action, p.Selected);
                Require(trial.Step(input), "stopped while reaching for chart");
            }
            using var recovered = Open(trial.Checkpoint());
            Require(recovered.Phase != 0 && recovered.Hunt.Crew[seat].Find(Ware.Chart) >= 0 &&
                recovered.Hunt.Piles.Count == count - 1 && recovered.Hunt.Coins == Run.Coins &&
                Me.Find(Ware.Chart) < 0 && Run.Piles.Count == count, $"seed {site.Seed}: recovery made or lost a chart or coins");
        }
    }
}

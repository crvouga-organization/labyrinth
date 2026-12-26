using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Simulation;
using Labyrinth.Tests.Journey;
using Labyrinth.World;

namespace Labyrinth.Checks.Run
{
    // One enemy, one hunter and open ground. Every attack has to land on
    // somebody who ignores it, and miss somebody who rolls in good time.
    internal sealed partial class HuntTrials : IDisposable
    {
        internal readonly struct Result
        {
            internal readonly FoeKind Kind;
            internal readonly int Still, First; // blows on a bystander, ticks before the first
            internal readonly int Early, Late;  // ticks before the blow lands between which a roll avoids it
            internal readonly int Trade;        // health lost standing toe to toe until it falls
            internal Result(FoeKind kind, int still, int first, int early, int late, int trade)
            {
                Kind = kind; Still = still; First = first; Early = early; Late = late; Trade = trade;
            }
        }

        readonly Expedition game;
        readonly byte[] start;
        readonly (IIsland First, IIsland Second) chart;
        readonly Command[] input = new Command[1];

        // A studio fight on the other island must also take its footing,
        // courts and checkpoint from that page of the original chart.
        internal HuntTrials(Chart pair, IIsland site = null)
        {
            if (site == null || ReferenceEquals(site, pair.First)) chart = (pair.First, pair.Second);
            else if (ReferenceEquals(site, pair.Second)) chart = (pair.Second, pair.First);
            else throw new ArgumentException("The scene is outside the trial chart", nameof(site));
            game = Mount(null);
            game.Join(0);
            var harbor = game.Harbor;
            if (harbor.Davits)
            {
                Walk(game, harbor.Ship + new Point(-1, 2.16f));
                Walk(game, harbor.Ship + new Point(-1.02f, Tender.Station));
                Walk(game, harbor.Boat(0));
            }
            else Walk(game, harbor.Boat(0) + new Point(-.28f, 1));
            for (int i = 0; i < 60 && game.Hint(0).Action != UseAction.Ashore; i++) Tick(game);
            Tick(game, verb: Verb.Use);
            for (int i = 0; i < 2 * harbor.Crossing && game.Phase != harbor.Crossing; i++) Tick(game);
            if (game.Phase != harbor.Crossing || !harbor.OnBoat(game[0].Position, game.Phase))
                throw new InvalidOperationException("The court trial never reached the pier");
            Walk(game, harbor.Landing);
            var map = Passages.Country(chart.First, game.HuntPlan, .6f, false);
            foreach (var p in map.Route(game, chart.First.Port.Exit, 0, 2, null)) Walk(game, p);
            start = game.Checkpoint();
        }

        Expedition Mount(byte[] saved) => saved == null
            ? new Expedition(chart.First, chart.Second, new Journey.SurveyContacts(yielding: true), new Labyrinth.Session.VillageLife(), hunt: true)
            : Expedition.Restore(saved, chart.First, chart.Second, new Journey.SurveyContacts(yielding: true), new Labyrinth.Session.VillageLife());

        void Tick(Expedition g, Point walk = default, Point? look = null, Verb verb = Verb.None, float pitch = -.08f)
        {
            Sailor p = g[0];
            float yaw = p.Yaw;
            if (look is Point d && d.Squared > .0001f)
                yaw += Rules.Clamp(MathF.Atan2(MathF.Sin(d.Yaw - yaw), MathF.Cos(d.Yaw - yaw)), -.24f, .24f);
            input[0] = new Command(p.Ack + 1, walk, yaw, pitch, verb, p.Selected);
            g.Step(input);
        }

        void Walk(Expedition g, Point to)
        {
            for (int i = 0; i < 900 && g[0].Position.Distance(to) > .1f; i++)
            {
                Point d = to - g[0].Position;
                Tick(g, d.Unit * MathF.Min(1, d.Length * 6), d);
            }
        }

        // The place is the same every time. Only the enemy changes.
        Expedition Meet(FoeKind kind, out int index, out Point ahead)
        {
            var g = Mount(start);
            var run = g.Hunt;
            for (int i = 1; i < run.FoeCount; i++) run.Foes[i].State = FoeState.Dead;
            index = run.FoeCount - 1;
            Point here = g[0].Position, best = default;
            float most = -1;
            // The clearest direction to be attacked from.
            for (int k = 0; k < 16; k++)
            {
                Point way = Point.Forward(k * MathF.PI / 8);
                float clear = 0;
                while (clear < 9 && MathF.Abs(chart.First.Sample(here + way * (clear + .5f)).Y - chart.First.Sample(here + way * clear).Y) < .3f &&
                       Room(here + way * (clear + .5f))) clear += .5f;
                if (clear > most) { most = clear; best = way; }
            }
            ahead = best;
            Point at = here + best * MathF.Min(6, most - .5f);
            run.Foes[index] = new Foe
            {
                Kind = kind, State = FoeState.Chase, Timer = 180, Home = -1, Target = 0, At = at, Anchor = at,
                Y = chart.First.Sample(at).Y, Yaw = (best * -1f).Yaw, Health = Foes.Card(kind).Health, Woken = true
            };
            Pose(ref run.Foes[index], here, best, MathF.Min(6, most - .5f));
            return g;
        }

        // A wild colony defends a much smaller place than the summoned
        // animal in the blow trial. Walk into it, save during the pursuit,
        // and try both waiting and leaving along the same clear stretch.
        internal (bool Safe, bool Bitten, float Home, bool Repeated) GuardStores()
        {
            using var g = Meet(FoeKind.Rat, out int index, out Point ahead);
            ref Foe rat = ref g.Hunt.Foes[index];
            rat.Woken = false;
            rat.State = FoeState.Rest;
            rat.Target = -1;
            rat.Timer = 0;
            int health = g.Hunt.Crew[0].Health;
            for (int i = 0; i < 2 * Rules.Hz; i++) Tick(g);
            bool safe = rat.State == FoeState.Rest && rat.At.Equals(rat.Anchor);
            for (int i = 0; i < 3 * Rules.Hz && rat.State != FoeState.Chase; i++) Tick(g, ahead, ahead);
            if (rat.State != FoeState.Chase) throw new InvalidOperationException("A visible intrusion went unanswered");
            var crossing = g.Checkpoint();
            byte[] Finish(Expedition visit, bool retreat)
            {
                for (int t = 0; t < 4 * Rules.Hz; t++)
                {
                    Point d = game[0].Position - visit[0].Position;
                    Tick(visit, retreat && d.Length > .15f ? d.Unit : default);
                }
                return visit.Checkpoint();
            }
            using var back = Mount(crossing);
            using var still = Mount(crossing);
            bool repeated = Finish(g, true).AsSpan().SequenceEqual(Finish(back, true));
            Finish(still, false);
            return (safe && g.Hunt.Crew[0].Health == health, still.Hunt.Crew[0].Health < health,
                rat.At.Distance(rat.Anchor), repeated);
        }

        bool Room(Point p)
        {
            foreach (var w in chart.First.Walls) if (w.Contains(p, .6f)) return false;
            foreach (int i in game.HuntPlan.Woods.Around(p, 2)) { var t = game.HuntPlan.Woods[i]; if (t.At.Distance(p) < t.Radius + .7f) return false; }
            foreach (var h in chart.First.Plots) if (h.Walls.Contains(p, .8f)) return false;
            foreach (var s in game.HuntPlan.Spots) if (s.At.Distance(p) < s.Solid + .7f) return false;
            return chart.First.Sample(p).Depth <= 0;
        }

        internal Result Try(FoeKind kind)
        {
            const int span = 20 * Rules.Hz;
            bool moth = kind == FoeKind.Moth;
            // First somebody who does nothing at all.
            int still = 0, first = -1;
            var blows = new List<int>();
            using (var g = Meet(kind, out int index, out _))
            {
                Vital v = g.Hunt.Crew[0];
                if (moth) Tick(g, verb: Verb.Lamp);
                for (int t = 0; t < span; t++)
                {
                    v.Health = v.Most;
                    if (moth && !v.Lit) Tick(g, verb: Verb.Lamp); else Tick(g, look: kind == FoeKind.Sentinel ? g[0].Position - g.Hunt.Foes[index].At : g.Hunt.Foes[index].At - g[0].Position, verb: Noisy(kind, t));
                    foreach (var e in g.Events)
                        if (e.Kind == VoyageEventKind.Struck && e.Seat == 0) { still++; blows.Add(t); if (first < 0) first = t; }
                }
            }
            if (first < 0) return new Result(kind, 0, -1, -1, -1, 0);
            // Then the same meeting, with one roll at a chosen moment before
            // the first blow would have landed.
            int early = -1, late = -1;
            for (int before = 0; before <= 14; before++)
            {
                using var g = Meet(kind, out int index, out _);
                Vital v = g.Hunt.Crew[0];
                if (moth) Tick(g, verb: Verb.Lamp);
                bool hurt = false;
                for (int t = 0; t <= first + 4; t++)
                {
                    v.Health = v.Most;
                    Point d = g.Hunt.Foes[index].At - g[0].Position;
                    if (kind == FoeKind.Sentinel) d *= -1f;
                    if (t == first - before) Tick(g, d.Unit.Right, d, Verb.Dodge); else Tick(g, look: d, verb: Noisy(kind, t));
                    foreach (var e in g.Events) hurt |= e.Kind == VoyageEventKind.Struck && e.Seat == 0;
                }
                if (hurt) continue;
                if (late < 0) late = before;
                early = before;
            }
            // Last, somebody who only ever hits back, with a spear.
            int trade = 0;
            using (var g = Meet(kind, out int index, out _))
            {
                Vital v = g.Hunt.Crew[0];
                v.Weapon = Ware.Spear;
                if (moth) Tick(g, verb: Verb.Lamp);
                for (int t = 0; t < 2 * span && g.Hunt.Foes[index].Alive; t++)
                {
                    v.Health = v.Most;
                    Point d = g.Hunt.Foes[index].At - g[0].Position;
                    bool reach = d.Length < Wares.Card(Ware.Spear).Reach + Foes.Card(kind).Radius - .1f;
                    Tick(g, reach ? default : d.Unit, d, reach && v.Ready == 0 && v.Swing == 0 ? Verb.Attack : Verb.None);
                    trade += v.Most - v.Health;
                }
            }
            return new Result(kind, still, first, early, late, trade);
        }

        public void Dispose() => game.Dispose();
    }
}

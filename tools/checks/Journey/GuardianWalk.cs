using System;
using System.Linq;
using System.Security.Cryptography;
using Labyrinth.Checks.Journey;
using Labyrinth.Contracts;
using Labyrinth.Player;
using Labyrinth.Session;
using Labyrinth.Simulation;
using Labyrinth.World;

namespace Labyrinth.Tests.Journey
{
    internal sealed partial class JourneyDriver
    {
        internal static void VisitRefuges(Chart chart)
        {
            byte[] bytes = chart.Encode();
            var pair = RoomCharts.Read(chart.First.Seed, bytes);
            using var walk = new JourneyDriver(chart, SHA256.HashData(bytes), _ => new SurveyContacts(), null);
            walk.Check(Guardians.For(pair.First).SequenceEqual(Guardians.For(chart.First)) &&
                Guardians.For(pair.Second).SequenceEqual(Guardians.For(chart.Second)), "guest refuge mismatch");
            walk.Join(0);
            walk.Join(1);
            using (var still = walk.Fork())
            {
                // A shout on deck cannot reach the refuges. The quiet
                // breaths still crest at the same local times after a reload.
                var homes = Guardians.For(walk.Site);
                still.Step(still.Input(0, verb: Verb.Call));
                still.Check(!homes.Any(h => still.Heard(h, GuardianMood.Answer)), "answered the distant deck");
                still.Reload();
                int last = homes.Max(h => h.BreathTicks / 2);
                while (still.game.Tick < (ulong)last)
                {
                    still.Step();
                    foreach (var h in homes)
                        still.Check(still.Heard(h, GuardianMood.Rest) == (still.game.Tick == (ulong)(h.BreathTicks / 2)),
                            "missing or premature breath");
                }
            }
            walk.SailAshore();
            walk.stage = "Approach counter";
            var port = Passages.Port(walk.Site);
            walk.Route(walk.Site.Port.Counter, map: port);
            walk.Face(walk.Site.Port.Seller, -.18f);
            foreach (var home in Guardians.For(chart.First))
            {
                using var visit = walk.Fork();
                visit.Visit(home, port);
                visit.CheckApproach(home);
                CheckGuardianSweep(home);
                visit.Bargain(home, pair);
            }
        }

        bool Heard(GuardianHome home, GuardianMood mood)
        {
            foreach (var e in game.Events)
                if (e.Kind == VoyageEventKind.Voice && e.Target == home.Source &&
                    Guardians.MoodOf(e.Value / 100) == mood && e.At.Equals(home.At) && e.Y == home.Mouth &&
                    e.Tick == game.Tick && e.Seat == (mood == GuardianMood.Rest ? -1 : 0)) return true;
            return false;
        }

        // Place a screen across the short line between the actual visitor
        // and mouth. Keep support, all other rays and the entire solve intact.
        sealed class Screen : IVoyageContacts
        {
            readonly SurveyContacts actual = new SurveyContacts();
            readonly Point center;
            internal Screen(Point center) => this.center = center;
            public void Bind(IIsland island, MotionFrame frame) => actual.Bind(island, frame);
            public void Solve(MotionFrame frame, ContactReport report) => actual.Solve(frame, report);
            public bool Clear(Point a, float yA, Point b, float yB, float radius = 0)
            {
                Point d = b - a;
                float t = Rules.Clamp((center - a).Dot(d) / MathF.Max(.001f, d.Squared), 0, 1);
                return center.Distance(a + d * t) > radius + .12f && actual.Clear(a, yA, b, yB, radius);
            }
            public void Dispose() => actual.Dispose();
        }

        void Bargain(GuardianHome h, RoomCharts pair)
        {
            var original = game[0];
            bool SamePack(Sailor p) => p.Gear == original.Gear && p.Provisions == original.Provisions &&
                p.WorkTicks == original.WorkTicks;
            var blocked = (Here + h.At) * .5f;
            using var hidden = new JourneyDriver(chart, digest, _ => new Screen(blocked), null, game.Checkpoint());
            Check(hidden.game.Hint(0).Action != UseAction.Guardian, "offer through screen");
            Command call = Input(0, verb: Verb.Call);
            Step(call);
            hidden.Step(call);
            Check(Heard(h, GuardianMood.Answer) && !hidden.Heard(h, GuardianMood.Answer), "unscreened hearing");
            Use(UseAction.Guardian);
            Check(Heard(h, GuardianMood.Answer) && SamePack(game[0]), "question spent gear");
            Step(Input(0, verb: Verb.Use, slot: Outfitter.TalkSlot));
            Check(SamePack(game[0]) && h.CanTrade(game[0]), "paid before quoted");
            Reload();
            byte[] saved = game.Checkpoint();
            using var replay = Fork();
            using var screened = new JourneyDriver(chart, digest, _ => new Screen(blocked), null, saved);
            Command trade = Use(UseAction.Guardian);
            replay.Step(trade);
            screened.Step(trade);
            Check(game.Checkpoint().SequenceEqual(replay.game.Checkpoint()) && Heard(h, GuardianMood.Exchange) &&
                replay.Heard(h, GuardianMood.Exchange) && SamePack(screened.game[0]) &&
                !screened.Heard(h, GuardianMood.Exchange), "trade replay or screen");
            Sailor p = game[0];
            bool gallery = h.Kind == GuardianKind.Vey;
            Check(!h.CanTrade(p) && p.Gear == (gallery ? Gear.None : Gear.Wraps) &&
                p.Provisions == (gallery ? h.RationSeconds : original.Provisions - h.RationSeconds) &&
                p.Purse == original.Purse && p.Credit == original.Credit && p.Items == original.Items &&
                game[1].Equals(screened.game[1]) && game[DoorId.Lock].Equals(screened.game[DoorId.Lock]) &&
                game[BodyId.Hunter].Equals(screened.game[BodyId.Hunter]) && Cargo.Equals(screened.Cargo) &&
                game.PaidMask == 0 && game.Hold.Count == 0 && game.Grip == Grip.Free && !game.Won,
                "wrong payment or independent state changed");
            ConfirmTrade(pair, saved, trade, h);
            if (gallery) CompareCarry(screened, h);
            else CompareSteps(screened, h.At);
            Reload();
            Step(trade);
            Check(!Heard(h, GuardianMood.Exchange) && game[0].Gear == p.Gear &&
                game[0].Provisions == p.Provisions, "repeated payment");
            Use(UseAction.Guardian);
            Check(Heard(h, GuardianMood.Answer) && game[0].Gear == p.Gear &&
                game[0].Provisions == p.Provisions, "second debit");
            Leave(0);
            Reload();
            Join(0);
            Check(game[0].Gear == p.Gear && game[0].Provisions == p.Provisions && !h.CanTrade(game[0]),
                "lost trade on reconnect");
            Console.WriteLine($"Visit {Site.Seed} {h.Kind} walked {walked:F1}m from counter, tick {game.Tick}, " +
                $"gear {original.Gear} to {p.Gear}, provisions {original.Provisions}s to {p.Provisions}s");
        }

        // Start both players at the same tick, in the same gallery, one
        // still armed. Lower the screen before solving either mechanism.
        void CompareCarry(JourneyDriver screened, GuardianHome gallery)
        {
            using var fed = Fork();
            using var armed = new JourneyDriver(chart, digest, contacts, null, screened.game.Checkpoint());
            armed.foot = fed.foot;
            armed.loaded = fed.loaded = Passages.District(Site, .5f, 1.35f);
            ulong Return(JourneyDriver walk)
            {
                walk.Step(walk.Input(0, slot: Outfitter.FoodSlot));
                walk.RaiseLock();
                walk.Retrieve();
                if (walk == fed) walk.CheckLoadedApproach(gallery);
                walk.stage = "Carry past the sluice";
                ulong start = walk.game.Tick;
                walk.CarryOut(true);
                return walk.game.Tick - start;
            }
            ulong provisioned = Return(fed), unassisted = Return(armed);
            Check(provisioned < unassisted && fed.game[0].Provisions < game[0].Provisions &&
                armed.game[0].Provisions == 0 && armed.game[0].Gear == Gear.Spear,
                "food did not help the loaded return");
            fed.SailHome();
            fed.Secure();
            Console.WriteLine($"  Carry from the chest to the entrance in {provisioned} ticks with Vey's food, " +
                $"{unassisted} keeping the spear. Banked after the trade at tick {fed.report.BankTick}.");
        }

        void CompareSteps(JourneyDriver bare, Point root)
        {
            static float StepLevel(Expedition expedition)
            {
                foreach (var e in expedition.Events)
                    if (e.Kind == VoyageEventKind.Foot && e.Seat == 0) return e.Value;
                return 0;
            }
            using var bound = Fork();
            // The first boot can settle against the planted base before
            // a full stride. Listen on the withdrawal in that case.
            Point inward = (root - Here).Unit;
            for (int t = 0; t < Rules.Hz; t++)
            {
                var step = bound.Input(0, t < Rules.Hz / 2 ? inward : -inward);
                bound.Step(step);
                bare.Step(step);
                float level = StepLevel(bare.game);
                if (level == 0) continue;
                Check(bound.Here.Equals(bare.Here) && StepLevel(bound.game) == .5f * level,
                    "wraps changed the stride or failed to soften the step");
                return;
            }
            Check(false, "no step at the refuge");
        }

        void ConfirmTrade(RoomCharts pair, byte[] saved, Command trade, GuardianHome h)
        {
            using var room = new VoyageGame(pair, digest, saved, _ => new SurveyContacts(), shared: true);
            var offers = new PlayOffer[Rules.Crew][];
            PlaySnapshot Publish()
            {
                var frame = new RoomFrame(room.Tick, room.Player(0).Ack, room.Run, room.Snapshot());
                var view = SnapshotCodec.Read(frame, pair, offers);
                view.Seat = 0;
                view.Offers = offers[0];
                return view;
            }
            var before = Publish();
            var lines = new PromptLines();
            lines.Update(before, Outfitter.TalkSlot, 0, true);
            string quote = lines.Action;
            Check(before.Offers[0].Kind == OfferKind.Use && before.Offers[0].Target == h.Source &&
                quote.Contains(h.RationSeconds + " s") && quote.Contains(h.Kind == GuardianKind.Vey ? "spear" : "wraps") &&
                h.Observe(before).Mood == GuardianMood.Watch, "missing price, payment or attention");
            lines.Update(before, Outfitter.FoodSlot, .1, true);
            Check(!lines.Action.Contains(quote), "pending selection showed stale trade");
            var controls = new Controls();
            var settings = new Preferences();
            controls.Orient(before.Crew[0]);
            controls.Sample(true, Buttons.None, 0, 0, settings, before);
            controls.Sample(true, Buttons.One | Buttons.E, 0, 0, settings, before);
            Check(controls.Next(before.Crew[0].Ack).Action == Verb.None, "spent during selection");
            room.Step(new[] { trade });
            var after = Publish();
            lines.Update(after, Outfitter.TalkSlot, .2, true);
            Check(after.Contacts.Count(c => c.Source == h.Source && c.Kind == ContactKind.Voice) == 1 &&
                h.Observe(after).Mood == GuardianMood.Exchange && lines.Action != quote &&
                lines.Detail.Contains(h.Kind.ToString()) && game.Checkpoint().SequenceEqual(room.Checkpoint()),
                "unconfirmed reply or changed payment");
            Console.WriteLine($"  {quote}   {lines.Detail}");
            room.Step(new[] { Input(0, verb: Verb.Use) });
            var question = Publish();
            lines.Update(question, Outfitter.TalkSlot, .3, true);
            string clue = lines.Detail;
            Check(h.Observe(question).Mood == GuardianMood.Answer &&
                clue.Contains(h.Kind == GuardianKind.Vey ? "pan" : "hunter"), "lost free clue");
            for (int i = 0; i < 5 * Rules.Hz + 1; i++) room.Step(Array.Empty<Command>());
            lines.Update(Publish(), Outfitter.TalkSlot, 5.4, true);
            Check(lines.Detail != clue, "stale voice after the contact window");
        }
    }
}

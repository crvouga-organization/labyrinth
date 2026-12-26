using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Labyrinth.Contracts;
using Labyrinth.Session;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Labyrinth.PlayTests
{
    public sealed class VoyageTests
    {
        [Test]
        public void DesktopResourcesSurvivePlayerBuild()
        {
            var surface = Resources.Load<Material>("Labyrinth/LabyrinthDistrict");
            var sky = Resources.Load<Material>("Labyrinth/LabyrinthSky");
            Assert.That(surface, Is.Not.Null);
            Assert.That(sky, Is.Not.Null);
            Assert.That(surface.shader.name, Is.EqualTo("Labyrinth/Tide and Timber"));
            Assert.That(sky.shader.name, Is.EqualTo("Labyrinth/High Water Sky"));
            Assert.That(surface.enableInstancing, Is.True);
            foreach (var property in new[] { "_Contacts", "_Cull", "_Coverage" })
                Assert.That(surface.HasProperty(property), Is.True, property);
            Assert.That(surface.shader.keywordSpace.FindKeyword("_FOLIAGE").isValid, Is.True);
            Assert.That(surface.IsKeywordEnabled("_FOLIAGE"), Is.False);
            foreach (var pass in new[] { "District", "Shadows", "Depth" })
                Assert.That(surface.FindPass(pass), Is.GreaterThanOrEqualTo(0), pass);
            foreach (var name in new[] { "Dome", "Ground", "Sea", "Stream", "Mantle" })
            {
                var part = Resources.Load<Material>("Labyrinth/Labyrinth" + name);
                Assert.That(part, Is.Not.Null, name);
                Assert.That(part.shader.name, Is.EqualTo("Labyrinth/" + name));
            }
            Assert.That(Resources.Load<ThemeStyleSheet>("Labyrinth/Tideglass"), Is.Not.Null);
        }

        [UnityTest]
        public IEnumerator InstalledTrialStartsOnDeck() => RunTrial(board: false);

        [UnityTest]
        public IEnumerator BoardFromDeck() => RunTrial(board: true);

        [UnityTest]
        public IEnumerator DeckTurnKeepsDistrictBounds() => RunTrial(board: false, checkBounds: true);

        static IEnumerator RunTrial(bool board, bool checkBounds = false)
        {
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            var trial = ExerciseTrial(board, checkBounds, stop.Token);
            try
            {
                // Admission and the contact solver resume on the Unity thread.
                while (!trial.IsCompleted && !stop.IsCancellationRequested) yield return null;
                Assert.That(trial.IsCompleted, Is.True, "The installed trial timed out.");
                trial.GetAwaiter().GetResult();
            }
            finally { stop.Cancel(); }
        }

        // Keep ownership inside the task so a late admission is disposed even
        // when the test coroutine has already stopped.
        static async Task ExerciseTrial(bool board, bool checkBounds, CancellationToken token)
        {
            string scratch = Path.Combine(Path.GetTempPath(), "labyrinth-trial-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(scratch);
            try
            {
                string profiles = Path.Combine(scratch, "profiles");
                using (var trial = await PlaySession.TrialAsync(profiles, null, token))
                {
                    token.ThrowIfCancellationRequested();
                    Assert.That(trial is IProfileSession, Is.False);
                    var start = trial.Snapshot;
                    Assert.That(start.Island is ISettlement, Is.True);
                    Assert.That(start.Tick, Is.EqualTo(0UL));
                    var sailor = start.Crew[start.Seat];
                    Assert.That(sailor.Online, Is.True);
                    Assert.That(start.Island.Port.Harbor.OnShip(sailor.Position), Is.True);
                    if (checkBounds) await DistrictFrustum.Check(start, token);

                    trial.Advance(new Command(1, default, 0.5f));
                    var next = trial.Snapshot;
                    Assert.That(next.Tick, Is.EqualTo(1UL));
                    Assert.That(next.Crew[start.Seat].Ack, Is.EqualTo(1UL));
                    Assert.That(next.Island, Is.SameAs(start.Island));
                    if (board) await CrossToPier(trial, token);
                    Assert.That(Directory.GetFileSystemEntries(scratch), Is.Empty);
                }
                Assert.That(Directory.GetFileSystemEntries(scratch), Is.Empty);
            }
            finally { Directory.Delete(scratch, true); }
        }

        static async Task CrossToPier(IPlaySession trial, CancellationToken token)
        {
            var view = trial.Snapshot;
            int seat = view.Seat;
            var harbor = view.Island.Port.Harbor;
            bool Offered(OfferKind action) => view.Offers.Any(offer => offer.Kind == action);
            void Step(Point walk, Verb action = Verb.None)
            {
                token.ThrowIfCancellationRequested();
                var before = view.Crew[seat];
                ulong tick = view.Tick + 1;
                trial.Advance(new Command(before.Ack + 1, walk, 0, action: action));
                view = trial.Snapshot;
                var sailor = view.Crew[seat];
                Assert.That(view.Tick, Is.EqualTo(tick));
                Assert.That(sailor.Ack, Is.EqualTo(before.Ack + 1));
                float floor = harbor.OnBoat(sailor.Position,view.Phase) ?
                    harbor.BoatStanding(sailor.Position,view.Phase) : Harbor.Deck;
                Assert.That(sailor.Active && MathF.Abs(sailor.Y - floor) < 0.08f &&
                    (harbor.OnShip(sailor.Position) || harbor.OnBoat(sailor.Position, view.Phase)),
                    Is.True, $"Left the deck at tick {tick}.");
            }

            // Follow the open boarding lane of the chart actually loaded.
            Assert.That(view.Phase, Is.Zero);
            Assert.That(Offered(OfferKind.Ashore), Is.False);
            Point[] lane = harbor.Davits ? new[] {
                harbor.Ship + new Point(-1,2.16f), harbor.Ship + new Point(-1.02f,.64f), harbor.Boat(0)
            } : new[] { harbor.Boat(0) + new Point(0,1) };
            foreach (var target in lane)
            {
                for (int i = 0; i < 6*Rules.Hz; i++)
                {
                    Point remaining = target - view.Crew[seat].Position;
                    if (remaining.Length < .08f) break;
                    Step(remaining.Unit);
                    if ((i+1)%Rules.Hz == 0) await Task.Yield();
                }
                Assert.That(view.Crew[seat].Position.Distance(target), Is.LessThan(.08f));
            }
            Assert.That(Offered(OfferKind.Ashore), Is.True);

            // Both offers require a live boat contact. Between them, leave
            // movement neutral and check that the launch carries the sailor.
            Point aboard = view.Crew[seat].Position - harbor.Boat(0);
            for (int phase = 1; phase <= harbor.Crossing; phase++)
            {
                Step(default, phase == 1 ? Verb.Use : Verb.None);
                Assert.That(view.Phase, Is.EqualTo(phase));
                Point offset = harbor.Passage(phase).Local(view.Crew[seat].Position);
                Assert.That(offset.Distance(aboard), Is.LessThan(0.08f), $"Lost the launch at phase {phase}.");
                if (phase % Rules.Hz == 0) await Task.Yield();
            }
            Assert.That(Offered(OfferKind.Home), Is.True);
        }
    }
}

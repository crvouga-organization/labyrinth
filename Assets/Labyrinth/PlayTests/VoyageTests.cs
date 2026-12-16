using System;
using System.Collections;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Labyrinth.Contracts;
using Labyrinth.Session;
using Labyrinth.Simulation;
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
            foreach (var property in new[] { "_Glazes", "_Pigments", "_Weather", "_Clouds" })
                Assert.That(surface.HasProperty(property), Is.True, property);
            Assert.That(sky.HasProperty("_Clouds"), Is.True);
            Assert.That(Resources.Load<ThemeStyleSheet>("Labyrinth/Tideglass"), Is.Not.Null);
        }

        [UnityTest]
        public IEnumerator InstalledTrialStartsOnDeck()
        {
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            var trial = ExerciseTrial(stop.Token);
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
        static async Task ExerciseTrial(CancellationToken token)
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
                    Assert.That(new Harbor(start.Island.Port.Landing).OnShip(sailor.Position), Is.True);

                    trial.Advance(new Command(1, default, 0.5f));
                    var next = trial.Snapshot;
                    Assert.That(next.Tick, Is.EqualTo(1UL));
                    Assert.That(next.Crew[start.Seat].Ack, Is.EqualTo(1UL));
                    Assert.That(next.Island, Is.SameAs(start.Island));
                    Assert.That(Directory.GetFileSystemEntries(scratch), Is.Empty);
                }
                Assert.That(Directory.GetFileSystemEntries(scratch), Is.Empty);
            }
            finally { Directory.Delete(scratch, true); }
        }

        [UnityTest]
        public IEnumerator BoardFromDeck()
        {
            var harbor = new Harbor(new Point(74, -420));
            var crew = new Crew(harbor);
            crew.Join(0);
            Assert.That(harbor.OnShip(crew[0].Position), Is.True);
            Assert.That(crew.CanCastOff(0), Is.False);
            // Simulate support reports at walking speed. The packaged input test also
            // needs to exercise the native contact solver across this seam.
            for (int i = 0; i < 83; i++)
            {
                var p = crew[0].Position + new Point(0, 4 * Rules.Seconds);
                Assert.That(harbor.OnShip(p) || harbor.OnBoat(p, 0), Is.True);
                crew.Contact(0, p, Harbor.Deck, default);
            }
            yield return null;
            Assert.That(crew.CanCastOff(0), Is.True);
        }
    }
}

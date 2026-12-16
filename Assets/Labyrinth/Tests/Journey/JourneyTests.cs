using System.IO;
using System.Linq;
using System.Threading;
using Labyrinth.Contracts;
using Labyrinth.Simulation;
using Labyrinth.World;
using NUnit.Framework;
using UnityEngine;

namespace Labyrinth.Tests.Journey
{
    public sealed class JourneyTests
    {
        static string ReviewDirectory()
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 1; i < args.Length; i++)
                if (string.Equals(args[i - 1], "-testResults", System.StringComparison.OrdinalIgnoreCase))
                    return Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[i])), "review");
            return Path.GetFullPath(Path.Combine(Application.dataPath, "../.local/review"));
        }

        [Test]
        public void BothSurveyedLandfallsReturnThroughTheirOpeningsAndPayOnce()
        {
            // A returning crew mounts the issued chart. Keep those exact bytes
            // with the trace so another runtime never has to regenerate them.
            var issued = Surveyor.Create(7, null, CancellationToken.None).Encode();
            var chart = Surveyor.Read(issued, 7);
            Assert.That(chart.Encode().SequenceEqual(issued), "Reopening the chart changed its bytes");
            Assert.That(Surveyor.Create(7, null, CancellationToken.None).Encode().SequenceEqual(issued),
                "Repeated surveys on this Editor produced different charts");
            using var recording = new JourneyRecording(ReviewDirectory(), chart, true, true, JsonUtility.ToJson);
            File.WriteAllBytes(Path.ChangeExtension(recording.PathToTrace, ".chart"), issued);
            var reports = JourneyDriver.Run(chart, life => new UnityContacts(world => life.Village.Attach(world)),
                recording.Observe);
            Assert.That(reports.Length, Is.EqualTo(2));
            foreach (var leg in reports)
            {
                Assert.That(leg.ReverseTicks, Is.Positive);
                Assert.That(leg.ShortTicks, Is.LessThan(leg.LongTicks));
                Assert.That(leg.EndTick - leg.BankTick, Is.GreaterThanOrEqualTo(6UL * Rules.Hz));
                TestContext.WriteLine($"Unity Physics island {leg.Seed}, {leg.WalkedMetres:F1} m, " +
                    $"loaded {leg.LongTicks}/{leg.ShortTicks} ticks, bank {leg.BankTick}, " +
                    $"last tick {leg.EndTick}, {leg.Reloads} reloads");
            }
            recording.Complete(reports);
        }
    }
}

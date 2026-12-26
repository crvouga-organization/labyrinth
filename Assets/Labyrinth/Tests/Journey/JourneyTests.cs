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
        // Two full crossings and both returns run in one test to preserve
        // the transfer. Shared Editor runs have taken 182 s including reloads.
        // JourneyDriver still enforces its own tick limits on every leg.
        const int TwoIslandMilliseconds = 300_000;

        static string ReviewDirectory()
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 1; i < args.Length; i++)
                if (string.Equals(args[i - 1], "-testResults", System.StringComparison.OrdinalIgnoreCase))
                    return Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[i])), "review");
            return Path.GetFullPath(Path.Combine(Application.dataPath, "../.local/review"));
        }

        [Test, TimeoutAttribute(TwoIslandMilliseconds)]
        public void BothSurveyedLandfallsReturnThroughTheirOpeningsAndPayOnce()
        {
            // The Editor and portable survey must record the same rejected bank.
            Assert.That(new Point(-594.5849609375f, 1.125f).ToString(), Is.EqualTo("(-594.58, 1.12)"));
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

        [Test, TimeoutAttribute(TwoIslandMilliseconds)]
        public void ALoadedCrewReturnsAlongTheWorkingPier()
        {
            // A resident passing the quay stores deflected a returning crew
            // into the barrel on this survey. Run the inhabited voyage on
            // native cylinders as well as the portable extended walk.
            var chart = Surveyor.Create(21, null, CancellationToken.None);
            var legs = JourneyDriver.Run(chart, life => new UnityContacts(world => life.Village.Attach(world)));
            Assert.That(legs.Length, Is.EqualTo(2));
            foreach (var leg in legs)
            {
                Assert.That(leg.BankTick, Is.Positive);
                Assert.That(leg.EndTick, Is.GreaterThan(leg.BankTick));
                TestContext.WriteLine($"Unity Physics island {leg.Seed}, bank {leg.BankTick}, " +
                    $"resident waits {leg.ResidentWaitTicks} ticks, {leg.Reloads} reloads");
            }
        }

        [Test]
        public void CrewKeepTheirFootingOnTheMarketSlopeAcrossReload()
        {
            JourneyDriver.CheckMarketFooting(Surveyor.Create(7, null, CancellationToken.None));
        }
    }

    internal sealed partial class JourneyDriver
    {
        internal static void CheckMarketFooting(Chart chart)
        {
            using var sha = System.Security.Cryptography.SHA256.Create();
            using var walk = new JourneyDriver(chart, sha.ComputeHash(chart.Encode()),
                life => new UnityContacts(world => life.Village.Attach(world)), null);
            walk.Join(0);
            walk.Join(1);
            walk.SailAshore();
            var port = walk.Site.Port;
            var map = Passages.Port(walk.Site);
            walk.Route(port.Counter, map: map);
            walk.Face(port.Seller, -0.18f);
            int expectedPurse = walk.game[0].Purse - port.Price;
            walk.Use(UseAction.Buy);
            Assert.That(walk.game[0].Purse, Is.EqualTo(expectedPurse));

            // The standing place from the market walk, measured from the trading counter.
            walk.Route(port.Counter + new Point(-5.47f, 0.816f), map: map);
            walk.Face(port.Seller);
            walk.Wait(10);
            Assert.That(walk.game[BodyId.Seat0].On(Support.Ground));
            var anchor = walk.Here;
            var span = new Point(0, 0.25f);
            float rise = walk.Site.Sample(anchor + span).Y - walk.Site.Sample(anchor - span).Y;
            Assert.That(System.Math.Abs(rise), Is.GreaterThan(0.01f), "The test needs sloping ground");
            float worst = 0;
            for (int i = 0; i < 30 * Rules.Hz; i++)
            {
                if (i == 15 * Rules.Hz) walk.Reload();
                walk.Step();
                worst = System.Math.Max(worst, anchor.Distance(walk.Here));
            }
            TestContext.WriteLine($"Max drift {worst * 1000:F3} mm over 30 seconds on a {rise / 0.5f:P1} grade");
            Assert.That(worst, Is.LessThan(0.01f), "Idle crew slid downhill");
            walk.Route(port.Counter, map: map);
            Assert.That(walk.game[0].Purse, Is.EqualTo(expectedPurse));
        }
    }
}

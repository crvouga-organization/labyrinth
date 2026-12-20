using System.Security.Cryptography;
using System.Threading;
using Labyrinth.Contracts;
using Labyrinth.Simulation;
using Labyrinth.World;
using NUnit.Framework;

namespace Labyrinth.Tests.Journey
{
    public sealed class GuardianVisitTests
    {
        [Test]
        public void VisitorsCanSpeakAndBackOutAgainstBothBodies()
        {
            JourneyDriver.VisitWithPhysics(Surveyor.Create(11, null, CancellationToken.None));
        }
    }

    internal sealed partial class JourneyDriver
    {
        internal static void VisitWithPhysics(Chart chart)
        {
            using var sha = SHA256.Create();
            using var walk = new JourneyDriver(chart, sha.ComputeHash(chart.Encode()),
                life => new UnityContacts(world => life.Village.Attach(world)), null);
            walk.Join(0);
            walk.Join(1);
            walk.SailAshore();
            var port = Passages.Port(walk.Site);
            walk.Route(walk.Site.Port.Counter, map: port);
            walk.Face(walk.Site.Port.Seller, -.18f);
            var homes = Guardians.For(walk.Site);
            Assert.That(homes.Count, Is.EqualTo(2));
            foreach (var home in homes)
            {
                using var visit = walk.Fork();
                visit.Visit(home, port);
                visit.CheckApproach(home);
                if (home.Kind != GuardianKind.Vey) continue;
                visit.Step(visit.Input(0, slot: Outfitter.TalkSlot));
                visit.Use(UseAction.Guardian);
                visit.Step(visit.Input(0, slot: Outfitter.FoodSlot));
                visit.loaded = Passages.District(visit.Site, .5f, 1.35f);
                visit.RaiseLock();
                visit.Retrieve();
                visit.CheckLoadedApproach(home);
            }
        }
    }
}

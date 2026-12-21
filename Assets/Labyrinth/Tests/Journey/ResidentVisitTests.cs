using System.Security.Cryptography;
using System.Threading;
using Labyrinth.Contracts;
using Labyrinth.Simulation;
using Labyrinth.World;
using NUnit.Framework;

namespace Labyrinth.Tests.Journey
{
    public sealed class ResidentVisitTests
    {
        [Test]
        public void VisitorsPressedIntoWorkersStayOutsideTheirFootprint()
        {
            JourneyDriver.PressWorkersWithPhysics(Surveyor.Create(11, null, CancellationToken.None));
        }
    }

    internal sealed partial class JourneyDriver
    {
        // The village attachment publishes data only. The solver that
        // stops the visitor is the shared resident contact in the voyage.
        internal static void PressWorkersWithPhysics(Chart chart)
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
            using var street = walk.Fork();
            Assert.That(street.CheckResidentPassage(port), Does.Contain("distant unchanged"));
        }
    }
}

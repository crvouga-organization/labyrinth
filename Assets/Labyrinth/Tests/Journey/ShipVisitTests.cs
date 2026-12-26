using System.Threading;
using Labyrinth.Simulation;
using Labyrinth.World;
using NUnit.Framework;

namespace Labyrinth.Tests.Journey
{
    public sealed class ShipVisitTests
    {
        [Test]
        public void ClimbTheLightAndReturnToTheLanding()
        {
            var chart = Surveyor.Create(7, null, CancellationToken.None);
            TestContext.WriteLine(JourneyDriver.VisitLight(chart,
                life => new UnityContacts(world => life.Village.Attach(world))));
        }

        [Test]
        public void ClimbTheGateWatchAndReturnToTheRoad()
        {
            var chart = Surveyor.Create(7, null, CancellationToken.None);
            TestContext.WriteLine(JourneyDriver.VisitWatch(chart,
                life => new UnityContacts(world => life.Village.Attach(world))));
        }

        [Test]
        public void WalkBothDecksRestoreOnTheStairsAndTakeTheLaunch()
        {
            var chart = Surveyor.Create(7, null, CancellationToken.None);
            TestContext.WriteLine(JourneyDriver.VisitShip(chart,
                life => new UnityContacts(world => life.Village.Attach(world))));
        }
    }
}

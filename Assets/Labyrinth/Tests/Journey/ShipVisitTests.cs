using System.Threading;
using Labyrinth.Simulation;
using Labyrinth.World;
using NUnit.Framework;

namespace Labyrinth.Tests.Journey
{
    public sealed class ShipVisitTests
    {
        [Test]
        public void WalkBothDecksRestoreOnTheStairsAndTakeTheLaunch()
        {
            var chart = Surveyor.Create(7, null, CancellationToken.None);
            TestContext.WriteLine(JourneyDriver.VisitShip(chart,
                life => new UnityContacts(world => life.Village.Attach(world))));
        }
    }
}

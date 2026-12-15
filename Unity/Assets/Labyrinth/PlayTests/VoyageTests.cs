using System.Collections;
using Labyrinth.Contracts;
using Labyrinth.Simulation;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Labyrinth.PlayTests
{
    public sealed class VoyageTests
    {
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

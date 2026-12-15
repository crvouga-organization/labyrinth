using Labyrinth.Contracts;
using Labyrinth.Simulation;
using NUnit.Framework;

namespace Labyrinth.Tests
{
    public sealed class AuthorityTests
    {
        [Test]
        public void AdmitOnlyFreshInput()
        {
            var crew = new Crew(new Harbor(default));
            crew.Join(0);
            var command = new Command(1, default, 0.25f, -0.125f, Verb.New, 2, 150);
            Assert.That(crew.Observe(new[] { command }), Is.True);
            Assert.That(crew[0].Voice, Is.EqualTo(100));
            crew.Observe(new[] { command });
            Assert.That(crew.Intent(0).Sequence, Is.EqualTo(0UL));
            crew.Leave(0);
            Assert.That(crew.Observe(new[] { command }), Is.False);
        }
    }
}

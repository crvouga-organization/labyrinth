using System;
using System.Security.Cryptography;
using Labyrinth.Contracts;
using Labyrinth.Session;
using Labyrinth.Simulation;
using Labyrinth.World;

namespace Labyrinth.Tests.Journey
{
    internal sealed partial class JourneyDriver
    {
        // Real input from the issued seat. Independently measured waypoints
        // keep a badly moved step, door or fitting from moving the test too.
        internal static string VisitShip(Chart chart, Func<VillageLife, IVoyageContacts> create)
        {
            using var sha = SHA256.Create();
            IVoyageContacts current = null;
            using var walk = new JourneyDriver(chart, sha.ComputeHash(chart.Encode()),
                life => current = create(life), null);
            walk.Join(0);
            walk.Join(1);
            walk.Wait(5);
            Point home = walk.Harbor.Ship;
            Point At(float x, float z) => home + new Point(x, z);
            const float deck = Harbor.Deck, sole = deck - 2.22f;
            float lastY = deck;
            int lowerSteps = 0;
            void ObserveDeck()
            {
                float y = walk.game[0].Y;
                walk.Check(MathF.Abs(y - lastY) < .13f, $"jumped from {lastY:F3} m to {y:F3} m aboard");
                lastY = y;
                foreach (var e in walk.game.Events)
                {
                    if (e.Seat != 0) continue;
                    walk.Check(e.Kind != VoyageEventKind.Splash, "splash inside the hull");
                    if (e.Kind == VoyageEventKind.Foot && y < deck - 1.8f) lowerSteps++;
                }
            }
            void Move(float x, float z) => walk.Go(At(x, z), witness: ObserveDeck);
            void Stand(float level)
            {
                Point at = walk.Here;
                walk.Wait(Rules.Hz / 2);
                walk.Check(at.Distance(walk.Here) < .08f && MathF.Abs(level - walk.game[0].Y) < .09f &&
                    walk.game.Seat(0).Body.On(Support.Ship), $"lost footing at {at}, y={walk.game[0].Y:F3}");
            }
            void Sight()
            {
                bool Door(float x) => current.Clear(At(x, -5.80f), deck + 1.60f, At(x, -7.55f), deck + 1.60f, .05f);
                bool Hatch(float x) => current.Clear(At(x, -2.80f), deck + .80f, At(x, -2.80f), sole + 1.50f, .05f);
                walk.Check(Door(-.68f) && !Door(.54f), "cabin wall and doorway cast the same sight");
                walk.Check(Hatch(1.845f) && !Hatch(.66f), "deck and hatch cast the same sight");
                walk.Check(!current.Clear(At(1.845f, -.85f), deck + .25f,
                    At(1.845f, -.85f), sole + .35f, .04f), "stair missing from sight");
            }
            walk.stage = "Stern cabin";
            Sight();
            Move(-.89f, 2.10f);
            Move(-.89f, -5.88f);
            Move(-.71f, -7.36f);
            Move(.08f, -8.55f);
            Stand(deck);
            walk.Reload();
            Stand(deck);
            Move(-.71f, -7.36f);
            Move(-.89f, -5.88f);
            Move(-.89f, 1.94f);
            walk.stage = "Companionway";
            Move(1.845f, 1.94f);
            Move(1.845f, -1.02f);
            Stand(deck - 1.11f);
            walk.Reload();
            Stand(deck - 1.11f);
            Move(1.845f, -4.04f);
            Stand(sole);
            walk.stage = "Cargo and forecastle";
            Move(1.62f, -5.76f);
            Move(-.75f, -5.76f);
            Move(-.75f, 2.24f);
            Move(-.05f, 4.18f);
            Stand(sole);
            walk.Reload();
            Stand(sole);
            Sight();
            walk.Check(lowerSteps > 5, "no footfalls along the lower aisle");
            Move(-.75f, 2.24f);
            Move(-.75f, -3.98f);
            Move(1.845f, -3.98f);
            walk.stage = "Climb to the launch";
            Move(1.845f, 1.94f);
            Move(0, 1.94f);
            Move(0, 8.55f);
            Stand(deck);
            walk.Check(walk.game[1].Position.Distance(walk.Harbor.Seat(1)) < .05f &&
                walk.game.Phase == 0 && walk.game.Hold.Count == 0, "ship visit affected the other seat or launch");
            float aboard = walk.walked;
            walk.SailAshore();
            walk.Check(walk.Harbor.OnPier(walk.Here) || walk.Here.Distance(walk.Harbor.Landing) < .08f,
                "launch did not meet the pier");
            return $"Ship {chart.First.Seed}, {aboard:F1} m walked aboard, {lowerSteps} lower footfalls, " +
                   $"{walk.report.Reloads} reloads through landfall";
        }
    }
}

using System;
using System.Linq;
using Labyrinth.Audio;
using Labyrinth.Contracts;
using Labyrinth.Player;
using Labyrinth.Rendering;
using Labyrinth.Simulation;
using Labyrinth.World;
using static Labyrinth.Checks.Program;
using static System.MathF;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        static void CheckGateWatch(SurveyedIsland island)
        {
            var site = island.Atlas.Ancients.Sites.Single(s => s.Kind == Feature.Watchtower);
            var relief = island.Relief;
            var tower = relief.Watch;
            string where = $"Gate watch on {island.Seed}";
            var stone = relief.Masonry.Single(s => s.Kind == Feature.Watchtower);
            Require(tower != null && tower == stone.Watch && stone.Center.Equals(tower.Center) &&
                tower.Floor > island.Sample(tower.Center).Y && Abs(tower.Top - stone.Top) < .001f &&
                tower.Stair.Rise <= .17f && tower.Stair.Pitch - GateWatch.Tread -
                WindingStair.Landing * tower.Stair.Rise > 2.16f, where + " lost the surveyed floor, pitch or headroom");
            var step = tower.Stair;
            // Use the actual edge of the contact triangle, independent of
            // how the tower chose its tread count.
            float run = Abs((step.Radial(1) * WindingStair.Pace).Dot(step.Radial(0).Right));
            Require(run / Sqrt(run * run + step.Rise * step.Rise) > Foundations.SupportNormal,
                where + " lacks standing support on the walking line");
            Point center = tower.Center;
            float floor = tower.Floor;
            Point start = center + tower.Door * WindingStair.Pace;
            Point jamb = tower.Door.Right * (GateWatch.Jamb + .05f);
            Point edge = tower.Door.Right * (GateWatch.Jamb - .05f);
            var space = new SpearSpace(island);
            const float fruit = Mechanics.FruitRadius;
            Point rest = tower.Landing;
            float middle = tower.Deck + fruit + .001f;
            Require(tower.OnLanding(rest, fruit) && !tower.Screens(rest, middle, rest, middle, fruit) &&
                    !tower.OnLanding(center + step.Radial(step.End) * WindingStair.Pace, fruit) &&
                    !tower.OnLanding(center + step.Radial(step.Steps - .5f) * WindingStair.Pace, fruit) &&
                    tower.Bearing(tower.SillAt - tower.Door * .07f, floor) == floor &&
                    tower.Bearing(center + new Point(1.03f, 1.03f), floor) == floor,
                where + " lost support on the landing, sill or a corner of the entry");

            float eye = floor + 1.6f;
            Require(!stone.Blocks(start, floor + .01f, tower.Entry, floor + .01f, .31f, 1.76f, true) &&
                space.InSight(start, eye, tower.Entry, eye) && space.InSight(start + edge, eye, tower.Entry + edge, eye) &&
                !space.InSight(start + jamb, eye, tower.Entry + jamb, eye), where + " lost the door or jamb");
            Require(tower.Openings.Count > 0, where + " had no daylight");
            foreach (var hole in tower.Openings)
            {
                Point a = center + hole.Normal * .924f, b = center + hole.Normal * 2;
                float y = hole.Foot + GateWatch.Light * .5f;
                Require(space.InSight(a, y, b, y) && !space.InSight(a, hole.Foot - .12f, b, hole.Foot - .12f) &&
                    stone.Blocks(a, y, b, y, .31f, 1.76f, true), where + " lost a sightline or let a body through the slit");
            }
            var sounds = new RoomSound(island);
            float peak = 0;
            for (int way = 0; way <= 1; way++)
            {
                float y = way == 0 ? floor : tower.Deck;
                int end = (step.Steps + 2) * 6;
                for (int j = 0; j <= end; j++)
                {
                    int k = way == 0 ? j : end - j;
                    Point p = center + step.Radial(k / 6f) * WindingStair.Pace;
                    float bearing = relief.Bed(p, y, island.Sample(p).Y);
                    peak = Max(peak, Abs(bearing - y));
                    Require(peak < .034f && !stone.Blocks(p, bearing + .22f, p, bearing + .22f, .31f, 1.54f, true) &&
                        Abs(floor + step.Rise * Min(step.Steps, k / 6f) - bearing) < .001f, where + $" missed tread {k}/6");
                    if (k % 6 == 0)
                        Require(sounds.Step(p, bearing, .7f, (ulong)k, out var hit) &&
                            hit.Surface == Footing.Stone, where + " lost the stone footfall");
                    y = bearing;
                }
            }
            var survey = new CoverSurvey(island);
            for (int x = -3; x <= 3; ++x)
                for (int z = -3; z <= 3; ++z)
                    Require(survey.At(center + new Point(x, z) * (tower.Half / 3)).Room == 0, where + " has grass under its plinth");
            for (int k = 0; k <= 12; k++)
                Require(survey.At(tower.Entry + (tower.RoadEnd - tower.Entry) * (k / 12f)).Room == 0, where + " has growth at the door");

            // Turn the end of the approach a quarter turn. Only the entry
            // and its flight follow. The site, horizon and masonry stay put.
            Point roadEnd = center + (tower.RoadEnd - center).Right;
            Point axis = (roadEnd - center).Unit;
            var road = new SiteRecord {
                Kind = Feature.Road, Why = Cause.Access, Radius = .93f,
                Direction = (island.Frame.ToGeographic(roadEnd + axis) - island.Frame.ToGeographic(roadEnd)).Unit,
                At = island.Frame.ToGeographic(roadEnd + axis * .93f)
            };
            var other = new GateWatch(site, island.Frame, new[] { road }, island.Sample(center).Y);
            Require(other.RoadEnd.Distance(roadEnd) < .0005f && other.Door.Equals(tower.Door.Right) && other.Floor == tower.Floor && other.Top == tower.Top &&
                other.Center.Equals(center) && other.Outlook.Equals(tower.Outlook) && other.Stair.Steps == step.Steps &&
                !other.Landing.Equals(tower.Landing), where + " ignored the road or moved on the hill");
            Console.WriteLine($"{where}, {step.Steps} treads, {tower.Openings.Count} loops, both ways. Peak {peak:F4} m.");
        }
    }
}

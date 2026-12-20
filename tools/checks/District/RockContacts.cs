using Labyrinth.Contracts;
using static Labyrinth.Checks.Program;
using static System.MathF;

namespace Labyrinth.Checks
{
    internal static partial class DistrictChecks
    {
        static void RockContacts()
        {
            var frame = new Geography(new Point(4,-3),new Point(-.6f,.8f));
            var site = new SiteRecord
            {
                Kind = Feature.Boulder, Why = Cause.Rockfall, Direction = new Point(1,0),
                Source = SurveyGrid.Index(new Point(-4,0)), Radius = 1.4f, Height = .97f, Y = 2.2f
            };
            var fall = new RockProfile(site,frame,Lithology.Shale);
            Require(fall.Axis.Equals(frame.North.Right) && fall.Top == fall.Roof(fall.Center) &&
                    fall.Center.Equals(frame.ToWorld(site.At)),"rock lost its orientation, support or survey height");
            for (int i = 0; i < 8; i++)
            {
                Point tip = fall.Edge(i);
                Require(fall.Contains(tip,.0001f) && !fall.Contains(tip,-.0001f) &&
                        tip.Distance(fall.Center) <= site.Radius+.0001f &&
                        fall.Contains(fall.Edge(i,1.05f),.1f) && !fall.Contains(fall.Edge(i,1.05f)),
                        "side plane disagrees with the rendered footprint");
                foreach (var band in new[] { (0f,fall.Crown), (fall.Crown,fall.Shoulder), (fall.Shoulder,1f) })
                {
                    Point a = fall.Edge(i,band.Item1), b = fall.Edge(i+1,band.Item2);
                    Require(Abs(fall.Roof((a+b)*.5f)-(fall.Roof(a)+fall.Roof(b))*.5f) < .0001f,
                            "collision roof does not follow the fitted facet");
                }
            }
            site.Why = Cause.Deposition;
            var worn = new RockProfile(site,frame,Lithology.Shale);
            Require(worn.Center.Equals(fall.Center) && worn.Top == fall.Top && worn.Radius == fall.Radius &&
                    worn.Width > fall.Width && worn.Crown < fall.Crown &&
                    worn.Roof(worn.Edge(0)) < fall.Roof(fall.Edge(0)),
                    "transport could not round the detached block");
        }
    }
}

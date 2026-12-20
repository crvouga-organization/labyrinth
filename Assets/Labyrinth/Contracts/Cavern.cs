using System;
using static System.MathF;

namespace Labyrinth.Contracts
{
    // The same surveyed void cuts the walking surface, the bank seen from
    // daylight and the sight volume. Units are world metres. The lip faces
    // away from its roof cell. A short open approach meets uncut ground at
    // both shoulders, even on a bank that falls steeply across the entrance.
    public readonly struct Cavern
    {
        public readonly Point Mouth, Inward;
        public readonly float Radius, Depth, Height, Floor;
        public Point Rear => Mouth + Inward * Depth;
        public float Apron => Min(Depth * .5f, Radius * 1.3f);
        public float Crown => Radius * .49f;
        public float Spring => Floor + Height * .69f;
        float Bevel => (Floor + Height - Spring) / (Radius - Crown);

        public Cavern(SiteRecord site, Geography frame)
        {
            if (site.Kind != Feature.Cavern || (uint)site.Source >= SurveyGrid.Count ||
                !site.At.Finite || !site.Direction.Finite || site.Direction.Squared < .0001f ||
                !Rules.Finite(site.Y) || !Rules.Finite(site.Height) || !Rules.Finite(site.Radius) ||
                site.Radius <= 0 || site.Height <= 0)
                throw new ArgumentException("Invalid cavern section.", nameof(site));
            Mouth = frame.ToWorld(site.At);
            Inward = -(frame.North.Right * site.Direction.X + frame.North * site.Direction.Z).Unit;
            Depth = site.At.Distance(SurveyGrid.At(site.Source));
            if (Depth < .001f || Inward.Dot((frame.ToWorld(SurveyGrid.At(site.Source)) - Mouth).Unit) < .99f)
                throw new ArgumentException("Cavern faces away from the measured roof.", nameof(site));
            Radius = site.Radius;
            Height = site.Height;
            Floor = site.Y;
        }

        public float Along(Point p) => (p - Mouth).Dot(Inward);
        public float Across(Point p) => (p - Mouth).Dot(Inward.Right);
        public bool Contains(Point p, float margin = 0)
        {
            float z = Along(p);
            return z >= -Apron && z <= Depth - margin && Abs(Across(p)) <= Radius - margin;
        }

        // Inside the headwall the lip stays level. Outside, follow the
        // actual terrain progressively so there is no vertical entry step.
        public float FloorAt(Point p) => Floor;
        public float FloorAt(Point p, float terrainY) =>
            Floor + (terrainY - Floor) * Max(0, Min(1, -Along(p) / Apron));

        public float Roof(Point p, float radius = 0) => Along(p) < 0
            ? float.PositiveInfinity
            : Floor + Height - Max(0, Abs(Across(p)) + radius - Crown) * Bevel;

        public bool Open(Point p, float y, float radius = 0, float height = 0) =>
            Contains(p, radius) && (Along(p) < 0 || y >= Floor && y + height <= Roof(p, radius));

        // Parameter interval of a sight segment passing through the void
        // under the bank. Test the daylight approach separately against its
        // fitted ground. Never continue through a side or the rear stop.
        public bool Clip(Point a, float ay, Point b, float by, out float enter, out float exit)
        {
            enter = 0;
            exit = 1;
            float az = Along(a), bz = Along(b), ax = Across(a), bx = Across(b);
            float slope = Bevel, cap = Floor + Height + Crown * slope;
            return Trim(az, bz, ref enter, ref exit) &&
                   Trim(Depth - az, Depth - bz, ref enter, ref exit) &&
                   Trim(Radius + ax, Radius + bx, ref enter, ref exit) &&
                   Trim(Radius - ax, Radius - bx, ref enter, ref exit) &&
                   Trim(ay - Floor, by - Floor, ref enter, ref exit) &&
                   Trim(Floor + Height - ay, Floor + Height - by, ref enter, ref exit) &&
                   Trim(cap - ay + ax * slope, cap - by + bx * slope, ref enter, ref exit) &&
                   Trim(cap - ay - ax * slope, cap - by - bx * slope, ref enter, ref exit);
        }

        static bool Trim(float a, float b, ref float enter, ref float exit)
        {
            if (a < 0 && b < 0) return false;
            if (a < 0) enter = Max(enter, a / (a - b));
            if (b < 0) exit = Min(exit, a / (a - b));
            return enter <= exit;
        }
    }
}

using System;

namespace Labyrinth.Contracts
{
    // What an area does to whoever breaks its rule.
    public enum HazardKind : byte { Roots, Bells, Chimney, Window, Axe, Hand, Count }

    // A place in the maze that hurts, in a way that can be seen coming. The
    // timed ones depend on the clock of the run alone, so nothing is stored.
    public readonly struct Hazard
    {
        public readonly HazardKind Kind;
        public readonly AreaKind Area;
        public readonly short Bay;
        public readonly Point At, Along;   // Along is the way the blow travels
        public readonly float Y;           // the floor beneath it
        public readonly float Reach;       // metres
        public readonly short Phase;
        public readonly float Hang, Throw; // how high an axe hangs over the floor, and how far it swings to either side

        public Hazard(HazardKind kind, AreaKind area, int bay, Point at, Point along, float y, float reach, int phase, float hang = Gantry, float swing = AxeSwing)
        {
            Kind = kind; Area = area; Bay = (short)bay; At = at; Along = along; Y = y; Reach = reach; Phase = (short)phase; Hang = hang; Throw = swing;
        }

        // From the pivot down to the lower edge, which clears the floor by this much.
        public const float Gantry = 5.3f, EdgeOver = .95f;
        public static float Arm(float hang) => hang - EdgeOver;
        // A short arm swings less far before the axe comes up to the beam.
        public static float Widest(float hang) => MathF.Min(AxeSwing, Arm(hang) * .74f);

        // Ticks from one blow to the next. Awake, everything is in a hurry.
        public static int Period(HazardKind kind, bool awake) => kind switch
        {
            HazardKind.Bells => awake ? 210 : 270, HazardKind.Window => awake ? 170 : 240,
            HazardKind.Axe => awake ? 84 : 108, HazardKind.Hand => awake ? 300 : 420, _ => 1
        };

        public int Beat(int ticks, bool awake) => (ticks + Phase) % Period(Kind, awake);

        // Bells swell for a second and a half and then breathe for two.
        public const int Swell = 45, Breath = 66;
        // The shutter opens, a shadow grows on the ground, and it lands.
        public const int Lean = 50, Crash = 6;
        public const float AxeSwing = 3.1f, AxeHalf = .55f, HandLength = 3.9f, HandHeight = .95f;

        public bool Warns(int ticks, bool awake)
        {
            int beat = Beat(ticks, awake), period = Period(Kind, awake);
            return Kind switch
            {
                HazardKind.Bells => beat >= period - Breath - Swell && beat < period - Breath,
                HazardKind.Window => beat >= period - Crash - Lean && beat < period - Crash,
                HazardKind.Axe or HazardKind.Hand => true,
                _ => false
            };
        }

        // How far along its path the axe hangs, in metres from the middle.
        public float Swing(float ticks, bool awake) =>
            Throw * MathF.Cos(2 * MathF.PI * ((ticks + Phase) % Period(Kind, awake)) / Period(Kind, awake));

        // The hand of the clock turns against the sun once the maze is awake.
        public Point Pointing(float ticks, bool awake)
        {
            float turn = 2 * MathF.PI * ((ticks + Phase) % Period(Kind, awake)) / Period(Kind, awake);
            return Point.Forward(awake ? -turn : turn);
        }

        // Whether a body standing here would be struck on this tick.
        public bool Strikes(Point p, float feet, float girth, int ticks, bool awake)
        {
            if (MathF.Abs(feet - Y) > 2.6f) return false;
            Point d = p - At;
            switch (Kind)
            {
                case HazardKind.Bells:
                    return Beat(ticks, awake) >= Period(Kind, awake) - Breath && d.Squared < Reach * Reach;
                case HazardKind.Window:
                    return Beat(ticks, awake) >= Period(Kind, awake) - Crash && d.Squared < Reach * Reach;
                case HazardKind.Axe:
                    return feet < Y + 1.9f && MathF.Abs(d.Dot(Along.Right)) < .22f + girth &&
                           MathF.Abs(d.Dot(Along) - Swing(ticks, awake)) < AxeHalf + girth;
                case HazardKind.Hand:
                    if (feet > Y + HandHeight + .2f || feet < Y - 1.2f) return false;
                    Point way = Pointing(ticks, awake);
                    float along = d.Dot(way);
                    return along > -1.2f && along < HandLength + girth && MathF.Abs(d.Dot(way.Right)) < .16f + girth;
                default: return false;
            }
        }
    }
}

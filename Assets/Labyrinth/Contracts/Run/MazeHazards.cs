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
        public readonly float Hang, Throw; // height of a pivot or sill over the floor, and the swing of an axe

        public Hazard(HazardKind kind, AreaKind area, int bay, Point at, Point along, float y, float reach, int phase, float hang = Gantry, float swing = AxeSwing)
        {
            Kind = kind; Area = area; Bay = (short)bay; At = at; Along = along; Y = y; Reach = reach; Phase = (short)phase; Hang = hang; Throw = swing;
        }

        // From the pivot down to the lower edge, which clears the floor by this much.
        public const float Gantry = 5.3f, EdgeOver = .95f;
        public static float Arm(float hang) => hang - EdgeOver;
        // A short arm swings less far before the axe comes up to the beam.
        public static float Widest(float hang) => MathF.Min(AxeSwing, Arm(hang) * .74f);

        // Ticks from one blow to the next. The fast clock belongs to
        // RunState.LegacyAlarm. Changing period mid-swing changes phase.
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
        public const float WindowReach = .95f, SillLip = .48f, Casing = 1.25f, Shutter = .90f, Pin = .62f;
        public Point WindowFoot => At - Along * WindowReach;
        public Point Hinge => WindowFoot + Along * Pin - Along.Right * (Shutter / 2);
        public float Sill => Y + Hang;
        public float BrokenAt => Y + .12f;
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

        // Air begins to move just before the lowest point. The peak
        // speed in m/s is the derivative of Swing at the crossing.
        public const int BladeLead = 6;
        public float BladeSpeed => Throw * (2 * MathF.PI * Rules.Hz / Period(HazardKind.Axe, false));
        public bool Passing(int beat, int period, bool early)
        {
            int centre = beat + (early ? BladeLead : 0);
            return centre == period / 4 || centre == period * 3 / 4;
        }

        // The old alarm also reversed the hand.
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

    // The mechanism charges over the existing warning interval. The
    // first damage tick is the instant the pot reaches the paving.
    public readonly struct FallingPot
    {
        public readonly float Open, Out, Height, Tilt, Scatter;
        public readonly bool Falling;

        public FallingPot(in Hazard h, int ticks, bool awake, float alpha)
        {
            float left = Hazard.Period(h.Kind, awake) - h.Beat(ticks, awake) + 1 - alpha;
            float until = left - Hazard.Crash;
            float age = Hazard.Lean - until;
            float latch = Rules.Clamp(MathF.Min(age / 10, until / 9), 0, 1);
            Open = latch * latch * (3 - 2 * latch);
            Scatter = -until / Hazard.Crash;
            Falling = age >= 0 && until > 0;

            // Rest on the edge of the foot while tipping. Leave it at the
            // shelf lip, with enough horizontal speed to reach the scar.
            const float angle = .38f, gravity = 9.81f, radius = .13f, rim = .21f;
            float time = MathF.Sqrt(2 * (h.Hang + radius * MathF.Sin(angle) - rim) / gravity);
            float flight = time - until * Rules.Seconds;
            float from = Hazard.WindowReach - Hazard.SillLip;
            float speed = from / time;
            if (flight <= 0)
            {
                const float roll = .38f;
                float u = Rules.Clamp(1 + flight / roll, 0, 1);
                Tilt = angle * u * u;
                Out = -from - speed * roll * .5f * (1 - u * u);
                Height = h.Sill + radius * MathF.Sin(Tilt);
            }
            else
            {
                float t = MathF.Min(flight, time);
                Tilt = angle + (MathF.PI * .5f - angle) * (t / time);
                Out = -from + t * speed;
                Height = h.Sill + radius * MathF.Sin(angle) - .5f * gravity * t * t;
            }
        }
    }
}

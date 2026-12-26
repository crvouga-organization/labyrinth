using System;
using static System.MathF;

namespace Labyrinth.Contracts
{
    // The pin fixes the oar in the moving gunwale, the leather sleeve
    // holds the gearing, and the boatman's grip slides along the loom
    // when he trails the blades. All positions are in the boat's frame,
    // in metres from the sole. Side is -1 to port, +1 to starboard.
    public readonly struct Scull
    {
        public const float Immersion = .045f;
        public Point WaterContact => Blade+(Pin-Blade)*(.101f*Wet);
        public readonly int Side;
        public readonly Point Handle, Pin, Blade, Grip;
        public float Yaw => (Blade-Pin).Yaw;
        public float Pitch => Asin((PinY-BladeY)/Tender.Outboard);
        public float Roll => Side*Feather*PI*.5f;
        public readonly float HandleY, PinY, BladeY, GripY, Drive, Wet, Feather, Reach, Working;
        internal Scull(int side, float yaw, float dip, float blade, float pull, float reach, float working)
        {
            Side = side;
            Pin = new Point(side*Tender.LockX,Tender.LockZ);
            PinY = Tender.LockY;
            float outwards = Sqrt(Max(0,1-dip*dip));
            Point shaft = new Point(side*Cos(yaw),Sin(yaw))*outwards;
            Handle = Pin-shaft*Tender.Inboard;
            HandleY = PinY+Tender.Inboard*dip;
            float hold = .286f+(Tender.Inboard-.286f)*Rules.Ease((working-.11f)/.795f);
            Grip = Pin-shaft*hold;
            GripY = PinY+hold*dip;
            Blade = Pin+shaft*Tender.Outboard;
            BladeY = PinY-Tender.Outboard*dip;
            Feather = blade;
            Drive = pull;
            Reach = reach;
            Working = working;
            const float sea = Harbor.Sea-Harbor.Deck+Tender.Drop;
            Wet = Rules.Clamp((sea-BladeY)/.144f,0,1);
        }
    }

    public static partial class Tender
    {
        public const float LockX = .756f, LockZ = -2.074f, LockY = .652f;
        public const float Inboard = .697f, Outboard = 1.68f, BladeLength = .54f;
        public const float Oarsman = -1.497f;
        public const float GripEnd = .081f;
        public const float SleeveRadius = .045f, SpoonWidth = .188f, SpoonEdge = .042f;
        public const int UnderWay = 224, Finish = Passage-71, Strokes = 11;
        public const float PushOff = 1.836f;
        public static float Beat => (Finish-UnderWay)/(float)Strokes;
        public static float StrokeTime(float tick) => (tick-UnderWay)/Beat;

        // Integrate one smooth acceleration, steady passage and braking.
        // At most a few centimetres of travel are redistributed from each
        // feathered recovery into that stroke's drive.
        internal static float Course(float t)
        {
            const float start = UnderWay-7, length = Passage-start, ramp = 82f;
            float u = Rules.Clamp(t-start,0,length);
            float d = u < ramp ? u*u/(2*ramp) :
                      u > length-ramp ? length-ramp-(length-u)*(length-u)/(2*ramp) : u-ramp*.5f;
            if (t > UnderWay && t < Finish)
            {
                float beat = 2*PI*StrokeTime(t);
                float trim = Rules.Ease((t-UnderWay)/ramp)*Rules.Ease((Finish-t)/ramp);
                d += (1-Cos(beat))*trim*.824f;
            }
            return d/(length-ramp);
        }

        public static Scull Oar(in BoatPose boat, int side)
        {
            if (side != -1 && side != 1) throw new ArgumentOutOfRangeException(nameof(side));
            float t = boat.Tick;
            bool home = t > Passage;
            if (home) t = 2*Passage-t;
            float q = Rules.Clamp(StrokeTime(t),0,Strokes);
            float part = home ? Strokes-q : q;
            float cycle = part-Floor(part);
            const float pull = .429f;
            float slide = cycle < pull ? Rules.Ease(cycle/pull) : 1-Rules.Ease((cycle-pull)/(1-pull));
            float reach = home ? slide : 1-slide;
            float gather = Rules.Ease((t-(UnderWay-32))/32) * Rules.Ease((Passage-8-t)/58);
            float drive = Sin(PI*Rules.Clamp(cycle/pull,0,1))*gather;
            float strokesLeft = Rules.Ease((Strokes-part-.145f)/.236f);
            float weight = (1-Rules.Ease((cycle-pull+.055f)/.122f)+Rules.Ease((cycle-.91f)/.09f))*gather*strokesLeft;
            float square = (1-Rules.Ease((cycle-pull-.011f)/.158f)+Rules.Ease((cycle-.784f)/.124f))*gather*strokesLeft;
            const float trail = -1.532f;
            float yaw = trail + (.992f*reach-.384f-trail)*gather;
            float dip = .036f + .142f*gather + .239f*weight;
            float outboard = gather;
            // The starboard blade pushes off against the schooner's side.
            // Keep it feathered while it bears on the rubbing strake.
            if (side > 0 && t < UnderWay)
            {
                float x = -Offset+boat.Offing-LockX-ShipLayout.HalfDeck-.03f;
                float bearing = Rules.Ease((t-Clear+14)/14);
                float shove = -Acos(Rules.Clamp(x/(Outboard*.99935f),0,.904f));
                float over = Rules.Ease((t-185)/34);
                float turn = trail+(shove-trail)*bearing;
                yaw = turn + (.992f*reach-.384f-turn)*over;
                outboard = Rules.Clamp((yaw-trail)/1.204f,0,1);
            }
            return new Scull(side,yaw,dip,1-square,drive,reach,outboard);
        }
    }
}

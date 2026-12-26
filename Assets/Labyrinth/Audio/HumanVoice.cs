using static Labyrinth.Contracts.Rules;
using static System.MathF;

namespace Labyrinth.Audio
{
    // One confirmed call. The person keeps the same voice in the doorway
    // and on the road. The oscillator and the jaw share the timing in seconds.
    public readonly struct HumanCall
    {
        internal enum Delivery : byte { Greeting, Answer, Rousing, Warning }
        internal enum Vowel : byte { Closed, Round, Open, Front }

        public readonly byte Speaker;
        public readonly float Seconds;
        internal readonly Delivery How;
        readonly Vowel vowel;
        readonly float first;

        internal Vowel Sound(bool next)
        {
            if (next || first == Seconds) return vowel;
            if (How == Delivery.Warning) return Vowel.Open;
            return vowel == Vowel.Round ? Vowel.Front : Vowel.Round;
        }

        // A standing neighbour speaks in a softer register than a warning.
        // The quiet answer has its own contour. This identity belongs to
        // the voice mixer only. Source zero is the first resident, while
        // voice zero denotes a sound with no individual articulation.
        public static HumanCall Neighbour(int id, float breath, ulong visit) =>
            new HumanCall(id + 1, visit, float.MaxValue, default,
                breath > .57f ? Delivery.Warning : breath < .31f ? Delivery.Answer : Delivery.Greeting);

        // RunHut sends .34 on waking. RunHands and companions speak at
        // .45–.55, warnings, danger and betrayal carry .60–.70.
        public HumanCall(int source, float breath, ulong visit, float since = float.MaxValue, HumanCall previous = default)
            : this(source, visit, since, previous, breath < .4f ? Delivery.Rousing : breath > .57f ? Delivery.Warning :
                since < 2 ? Delivery.Answer : Delivery.Greeting) { }

        HumanCall(int source, ulong visit, float since, HumanCall previous, Delivery how)
        {
            Speaker = checked((byte)source);
            How = how;
            // Avoid the same response shape twice in succession.
            vowel = (Vowel)(Stream(visit, 53) & 3);
            if (How == Delivery.Answer && previous.vowel == vowel) vowel = (Vowel)(((int)vowel + 1) % 4);
            if (How == Delivery.Rousing) vowel = Vowel.Closed;
            if (How == Delivery.Warning) vowel = Vowel.Front;
            if (How == Delivery.Greeting && vowel == Vowel.Closed) vowel = Vowel.Open;
            float draw = Unit(visit, 51);
            // An answer within 180 ms of the last vowel uses the remaining
            // breath. A listener who waits gives the speaker time to inhale.
            bool shortBreath = since < previous.Seconds + .18f;
            Seconds = How switch
            {
                Delivery.Rousing => .79f + .12f*draw,
                Delivery.Warning => .5f + .13f*draw,
                Delivery.Answer => (.165f + .12f*draw) * (shortBreath ? 1 : 2),
                _ => .57f + .19f*draw
            };
            bool single = How == Delivery.Rousing || How == Delivery.Answer && (shortBreath || vowel != Vowel.Open);
            first = single ? Seconds : Seconds * ((How == Delivery.Warning ? .23f : .34f) + .14f*Unit(visit, 52));
        }

        public float Mouth(float seconds)
        {
            float strength = Shape(seconds, out bool next, out _);
            return Sound(next) == Vowel.Closed ? strength*.41f : strength;
        }

        internal float Shape(float seconds, out bool next, out float u)
        {
            next = seconds >= first;
            if (seconds <= 0 || seconds >= Seconds) { u = 0; return 0; }
            u = next ? (seconds - first) / (Seconds - first) : seconds / first;
            float stress = How == Delivery.Rousing ? .69f : next ? 1 : How == Delivery.Answer ? .84f : .76f;
            float opening = How == Delivery.Rousing ? 3.2f : How == Delivery.Warning ? 9.7f : 6.5f;
            return stress*Ease(opening*u)*Ease((1-u)*2.25f);
        }
    }

    // Source-filter model, after UNSW's Speech and helium speech
    // https://phys.unsw.edu.au/jw/speechmodel.html
    // A short glottal pulse excites three bands. The jaw opens the first
    // band and the tongue moves the second independently of voice pitch.
    internal struct HumanVoice
    {
        struct Band
        {
            readonly float radius, gain;
            float x, y, real, imaginary;
            public Band(float tick, float width, float level)
            {
                this = default;
                radius = Exp(-PI*width*tick);
                gain = 2*(1-radius)*level;
            }
            public void Tune(float angle)
            {
                x = radius*Cos(angle);
                y = radius*Sin(angle);
            }
            public float Ring(float source)
            {
                float next = x*real - y*imaginary + gain*source;
                imaginary = y*real + x*imaginary;
                real = next;
                return real;
            }
        }

        readonly HumanCall call;
        readonly float tick, pitch, scale, air, colour, stress;
        Band jaw, tongue, roof;
        float phase, flow, noise, drift;
        Noise wind;
        public readonly int Frames;

        public HumanVoice(int rate, in SoundContact hit, ulong identity)
        {
            this = default;
            tick = 1f / rate;
            call = hit.Speech;
            Frames = (int)(rate*call.Seconds);
            pitch = CallShape.Pitch(hit.Tone, Unit(identity, 0x93));
            scale = 2*PI*tick*(.91f + .09f*hit.Tone/128);
            air = 1-Exp(-2*PI*tick*2700);
            colour = Unit(identity, 12);
            stress = hit.Energy;
            wind = new Noise(Stream(identity, 0x8a));
            jaw = new Band(tick, 109, .89f);
            tongue = new Band(tick, 143, .65f);
            roof = new Band(tick, 236, .4f);
            roof.Tune(scale*(2590+325*Unit(hit.Tone,13)));
        }

        public float Next(int age, int remaining)
        {
            float opening = call.Shape(age*tick, out bool next, out float u);
            bool loud = call.How == HumanCall.Delivery.Warning;
            bool tired = call.How == HumanCall.Delivery.Rousing;
            bool shortReply = call.How == HumanCall.Delivery.Answer;
            var sound = call.Sound(next);
            float arch = 4*u*(1-u);
            float lift = loud ? 1.16f : tired ? .72f : shortReply ? .91f : .96f;
            float bend = loud ? .18f*arch-.29f*u : tired ? .16f*arch+.22f*u :
                sound == HumanCall.Vowel.Closed ? .19f*(u-.5f) + .09f*arch :
                sound == HumanCall.Vowel.Round ? .19f*u + .13f*arch-.12f :
                sound == HumanCall.Vowel.Open ? .16f-.31f*u+.08f*arch : .10f*arch + (.44f*colour-.23f)*u;
            // A little air before the vowel, then the fall of pressure.
            noise += air*(wind.Next()-noise);
            drift += 78*tick*(noise-drift);
            float voice = Ease((u-.026f)*(loud ? 15 : tired ? 4 : 9));
            float end = Ease(4*u-3);
            phase += tick*pitch*(lift+bend+.69f*drift+.16f*(u-.44f)-.07f*end);
            if (phase >= 1) --phase;
            float pulse = phase < .41f ? .5f-.5f*Cos(PI*phase/.41f) :
                          phase < .62f ? .5f+.5f*Cos(PI*(phase-.41f)/.21f) : 0;
            float folded = (pulse-flow)*(.125f/(pitch*tick));
            flow = pulse;
            // The first two resonances move with articulation. Retune every
            // 16 samples, at most 1 ms apart at the lowest supported rate.
            if ((age & 15) == 0)
            {
                float rounding = Ease(u*1.5f);
                var (f1, f2) = sound switch
                {
                    HumanCall.Vowel.Closed => (212f+93*arch, 1160f-290*rounding),
                    HumanCall.Vowel.Round => (385f+127*arch, 1090f-371*rounding),
                    HumanCall.Vowel.Open => (525f+228*arch, 1110f+229*rounding),
                    _ => (598f-288*rounding, 1560f+714*rounding)
                };
                jaw.Tune(scale*f1);
                tongue.Tune(scale*f2);
            }
            float breath = (tired ? .67f : sound == HumanCall.Vowel.Closed ? .24f : .36f) + 1.15f*(1-voice) + .61f*end;
            float source = (folded*voice + breath*noise)*opening;
            float high = tongue.Ring(source)+roof.Ring(source);
            float throat = source*.12f + jaw.Ring(source) + high*(sound == HumanCall.Vowel.Closed ? .24f : .92f);
            return stress*throat*.51f*Min(1, remaining*100*tick);
        }
    }
}

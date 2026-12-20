using Labyrinth.Contracts;
using static System.MathF;
using static Labyrinth.Contracts.Rules;

namespace Labyrinth.Audio
{
    // Time at the mouth, in seconds since the confirmed voice. Spatial
    // filtering and the speed of sound apply only after this articulation.
    public readonly struct GuardianCall
    {
        public readonly GuardianMood Mood;
        public readonly float Seconds;
        readonly float draw, first, second;

        public GuardianCall(GuardianKind kind, float pressure)
        {
            Mood = Guardians.MoodOf(pressure);
            bool vey = kind == GuardianKind.Vey;
            // A call and its answer can be confirmed in the same tick.
            // Draw breath as the sailor starts. Leave the first syllable
            // clear for the caller. A trade needs no such preparation.
            draw = Mood == GuardianMood.Answer ? (vey ? .57f : .65f) : 0;
            first = draw + (vey ? .26f : .57f);
            second = first + (vey ? .62f : .28f);
            Seconds = Mood == GuardianMood.Rest ? .60f :
                      Mood == GuardianMood.Answer ? second : second + (vey ? .35f : .56f);
        }

        public float Mouth(float seconds) => Shape(seconds, out _, out _);

        public float Intake(float seconds) => seconds <= 0 || seconds >= draw ? 0 :
            Ease(1.8f * seconds / draw) * Ease(4 * (draw - seconds) / draw);

        internal float Shape(float t, out int syllable, out float u)
        {
            if (t <= draw || t >= Seconds) { syllable = 0; u = 0; return 0; }
            syllable = Mood == GuardianMood.Rest || t < first ? 0 : t < second ? 1 : 2;
            float start = syllable == 0 ? draw : syllable == 1 ? first : second;
            float end = Mood == GuardianMood.Rest ? Seconds : syllable == 0 ? first : syllable == 1 ? second : Seconds;
            u = (t - start) / (end - start);
            float stress = Mood == GuardianMood.Rest ? .55f : syllable == 1 ? 1 : syllable == 2 ? .78f : .84f;
            return stress * Ease(u * 5.8f) * Ease((1 - u) * 1.70f);
        }
    }

    // A breath through a constriction, followed by a bank of damped air
    // and shell modes. The pitch can bend independently of the cavity.
    internal struct GuardianVoice
    {
        struct Resonance
        {
            readonly float x, y, drive;
            float real, imaginary;

            public Resonance(int rate, float hz, float decay, float gain)
            {
                float rotation = 2 * PI * hz / rate;
                float radius = Exp(-1 / (decay * rate));
                x = radius * Cos(rotation);
                y = radius * Sin(rotation);
                drive = 2 * (1 - radius) * gain;
                real = imaginary = 0;
            }

            // An impulse changes velocity without discontinuously resetting
            // a vibrating wall. The previous syllable can keep ringing.
            public void Strike(float speed) => imaginary -= speed;

            public float Filter(float input)
            {
                float next = x * real - y * imaginary + drive * input;
                imaginary = y * real + x * imaginary;
                real = next;
                return real;
            }
        }

        readonly GuardianCall call;
        readonly bool vey;
        readonly float tick, step, pitch, level, air, flutter;
        float phase, second, wind, tremor;
        Resonance edge, root;
        int next;
        Noise noise;
        Resonance throat, lip, rim;
        public readonly int Frames;

        public GuardianVoice(int rate, in SoundContact hit, ulong identity)
        {
            vey = hit.Guardian == GuardianKind.Vey;
            call = new GuardianCall(hit.Guardian, hit.Energy);
            Frames = (int)((call.Seconds + (vey ? .51f : .21f)) * rate);
            tick = 1f / rate;
            step = 2 * PI * tick;
            air = 1 - Exp(-step * (vey ? 1750 : 1120));
            flutter = 1 - Exp(-step * 16);
            phase = second = wind = tremor = 0;
            next = 0;
            ulong key = Stream(identity, (ulong)hit.Guardian);
            noise = new Noise(Stream(key, 1));
            pitch = (vey ? 342 : 101) * (.978f + .044f * Unit(key, 2));
            level = hit.Energy * (vey ? .141f : .128f);
            edge = vey ? new Resonance(rate, 1763, .142f, .19f) : new Resonance(rate, 849, .019f, .41f);
            root = vey ? new Resonance(rate, 1031, .226f, .27f) : new Resonance(rate, 263, .052f, .28f);
            throat = vey ? new Resonance(rate, 654, .005f, .58f) : new Resonance(rate, 309, .004f, .82f);
            lip = vey ? new Resonance(rate, 1101, .012f, .91f) : new Resonance(rate, 651, .003f, .84f);
            rim = vey ? new Resonance(rate, 1339, .052f, 1.27f) : new Resonance(rate, 1450, .004f, 1.22f);
        }

        public bool Articulating(int age) => age * tick < call.Seconds;

        public float Next(int age, int frames)
        {
            float t = age * tick;
            float open = call.Shape(t, out int syllable, out float u);
            float source = 0;
            float intake = call.Intake(t);
            if (intake > 0)
            {
                float n = noise.Next();
                wind += air * (n - wind);
                source = intake * (.45f * wind + .115f * (n - wind));
            }
            else if (open > 0)
            {
                // Short, unpitched breath at the onset. Excite two modes
                // as pressure unseats the lip, then let the material ring.
                if (syllable == next && u >= .063f)
                {
                    ++next;
                    float force = call.Mood == GuardianMood.Rest ? .13f : syllable == 0 ? .85f : 1;
                    edge.Strike((vey ? .37f : .53f) * force);
                    root.Strike((vey ? .32f : .66f) * force);
                }
                float n = noise.Next();
                wind += air * (n - wind);
                tremor += flutter * (n - tremor);
                float contour = vey ? (syllable == 0 ? 1.08f : syllable == 1 ? .96f : .79f)
                                      + .31f * Ease(3 * u) - .38f * Ease((u - .36f) * 1.6f)
                                      + .027f * Sin(t * 41) * Ease(4 * u)
                                    : (syllable == 0 ? .89f : syllable == 1 ? 1.17f : 1.04f)
                                      + .25f * Ease(5 * u) - .29f * Ease((u - .23f) * 1.5f)
                                      + .047f * Sin(t * 29) * Ease(4 * u);
                phase += step * pitch * (contour + .49f * tremor);
                if (phase > 2 * PI)
                {
                    phase -= 2 * PI;
                    if (!vey) edge.Strike(open * (.038f + .092f * wind));
                }
                // The two sides of a valve speak a little apart. Orro's
                // loose reed couples to a lower, slower throat vibration.
                float ratio = vey ? 1.566f - .124f * Ease(u * 2.3f) : .501f;
                second += step * pitch * ratio * (contour - .31f * tremor);
                if (second > 2 * PI) second -= 2 * PI;
                float s = Sin(phase), c = Cos(phase);
                float h2 = 2 * s * c, h3 = 2 * h2 * c - s;
                float h4 = 2 * h3 * c - h2, h5 = 2 * h4 * c - h3;
                // The reed favours odd partials. The shell has a stronger
                // second and a short, bright edge as each valve parts.
                float tone;
                if (vey)
                {
                    float split = Sin(second) * (.53f + .09f * Sin(59 * t)) * Ease(6 * u);
                    tone = .49f * s + .24f * h2 + .17f * h3 + .044f * h4 + .063f * h5 + split;
                }
                else
                {
                    float even = 4 * c * c - 2;
                    float h7 = even * h5 - h3, h9 = even * h7 - h5;
                    float reed = .40f * s + .07f * h2 + .42f * h3 + .28f * h5 + .25f * h7 + .19f * h9;
                    float buzz = .74f + .26f * Sin(136 * t + 1.2f * c) + .37f * wind;
                    tone = reed * buzz + .24f * Sin(second) + .22f * s * Sin(second);
                }
                float voice = call.Mood == GuardianMood.Rest ? .21f : Ease(u * 4.8f);
                float breath = (.96f - .56f * voice) * wind + (.27f - .22f * voice) * (n - wind);
                source = open * (voice * tone + breath);
            }
            float body = .75f * source + throat.Filter(source) + lip.Filter(source) + rim.Filter(source);
            return level * (body + edge.Filter(source) + root.Filter(source)) *
                   Min(1, (frames - age) * tick * 100);
        }
    }
}

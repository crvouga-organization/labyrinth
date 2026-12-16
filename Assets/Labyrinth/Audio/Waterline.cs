using System;
using Labyrinth.Contracts;
using static Labyrinth.Contracts.Rules;

namespace Labyrinth.Audio
{
    // Original 6/8 harbour air. Three voices leave breaths for local activity.
    // Pitches are MIDI numbers, zero is a rest. The return changes the upper
    // line and bass inversion. The works use a separate, unresolved interval.
    internal sealed class Waterline
    {
        static readonly int[] Bass = { 50, 47, 43, 45, 50, 54, 43, 45, 47, 43, 45, 50 };
        static readonly int[] Fifth = { 57, 54, 50, 52, 57, 61, 50, 52, 54, 50, 52, 57 };
        static readonly int[] Reed =
        {
            66, 0, 69, 71, 0, 0,  69, 0, 66, 62, 0, 0,
            0, 0, 64, 67, 0, 66,  64, 0, 0, 0, 0, 0,
            62, 0, 66, 69, 0, 71,  73, 0, 0, 69, 0, 0,
            67, 0, 0, 64, 0, 62,  0, 0, 0, 0, 0, 0,
            71, 0, 69, 66, 0, 0,  67, 0, 62, 64, 0, 0,
            0, 0, 61, 64, 0, 66,  62, 0, 0, 0, 0, 0
        };
        static readonly int[] Answer =
        {
            74, 73, 69, 0, 71, 66, 0, 64, 69, 67, 73, 74
        };

        enum Voice { Lute, Reed, Bow }
        struct Note
        {
            Mode one, two, three, pulse;
            float attack, tail, left, right;
            int age, frames;
            public bool Playing => age < frames;
            public void Start(int rate, int key, Voice voice, float volume, float pan, float seconds)
            {
                float pitch = 440 * MathF.Pow(2, (key - 69) / 12f);
                bool pluck = voice == Voice.Lute, hollow = voice == Voice.Bow;
                float decay = (pluck ? 0.27f : 1.01f) * seconds;
                one = new Mode(rate, pitch, decay, 1);
                two = new Mode(rate, pitch * (hollow ? 1.006f : 2.002f), decay * 0.84f,
                               hollow ? 0.61f : pluck ? 0.44f : 0.22f);
                three = new Mode(rate, pitch * (pluck ? 3.017f : 3.002f), decay * 0.49f, pluck ? 0.21f : 0.098f);
                pulse = new Mode(rate, hollow ? 2.1f : 4.83f, seconds * 3, pluck ? 0.01f : 0.075f);
                left = volume * MathF.Sqrt(0.5f - pan * 0.5f);
                right = volume * MathF.Sqrt(0.5f + pan * 0.5f);
                attack = 1 / ((pluck ? 0.004f : hollow ? 0.62f : 0.073f) * rate);
                tail = 1 / ((pluck ? 0.11f : hollow ? 0.83f : 0.19f) * rate);
                frames = (int)(seconds * rate); age = 0;
            }

            public void Mix(float gain, ref float l, ref float r)
            {
                float envelope = Ease(age * attack) * Ease((frames - age) * tail);
                float wave = (one.Next() + two.Next() + three.Next()) * (1 + pulse.Next());
                l += wave * envelope * gain * left;
                r += wave * envelope * gain * right;
                ++age;
            }
        }

        readonly int rate;
        readonly double pulse;
        readonly ulong seed;
        readonly Note[] harbour = new Note[12];
        readonly Note[] hollow = new Note[4];
        readonly float smooth, recovery;
        float warmth, unease, duck;
        int index, cutIndex;
        long beats, frame;
        double next;

        // Materialise the four score arrays when the game constructs the mix,
        // before the DSP thread first reads them in Beat.
        static Waterline() { }

        public Waterline(int rate, ulong seed)
        {
            this.rate = rate; this.seed = seed;
            pulse = rate * 60.0 / (3 * (69 + 7 * Unit(seed, 0xba)));
            smooth = 1 - MathF.Exp(-2.6f / rate);
            recovery = MathF.Exp(-3.8f / rate);
        }

        public void Duck(float depth) => duck = MathF.Max(duck, Clamp(depth, 0, 0.78f));

        void Sound(int key, Voice voice, float level, float pan, float duration)
        {
            if (voice == Voice.Bow)
            {
                hollow[cutIndex].Start(rate, key, voice, level, pan, duration);
                cutIndex = (cutIndex + 1) % hollow.Length;
            }
            else
            {
                harbour[index].Start(rate, key, voice, level, pan, duration);
                index = (index + 1) % harbour.Length;
            }
        }

        void Beat(in AcousticScene scene)
        {
            int bar = (int)(beats / 6 % Bass.Length), step = (int)(beats % 6);
            int phrase = (int)(beats / Reed.Length % 4);
            float length = (float)(pulse / rate);
            // Use whole bars of rest. Keep phrase variation on its own stream.
            float touch = 0.88f + 0.16f * Unit(seed, (ulong)beats + 0x3480);
            if (scene.Harbor > 0.003f && !(phrase == 3 && bar >= 6))
            {
                if (step == 0)
                    Sound(Bass[bar] - (scene.Returning ? 0 : 12), Voice.Lute, 0.050f * touch, -0.22f, 1.43f);
                if (step == 2 || step == 4 && (bar & 1) == 0)
                    Sound(Fifth[bar] + (step == 4 ? 12 : 0), Voice.Lute, 0.029f * touch, 0.34f, 0.91f);
                if (scene.Returning && step == 3 && Answer[bar] != 0)
                    Sound(Answer[bar], Voice.Lute, 0.038f, 0.19f, 1.27f);
                int key = Reed[bar * 6 + step];
                if (key != 0 && phrase != 2)
                {
                    int hold = 1;
                    while (hold < 4 && Reed[(bar * 6 + step + hold) % Reed.Length] == 0) ++hold;
                    Sound(key, Voice.Reed, 0.049f * touch, -0.08f, length * hold + 0.064f);
                }
            }
            if (scene.Works > 0.003f && step == 0 && (bar % 4) < 2)
            {
                Sound(bar % 4 == 0 ? 38 : 45, Voice.Bow, 0.027f, -0.41f, 3.86f);
                if (bar % 4 == 1)
                    Sound(phrase % 2 == 0 ? 51 : 56, Voice.Bow, 0.016f, 0.49f, 3.2f);
            }
            ++beats;
            next += pulse;
        }

        public void Add(in AcousticScene scene, ref float l, ref float r)
        {
            if (frame++ >= next) Beat(scene);
            warmth += (scene.Harbor * (1 - scene.Works) - warmth) * smooth;
            unease += (scene.Works - unease) * smooth;
            duck *= recovery;
            for (int i = 0; i < harbour.Length; ++i)
                if (harbour[i].Playing) harbour[i].Mix(warmth * (1 - duck), ref l, ref r);
            for (int i = 0; i < hollow.Length; ++i)
                if (hollow[i].Playing) hollow[i].Mix(unease * (1 - duck), ref l, ref r);
        }
    }
}

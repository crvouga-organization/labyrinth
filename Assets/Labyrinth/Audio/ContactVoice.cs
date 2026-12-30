using System;
using System.Runtime.CompilerServices;
using Labyrinth.Contracts;
using static Labyrinth.Contracts.Rules;

namespace Labyrinth.Audio
{
    // A freely decaying sinusoid. Decay is the time to 1/e amplitude, in seconds.
    // No per-sample exponentials or phase drift from a growing float time.
    internal struct Mode
    {
        float cosine, sine, real, imaginary;
        int wait;

        public Mode(int rate, float hz, float decay, float amplitude, float delay = 0)
        {
            float step = 2 * MathF.PI * hz / rate;
            float radius = MathF.Exp(-1 / (decay * rate));
            cosine = radius * MathF.Cos(step); sine = radius * MathF.Sin(step);
            real = amplitude; imaginary = 0;
            wait = (int)(rate * delay);
        }

        public float Next()
        {
            if (wait > 0) { --wait; return 0; }
            float x = real * cosine - imaginary * sine;
            imaginary = real * sine + imaginary * cosine;
            real = x;
            return imaginary;
        }
    }

    internal struct Noise
    {
        uint state;
        public Noise(ulong stream) { state = (uint)(stream ^ (stream >> 32)) | 1u; }
        public float Next()
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return (state >> 8) * (1f / 8388608f) - 1;
        }
    }

    // The figure's lips and the oscillator use the same two syllables. Only
    // the source envelope is shared. Distance and screening affect sound alone.
    public static class CallShape
    {
        // A known voice has a stable register. The onset varies it
        // by at most two per cent. Zero keeps the unassigned call.
        public static byte Tone(float voice) => (byte)Clamp(MathF.Round(128 * voice), 1, 255);
        internal static float Pitch(byte tone, float accent) =>
            tone == 0 ? 168 + 81 * accent : 206 * (tone / 128f) * (.98f + .04f * accent);

        public const float Seconds = 0.88f;
        internal const float First = 0.42f;
        internal static float Syllable(float t) => t < First ? t / First : (t - First) / 0.58f;
        internal static float Envelope(float u) => Ease(u * 8) * Ease((1 - u) * 2.1f);
        public static float At(float seconds) =>
            seconds <= 0 || seconds >= Seconds ? 0 : Envelope(Syllable(seconds / Seconds));
    }

    internal sealed class ContactVoice
    {
        readonly int rate;
        readonly ContactTimbres timbres;
        readonly float glide, maxDelay, wetPass;
        readonly float[] history;
        ContactTimbres.Strike strike;
        double stride;
        float damping, low;
        Mode a, b, c, d, e;
        Noise noise;
        SoundContact contact;
        GuardianVoice guardian;
        HumanVoice human;
        int age, frames, cursor;
        float rattle, grit, dry, friction, envelope, pressure, pitch;
        float filtered, left, right, targetL, targetR, shade, targetShade, delay, targetDelay;
        float sparkle, amount, tail, attack;
        public bool Playing => age < frames;
        public int Remaining => Math.Max(1, frames - age);
        float prominence;
        public float Importance => prominence * (frames - age) / frames;

        public ContactVoice(int rate, ContactTimbres timbres = null)
        {
            this.rate = rate;
            this.timbres = timbres;
            glide = 1 - MathF.Exp(-95f / rate);
            maxDelay = rate * 0.00061f;
            wetPass = 1 - MathF.Exp(-2 * MathF.PI * 220 / rate);
            history = new float[(int)MathF.Ceiling(maxDelay) + 2];
        }

        public void Begin(in SoundContact hit, ulong seed, in AcousticScene scene)
        {
            contact = hit;
            age = cursor = 0;
            filtered = dry = pressure = rattle = sparkle = 0;
            Array.Clear(history, 0, history.Length);
            ulong identity = Identity(seed, hit.Kind, hit.Id);
            strike = timbres?.Select(hit);
            if (strike != null) BeginStrike(hit, seed, identity);
            else BeginSynthesis(hit, seed, identity);
            Aim(scene);
            left = targetL; right = targetR; delay = targetDelay; shade = targetShade;
        }

        static ulong Identity(ulong seed, Cue kind, ulong id) => Stream(seed, id ^ ((ulong)kind << 50));
        static float Tuning(ulong identity) => 0.964f + 0.072f * Unit(identity, 0x8b);
        static float Bronze(ulong seed) => 306.2f * (0.991f + 0.018f * Unit(seed, 0x9b));

        void BeginStrike(in SoundContact hit, ulong seed, ulong identity)
        {
            // The workshop records seed 0, indexing only foot strikes by surface.
            // Retune relative to that take. Keep the pitched reward chords fixed.
            ulong key = ((ulong)hit.Kind << 8) | (hit.Kind == Cue.Foot ? (byte)hit.Surface : 0UL);
            float speed = hit.Kind switch
            {
                Cue.Foot or Cue.Wheel or Cue.Mechanism => Tuning(identity) / Tuning(Identity(0, hit.Kind, key)),
                Cue.Bell => Bronze(seed) / Bronze(0),
                _ => 1
            };
            stride = ContactTimbres.Rate * (double)speed / rate;
            frames = Math.Max(1, (int)Math.Round(strike.Length / stride));
            amount = hit.Energy;
            // A film of water softens the high modes more on timber and stone.
            // Preserve the heel and the recorded onset, independent of air loss.
            low = 0;
            damping = hit.Kind == Cue.Foot ? hit.Moisture *
                (hit.Surface == Footing.Timber || hit.Surface == Footing.Stone ? 0.56f : 0.28f) : 0;
        }

        void BeginSynthesis(in SoundContact hit, ulong seed, ulong identity)
        {
            if (hit.Guardian != GuardianKind.None)
            {
                guardian = new GuardianVoice(rate, hit, identity);
                frames = guardian.Frames;
                return;
            }
            if (hit.Speech.Speaker != 0)
            {
                human = new HumanVoice(rate, hit, identity);
                frames = human.Frames;
                return;
            }
            noise = new Noise(Stream(identity, 0x8a));
            float tuning = Tuning(identity);
            float damp = hit.Moisture, seconds, scrape;
            pitch = tuning;
            grit = 0;
            friction = 0.32f;
            attack = 1 / (0.0018f * rate);
            amount = 0.32f * hit.Energy;
            a = b = c = d = e = default;
            // Modes here are original, deliberately inharmonic tunings. Hard
            // impacts start together, a shoe rolls heel-to-toe, wet grit trails.
            switch (hit.Kind)
            {
                case Cue.Foot:
                    bool water = hit.Surface == Footing.Water;
                    float wood = hit.Surface == Footing.Timber ? 1 : 0;
                    float rock = hit.Surface == Footing.Stone ? 1 : 0;
                    float leaf = hit.Surface == Footing.Grass ? 1 : 0;
                    float hard = (wood + rock) * (1 - 0.56f * damp);
                    float heel = (water ? 72 : 91 + 37 * wood + 72 * rock) * tuning;
                    a = new Mode(rate, heel, 0.031f, 0.46f);
                    b = new Mode(rate, (186 + 269 * wood + 724 * rock) * tuning, 0.047f, 0.077f + 0.17f * hard);
                    c = new Mode(rate, (270 + 586 * wood + 1360 * rock) * tuning, 0.022f, 0.13f * hard);
                    d = new Mode(rate, heel * 0.83f, 0.036f, 0.18f, 0.062f);
                    e = new Mode(rate, 555 * tuning, 0.029f, water ? 0.15f : 0.06f * damp, 0.046f);
                    // Inspection keeps every baked strike longer than a quarter second.
                    // A quieter scrape still dies inside that recording.
                    seconds = 0.26f; scrape = 0.028f + 0.02f * (leaf + damp);
                    grit = 0.14f + 0.12f * leaf + 0.05f * rock;
                    friction = 0.27f + 0.43f * hard;
                    sparkle = water ? 0.42f : 0.24f * damp;
                    break;
                case Cue.Rooting:
                    // A push through soil, then the loose tips of stems
                    // brushing back past the snout. No heel strike.
                    float litter = hit.Surface == Footing.Grass ? 1 - .69f * damp : 0;
                    seconds = .44f;
                    scrape = .119f + .064f * litter;
                    grit = .62f + .17f * litter;
                    friction = .197f + .119f * litter - .071f * damp;
                    sparkle = .117f + .322f * litter;
                    attack = 1 / (.043f * rate);
                    break;
                case Cue.Wing:
                    // The tone byte carries body length in centimetres.
                    // Longer primaries make a broader, lower air stroke.
                    float span = MathF.Min(1, hit.Tone * .0125f);
                    seconds = .066f + .11f * span;
                    scrape = seconds * .265f;
                    grit = 1.08f;
                    friction = .39f - .293f * span;
                    attack = 1 / (.21f * seconds * rate);
                    break;
                case Cue.Blade:
                    // A narrow band of displaced air and a weaker band
                    // off the edge. Tone carries the speed in tenths of
                    // a metre per second. Centre both on the low passage.
                    seconds = 2 * Hazard.BladeLead * Rules.Seconds;
                    pitch = (110 + 8 * hit.Tone) * (2 * MathF.PI / rate);
                    amount = .82f * hit.Energy;
                    low = 0;
                    scrape = seconds;
                    break;
                case Cue.Thrust:
                    a = new Mode(rate, 83 * tuning, 0.064f, 0.49f);
                    b = new Mode(rate, 128 * tuning, 0.018f, 0.37f);
                    c = new Mode(rate, 455 * tuning, 0.021f, 0.19f);
                    d = new Mode(rate, 856 * tuning, 0.011f, 0.09f);
                    seconds = 0.14f; scrape = 0.027f; grit = 0.37f; friction = 0.48f;
                    break;
                case Cue.Wheel:
                    a = new Mode(rate, 58 * tuning, 0.145f, 0.33f);
                    b = new Mode(rate, 136 * tuning, 0.105f, 0.14f);
                    c = new Mode(rate, 351 * tuning, 0.12f, 0.061f);
                    d = new Mode(rate, 435 * tuning, 0.053f, 0.094f, 0.082f);
                    seconds = 0.94f; scrape = 0.11f; grit = 0.38f; sparkle = 0.25f;
                    friction = 0.18f;
                    break;
                case Cue.Bell:
                    float bronze = Bronze(seed);
                    a = new Mode(rate, bronze * 0.51f, 1.12f, 0.17f);
                    b = new Mode(rate, bronze, 0.93f, 0.33f);
                    c = new Mode(rate, bronze + 1.53f, 0.86f, 0.14f);
                    d = new Mode(rate, bronze * 2.407f, 0.61f, 0.18f);
                    e = new Mode(rate, bronze * 3.812f, 0.31f, 0.1f);
                    seconds = 5.7f; scrape = 0.013f; grit = 0.22f;
                    break;
                case Cue.Call:
                case Cue.Bird:
                    pitch = hit.Kind == Cue.Bird ? 1710 * tuning : CallShape.Pitch(hit.Tone, Unit(identity, 0x93));
                    seconds = hit.Kind == Cue.Bird ? 0.51f : CallShape.Seconds;
                    scrape = 0.17f; grit = 0.07f; friction = 0.52f;
                    attack = 1 / (0.018f * rate);
                    break;
                case Cue.Mechanism:
                    a = new Mode(rate, 42 * tuning, 0.128f, 0.48f);
                    b = new Mode(rate, 69 * tuning, 0.112f, 0.27f);
                    c = new Mode(rate, 153 * tuning, 0.09f, 0.12f);
                    d = new Mode(rate, 383 * tuning, 0.038f, 0.054f, 0.058f);
                    seconds = 0.72f; scrape = 0.126f; grit = 0.41f; friction = 0.077f;
                    attack = 1 / (0.013f * rate);
                    break;
                case Cue.Latch:
                    a = new Mode(rate, 109, 0.061f, 0.55f);
                    b = new Mode(rate, 387, 0.12f, 0.21f);
                    c = new Mode(rate, 899, 0.064f, 0.18f);
                    d = new Mode(rate, 1323, 0.052f, 0.16f, 0.028f);
                    seconds = 0.8f; scrape = 0.022f; grit = 0.37f;
                    break;
                case Cue.Lift:
                    a = new Mode(rate, 83, 0.157f, 0.38f);
                    b = new Mode(rate, 191, 0.093f, 0.15f);
                    c = new Mode(rate, 431, 0.141f, 0.17f, 0.105f);
                    d = new Mode(rate, 853, 0.131f, 0.084f, 0.107f);
                    seconds = 1.03f; scrape = 0.092f; grit = 0.34f; friction = 0.16f;
                    break;
                case Cue.Discovery:
                    a = new Mode(rate, 329.63f, 0.58f, 0.21f);
                    b = new Mode(rate, 493.88f, 0.69f, 0.24f, 0.092f);
                    c = new Mode(rate, 699.3f, 0.82f, 0.153f, 0.215f);
                    d = new Mode(rate, 1320, 0.46f, 0.058f, 0.226f);
                    seconds = 4.6f; scrape = 0.051f; grit = 0.077f;
                    break;
                case Cue.Hit: // A dull blow, with bone or stone behind it.
                    a = new Mode(rate, 74 * tuning, 0.075f, 0.62f);
                    b = new Mode(rate, 141 * tuning, 0.034f, 0.4f);
                    c = new Mode(rate, (hit.Tone > 0 ? 1210 : 330) * tuning, 0.03f, hit.Tone > 0 ? 0.24f : 0.13f);
                    seconds = 0.3f; scrape = 0.034f; grit = 0.6f; friction = hit.Tone > 0 ? 0.7f : 0.3f;
                    break;
                case Cue.Growl:
                    if (hit.Tone is SoundContact.Scratching or SoundContact.Chattering)
                    {
                        // Claws on stone at notice, a short tooth rattle as
                        // it gathers itself for the lunge. Each ends within
                        // its own part of the warning.
                        bool coiled = hit.Tone == SoundContact.Chattering;
                        seconds = coiled ? .262f : .237f;
                        pitch = (coiled ? 1620 : 925) * tuning;
                        scrape = seconds; grit = 0; friction = .25f;
                        attack = 1 / (.003f * rate);
                        amount = .39f * hit.Energy;
                        break;
                    }
                    // Zero is a small chest, three the Warden.
                    pitch = (hit.Tone switch { 0 => 310f, 1 => 118f, 2 => 71f, _ => 39f }) * tuning;
                    seconds = hit.Tone switch { 0 => 0.24f, 1 => 0.62f, 2 => 0.95f, _ => 1.7f };
                    scrape = seconds; grit = 0; friction = 0.13f;
                    attack = 1 / (0.03f * rate);
                    amount = 0.4f * hit.Energy;
                    break;
                case Cue.Chime:
                    float bell = hit.Tone switch { 0 => 392f, 1 => 523.25f, 2 => 659.26f, 3 => 880f, _ => 587.33f };
                    a = new Mode(rate, bell * 0.5f, 0.9f, 0.1f);
                    b = new Mode(rate, bell, 0.8f, 0.36f);
                    c = new Mode(rate, bell * 2.41f, 0.42f, 0.17f);
                    d = new Mode(rate, bell * 3.79f, 0.2f, 0.09f);
                    seconds = 2.6f; scrape = 0.008f; grit = 0.2f;
                    break;
                case Cue.Burst:
                    a = new Mode(rate, 47 * tuning, 0.16f, 0.75f);
                    b = new Mode(rate, 96 * tuning, 0.09f, 0.4f);
                    seconds = 1.2f; scrape = 0.24f; grit = 0.95f; friction = 0.22f; sparkle = 0.5f;
                    break;
                case Cue.Break:
                    a = new Mode(rate, 611 * tuning, 0.06f, 0.3f);
                    b = new Mode(rate, 1490 * tuning, 0.11f, 0.22f);
                    c = new Mode(rate, 2310 * tuning, 0.07f, 0.13f, 0.05f);
                    seconds = 0.6f; scrape = 0.05f; grit = 0.6f; friction = 0.7f;
                    break;
                case Cue.Wake: // The whole place takes a breath.
                    a = new Mode(rate, 31, 1.9f, 0.6f);
                    b = new Mode(rate, 46.2f, 1.6f, 0.42f, 0.3f);
                    c = new Mode(rate, 92.7f, 1.3f, 0.2f, 0.8f);
                    d = new Mode(rate, 138.1f, 1.1f, 0.13f, 1.3f);
                    e = new Mode(rate, 233.1f, 0.9f, 0.08f, 1.7f);
                    seconds = 6; scrape = 1.4f; grit = 0.5f; friction = 0.05f;
                    attack = 1 / (0.25f * rate);
                    break;
                case Cue.Sheave:
                    // The dry pawl comes first, with a quieter rasp of hemp
                    // against the groove and the hollow answer of the block.
                    a = new Mode(rate, 179 * tuning, .051f, .32f);
                    b = new Mode(rate, 391 * tuning, .040f, .23f);
                    c = new Mode(rate, 871 * tuning, .034f, .15f, .021f);
                    d = new Mode(rate, 1938 * tuning, .023f, .081f);
                    seconds = .34f; scrape = .078f; grit = .39f; friction = .52f;
                    break;
                case Cue.Oar:
                    // A cupped blade catches a low pocket of air. As it
                    // feathers back out only the thin tail of water remains.
                    bool leaving = hit.Tone != 0;
                    a = new Mode(rate, 91 * tuning, .085f, leaving ? .038f : .31f);
                    b = new Mode(rate, 173 * tuning, .047f, leaving ? .065f : .19f);
                    c = new Mode(rate, 691 * tuning, .059f, .057f, .021f);
                    d = new Mode(rate, 1349 * tuning, .027f, .037f, .049f);
                    seconds = leaving ? .52f : .75f; scrape = leaving ? .18f : .13f;
                    grit = leaving ? .33f : .67f; friction = leaving ? .32f : .13f;
                    sparkle = leaving ? .49f : .28f;
                    attack = 1 / ((leaving ? .013f : .0045f) * rate);
                    break;
                case Cue.Beast:
                    if (hit.Tone == SoundContact.Bristle)
                    {
                        pitch = 112 * tuning;
                        seconds = .32f; scrape = .14f; friction = .24f;
                        attack = 1 / (.009f * rate);
                        amount = .51f * hit.Energy;
                        break;
                    }
                    pitch = (hit.Tone switch { 0 => 1080f, 1 => 505f, 2 => 292f, _ => 610f }) * (0.93f + 0.14f * Unit(identity, 0x95));
                    seconds = hit.Tone switch { 0 => 0.92f, 1 => 0.34f, 2 => 0.19f, _ => 0.3f };
                    scrape = seconds; grit = hit.Tone == 2 ? 0.16f : 0.05f; friction = 0.42f;
                    attack = 1 / (0.006f * rate);
                    amount = 0.36f * hit.Energy;
                    break;
                default: // Only a confirmed bank excites the wooden socket and the answering chord.
                    a = new Mode(rate, 73.42f, 0.25f, 0.54f);
                    b = new Mode(rate, 220, 0.82f, 0.22f, 0.09f);
                    c = new Mode(rate, 293.66f, 1.06f, 0.24f, 0.18f);
                    d = new Mode(rate, 369.99f, 0.88f, 0.17f, 0.30f);
                    e = new Mode(rate, 659.26f, 1.13f, 0.15f, 0.51f);
                    seconds = 6.2f; scrape = 0.042f; grit = 0.36f;
                    break;
            }
            frames = (int)(seconds * rate);
            tail = MathF.Exp(-1 / (scrape * rate));
            friction = 1 - MathF.Pow(1 - friction, 48000f / rate);
            envelope = 1;
        }

        public void Aim(in AcousticScene scene)
        {
            Point offset = contact.At - scene.Listener;
            float distance = contact.Distance(scene);
            var forward = Point.Forward(scene.Yaw);
            float pan = Clamp(offset.Dot(forward.Right) / MathF.Max(0.7f, distance), -1, 1);
            float behind = Clamp(-offset.Dot(forward) / MathF.Max(1, distance), 0, 1);
            prominence = contact.Priority(distance);
            float level = contact.Gain(distance) * (1 - 0.15f * behind);
            targetL = MathF.Sqrt(0.5f - pan * 0.41f) * level;
            targetR = MathF.Sqrt(0.5f + pan * 0.41f) * level;
            targetDelay = pan * maxDelay;
            targetShade = AirFilter(rate, distance, behind, contact.Obstruction);
        }

        internal static float AirFilter(int rate, float distance, float behind, float obstruction)
        {
            float cutoff = 15800 * (1 - 0.66f * behind) * (1 - 0.96f * obstruction) /
                           (1 + distance * 0.023f);
            return 1 - MathF.Exp(-2 * MathF.PI * cutoff / rate);
        }

        float Call()
        {
            float t = age / (float)frames;
            bool bird = contact.Kind == Cue.Bird;
            float u = CallShape.Syllable(t);
            float f = pitch * (bird ? 1 + 0.54f * u - 0.31f * u * u + 0.071f * MathF.Sin(23 * u)
                                    : 1 + 0.14f * MathF.Sin(4.7f * u) + 0.025f * MathF.Sin(16 * u));
            pressure += (2 * MathF.PI / rate) * f * (t < CallShape.First ? 1.14f : 1);
            if (pressure > 2 * MathF.PI) pressure -= 2 * MathF.PI;
            float s = MathF.Sin(pressure);
            float formant = bird ? 0.085f * MathF.Sin(pressure * 2) :
                0.18f * MathF.Sin(pressure * 2) + 0.11f * MathF.Sin(pressure * 3) +
                (1 - u) * 0.051f * MathF.Sin(pressure * 5);
            return CallShape.Envelope(u) * (s * 0.29f + formant + 0.033f * dry);
        }

        // Folds of the throat, not a tone. Pressure wobbles and the breath rides on it.
        float Growl()
        {
            float t = age / (float)frames;
            if (contact.Tone is SoundContact.Scratching or SoundContact.Chattering)
            {
                bool coiled = contact.Tone == SoundContact.Chattering;
                float pull = coiled ? t * (2.75f + 1.25f * t) : t * (3.47f - .47f * t);
                float u = pull - MathF.Floor(pull);
                float grip = Ease(12 * u) * Ease(1 - u);
                float speed = coiled ? 1.24f - .52f * u - .17f * t : .67f + u * .53f;
                pressure += 2 * MathF.PI * pitch / rate * speed * (1 + .24f * dry);
                if (pressure > 2 * MathF.PI) pressure -= 2 * MathF.PI;
                float tooth = MathF.Sin(pressure), rasp = dry * (1 + tooth * .63f);
                float cry = coiled ? .48f * tooth + .19f * MathF.Sin(2 * pressure) : .067f * tooth;
                return grip * (coiled ? 1 - t * .37f : .68f + .32f * t) * (rasp + cry);
            }
            float sag = 1 + 0.22f * MathF.Sin(MathF.PI * t) - 0.2f * t;
            pressure += 2 * MathF.PI / rate * pitch * sag * (1 + 0.8f * dry);
            if (pressure > 2 * MathF.PI) pressure -= 2 * MathF.PI;
            float fold = MathF.Max(0, MathF.Sin(pressure));
            float rough = 0.62f + 0.38f * MathF.Sin(2 * MathF.PI * 27 * age / rate);
            return MathF.Sin(MathF.PI * MathF.Sqrt(t)) * rough * (fold * fold * 1.3f - 0.34f + 1.5f * dry * fold);
        }

        // One throat for gull, crow, dog and hen: a note that falls, all its
        // overtones, and as much gravel as each of them has.
        float Throat()
        {
            // Brief, low folds of the throat over an unvoiced rush
            // through the snout. Ease the pitch down as the air runs out.
            if (contact.Tone == SoundContact.Bristle)
            {
                float left = 1 - age / (float)frames;
                float push = Ease((1 - left) * 11) * Ease(left * 1.65f);
                pressure += 2 * MathF.PI / rate * pitch * (.78f + .45f * left + .30f * dry);
                if (pressure > 2 * MathF.PI) pressure -= 2 * MathF.PI;
                float pulse = MathF.Sin(pressure), edge = MathF.Cos(pressure);
                float air = dry * (.82f + .54f * left);
                float throat = pulse * (.49f + edge * (.66f + .92f * edge));
                return push * (.53f * throat + air * (.62f + .27f * pulse));
            }
            int calls = contact.Tone is 0 or 3 ? 2 : 1;
            float t = age / (float)frames * calls, u = t - (int)t;
            float bend = contact.Tone switch
            {
                0 => 0.86f + 0.42f * MathF.Sin(MathF.PI * MathF.Min(1, u * 1.9f)) - 0.2f * u,
                1 => 1 + 0.10f * MathF.Sin(MathF.PI * u) - 0.16f * u,
                2 => 0.8f + 0.75f * MathF.Exp(-7 * u),
                _ => 1.12f - 0.4f * u
            };
            float gravel = contact.Tone switch
            {
                1 => 0.58f + 0.42f * MathF.Sin(2 * MathF.PI * 84 * age / rate),
                2 => 0.78f + 0.22f * MathF.Sin(2 * MathF.PI * 57 * age / rate),
                _ => 1
            };
            pressure += 2 * MathF.PI / rate * pitch * bend * (1 + (contact.Tone == 0 ? 0.04f : 0.35f) * dry);
            if (pressure > 2 * MathF.PI) pressure -= 2 * MathF.PI;
            float s = MathF.Sin(pressure), c = MathF.Cos(pressure), s2 = 2 * s * c, c2 = c * c - s * s, s3 = s2 * c + c2 * s, s4 = 2 * s2 * c2;
            float fold = contact.Tone == 2 ? 0.8f * s + 0.75f * s2 + 0.4f * s3 + 0.2f * s4 : 0.5f * s + 0.62f * s2 + 0.5f * s3 + 0.3f * s4;
            return Ease(u * (contact.Tone == 2 ? 14 : 7)) * Ease((1 - u) * 2.6f) * gravel * fold * 0.42f;
        }

        float Sample()
        {
            float value = strike.At(age * stride);
            if (damping > 0)
            {
                low += wetPass * (value - low);
                value += damping * (low - value);
            }
            // The take already carries its envelope. Another ramp misses the baked PCM.
            return amount * value;
        }

        // Let a finished note ring. Interrupt a sounding syllable with
        // its usual 10 ms release, without cutting the waveform mid-cycle.
        internal void Release(in SoundContact next)
        {
            if (next.Guardian != GuardianKind.None && contact.Guardian == next.Guardian && guardian.Articulating(age) ||
                next.Speech.Speaker != 0 && contact.Speech.Speaker == next.Speech.Speaker)
                frames = Math.Min(frames, age + rate / 100);
        }

        float Sweep()
        {
            float t = (2f * age - frames) / frames;
            float air = 1 - t * t;
            float step = pitch * (.67f + .33f * air);
            // Damped band-pass. The broadband edge reaches the ear
            // just before the softer, lower part of the wake.
            float n = noise.Next();
            low += step * pressure;
            pressure += step * (n - low - .72f * pressure);
            dry += .18f * (n - dry);
            return amount * air * air * (.68f * pressure + (.21f - .12f * t) * dry);
        }

        float Synthesize()
        {
            if (contact.Kind == Cue.Blade) return Sweep();
            if (contact.Guardian != GuardianKind.None) return guardian.Next(age, frames);
            if (contact.Speech.Speaker != 0) return human.Next(age, frames-age);
            float n = noise.Next();
            dry += friction * (n - dry);
            rattle = MathF.Max(rattle * 0.994f, MathF.Max(0, (MathF.Abs(n) - 0.996f) * 250));
            float value = grit * dry * envelope + sparkle * (n - dry) * rattle * envelope;
            envelope *= tail;
            value += contact.Kind == Cue.Growl ? Growl() : contact.Kind == Cue.Beast ? Throat() : contact.Kind == Cue.Call || contact.Kind == Cue.Bird
                ? Call() : a.Next() + b.Next() + c.Next() + d.Next() + e.Next();
            float fade = MathF.Min(1, MathF.Min(age * attack, (frames - age) * 140f / rate));
            return amount * value * fade;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Add(ref float l, ref float r)
        {
            left += (targetL - left) * glide; right += (targetR - right) * glide;
            shade += (targetShade - shade) * glide; delay += (targetDelay - delay) * glide;
            float source = strike == null ? Synthesize() : Sample();
            filtered += shade * (source - filtered);
            history[cursor] = filtered;
            float lag = MathF.Abs(delay);
            int index = cursor - (int)lag;
            if (index < 0) index += history.Length;
            float remote = history[index] + (lag - (int)lag) *
                            (history[index == 0 ? history.Length - 1 : index - 1] - history[index]);
            l += left * (delay > 0 ? remote : filtered);
            r += right * (delay < 0 ? remote : filtered);
            if (++cursor == history.Length) cursor = 0;
            ++age;
        }
    }
}

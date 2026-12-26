using System;
using Labyrinth.Contracts;
using static Labyrinth.Contracts.Rules;

namespace Labyrinth.Audio
{
    // Crickets by night and a few birds by day, wherever something grows. They
    // break off all at once when something comes that they are afraid of, and
    // it is a while before the first of them tries again.
    internal sealed class MeadowVoice
    {
        struct Cricket { public float Phase, Beat, Pitch, Pace, Loud; public Point Direction; }

        readonly Cricket[] crickets = new Cricket[4];
        readonly float step, fall, rise;
        Noise chance;
        float song, target, dark, sourceDark;
        float wings, power, bearing, pan, wing, beat;
        // The one bird that is singing.
        float wait, note, length, from, to, phase;
        Point bird, right, targetRight;
        readonly float turn;
        int left;

        public MeadowVoice(int rate, ulong seed)
        {
            step = 1f / rate;
            turn = 1 - MathF.Exp(-65f / rate);
            fall = 1 - MathF.Exp(-9f / rate);
            rise = 1 - MathF.Exp(-.35f / rate);
            chance = new Noise(Stream(seed, 0xc4));
            for (int i = 0; i < crickets.Length; i++)
            {
                ulong own = Stream(seed, 0xc5 + (ulong)i);
                crickets[i] = new Cricket { Beat = Unit(own, 1), Pitch = 3850 + 880 * Unit(own, 2), Pace = 1.15f + .75f * Unit(own, 3), Direction = Point.Forward(2 * MathF.PI * Unit(own, 4)), Loud = .4f + .6f * Unit(own, 5) };
            }
            wait = 2;
        }

        public void Listen(in AcousticScene scene)
        {
            target = scene.Song * (1 - .85f * scene.Shelter) * (1 - Clamp(scene.Rain * 2, 0, 1));
            targetRight = Point.Forward(scene.Yaw).Right;
            sourceDark = scene.Dark;
            power = scene.Wings;
            pan = scene.WingPan;
        }

        void Flight(ref float l, ref float r)
        {
            // Short, rapid strokes resonate at about 230 Hz. Modulate
            // their second and third harmonics as the animal banks.
            const float tau = 2 * MathF.PI;
            wings += (power - wings) * turn;
            bearing += (pan - bearing) * turn;
            beat += 6.7f * step;
            beat -= (int)beat;
            float lift = MathF.Sin(tau * beat);
            wing += (227 + 7 * lift) * step;
            wing -= (int)wing;
            float fundamental = MathF.Sin(tau * wing);
            float third = fundamental * (3 - 4 * fundamental * fundamental);
            float hum = (fundamental + (.36f + .14f * lift) * MathF.Sin(2 * tau * wing) +
                         .27f * third) * .036f * wings;
            l += hum * (1 - .72f * bearing);
            r += hum * (1 + .72f * bearing);
        }

        public void Add(ref float l, ref float r)
        {
            if (power > 0 || wings > .00001f) Flight(ref l, ref r);
            song += (target - song) * (target < song ? fall : rise);
            dark += (sourceDark - dark) * rise;
            if (song < .002f) return;
            // Ambient voices have world bearings, not individual animal
            // positions. A head turn moves the image without restarting a call.
            right += (targetRight - right) * turn;
            if (dark > .02f)
                for (int i = 0; i < crickets.Length; i++)
                {
                    ref var c = ref crickets[i];
                    c.Beat += c.Pace * step;
                    if (c.Beat >= 1) c.Beat -= 1;
                    // Three short strokes of the wing, and a rest.
                    float stroke = c.Beat * 9;
                    if (stroke >= 3) continue;
                    c.Phase += c.Pitch * step;
                    c.Phase -= (int)c.Phase;
                    float u = stroke - (int)stroke, swell = u * (1 - u) * 4;
                    float tone = MathF.Sin(2 * MathF.PI * c.Phase) * swell * swell * c.Loud * .0105f * song * dark;
                    float pan = .75f * c.Direction.Dot(right);
                    l += tone * (1 - pan); r += tone * (1 + pan);
                }
            float day = song * (1 - dark);
            if (day < .02f) return;
            if ((wait -= step) > 0) return;
            if (length <= 0)
            {
                // The next note, or the next bird.
                if (left <= 0)
                {
                    left = 2 + (int)(2 + 2 * chance.Next());
                    bird = Point.Forward(MathF.PI * chance.Next());
                    wait = 2.4f + 2.1f * chance.Next() + 2 * (1 - song);
                    from = 2900 + 900 * chance.Next();
                    length = 0; note = 0;
                    to = from;
                    length = .11f;
                    return;
                }
                left--;
                from = to; to = Clamp(from + 1100 * chance.Next(), 2100, 4900);
                length = .09f + .05f * chance.Next(); note = 0;
                wait = .035f;
                return;
            }
            note += step;
            float t = note / length;
            if (t >= 1) { length = 0; return; }
            phase += (from + (to - from) * t) * step;
            phase -= (int)phase;
            float whistle = MathF.Sin(2 * MathF.PI * phase) * t * (1 - t) * 4 * .017f * day;
            float side = .8f * bird.Dot(right);
            l += whistle * (1 - side); r += whistle * (1 + side);
        }
    }
}

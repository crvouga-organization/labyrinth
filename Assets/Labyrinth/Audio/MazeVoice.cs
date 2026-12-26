using System;
using Labyrinth.Contracts;
using static Labyrinth.Contracts.Rules;

namespace Labyrinth.Audio
{
    // What each part of the maze sounds like when nothing is happening in it.
    // One quiet thing, always the same, so that somebody who has been here
    // before knows where they are with their eyes shut.
    internal sealed class MazeVoice
    {
        readonly float step, fade, turn;
        Point drop, right, targetRight;
        readonly int rate;
        Noise noise, chance;
        AreaKind area, wanted;
        float level, surge, wantedSurge, low, band, ring, bell, bellPhase, bellPitch, wander;
        double time;
        long beat;
        int wait;

        public MazeVoice(int rate, ulong seed)
        {
            this.rate = rate; step = 1f / rate; fade = 1 - MathF.Exp(-1.6f / rate);
            turn = 1 - MathF.Exp(-65f / rate);
            noise = new Noise(Stream(seed, 0xc0)); chance = new Noise(Stream(seed, 0xc1));
        }

        public void Listen(in AcousticScene scene)
        {
            wanted = scene.Area;
            wantedSurge = scene.Surge;
            targetRight = Point.Forward(scene.Yaw).Right;
        }

        // A struck thing: it rings at one pitch and dies away.
        void Strike(float pitch, float force) { bellPitch = pitch; bell = force; bellPhase = 0; }

        public void Add(ref float l, ref float r)
        {
            // Leave one place before entering the next.
            level += ((area == wanted ? 1 : 0) - level) * fade;
            if (area != wanted && level < .02f) { area = wanted; beat = 0; wait = rate / 3; bell = 0; }
            surge += (wantedSurge - surge) * fade * 2;
            if (area == AreaKind.None) return;
            time += step;
            if (time > 4096) time -= 4096;
            float t = (float)time, white = noise.Next(), sound = 0, side = 0;
            float Tone(float hz) => MathF.Sin(2 * MathF.PI * (float)((time * hz) % 1));
            float Slow(float hz) => .5f + .5f * MathF.Sin(2 * MathF.PI * (float)((time * hz) % 1));
            // A narrow band of the noise, at a pitch that drifts.
            float Whistle(float hz, float narrow)
            {
                float f = 2 * MathF.Sin(MathF.PI * MathF.Min(hz * step, .2f));
                low += f * band;
                band += f * (white - low - narrow * band);
                return band;
            }
            bool Now(float least, float most)
            {
                if (--wait > 0) return false;
                wait = (int)(rate * (least + (most - least) * (.5f + .5f * chance.Next())));
                return true;
            }
            switch (area)
            {
                case AreaKind.Clock:
                    if (--wait <= 0)
                    {
                        // Tick, tock, and a heavier wheel every eighth.
                        wait = rate / 2; beat++;
                        Strike(beat % 8 == 0 ? 190 : beat % 2 == 0 ? 1450 : 1900, beat % 8 == 0 ? 1.6f : .7f);
                    }
                    sound = Whistle(140, .5f) * .02f; side = beat % 2 == 0 ? .35f : -.35f;
                    break;
                case AreaKind.Flood:
                    right += (targetRight - right) * turn;
                    if (Now(.3f, 2.2f))
                    {
                        Strike(820 + 500 * chance.Next(), .8f);
                        drop = Point.Forward(MathF.PI * chance.Next());
                    }
                    low += .02f * (white - low);
                    sound = low * (.05f + 1.5f * surge);
                    break;
                case AreaKind.Crypt:
                    sound = (Tone(55) * .5f + Tone(58.3f) * .35f) * (.05f + .05f * Slow(.07f));
                    if (Now(7, 19)) Strike(96, 1.9f);
                    break;
                case AreaKind.Library:
                    if (Now(1.4f, 6)) ring = 1;
                    ring *= 1 - 5 * step;
                    low += .3f * (white - low);
                    sound = (white - low) * ring * ring * (.02f + .02f * Slow(7)) + Tone(73.4f) * .012f * Slow(.05f);
                    break;
                case AreaKind.Halls:
                    sound = (Tone(98) + .6f * Tone(146.8f) + .3f * Tone(196.4f)) * .022f * Slow(.09f) + Whistle(210, .4f) * .012f;
                    break;
                case AreaKind.Alleys:
                    wander += (chance.Next() * 60 - wander * .0004f) * step;
                    sound = Whistle(560 + 180 * Slow(.11f) + wander, .05f) * (.006f + .012f * Slow(.17f));
                    if (Now(4, 13)) Strike(330 + 90 * chance.Next(), 1.1f);
                    break;
                case AreaKind.Ruins:
                    sound = Whistle(280 + 120 * Slow(.08f), .06f) * (.008f + .016f * Slow(.13f));
                    if (Now(.2f, 2.6f)) ring = .8f;
                    ring *= 1 - 90 * step;
                    sound += white * ring * .05f;
                    break;
                case AreaKind.Garden:
                    // Two crickets that cannot agree.
                    sound = Tone(4180) * MathF.Pow(Slow(17), 6) * Slow(.23f) * .013f + Tone(4460) * MathF.Pow(Slow(19.5f), 6) * Slow(.31f) * .01f;
                    side = .4f * MathF.Sin(t * .2f);
                    break;
                case AreaKind.Hedges:
                    low += .4f * (white - low);
                    sound = (white - low) * .02f * Slow(.21f) * Slow(.083f);
                    if (Now(6, 16)) Strike(140, .5f);
                    break;
                default:
                    sound = (Tone(41.2f) + .5f * Tone(61.9f)) * (.05f + .04f * Slow(.045f));
                    break;
            }
            if (bell > .001f)
            {
                bellPhase += bellPitch * step;
                if (bellPhase > 1) bellPhase -= 1;
                float strike = MathF.Sin(2 * MathF.PI * bellPhase) * bell * .06f;
                // Hold the droplet bearing through its decay. The broader
                // flood noise stays centred even at the instant of impact.
                if (area == AreaKind.Flood)
                {
                    float pan = .5f * drop.Dot(right);
                    l += strike * level * (1 - pan);
                    r += strike * level * (1 + pan);
                }
                else sound += strike;
                bell *= 1 - MathF.Min(.5f, (bellPitch > 700 ? 34 : bellPitch > 250 ? 9 : 5) * step);
                // A drop rises as it goes under.
                if (area == AreaKind.Flood) bellPitch += 2600 * step;
            }
            sound *= level;
            l += sound * (1 - side);
            r += sound * (1 + side);
        }
    }
}

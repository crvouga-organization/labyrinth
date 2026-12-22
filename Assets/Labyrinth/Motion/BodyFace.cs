using System;
using Labyrinth.Contracts;
using static Labyrinth.Contracts.Rules;

namespace Labyrinth.Motion
{
    // What a face shows. Level brows and closed lips are where it rests, and
    // everything else comes of what the body it belongs to is going through.
    public struct Expression
    {
        public float Brow;                  // 1 raised, -1 heavy
        public float Knit;                  // 1 drawn together over the nose
        public float Smile;                 // 1 with the corners of the mouth up, -1 with them down
        public float Heavy;                 // 1 with the lids half shut
    }

    public sealed partial class BodyMotion
    {
        float cheer, alarm, weary, idle;

        Expression Feel(in BodyInput input, float speed, float dt, bool cut)
        {
            float glad = Clamp(input.Cheer, -1, 1), fright = Clamp(input.Alarm + input.Blow.Length, 0, 1);
            // Loads and miles tire a face. It takes a while, and as long again to pass.
            float toil = Clamp(MathF.Max(input.Fatigue, input.LoadKg / 14 + .15f * Ease(speed)), 0, 1);
            if (cut) { cheer = glad; alarm = fright; weary = toil * .6f; idle = 30 * Unit(shape.Identity, 0x90); }
            cheer += (glad - cheer) * Follow(3, dt);
            // Startled at once, and wary for some seconds after.
            alarm += (fright - alarm) * Follow(fright > alarm ? 14 : .3f, dt);
            weary += (toil - weary) * Follow(1 / 30f, dt);
            bool busied = input.Work.Active || busy > 0 || input.Spear.Drawn || kneeling > 0;
            idle = speed > .05f || busied || input.Speaking > 0 || fright > 0 || glad > 0 ? 0 : idle + dt;
            float bored = Ease((idle - 12) / 25) * (.35f + .65f * Unit(shape.Identity, 0x91));
            float jump = Ease((alarm - .55f) * 2.6f), wary = Ease(alarm * 2.5f) * (1 - jump);
            float rain = Clamp(input.Rain, 0, 1), temper = 2 * Unit(shape.Identity, 0x92) - 1;
            return new Expression
            {
                Brow = Clamp(.16f * (2 * Unit(shape.Identity, 0x93) - 1) + jump + .28f * MathF.Max(0, cheer) + .9f * MathF.Min(speaking, .4f) * MathF.Sin((float)elapsed * 2.3f)
                             - .35f * weary - .45f * bored - .35f * wary, -1, 1),
                Knit = Clamp(.45f * rain + .30f * (busied ? 1 : 0) + .75f * wary + .8f * hurt + .3f * MathF.Max(0, -cheer) - .3f * jump, 0, 1),
                Smile = Clamp(.10f + .20f * temper + .8f * cheer - .35f * weary - .30f * bored - .5f * MathF.Max(jump, wary) - .4f * hurt, -1, 1),
                Heavy = Clamp(.6f * weary + .8f * bored + .3f * MathF.Max(0, cheer) - 1.2f * jump, -1, 1)
            };
        }
    }
}

using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Motion;

namespace Labyrinth.Player
{
    // The leader's seat in Foe.Target is a travel instruction. The
    // companion's own observation decides where to look and strike.
    internal static class HuntCompanion
    {
        public static void Observe(ref BodyInput input, RunState run, int index, MateKind kind,
                                   float alpha, ISpearSpace space, Vector3? torso = null)
        {
            ref var f = ref run.Foes[index];
            ref var focus = ref run.Minds[index];
            var card = Mates.Card(kind);
            input.Hurt = Rules.Clamp(1 - f.Health / (float)card.Health, 0, 1);
            input.Gaze = Point.Forward(input.Yaw) * 4;
            bool alert = focus.Step > 0 && focus.Step < run.FoeCount;
            if (alert)
            {
                input.Gaze = focus.Aim - input.Position;
                input.Alarm = kind is MateKind.Perrin or MateKind.Wren || input.Hurt > .5f ? .95f : .48f;
            }
            bool fighting = f.State == FoeState.Windup || f.State == FoeState.Recover;
            float wound = 0, drive = 0;
            if (fighting && alert)
            {
                float age = card.Windup + (f.State == FoeState.Recover ? card.Recover : 0) - f.Timer + alpha - 1;
                if (kind == MateKind.Issa)
                {
                    // Ease the elbow back, thrust to meet the target on
                    // impact, then draw the point back into guard.
                    float beat = age / card.Windup;
                    // On a checked thrust, turn the hand back from its
                    // last safe extension, one tick before contact.
                    float stop = card.Windup;
                    if (f.State == FoeState.Recover && focus.Phase == Mates.Withheld) stop--;
                    float through = Rules.Ease((System.MathF.Min(age, stop) / card.Windup - .62f) / .38f);
                    drive = through * (1 - Rules.Ease((age - stop) / (.7f * card.Recover)));
                    wound = Rules.Ease(beat / .62f) * (1 - Rules.Ease((beat - .62f) / .38f));
                }
                else HuntHands.Stroke(age, card.Windup, card.Recover, out wound, out drive);
            }
            if (kind == MateKind.Issa)
            {
                Vector3? aim = null;
                if (drive > 0 || wound > 0)
                {
                    // Follow the last bearing through recovery. A foe that
                    // runs past the shoulder cannot drag the point around.
                    ref var target = ref run.Foes[focus.Step];
                    float high = target.Y + Foes.Card(target.Kind).AimHeight;
                    aim = new Vector3(focus.Aim.X, high, focus.Aim.Z);
                    if (focus.Phase != Mates.Withheld && torso.HasValue && (focus.Aim - target.At).Squared < .01f)
                        aim = Vector3.Lerp(aim.Value, torso.Value, drive);
                }
                input.Spear = new SpearMotion(true, drive, aim, space, wound);
            }
            else if (fighting && card.Harm > 0)
                input.Spear = SpearMotion.Swing(wound, drive, space);
        }
    }
}

using System;

namespace Labyrinth.Contracts
{
    // One confirmed sample. Body.At is the fixed root in game metres,
    // Bottom its bearing Y and Yaw radians toward Attention (a world point).
    // Phase is a breath cycle [0,1), empty at 0 and full at .5.
    // Open is the unfurling amplitude, 0 folded to 1 completely open.
    public readonly struct GuardianPose
    {
        public readonly PropPose Body;
        public readonly Point Attention;
        public readonly float Phase, Open;
        public readonly GuardianMood Mood;

        internal GuardianPose(PropPose body, Point attention, float phase, float open, GuardianMood mood)
        {
            Body = body; Attention = attention; Phase = phase; Open = open; Mood = mood;
        }
    }

    public readonly partial struct GuardianHome
    {
        // The visitor side is surveyed clear across the whole turn of the
        // head. No glance can be drawn towards a voice behind a partition.
        public GuardianPose Observe(PlaySnapshot view)
        {
            float phase = (view.Tick % (ulong)BreathTicks) / (float)BreathTicks;
            float breath = .5f - .5f * MathF.Cos(2 * MathF.PI * phase);
            Point attention = At + Forward;
            float nearest = Guardians.LookRadius * Guardians.LookRadius;
            GuardianMood mood = GuardianMood.Rest;
            for (int i = 0; i < view.Crew.Count; i++)
            {
                var p = view.Crew[i];
                float d = (p.Position - Visitor).Squared;
                if (!p.Active || d >= nearest || MathF.Abs(p.Y - Y) > .8f) continue;
                nearest = d;
                attention = p.Position;
                mood = GuardianMood.Watch;
            }
            float open = .12f + .16f * breath;
            if (mood == GuardianMood.Watch) open += .42f;
            // Resting breaths, a deliberate reply and a full-throated
            // exchange share one acoustic source. Never play sound here.
            for (int i = view.Contacts.Count - 1; i >= 0; i--)
            {
                var c = view.Contacts[i];
                if (c.Kind != ContactKind.Voice || c.Source != Source) continue;
                var voice = Guardians.MoodOf(c.Loudness);
                if (voice != GuardianMood.Rest)
                {
                    mood = voice;
                    open = MathF.Max(open, c.Loudness);
                }
                break;
            }
            return new GuardianPose(new PropPose(At, Y, (attention - At).Yaw), attention, phase, open, mood);
        }
    }
}

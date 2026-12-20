using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Labyrinth.Contracts
{
    public enum GuardianKind : byte { None, Vey, Orro }
    public enum GuardianMood : byte { Rest, Watch, Answer, Exchange }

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

    public readonly struct GuardianHome
    {
        public readonly GuardianKind Kind;
        public readonly int Site, Source; // one-based ancient site, confirmed voice ID
        public readonly Point At, Forward, Visitor; // game metres, unit vector, clear standing place
        public readonly float Y, Height, Radius; // supported base, fully extended envelope in m
        public readonly int BreathTicks;
        public float Mouth => Y + Height * .74f;

        internal GuardianHome(GuardianKind kind, int site, Point at, float y, Point forward,
                              Point visitor, float height, float radius, int breathTicks)
        {
            Kind = kind; Site = site; Source = kind == GuardianKind.Vey ? Guardians.Vey : Guardians.Orro;
            At = at; Y = y; Forward = forward; Visitor = visitor;
            Height = height; Radius = radius; BreathTicks = breathTicks;
        }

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
                if (c.Loudness >= .5f)
                {
                    mood = c.Loudness >= .85f ? GuardianMood.Exchange : GuardianMood.Answer;
                    open = MathF.Max(open, c.Loudness);
                }
                break;
            }
            return new GuardianPose(new PropPose(At, Y, (attention - At).Yaw), attention, phase, open, mood);
        }
    }

    // The history and chart own these sites. No additional actor slots,
    // persistent clocks or generated survey on a guest or an old island.
    public static partial class Guardians
    {
        public const int Vey = 194, Orro = 195;
        internal const float LookRadius = .50f;
        static readonly ConditionalWeakTable<IIsland, IReadOnlyList<GuardianHome>> charts =
            new ConditionalWeakTable<IIsland, IReadOnlyList<GuardianHome>>();
        static readonly ConditionalWeakTable<IIsland, IReadOnlyList<GuardianHome>>.CreateValueCallback
            mount = Fit;

        public static GuardianKind KindOf(int source) => source switch
        {
            Vey => GuardianKind.Vey,
            Orro => GuardianKind.Orro,
            _ => GuardianKind.None
        };

        public static IReadOnlyList<GuardianHome> For(IIsland island) =>
            island is ILayeredIsland { Atlas: { } } ? charts.GetValue(island, mount) : Array.Empty<GuardianHome>();
    }
}

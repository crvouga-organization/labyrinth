using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Labyrinth.Contracts
{
    public enum GuardianKind : byte { None, Vey, Orro }
    public enum GuardianMood : byte { Rest, Watch, Answer, Exchange }

    public readonly partial struct GuardianHome
    {
        public readonly GuardianKind Kind;
        public readonly int Site, Source; // one-based ancient site, confirmed voice ID
        public readonly Point At, Forward, Visitor; // game metres, unit vector, clear standing place
        public readonly float Y, Height, Radius; // supported base, fully extended envelope in m
        public readonly int BreathTicks;
        public readonly byte RationSeconds; // seconds of provisioned carrying, given or requested
        readonly string quote, request;
        public float Mouth => Y + Height * .74f;

        internal GuardianHome(GuardianKind kind, int site, Point at, float y, Point forward,
                              Point visitor, float height, float radius, int breathTicks, byte ration)
        {
            Kind = kind; Site = site; Source = kind == GuardianKind.Vey ? Guardians.Vey : Guardians.Orro;
            At = at; Y = y; Forward = forward; Visitor = visitor;
            Height = height; Radius = radius; BreathTicks = breathTicks; RationSeconds = ration;
            (quote, request) = TradeText(kind, ration);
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

        // Normalized source pressure before distance and wall screening.
        public static GuardianMood MoodOf(float loudness) => loudness < .5f ? GuardianMood.Rest :
            loudness < .85f ? GuardianMood.Answer : GuardianMood.Exchange;

        public static IReadOnlyList<GuardianHome> For(IIsland island) =>
            island is ILayeredIsland { Atlas: { } } ? charts.GetValue(island, mount) : Array.Empty<GuardianHome>();
    }
}

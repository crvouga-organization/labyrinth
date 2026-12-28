using System;
using System.Threading;
using System.Threading.Tasks;
using Labyrinth.Contracts;

namespace Labyrinth.World
{
    // Call Create once on the authority's creation worker. There is no process
    // registry, random state, player profile or file system in this assembly.
    public static class Surveyor
    {
        internal const int LastScale = 3;

        public static Chart Create(ulong seed, Action<string> progress, CancellationToken token)
        {
            var first = Survey(seed, 1, progress, token);
            var second = Survey(Rules.Successor(seed), 2, progress, token);
            Report("Sealing both landfalls", progress, token);
            var chart = new Chart(first, second);
            token.ThrowIfCancellationRequested();
            return chart;
        }

        public static Chart Read(byte[] bytes) => ChartCodec.Read(bytes, null);
        public static Chart Read(byte[] bytes, ulong expectedSeed) => ChartCodec.Read(bytes, expectedSeed);

        // For whoever does not pass the chart on: the same checks, and no second
        // copy of the file, which weighs as much as an unpacked island.
        public static (IIsland First, IIsland Second) Islands(byte[] bytes, ulong expectedSeed) =>
            ChartCodec.Islands(bytes, expectedSeed);

        // As with Islands, the caller owns the input until reading finishes.
        public static async Task<(IIsland First, IIsland Second)> IslandsAsync(
            byte[] bytes, ulong expectedSeed, CancellationToken token) =>
            await ChartCodec.Unpack(bytes, expectedSeed, token);

        static void Report(string phase, Action<string> progress, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            progress?.Invoke(phase);
            token.ThrowIfCancellationRequested();
        }

        // The seasonal experiment changes supply after the rock has weathered.
        // A study is never published as a production chart.
        internal static SurveyedIsland Survey(ulong seed, int number, Action<string> progress,
                                               CancellationToken token, float rainScale = 1)
        {
            void Phase(string label) => Report(FormattableString.Invariant(
                $"Island {number}/2 ({seed}) · {label}"), progress, token);

            return Chronology.Survey(seed, Phase, token, rainScale);
        }
    }

    public sealed class Chart
    {
        public IIsland First { get; }
        public IIsland Second { get; }
        readonly byte[] bytes;

        internal Chart(SurveyedIsland first, SurveyedIsland second, byte[] encoded = null)
        {
            First = first;
            Second = second;
            bytes = encoded ?? ChartCodec.Encode(first, second);
        }

        // Neither a caller-owned input nor an output array aliases the mounted bytes.
        public byte[] Encode() => (byte[])bytes.Clone();
    }
}

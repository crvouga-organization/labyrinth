using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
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

            var failures = new List<string>();
            for (int scale = 0; scale <= LastScale; scale++)
            {
                Phase(scale == 0 ? "Surveying the basement" : "Resurveying the same faults at a wider scale");
                var land = Watershed.Build(seed, scale, rainScale, Phase, token);
                Phase("Measuring connected uplands");
                var reserve = Reservation.Find(land, token);
                if (reserve == null)
                {
                    failures.Add("Insufficient connected dry bays");
                    continue;
                }

                Phase("Sounding the coast");
                var offers = Coast.Rank(land, reserve, token);
                int attempts = Math.Min(offers.Count, 96);
                for (int rank = 0; rank < attempts; rank++)
                {
                    token.ThrowIfCancellationRequested();
                    var plan = new Plan(land, reserve, offers[rank], offers.Count, failures);
                    try
                    {
                        Phase("Fitting the mill, homes and holding");
                        Settlement.Found(plan, token);
                        plan.Drive = Millrace.Fit(plan);
                        Holding.Graze(plan);
                        Phase("Fitting the waterworks and crossings");
                        Masonry.Build(plan, token);
                        Phase("Walking the freight road");
                        Travel.Connect(plan, token);
                        Phase("Resolving woodland and wear");
                        Woodland.Plant(plan, token);
                        var island = new SettledIsland(plan);
                        Phase("Checking doors, loads and waterways");
                        Stands.Require(island);
                        Proof.Verify(island, token);
                        return island;
                    }
                    catch (SiteRejected e)
                    {
                        failures.Add(FormattableString.Invariant(
                            $"Scale {scale}, site {rank + 1} at {offers[rank].Landing} · {e.Message}"));
                    }
                }
                failures.Add($"No landing passed ({attempts} detailed fits of {offers.Count} offers)");
            }
            throw new InvalidDataException(FormattableString.Invariant(
                $"Island {seed} could not be occupied. ") + string.Join(Environment.NewLine, failures));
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

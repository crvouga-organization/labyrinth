#if UNITY_WEBGL && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using UnityEngine;

namespace Labyrinth.Player
{
    // One island shaped between frames. A browser gives the player a single
    // thread, so the work rests whenever its share of the frame is spent.
    internal sealed class BrowserLand : IDisposable
    {
        readonly CancellationTokenSource stop = new CancellationTokenSource();
        readonly Func<double> share; // seconds of work in this frame

        public readonly IIsland Island;
        public readonly List<Chunk> Chunks = new List<Chunk>();
        public readonly WildSupports Supports = new WildSupports();
        public WildlifeRoutes Routes { get; private set; }
        public DistrictModels Models { get; private set; }
        public Task Done { get; }

        public BrowserLand(IIsland island, IngredientLibrary library, Func<double> share)
        {
            Island = island;
            this.share = share;
            Done = Shape(library, stop.Token);
        }

        async Task Shape(IngredientLibrary library, CancellationToken token)
        {
            // Every Task.Yield resumes on another Web player loop.
            await Task.Yield();
            PageMemory.StartWork();
            double resume = Time.realtimeSinceStartupAsDouble, spend = share();
            bool Spent() => Time.realtimeSinceStartupAsDouble - resume >= spend || PageMemory.Due();
            async Task Rest()
            {
                PageMemory.Mark("land");
                await Task.Yield();
                token.ThrowIfCancellationRequested();
                resume = Time.realtimeSinceStartupAsDouble;
                spend = share();
                PageMemory.StartWork();
            }
            token.ThrowIfCancellationRequested();
            Routes = WildlifeRoutes.For(Island, token);
            PageMemory.Measure("routes");
            // The ground asks where the brooks run.
            foreach (var _ in Brook.Steps(Island))
                if (Spent()) { PageMemory.Measure("waterways"); await Rest(); }
            PageMemory.Measure("waterways");
            Models = EarlyMeshes.Cut(Island, library);
            foreach (var batch in District.Steps(Island, library, groupByStreet: true, wildlife: Routes, supports: Supports, undergrowth: false))
            {
                if (batch != null)
                    foreach (var chunk in District.VisibleSections(batch))
                    {
                        Chunks.Add(chunk);
                        PageMemory.Measure("district");
                        foreach (var _ in Models.Steps(chunk))
                            if (Spent()) { PageMemory.Measure("meshes"); await Rest(); }
                        PageMemory.Measure("meshes");
                    }
                if (Spent()) { PageMemory.Measure("district"); await Rest(); }
            }
            PageMemory.Measure("district");
        }

        public void Dispose()
        {
            stop.Cancel();
            stop.Dispose();
            Models?.Dispose();
            _ = Done.ContinueWith(task => { _ = task.Exception; }, CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
    }
}
#endif

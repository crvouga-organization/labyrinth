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
    // One island on the loading page. Return to the browser between
    // batches on the same thread, with the scene's cancellation token.
    internal sealed class BrowserLand
    {
        public readonly List<Chunk> Chunks = new List<Chunk>();
        public readonly WildSupports Supports = new WildSupports();
        public WildlifeRoutes Routes { get; private set; }
        public DistrictModels Models { get; private set; }

        public async Task Shape(IIsland island, IngredientLibrary library, Func<double> share, CancellationToken token, bool waterSheet)
        {
            // Starting in Update, the first continuation can still run
            // before this frame draws. Present the loading page first.
            int opening = Time.frameCount;
            do
            {
                await Task.Yield();
                token.ThrowIfCancellationRequested();
            }
            while (Time.frameCount == opening);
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
            // The ground and the drinking pools of displaced colonies
            // can both ask where the brooks run.
            foreach (var _ in Swell.Steps(island))
                if (Spent()) { PageMemory.Measure("waterways"); await Rest(); }
            foreach (var _ in Brook.Steps(island))
                if (Spent()) { PageMemory.Measure("waterways"); await Rest(); }
            PageMemory.Measure("waterways");
            if (Spent()) await Rest();

            foreach (var _ in WildlifeRoutes.Steps(island, token))
                if (Spent()) { PageMemory.Measure("routes"); await Rest(); }
            Routes = WildlifeRoutes.For(island, token);
            PageMemory.Measure("routes");
            if (Spent()) await Rest();
            foreach (var _ in Woods.Steps(island))
                if (Spent()) { PageMemory.Measure("woods"); await Rest(); }
            PageMemory.Measure("woods");
            if (Spent()) await Rest();

            Models = EarlyMeshes.Cut(island, library);
            foreach (var batch in District.Steps(island, library, groupByStreet: true, wildlife: Routes,
                supports: Supports, undergrowth: false, waterSheet: waterSheet))
            {
                if (batch != null)
                    foreach (var chunk in District.VisibleSteps(batch))
                    {
                        if (Spent()) { PageMemory.Measure("district"); await Rest(); }
                        if (chunk == null) continue;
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
    }
}
#endif

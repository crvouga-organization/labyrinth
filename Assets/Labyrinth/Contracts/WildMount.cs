using System;
using System.Runtime.CompilerServices;
using System.Threading;

namespace Labyrinth.Contracts
{
    public sealed partial class WildlifeRoutes
    {
        // Fits refer to measured island objects. Equal seeds (even two
        // decodes of the same bytes) do not confer object identity.
        sealed class Mount
        {
            internal WildlifeRoutes Routes;
        }

        static readonly ConditionalWeakTable<IIsland, Mount> mounts =
            new ConditionalWeakTable<IIsland, Mount>();

        // Use the same installation for the authority, replay and
        // presentation. A cancelled fit publishes nothing. Waiting for a
        // different island's fit never holds up a new mount.
        public static WildlifeRoutes For(IIsland island, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            var mount = mounts.GetOrCreateValue(island);
            while (!Monitor.TryEnter(mount, 20)) token.ThrowIfCancellationRequested();
            try
            {
                token.ThrowIfCancellationRequested();
                if (mount.Routes == null)
                {
                    var result = new WildlifeRoutes(island, token);
                    token.ThrowIfCancellationRequested();
                    mount.Routes = result;
                }
                return mount.Routes;
            }
            finally { Monitor.Exit(mount); }
        }
    }
}

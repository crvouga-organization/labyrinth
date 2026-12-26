using System;
using System.Collections.Generic;
using Labyrinth.Art;
using Labyrinth.Contracts;
using V = System.Numerics.Vector3;

namespace Labyrinth.Player
{
    // All the observed animals share one dynamic draw. Only after picking
    // that draw, match a real vertex of the winning triangle against the
    // same immutable journeys and articulated poses at that frame's clock.
    // Never infer the animal from the nearest home, shadow or range centre.
    public sealed class AtlasWildlife
    {
        readonly WildlifeRoutes journeys;
        readonly WildSupports supports;

        public AtlasWildlife(WildlifeRoutes routes, WildSupports supports = null)
        {
            journeys = routes ?? throw new ArgumentNullException(nameof(routes));
            this.supports = supports;
        }

        public AtlasHit Resolve(AtlasHit hit, V vertex, float clock, float seconds, in WildPassage passage = default,
                                in WildSurface surface = default)
        {
            var skins = new Dictionary<byte, (WildBody Near, WildBody Far, WildBody Tiny)>();
            AnimalSkin.Frame[] posed = Array.Empty<AnimalSkin.Frame>();
            AtlasHit match = hit;
            foreach (var route in journeys.Ranges)
            {
                if (route.HomeStatus != TrailEnd.Resource) continue;
                var species = route.Species;
                float reach = 3 * species.Length;
                if (vertex.X + reach < route.Minimum.X || vertex.X - reach > route.Maximum.X ||
                    vertex.Z + reach < route.Minimum.Z || vertex.Z - reach > route.Maximum.Z) continue;
                for (int j = 0; j < route.Slots; ++j)
                {
                    if (!passage.Observe(route, j, clock, out int member, out var pose)) continue;
                    if (supports != null) pose = supports.Place(route, pose);
                    if ((pose.At - new Point(vertex.X, vertex.Z)).Squared > reach * reach) continue;
                    var fitted = surface.Place(pose, species, seconds, out var floating);
                    var center = new V(fitted.At.X, fitted.Y, fitted.At.Z);
                    if (V.DistanceSquared(vertex, center) > reach * reach) continue;
                    if (!skins.TryGetValue(species.Id, out var cut))
                    {
                        var far = new WildBody(species, false);
                        cut = (new WildBody(species, true), far, far.Silhouette());
                        skins.Add(species.Id, cut);
                    }
                    if (!Contains(cut.Near) && !Contains(cut.Far) &&
                        (cut.Tiny == cut.Far || !Contains(cut.Tiny))) continue;
                    if (match.Colony != 0)
                    {
                        if (match.Colony != route.Index + 1) return hit;
                        // Two overlapping bodies can share a point of contact.
                        // Retain only their common refuge in that case.
                        if (match.Member != member + 1)
                            match = new AtlasHit(hit.World, hit.Y, hit.Surface, hit.Object, hit.Group, match.Colony);
                        continue;
                    }
                    match = new AtlasHit(hit.World, hit.Y, hit.Surface, hit.Object, hit.Group,
                        route.Index + 1, member + 1, pose);

                    bool Contains(WildBody skin)
                    {
                        if (posed.Length < skin.Coat.Length) posed = new AnimalSkin.Frame[skin.Coat.Length];
                        skin.Pose(fitted, seconds, member, posed, 0, floating);
                        for (int i = 0; i < skin.Coat.Length; ++i)
                            if (posed[i].At.Equals(vertex)) return true;
                        return false;
                    }
                }
            }
            return match;
        }
    }
}

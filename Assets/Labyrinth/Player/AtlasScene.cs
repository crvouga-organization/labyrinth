using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.FormattableString;

namespace Labyrinth.Player
{
    // The first eight values are the district vertex material. A tree bole
    // and a short plant can be distinguished by the uploaded detail byte.
    public enum AtlasSurface : byte { Stone, Wood, Metal, Cloth, Leaf, Glass, Water, Earth, Bark, Meadow, Animal }

    public readonly struct AtlasHit
    {
        public readonly Point World;
        public readonly float Y;
        public readonly AtlasSurface Surface;
        public readonly string Object, Group;
        public readonly int Colony, Member;
        public readonly WildPose? Pose;
        public AtlasHit(Point world, float y, AtlasSurface surface, string name, string group = null, int colony = 0,
                        int member = 0, WildPose? pose = null)
        {
            World = world; Y = y; Surface = surface; Object = name; Group = group;
            Colony = colony;
            Member = member; Pose = pose;
        }
    }

    public static partial class AtlasInspector
    {
        // The caller supplies the foremost rendered surface, never a location
        // selected by proximity to a quest or a mechanism. Resolve grouped
        // district meshes against the original chart footprints only on click.
        public static AtlasNote Visible(IIsland island, AtlasHit hit, bool protect,
                                        IReadOnlyList<ActorPose> actors = null)
        {
            var atlas = (island as ILayeredIsland)?.Atlas;
            if (atlas == null) return Read(null, default);
            Point world = hit.World;
            int cell = AtlasProjection.FromScene(island.Frame, world);
            if (cell < 0 || !Rules.Finite(hit.Y)) return Read(atlas, new AtlasAddress(AtlasPage.Land, -1));
            Point geo = island.Frame.ToGeographic(world);
            var ground = island.Sample(world);
            string contact = Invariant($"Hit {geo} m E,N  ·  {hit.Y:F2} m  ·  {hit.Surface}\n") +
                Invariant($"Occupied ground {ground.Y:F2} m  ·  water {ground.Water:F2} m  ·  wear {ground.Wear:P0}");

            AtlasNote Observe(string label, AtlasPage page, Point root, Feature kind = Feature.None,
                              string fact = null, int home = 0, int ordinal = -1)
            {
                Point at = island.Frame.ToGeographic(root);
                int source = SurveyGrid.Index(at);
                if (source < 0) return Read(atlas, new AtlasAddress(page, -1));
                int site = 0;
                if (kind != Feature.None)
                {
                    var sites = AtlasMap.Sites(atlas, page);
                    for (int j = 0; j < sites.Count; ++j)
                    {
                        var s = sites[j];
                        if (s.Kind != kind) continue;
                        if (ordinal > 0) { ordinal--; continue; }
                        if (s.At.Distance(at) > 0.025f) continue;
                        if (home > 0 && s.Subtype != atlas.Wildlife.Homes[home - 1].Species) continue;
                        site = j + 1; source = s.Cell; break;
                    }
                }
                var address = new AtlasAddress(page, source, site, home);
                var note = Measure(atlas, address, protect);
                string details = contact + (fact == null ? "" : "\n" + fact);
                if (kind != Feature.None && site == 0) details += "\nNo matching site record. Local measurements follow.";
                if (site != 0 || home != 0) details += "\n" + note.Heading;
                var links = new List<AtlasLink>(note.Links);
                if (source != cell || page != AtlasPage.Land)
                    links.Add(new AtlasLink("Ground at the hit", new AtlasAddress(AtlasPage.Land, cell), false));
                return new AtlasNote(address, label, details + "\n\n" + note.Text, links);
            }

            if (hit.Colony > 0 && hit.Colony <= atlas.Wildlife.Homes.Count)
            {
                var h = atlas.Wildlife.Homes[hit.Colony - 1];
                string detail = Invariant($"Distance from refuge {geo.Distance(h.Root):F1} m");
                if (hit.Pose is WildPose pose)
                    detail += Invariant($"\nMember {hit.Member}  ·  {pose.Action}  ·  {pose.Support}  ·  {pose.Speed:F2} m/s");
                return Observe(Animal(h.Species), AtlasPage.Wildlife, island.Frame.ToWorld(h.Root),
                    Feature.Colony, detail, hit.Colony);
            }
            string name = hit.Object ?? "";
            if (name == "Wildlife")
                return Observe("Wildlife", AtlasPage.Wildlife, world,
                    fact: "No unique colony match at this observation. Local habitat follows.");
            if (name is "Sheep" or "Hunter" or "Bird" || name.StartsWith("Island traveller ", StringComparison.Ordinal))
            {
                ActorPose? best = null;
                float range = 2.5f;
                if (actors != null)
                    foreach (var actor in actors)
                    {
                        if (!actor.Body.Visible) continue;
                        if (actor.Kind == ActorKind.Resident)
                        {
                            if (!actor.Appearance.HasValue || name != "Island traveller " + actor.Appearance.Value.Face) continue;
                        }
                        else if (actor.Kind.ToString() != name) continue;
                        float d = actor.Body.At.Distance(world);
                        if (d >= range) continue;
                        best = actor; range = d;
                    }
                if (best is ActorPose a)
                {
                    string activity = Invariant($"Body {a.Body.Bottom:F2} m  ·  speed {a.Velocity.Length:F2} m/s  ·  load {a.LoadKg:F1} kg");
                    if (a.Kind == ActorKind.Resident && island is ISettlement town && (uint)a.Id < town.Homes.Count)
                    {
                        var home = town.Homes[a.Id];
                        return Observe($"{home.Work} resident", AtlasPage.Town, home.Bed, Feature.Resident,
                            activity + $"\nHousehold {home.Residents}  ·  work journey {home.WorkMetres} m  ·  trips {home.Trips}");
                    }
                    if (a.Kind == ActorKind.Sheep)
                    {
                        var f = island.Farm;
                        return Observe("Farm sheep", AtlasPage.Town, f.Pasture, Feature.Pasture,
                            activity + Invariant($"\nPasture {f.Pasture.Distance(world):F1} m  ·  water {f.Drink.Distance(world):F1} m") +
                            Invariant($"  ·  shelter {f.Shelter.Distance(world):F1} m from hit"));
                    }
                    return Observe(a.Kind.ToString(), AtlasPage.Wildlife, a.Body.At,
                        fact: activity + "\nLocal habitat only. This actor has no survey colony ID.");
                }
                return Observe("Traveller", AtlasPage.Land, world);
            }

            if (hit.Group == "Wheel")
            {
                string drive = null;
                if (island is ISettlement town)
                {
                    var m = town.Drive;
                    drive = Invariant($"Radius {m.Radius:F2} m  ·  current {m.Flow.Length:F2} m/s  ·  drive {m.RadiansPerSecond:F2} rad/s");
                }
                return Observe("Mill wheel", AtlasPage.Town, island.Port.Wheel, Feature.Mill, drive);
            }
            if (hit.Group == "Landing boat")
                return Observe("Landing boat", AtlasPage.Town, island.Port.Landing, Feature.Landing);

            var works = island.Works;
            switch (name)
            {
                case "Outer shutter": return Aperture(works.Entrance);
                case "Lock": return Aperture(works.Lock);
                case "Return grille": return Aperture(works.Shortcut);
                case "Waterworks": return Aperture(works.Sluice);
                case "Ballast pan": return Observe(name, AtlasPage.Ancients, works.Pan, Feature.Mechanism);
                case "Scale": return Observe(name, AtlasPage.Ancients, works.Plate, Feature.Mechanism);
                case "Return lever": return Observe(name, AtlasPage.Ancients, works.Latch, Feature.Mechanism);
                case "Coffer":
                case "Hinged hood": return Observe(name, AtlasPage.Ancients, works.Chest, Feature.Treasure);
                case "Cask":
                case "Ballast":
                    Point origin = name == "Cask" ? works.Barrel : works.Ballast;
                    if (!protect || origin.Distance(world) < 0.75f)
                        return Observe(name, AtlasPage.Ancients, origin, Feature.Mechanism,
                            Invariant($"Installed position · {origin.Distance(world):F2} m from the hit"));
                    return Observe(name, AtlasPage.Land, world, fact: "Mobile object · support at its current position.");
                case "Spear":
                case "Crew arms":
                case "Tideglass":
                case "Apple": return Observe(name, AtlasPage.Land, world, fact: "Mobile object · support at its current position.");
            }
            AtlasNote Aperture(Portal portal) => Observe(name, AtlasPage.Ancients, portal.Center, Feature.Gate,
                Invariant($"Clear span {2 * portal.HalfWidth:F2} m  ·  sill {portal.Base:F2} m"));

            if (hit.Surface == AtlasSurface.Water)
            {
                foreach (var pool in atlas.Ruins.Sites)
                {
                    if (pool.Kind != Feature.Flood || MathF.Abs(hit.Y - pool.Y - pool.Height) > 0.15f) continue;
                    Point d = geo - pool.At;
                    if (MathF.Abs(d.Dot(pool.Direction)) <= pool.Radius && MathF.Abs(d.Dot(pool.Direction.Right)) <= pool.Radius)
                        return Observe("Flooded floor", AtlasPage.Ruins, island.Frame.ToWorld(pool.At), pool.Kind);
                }
                foreach (var site in atlas.Land.Sites)
                    if (site.Kind == Feature.Spring && site.At.Distance(geo) <= site.Radius &&
                        MathF.Abs(hit.Y - site.Y) < site.Height + 0.25f)
                        return Observe("Spring", AtlasPage.Land, island.Frame.ToWorld(site.At), site.Kind);
                return Observe("Water surface", AtlasPage.Land, world);
            }
            if (hit.Surface is AtlasSurface.Bark or AtlasSurface.Wood)
                foreach (var log in atlas.Ruins.Sites)
                {
                    if (log.Kind != Feature.FallenTree) continue;
                    if (LogCrossing.Lodged(log))
                    {
                        var stem = new LogCrossing(log, island.Frame, atlas.Plants.Sites[log.Parent - 1]);
                        if (stem.Blocks(world, hit.Y - .035f, world, hit.Y + .035f, .035f, 0))
                            return Observe("Fallen tree", AtlasPage.Ruins, stem.Center, log.Kind);
                        continue;
                    }
                    Point d = geo - log.At;
                    if (MathF.Abs(d.Dot(log.Direction)) <= log.Radius &&
                        MathF.Abs(d.Dot(log.Direction.Right)) <= log.Height * 0.5f + 0.1f &&
                        MathF.Abs(hit.Y - ground.Y) < log.Height + 0.25f)
                        return Observe("Fallen tree", AtlasPage.Ruins, island.Frame.ToWorld(log.At), log.Kind);
                }
            if (hit.Surface is AtlasSurface.Leaf or AtlasSurface.Meadow)
            {
                // Small plants and the tree behind them can share a cell.
                // Use the exposed flower head or a surviving climbing root
                // before considering a whole crown. A soil cohort alone
                // does not prove an individual survived town clearance.
                if (PlantSupport.VisibleFlower(island, atlas, cell, out var flower))
                {
                    PlantSupport.Bloom(flower, out Point tip, out float pollen);
                    if (geo.Distance(tip) <= 0.18f && MathF.Abs(hit.Y - pollen) <= 0.15f)
                        return Observe(Plant(flower.Subtype), AtlasPage.Regrowth, island.Frame.ToWorld(flower.At),
                            fact: Invariant($"Near flower head at rest · {pollen:F2} m  ·  nectar {atlas.Regrowth[cell].Nectar}/255"));
                }
                var growth = atlas.Regrowth[cell];
                if (growth.Climber != 0 && PlantSupport.Remaining(growth.Cover, atlas.Town[cell]) != 0)
                    foreach (var vine in atlas.Regrowth.Sites)
                    {
                        if (vine.Kind != Feature.Vine || vine.Cell != cell || vine.Subtype != growth.Climber ||
                            hit.Y < vine.Y - 0.12f || hit.Y > vine.Y + vine.Height + 0.18f ||
                            geo.Distance(vine.At) > vine.Radius + 0.20f) continue;
                        Point root = island.Frame.ToWorld(vine.At);
                        if (vine.Parent == 0)
                        {
                            bool standing = false;
                            foreach (var tree in island.Trees)
                                if (tree.At.Distance(root) <= 0.025f) { standing = true; break; }
                            if (!standing) continue;
                        }
                        return Observe(Plant(vine.Subtype), AtlasPage.Regrowth, root, Feature.Vine,
                            Invariant($"Closest climbing root · {geo.Distance(vine.At):F2} m horizontally"));
                    }
            }
            if (hit.Surface is AtlasSurface.Bark or AtlasSurface.Leaf)
            {
                int nearest = -1;
                float best = float.PositiveInfinity;
                for (int i = 0; i < island.Trees.Count; ++i)
                {
                    var stem = island.Trees[i];
                    float d = stem.At.Distance(world);
                    if (d > stem.Height * 0.55f + 0.45f || d >= best) continue;
                    float y = hit.Y - island.Sample(stem.At).Y;
                    if (y < -0.6f || y > 1.3f * stem.Height || (hit.Surface == AtlasSurface.Leaf && y < 0.18f * stem.Height)) continue;
                    nearest = i; best = d;
                }
                if (nearest >= 0)
                {
                    var tree = island.Trees[nearest];
                    return Observe($"Standing tree {nearest + 1}", AtlasPage.Regrowth, tree.At, Feature.Tree,
                        Invariant($"Closest stem {best:F2} m from hit  ·  chart height {tree.Height:F2} m"));
                }
            }
            // Crops and pasture are later than the plant community. A
            // cultivated site owns only the part within its measured reach.
            if (hit.Surface is AtlasSurface.Earth or AtlasSurface.Meadow or AtlasSurface.Leaf)
            {
                foreach (var crop in atlas.Town.Sites)
                {
                    if (crop.Kind is not (Feature.Garden or Feature.Field or Feature.Pasture)) continue;
                    Point d = geo - crop.At;
                    if (crop.Kind == Feature.Field)
                    {
                        if (MathF.Abs(d.Dot(crop.Direction)) > crop.Radius ||
                            MathF.Abs(d.Dot(crop.Direction.Right)) > 1.5f) continue;
                    }
                    else if (d.Length > crop.Radius) continue;
                    if (hit.Y > crop.Y + crop.Height + 0.65f) continue;
                    return Observe(crop.Kind.ToString(), AtlasPage.Town, island.Frame.ToWorld(crop.At), crop.Kind);
                }
            }
            if (hit.Surface is AtlasSurface.Meadow or AtlasSurface.Leaf or AtlasSurface.Bark)
                return Observe("Plant community", AtlasPage.Regrowth, world);

            var relief = IslandRelief.For(island);
            if (hit.Surface != AtlasSurface.Earth)
            {
                var harbor = island.Port.Harbor;
                if (harbor.OnShip(world)) return Observe("Home ship", AtlasPage.Town, harbor.Ship, Feature.Ship);
                if (harbor.OnPier(world)) return Observe("Landing", AtlasPage.Town, harbor.Landing, Feature.Landing);
                if (island.Port.Bridge.Contains(world, 0.35f) &&
                    MathF.Abs(hit.Y - island.Port.Bridge.Top) < 1.8f)
                    return Observe("Bridge", AtlasPage.Town, island.Port.Bridge.Center, Feature.Bridge);
                if (world.Distance(island.Farm.Shelter) < 2.5f && hit.Y - ground.Y < 3)
                    return Observe("Animal shelter", AtlasPage.Town, island.Farm.Shelter, Feature.Workshop);
                if (world.Distance(island.Port.Counter) < 0.8f && hit.Y - ground.Y < 1.5f)
                    return Observe("Trading counter", AtlasPage.Town, island.Port.Counter, Feature.Shop);
                foreach (var slab in relief.Masonry)
                {
                    if (!slab.Contains(world, 0.08f) || hit.Y < slab.Bottom - 0.1f || hit.Y > slab.Top + 0.1f) continue;
                    return Observe(slab.Kind.ToString(), slab.Kind == Feature.Roof ? AtlasPage.Ruins : AtlasPage.Ancients,
                        slab.Center, slab.Kind, Invariant($"Bottom {slab.Bottom:F2} m  ·  top {slab.Top:F2} m"));
                }
                for (int i = 0; i < island.Plots.Count; ++i)
                {
                    var p = island.Plots[i];
                    if (!p.Walls.Contains(world, 1.2f) || hit.Y > p.Walls.Top + 3) continue;
                    return Observe($"{p.Use} plot {i + 1}", AtlasPage.Town, p.Walls.Center, Feature.House,
                        Invariant($"Footprint {p.Walls.Half.X * 2:F1} × {p.Walls.Half.Z * 2:F1} m  ·  top {p.Walls.Top:F2} m"));
                }
                var walls = island.FittedWalls();
                for (int i = 0; i < walls.Count; ++i)
                {
                    var wall = walls[i];
                    float head = walls.Profile(i).Head(world);
                    if (!wall.Contains(world, 0.4f) || hit.Y > head + 0.8f) continue;
                    string size = Invariant($"Footprint {wall.Half.X * 2:F2} × {wall.Half.Z * 2:F2} m  ·  fitted top {head:F2} m");
                    Point centre = island.Frame.ToGeographic(wall.Center);
                    foreach (var aged in atlas.Ruins.Sites)
                        if (aged.Kind is Feature.Ruin or Feature.Rubble && aged.At.Distance(centre) <= 0.025f)
                            return Observe($"{aged.Kind} · wall {i + 1}", AtlasPage.Ruins, wall.Center, aged.Kind, size);
                    return Observe($"Wall {i + 1}", AtlasPage.Ancients, wall.Center, Feature.Wall, size, ordinal: i);
                }
                if (world.Distance(island.Port.Beacon) < 5)
                    return Observe("Light tower", AtlasPage.Town, island.Port.Beacon, Feature.Beacon);
                if (world.Distance(island.Port.Well) < 2)
                    return Observe("Well", AtlasPage.Town, island.Port.Well, Feature.Well);
            }
            // Mounted relief already excludes quarried rock and missing
            // roofs. Repeating the raw land inventory would resurrect both.
            if (hit.Surface is AtlasSurface.Stone or AtlasSurface.Earth)
            {
                foreach (var cave in relief.Caves)
                    if (cave.Contains(world, -0.08f) && hit.Y <= cave.Floor + cave.Height + 0.1f)
                        return Observe("Cavern", AtlasPage.Land, cave.Mouth, Feature.Cavern,
                            Invariant($"Depth {cave.Depth:F2} m  ·  floor {cave.Floor:F2} m"));
                foreach (var rock in relief.Rocks)
                {
                    if (!rock.Contains(world, 0.08f) || hit.Y > rock.Top + 0.1f) continue;
                    float foot = rock.Joints == null ? rock.Base : island.Sample(world).Y;
                    if (hit.Y < foot - 0.1f) continue;
                    for (int i = 0; i < atlas.Land.Sites.Count; ++i)
                    {
                        var site = atlas.Land.Sites[i];
                        if (site.Kind is Feature.Boulder or Feature.Outcrop && atlas.Exposed(i) &&
                            rock.Center.Equals(island.Frame.ToWorld(site.At)))
                            return Observe(site.Kind.ToString(), AtlasPage.Land, rock.Center, site.Kind);
                    }
                }
            }

            // Spans are stored by their midpoints. Never use the radius
            // as a circular search area or identify a road by its terminus.
            foreach (var s in atlas.Ancients.Sites)
            {
                Point offset = geo - s.At;
                if (s.Kind is Feature.Road or Feature.Stair or Feature.Causeway)
                {
                    float along = offset.Dot(s.Direction), across = offset.Dot(s.Direction.Right);
                    if (MathF.Abs(along) > s.Radius + 0.1f) continue;
                    if (ground.Wear <= 0 || MathF.Abs(across) > (s.Kind == Feature.Road ? 1.6f : 2.25f) ||
                        MathF.Abs(hit.Y - (s.Y + along * s.Subtype * 0.005f)) > 0.5f) continue;
                    foreach (var aged in atlas.Ruins.Sites)
                        if (aged.Kind == s.Kind && aged.At.Equals(s.At))
                            return Observe($"Weathered {s.Kind}", AtlasPage.Ruins, island.Frame.ToWorld(s.At), aged.Kind);
                }
                else if (s.Kind == Feature.Cistern)
                {
                    if (hit.Surface != AtlasSurface.Stone || offset.Length > s.Radius ||
                        hit.Y < s.Y || hit.Y > s.Y + s.Height) continue;
                }
                else continue;
                return Observe($"Ancient {s.Kind}", AtlasPage.Ancients, island.Frame.ToWorld(s.At), s.Kind);
            }

            if (ground.Wear > 0) return Observe("Occupied surface", AtlasPage.Town, world);
            return Observe(name.StartsWith("District ", StringComparison.Ordinal) ? "District surface" : name, AtlasPage.Land, world);
        }
    }
}

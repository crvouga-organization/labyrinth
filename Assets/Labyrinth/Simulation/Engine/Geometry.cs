using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;

namespace Labyrinth.Simulation
{
    internal sealed partial class VoyagePhysicsSystem
    {
        Entity Static(BlobAssetReference<Collider> shape, float3 center, Support support, bool streamed = false)
        {
            if (!streamed) permanent.Add(shape);
            Entity entity = EntityManager.CreateEntity(typeof(LocalTransform), typeof(PhysicsWorldIndex),
                                                       typeof(PhysicsCollider));
            EntityManager.SetComponentData(entity, LocalTransform.FromPosition(center));
            EntityManager.SetComponentData(entity, new PhysicsCollider { Value = shape });
            bearings.Add(entity, support);
            return entity;
        }

        void Slab(Point p, Point half, float top, float height, Support surface, uint layer = Masonry, float yaw = 0)
        {
            Static(Box(new float3(2 * half.X, height, 2 * half.Z), layer, yaw: yaw),
                   At(p, top - height / 2), surface);
        }

        void InstallBridgeTimber(BridgeTimber timber)
        {
            var box = new BoxGeometry
            {
                Size = new float3(timber.Size.X, timber.Depth, timber.Size.Z),
                Orientation = timber.Size.X > timber.Size.Z
                    ? quaternion.RotateZ(timber.Pitch) : quaternion.RotateX(-timber.Pitch),
                BevelRadius = 0
            };
            Static(BoxCollider.Create(box, Filter(Masonry), SurfaceMaterial(.75f)),
                   At(timber.Center, (timber.Bottom + timber.Top) / 2), Support.Other);
        }

        void InstallWell(Wellhead well)
        {
            Static(Cylinder(Wellhead.Radius, Wellhead.Cap - Wellhead.Foot, Masonry),
                   At(well.Center, well.Base + (Wellhead.Foot + Wellhead.Cap) / 2), Support.Other);
            Slab(well.Center, new Point(Wellhead.HalfSpan, Wellhead.Drum), well.Base + Wellhead.Axle + Wellhead.Drum,
                 2 * Wellhead.Drum, Support.Other);
            var post = new Point(Wellhead.PostHalf, Wellhead.PostHalf);
            float angle = MathF.Atan2(Wellhead.Rise, Wellhead.Run);
            float length = MathF.Sqrt(Wellhead.Run * Wellhead.Run + Wellhead.Rise * Wellhead.Rise);
            for (int side = -1; side <= 1; side += 2)
            {
                Slab(well.Post(side), post, well.Base + Wellhead.PostTop, Wellhead.PostTop, Support.Other);
                var roof = BoxCollider.Create(new BoxGeometry
                {
                    Orientation = quaternion.RotateZ(-side * angle),
                    Size = new float3(length, Wellhead.Thickness * MathF.Cos(angle), Wellhead.RoofDepth)
                }, Filter(Masonry), SurfaceMaterial(.75f));
                Static(roof, At(well.Center + new Point(side * Wellhead.RoofX, 0), well.Base + Wellhead.RoofY),
                       Support.Other);
            }
        }

        readonly DeferredSolids deferred = new DeferredSolids();

        void InstallShore(MotionFrame start)
        {
            InstallRelief();
            var well = new Wellhead(island);
            deferred.InstallWhenClear(start, frame => frame.Occupied(well), () => InstallWell(well));
            foreach (var part in MillShaft.Contacts(island))
            {
                Block box = part.Box;
                deferred.InstallWhenClear(start, frame => frame.Occupied(box.Center, box.Half, part.Bottom, box.Top),
                    () => Slab(box.Center, box.Half, box.Top, box.Top - part.Bottom, Support.Other));
            }
            InstallFarm(start);
            var stand = TradeStand.Fit(island);
            if (stand.Installed(island))
            {
                var table = stand.Table;
                float baseY = stand.Floor(island, table.Center);
                float top = stand.Level(island) + TradeStand.Eave;
                void Install()
                {
                    var half = new Point(TradeStand.PostHalf, TradeStand.PostHalf);
                    Slab(table.Center, table.Half, baseY + table.Top, table.Top + .5f, Support.Other);
                    for (int i = -1; i <= 1; i += 2)
                    {
                        Point post = stand.Post(i);
                        Slab(post, half, top, top - stand.Floor(island, post) + .3f, Support.Other);
                    }
                }
                if (stand.Exchange)
                    deferred.InstallWhenClear(start, f => f.Occupied(table.Center, table.Half, baseY - .5f, top), Install);
                else Install();
            }
            // A plot is an envelope with a surveyed doorway. If a chart also lists
            // that exact envelope among static solids, install its perimeter only once.
            var plots = new HashSet<Block>();
            foreach (Plot plot in island.Plots)
                if (plots.Add(plot.Walls)) House(plot);
            foreach (Block wall in island.FittedWalls())
            {
                if (plots.Contains(wall)) continue;
                Slab(wall.Center, wall.Half, wall.Top, MathF.Max(1, wall.Top + 64), Support.Other);
            }
            Block bridge = island.Port.Bridge;
            if (bridge.Half.X > 0 && bridge.Half.Z > 0)
            {
                Slab(bridge.Center, bridge.Half, bridge.Top, 0.24f, Support.Bridge, Deck);
                BridgeContacts.Bind(island, start, deferred, InstallBridgeTimber);
            }
            Works w = island.Works;
            Slab(w.Pan, new Point(Mechanics.PanHalf, Mechanics.PanHalf),
                w.Lock.Base + Mechanics.PanLip, 0.16f, Support.Pan);
            Slab(w.Plate, new Point(Mechanics.PlateHalf, Mechanics.PlateHalf),
                island.Sample(w.Plate).Y + Mechanics.PanLip, 0.16f, Support.Plate);
            foreach (Bole tree in Bole.Of(island, start.Woods))
            {
                int2 key = Tile(tree.At);
                if (!groves.TryGetValue(key, out var stems)) groves.Add(key, stems = new List<Bole>());
                stems.Add(tree);
            }
            InstallQuay(start);
        }

        void House(Plot plot)
        {
            Block b = plot.Walls;
            if (Interior.AtPlot(island, b, out var room))
            {
                OccupiedHouse(plot, room);
                return;
            }
            Point door = plot.Door - b.Center;
            bool end = MathF.Abs(MathF.Abs(door.Z) - b.Half.Z) <= MathF.Abs(MathF.Abs(door.X) - b.Half.X);
            const float wall = 0.09f, halfDoor = 0.72f;
            float height = MathF.Max(1, b.Top + 64);
            for (int face = 0; face < 4; face++)
            {
                bool alongX = face < 2;
                float side = (face & 1) == 0 ? -1 : 1;
                float half = alongX ? b.Half.X : b.Half.Z;
                float wallAt = side * ((alongX ? b.Half.Z : b.Half.X) - wall);
                void Section(float from, float to)
                {
                    if (to - from <= 0.01f) return;
                    float middle = (from + to) / 2, length = (to - from) / 2;
                    Point q = alongX ? new Point(middle, wallAt) : new Point(wallAt, middle);
                    Point extent = alongX ? new Point(length, wall) : new Point(wall, length);
                    Slab(b.Center + q, extent, b.Top, height, Support.Other);
                }
                if (alongX != end || (alongX ? door.Z : door.X) * side <= 0) Section(-half, half);
                else
                {
                    float cut = Rules.Clamp(alongX ? door.X : door.Z, -half, half);
                    Section(-half, cut - halfDoor);
                    Section(cut + halfDoor, half);
                }
            }
        }

        void InstallHarbor(Harbor h)
        {
            Slab(h.Landing - new Point(0, Harbor.PierLength / 2),
                new Point(Harbor.PierHalfWidth, Harbor.PierLength / 2), Harbor.Deck, 1.94f, Support.Pier, Deck);
            Slab(h.Ship, new Point(3.25f, Harbor.ShipHalfLength), Harbor.Deck, 1.94f, Support.Ship, Deck);
            Static(Cylinder(Mechanics.CradleRadius, Harbor.Lip, Deck),
                   At(h.Cradle, Harbor.Deck + Harbor.Lip / 2), Support.Cradle);
            void Fitting(float x, float z, float a, float c, float y) =>
                Slab(h.Ship + new Point(x, z), new Point(a, c), Harbor.Deck + y, y, Support.Other);
            Fitting(0, -8.42f, 1.91f, 1.56f, 2.46f);
            Fitting(-2.46f, 3.35f, 0.37f, 1.94f, 1.56f);
            Fitting(0, 0.85f, 0.25f, 0.25f, 11.95f);
            Fitting(0, -4.65f, 0.29f, 0.29f, 14.15f);
            Fitting(-2.31f, -1.85f, 0.54f, 1.72f, 1.23f);
            Fitting(2.31f, -1.15f, 0.54f, 1.54f, 1.03f);
            Fitting(0, -Harbor.ShipHalfLength + 0.08f, Harbor.Beam(-Harbor.ShipHalfLength), 0.08f, 0.94f);
            // Fill outboard corners of the rectangular deck up to the measured rail.
            for (float z = -Harbor.ShipHalfLength; z < Harbor.ShipHalfLength; z += 0.5f)
            {
                float inside = MathF.Min(Harbor.Beam(z), Harbor.Beam(z + 0.5f)) - 0.16f;
                float x = (3.25f + inside) / 2;
                Fitting(x, z + 0.25f, 3.25f - x, 0.25f, 0.94f);
                Fitting(-x, z + 0.25f, 3.25f - x, 0.25f, 0.94f);
            }

            FixtureBody(Box(new float3(2 * Harbor.BoatHalfWidth, 1.94f, 2 * Harbor.BoatHalfLength), Deck),
                        new float3(0, -0.97f, 0), false, Support.Boat);
            FixtureBody(Cylinder(0.172f, 4.2f, Deck), new float3(-1.12f, 2.1f, -3.15f), false);
            for (int side = -1; side <= 1; side += 2)
                FixtureBody(Box(new float3(0.11f, 0.36f, 2 * Harbor.BoatHalfLength - 0.5f), Deck),
                            new float3(side * (Harbor.BoatHalfWidth - 0.055f), 0.18f, 0), false);
        }

        void InstallCoffer()
        {
            Point chest = island.Works.Chest, half = Chest.Half;
            Point forward = island.Works.Sluice.Outward;
            chestOrientation = quaternion.RotateY(forward.Yaw);
            float y = island.Sample(chest).Y;
            const float wall = Chest.Wall, rim = Chest.Rim, crown = Chest.Crown;
            hinge = At(Chest.Hinge(island.Works), y + rim);
            Slab(chest, half, y + Chest.Rest, Chest.Rest, Support.Chest, yaw: forward.Yaw);
            FixtureBody(Box(new float3(2 * half.X, wall, 2 * half.Z), Lid),
                        new float3(0, crown - rim - wall / 2, -half.Z), true);
            // Front, back and sides of both halves keep the one body inside while shut.
            void Board(Point offset, Point extent)
            {
                Point p = chest + forward.Right * offset.X + forward * offset.Z;
                Slab(p, extent, y + rim, rim, Support.Chest, yaw: forward.Yaw);
                float height = crown - rim - wall;
                FixtureBody(Box(new float3(2 * extent.X, height, 2 * extent.Z), Lid),
                    new float3(offset.X, height / 2, offset.Z - half.Z), true);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                Board(new Point(side * (half.X - wall / 2), 0), new Point(wall / 2, half.Z));
                Board(new Point(0, side * (half.Z - wall / 2)), new Point(half.X - wall, wall / 2));
            }
        }
    }
}

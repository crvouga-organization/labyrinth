using System;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class DistrictChecks
    {
        // Include an empty mill. A shutter on a vacant wall can foul the
        // drive just as easily as a window in a newly occupied one.
        internal static void DriveWall(ISettlement town, Workshop workshop)
        {
            var shaft = MillShaft.For(town);
            if (!shaft.Connected) return;
            for (int i = 0; i < town.Plots.Count; i++)
            {
                var plot = town.Plots[i];
                if (plot.Use != Trade.Mill) continue;
                workshop.House(plot, i);
                var house = workshop.Take();
                CheckMesh(house);
                // Project each face of the mill onto the cross section.
                // A whole panel can span the spindle without a single
                // vertex inside it. Check the triangle and its edges.
                const float radius = MillShaft.SleeveRadius * .965f; // inside the twelve flats
                float Depth(Vertex v) => (v.X - shaft.Wall.X) * shaft.Axis.X;
                Point End(Vertex v) => new Point(v.Z - shaft.Wall.Z, v.Y - shaft.Axle);
                static bool Hits(Point a, Point b)
                {
                    Point d = b - a;
                    float t = d.Squared == 0 ? 0 : Rules.Clamp(-a.Dot(d) / d.Squared, 0, 1);
                    return (a + d * t).Squared < radius * radius;
                }
                var f = house.Indices;
                var v = house.Vertices;
                for (int k = 0; k < f.Length; k += 3)
                {
                    Vertex p = v[f[k]], q = v[f[k + 1]], r = v[f[k + 2]];
                    float start = MathF.Min(Depth(p), MathF.Min(Depth(q), Depth(r)));
                    float end = MathF.Max(Depth(p), MathF.Max(Depth(q), Depth(r)));
                    if (start > (shaft.Bearing ? MillShaft.Front : shaft.Inset) || end < -.6f) continue;
                    Point a = End(p), b = End(q), c = End(r);
                    float e = a.Right.Dot(b), g = b.Right.Dot(c), h = c.Right.Dot(a);
                    bool covers = e > 0 && g > 0 && h > 0 || e < 0 && g < 0 && h < 0;
                    if (covers || Hits(a, b) || Hits(b, c) || Hits(c, a))
                        Require(false, $"Drive occluded on {town.Seed} at {a} {b} {c}, depth {start}..{end}");
                }
                foreach (ref readonly var vertex in house.Vertices.AsSpan())
                {
                    float projection = (shaft.Wall.X - vertex.X) * shaft.Axis.X;
                    float height = vertex.Y - shaft.Floor;
                    if (height < .76f || height > 2.04f || projection < .1f || projection > .56f) continue;
                    Require(MathF.Abs(vertex.Z - shaft.Wall.Z) > MillShaft.HalfWidth,
                            $"Window projects into the drive at {town.Seed}, mill {i}");
                }
            }
        }

        // A good contact ray alone misses the scales which once cut
        // across the builder's eyes on island 7. Sweep a face-sized box
        // through the actual triangles between the two standing points.
        static void CounterView(Chunk batch, ServiceBay bay, string tag)
        {
            var side = bay.Facing.Right;
            float depth = bay.Host.Distance(bay.Caller);
            Point Offset(Vertex v) => new Point(v.X, v.Z) - bay.Host;
            static bool Outside(float a, float b, float c, float low, float high) =>
                a < low && b < low && c < low || a > high && b > high && c > high;
            var f = batch.Indices;
            var v = batch.Vertices;
            for (int j = 0; j < f.Length; j += 3)
            {
                Vertex a = v[f[j]], b = v[f[j + 1]], c = v[f[j + 2]];
                if (Outside(a.Y, b.Y, c.Y, bay.Floor + 1.36f, bay.Floor + 1.76f)) continue;
                Point p = Offset(a), q = Offset(b), r = Offset(c);
                if (Outside(p.Dot(side), q.Dot(side), r.Dot(side), -.155f, .155f)) continue;
                if (!Outside(p.Dot(bay.Facing), q.Dot(bay.Facing), r.Dot(bay.Facing), 0, depth))
                    throw new InvalidOperationException($"Stock covers the seller's face at {tag}, {p}, " +
                        $"heights {a.Y - bay.Floor:F3}, {b.Y - bay.Floor:F3}, {c.Y - bay.Floor:F3} m");
            }
        }

        internal static int Fittings(ISettlement town)
        {
            var workshop = new Workshop(town);
            DriveWall(town, workshop);
            var market = Market.For(town);
            int most = 0;
            for (int i = 0; i < town.Homes.Count; ++i)
            {
                if (!Interior.TryGet(town, i, out Interior room)) continue;
                var home = town.Homes[i];
                var role = market.Role(i);
                Block shell = town.Plots[home.Plot].Walls;
                string tag = $"seed {town.Seed} home {i} {role}";
                // Drop the roof to its lowest legal plate. The cut board
                // still needs timber behind it, a clear cap and a full door.
                const float low = 2.61f;
                workshop.ShopBoard(room, low, 0x368681, .35f);
                var sign = workshop.Take();
                bool shop = ServiceBay.TryGet(town, i, out _);
                Require((sign.Indices.Length > 0) == shop, $"Wrong service sign at {tag}");
                if (shop)
                {
                    CheckMesh(sign);
                    bool fixedToLintel = false;
                    foreach (ref readonly var v in sign.Vertices.AsSpan())
                    {
                        Point at = new Point(v.X, v.Z) - home.Door;
                        float d = at.Dot(home.Outward), h = v.Y - home.Sill;
                        Require(MathF.Abs(at.Dot(home.Outward.Right)) <= .60f &&
                                d > .15f && d < .30f && h > 2.18f && h <= low - .259f,
                                $"Sign reaches the roof, jamb or opening at {tag}");
                        if (d < .174f && h <= 2.346f) fixedToLintel = true;
                    }
                    Require(fixedToLintel, $"Sign misses its lintel at {tag}");
                }
                const float height = 2.395f;
                Chunk Fit(Residence h, float eave = height)
                {
                    workshop.Furnish(h, room, role, eave, 0xe2b782, 0x348387);
                    return workshop.Take();
                }
                Chunk batch = Fit(home);
                CheckMesh(batch);
                if (shop) CounterView(batch, room.Service, tag);
                if (shop && room.RangeSide != 0 && room.Cupboard.Face.Equals(room.Outward))
                {
                    // 90 to 120 mm behind the pipe axis. A shelf once
                    // projected through it on the outfitter's rear wall.
                    Require(!Obstruction(batch, room.Flue, room.Outward, .31f, -.12f, -.09f,
                                         room.Floor + .99f, room.Floor + 1.12f),
                            $"Shop stock against the stove pipe at {tag}");
                }
                var surfaces = DistrictPanels.Fit(batch);
                int panes = 0;
                foreach (byte corner in surfaces)
                    if ((corner & 60) == DistrictPanels.Pane) panes++;
                Require(panes >= 24 && panes % 8 == 0 && Lamps(new[] { batch }).Length == 1,
                        $"Missing glazing or a light split at {tag}");
                int cost = batch.Indices.Length / 3;
                most = Math.Max(cost, most);
                Require(cost <= 3600 && batch.Vertices.Length <= 7400 && batch.LeafFlex.Length == 0,
                        $"Room budget exceeded at {tag} with {cost} triangles, {batch.Vertices.Length} vertices");
                bool pillow = false, glass = false;
                int wetCorners = 0;
                foreach (ref readonly var vertex in batch.Vertices.AsSpan())
                {
                    Point p = new Point(vertex.X, vertex.Z);
                    if (!shell.Contains(p, .001f) || vertex.Y < room.Sill || vertex.Y > room.Sill + height + .001f)
                        throw new InvalidOperationException($"Furnishing outside shell at {p} {vertex.Y} for {tag}");
                    if (p.Distance(room.Pillow) < .001f && MathF.Abs(vertex.Y - room.PillowY) < .001f)
                        pillow = true;
                    if (vertex.Material == 5) glass = true;
                    if (vertex.Material == Finishes.StillWater)
                    {
                        var corner = new DistrictCorner(vertex,null,0,false);
                        var trough = room.Service.Grindstone;
                        Require(trough.Length > 0 && trough.On(room.Floor).Contains(p) &&
                                vertex.Y < room.Floor + trough.Height && vertex.NY > .99f &&
                                corner.Material == 2 && corner.Detail == DistrictPanels.Rill && corner.Pigment == 0,
                                $"Lost or luminous grindstone bath at {tag}");
                        wetCorners++;
                    }
                    float d = (p - home.Door).Dot(-home.Outward);
                    float x = MathF.Abs((p - home.Door).Dot(home.Outward.Right));
                    if (d > 0 && d < 1.9f && x < Interior.HalfOpening &&
                        vertex.Y > room.Floor + .025f && vertex.Y < room.Floor + 1.78f)
                        throw new InvalidOperationException($"Obstructed entrance at {p} for {tag}");
                }
                Require(wetCorners == (room.Service.Grindstone.Length > 0 ? 4 : 0), $"Missing bath surface at {tag}");
                Require(glass && pillow && Same(batch, Fit(home)), $"Missing light, pillow, or unstable room at {tag}");

                // Top edges on both sides of the serving run and every
                // trestle must be the edges that stop a walking sailor.
                foreach (var fit in room.PublicFittings())
                {
                    if (fit.Equals(room.Hearth) || fit.Equals(room.BedCurtain)) continue;
                    foreach (int dx in new[] { -1, 1 })
                    foreach (int dz in new[] { -1, 1 })
                    {
                        var block = fit.On(room.Floor);
                        var corner = block.Center + new Point(dx * block.Half.X, dz * block.Half.Z);
                        Require(Array.Exists(batch.Vertices, v =>
                            new Point(v.X, v.Z).Distance(corner) < .001f && MathF.Abs(v.Y - block.Top) < .001f),
                            $"Serving furniture separated from its contact at {corner} on {tag}");
                    }
                }

                // A sailor can share a fisher's old charter. Change only
                // the workshop record and check for a different set of
                // tools without disturbing the aperture or the mattress.
                if (role == MarketRole.Fisher)
                {
                    workshop.Furnish(home, room, MarketRole.Sailor, height, 0xe2b782, 0x348387);
                    var sail = workshop.Take();
                    Require(sail.Indices.Length != batch.Indices.Length && Same(batch, Fit(home)),
                            $"Identical sail loft and net frame at {tag}");
                }

                // Empty both shelves. Change only the stocks. Also test
                // maximum storage with the same household in a good year.
                Residence Stock(ushort sacks, byte shortfall = 0) => new Residence(home.Plot, home.Approach, home.Door, home.Outward, home.Bed,
                    home.Sill, home.Floor, home.Work, home.Workplace, home.Founded, home.Residents,
                    home.WorkMetres, home.Income, shortfall, sacks, home.Trips);
                var bare = Stock(0, home.Shortfall);
                var empty = Fit(bare);
                var enough = home.Shortfall == 0 ? empty : Fit(Stock(0));
                var full = Fit(Stock((ushort)(2 * home.Residents)));
                const int sackFaces = 54;
                Require(batch.Indices.Length - empty.Indices.Length == home.Stores * sackFaces * 3 &&
                        full.Indices.Length - enough.Indices.Length == 2 * home.Residents * sackFaces * 3 &&
                        empty.Vertices.Length > 0 && new Interior(bare, shell).Cupboard.Equals(room.Cupboard),
                        $"Store balance or supports changed at {tag}");
                Require(full.Indices.Length <= 3600 * 3 && full.Vertices.Length <= 7400,
                        $"Full shelves exceed room budget at {tag} with {full.Indices.Length / 3} triangles");
                if (room.Hearth.Length > 0)
                {
                    var lot = town.Plots[home.Plot];
                    var face = new Workshop.Frontage(town, lot, role, false, 0xe2b782, 0x348387, 0, home);
                    float eave = face.Plate(shell.Top - home.Sill, MathF.Min(shell.Half.X, shell.Half.Z), true);
                    var hall = Fit(Stock((ushort)(2 * home.Residents)), eave);
                    CheckMesh(hall);
                    if (shop) CounterView(hall, room.Service, tag);
                    int lights = Array.FindAll(DistrictPanels.Fit(hall),
                        corner => (corner & 60) == DistrictPanels.Pane).Length;
                    int triangles = hall.Indices.Length / 3;
                    most = Math.Max(most, triangles);
                    Require(lights == panes + 6 * 8 && triangles <= 3600 && hall.Vertices.Length <= 7400 &&
                            Lamps(new[] { hall }).Length == 1,
                            $"High hall exceeds its lighting or mesh budget at {tag}, {lights} pane corners, " +
                            $"{triangles} triangles, {hall.Vertices.Length} vertices");
                    if (room.Loft.Built)
                    {
                        var loft = room.Loft;
                        workshop.GalleryFrame(loft, face.Frame, face.Paint);
                        var frame = workshop.Take();
                        CheckMesh(frame);
                        Require(frame.Indices.Length <= 1800 * 3 && frame.Vertices.Length <= 3800,
                                $"Gallery framing at {tag} costs {frame.Indices.Length / 3} triangles, {frame.Vertices.Length} vertices");
                        var lamps = Lamps(new[] { frame });
                        Require(lamps.Length == 1 && lamps[0].Y > loft.Level + InnLoft.Guard &&
                                lamps[0].Y < loft.Tie &&
                                !loft.OnDeck(new Point(lamps[0].X, lamps[0].Z)),
                                $"Gallery lantern in the aisle at {tag}");
                        if (loft.Berths == 2)
                        {
                            foreach (var b in new[] { loft.LinenChest, loft.Ewer, loft.Basin })
                                Require(Array.Exists(frame.Vertices, v =>
                                    b.Contains(new Point(v.X, v.Z), .001f) && MathF.Abs(v.Y - b.Top) < .001f),
                                    $"Wash set separated from its support at {b.Center} on {tag}");
                        }
                        // The rear wall takes one peg per guest. The
                        // last screen can approach within a hand of it.
                        for (int j = 0; j < loft.Berths; j++)
                        {
                            Point pin = loft.At(-loft.EdgeX + 1.37f + (j - (loft.Berths - 1) * .5f) * .605f,
                                               loft.Back - .163f);
                            Require(Array.Exists(frame.Vertices, v =>
                                new Point(v.X, v.Z).Distance(pin) < .024f &&
                                MathF.Abs(v.Y - (loft.Level + 1.61f)) < .024f), $"No peg for guest {j} at {tag}");
                        }
                        var runner = loft.Runner;
                        Require(Array.Exists(frame.Vertices, v =>
                            new Point(v.X, v.Z).Distance(runner.Center + runner.Half) < .001f &&
                            MathF.Abs(v.Y - runner.Top) < .001f), $"Missing hallway runner at {tag}");
                        for (int j = 0; j <= loft.Berths; ++j)
                        {
                            Block end = loft.Divider(j);
                            Require(Array.Exists(frame.Vertices, v =>
                                new Point(v.X, v.Z).Distance(end.Center + end.Half) < .001f &&
                                MathF.Abs(v.Y - end.Top) < .001f), $"Missing partition {j} at {tag}");
                        }
                        for (int j = 0; j < InnLoft.Steps; ++j)
                        {
                            Point p = loft.At(loft.StairX, InnLoft.Toe + (j + 1) * InnLoft.Tread);
                            Require(Array.Exists(frame.Vertices, v =>
                                new Point(v.X, v.Z).Distance(p) < .001f && MathF.Abs(v.Y - loft.Step(j).Top) < .001f),
                                $"Stair nosing {j} separated from the pitch at {tag}");
                        }
                        for (int j = 0; j < loft.Berths; ++j)
                        {
                            Block guest = loft.Berth(j);
                            var mat = new GuestBed(loft, j);
                            Require(Array.Exists(hall.Vertices, v =>
                                new Point(v.X, v.Z).Distance(mat.Pillow) < .001f &&
                                MathF.Abs(v.Y - mat.PillowY) < .001f), $"Missing guest pillow {j} at {tag}");
                            Require(Array.Exists(hall.Vertices, v =>
                                new Point(v.X, v.Z).Distance(guest.Center + guest.Half) < .001f &&
                                MathF.Abs(v.Y - guest.Top) < .001f), $"Missing guest pallet {j} at {tag}");
                            // A cover ending flush with the mattress left
                            // an open seam at the foot and shared a face
                            // with the straw all the way down the sides.
                            var foot = guest.Center + loft.Across * (Interior.MatLength * .5f);
                            Require(Array.Exists(hall.Vertices, v =>
                            {
                                var d = new Point(v.X, v.Z) - foot;
                                float end = d.Dot(loft.Across);
                                return end > .001f && end < .02f && MathF.Abs(d.Dot(loft.Inward)) < Interior.MatWidth * .5f &&
                                       v.Y < guest.Top - .02f && v.Y > loft.Level;
                            }), $"Unfinished guest blanket {j} at {tag}");
                        }
                    }
                }
            }
            return most;
        }
    }
}

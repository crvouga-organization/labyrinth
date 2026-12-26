using System;
using System.Collections.Generic;
using static System.MathF;

namespace Labyrinth.Contracts
{
    // A transverse arch of the old water gallery. A spring is the level of
    // the bed the first wedge rests on. All lengths here are in metres.
    public readonly struct VaultRib
    {
        public const float Radius = (Stonework.Bay - Stonework.Thickness) / 2;
        public const float RingDepth = .62f, Width = 1.14f;
        public readonly Point At, Across;
        public readonly Block Left, Right;
        public readonly float Spring, Floor;
        public readonly Lithology Rock;
        public readonly byte Damp, Fracture;
        public readonly int Bay;
        public float Crown => Spring + Radius + RingDepth;
        public Point Bearing(int side) => At + Across * (side * (Radius + RingDepth / 2));

        VaultRib(int bay, Point at, Point across, Block left, Block right, float spring, float floor, LandCell bed, RuinCell ruin)
        {
            Bay = bay; At = at; Across = across;
            Left = left; Right = right; Spring = spring; Floor = floor;
            Rock = bed.Rock; Damp = ruin.Damp; Fracture = ruin.Fracture;
        }

        public static IReadOnlyList<VaultRib> Fit(IIsland island, RunPlan plan, IReadOnlyList<Block> walls)
        {
            if (island is not ILayeredIsland map || map.Atlas.Ancients == null) return Array.Empty<VaultRib>();
            Point? tank = null, feed = null;
            foreach (var site in map.Atlas.Ancients.Sites)
            {
                if (site.Kind == Feature.Cistern && site.Height > 0) tank = map.Frame.ToWorld(site.At);
                if (site.Kind == Feature.Canal) feed = map.Frame.ToWorld(site.At);
            }
            if (!tank.HasValue || !feed.HasValue) return Array.Empty<VaultRib>();
            return Span(island, map, plan, walls, tank.Value, feed.Value);
        }

        // A wall can carry half a spring on each face. A door, an isolated
        // stump, a hedge or a span without its other bank carries nothing.
        static IReadOnlyList<VaultRib> Span(IIsland island, ILayeredIsland map, RunPlan plan, IReadOnlyList<Block> walls, Point tank, Point feed)
        {
            const float pitch = Stonework.Bay, half = pitch / 2;
            var runs = new Dictionary<Point, Block>();
            foreach (var wall in walls)
                if (Max(wall.Half.X, wall.Half.Z) == (pitch + Stonework.Thickness) / 2 &&
                    Min(wall.Half.X, wall.Half.Z) == Stonework.Thickness / 2)
                    runs[wall.Center] = wall;
            var ribs = new List<VaultRib>();
            Point current = (tank - feed).Unit;
            int first = Abs(current.X) < Abs(current.Z) ? 0 : 1;
            for (int i = 0; i < plan.Maze.Bays.Count; i++)
            {
                var bay = plan.Maze.Bays[i];
                if (bay.Ring == Ring.Hedge || bay.At.Distance(tank) > pitch * 1.5f) continue;
                // The hanging crown needs all four corners of its court.
                if (plan.AreaOf(i) == AreaKind.Heart && plan.Arena.Distance(bay.At) < 3) continue;
                // Carry the roof across the flow where both directions fit.
                for (int trial = 0; trial < 2; trial++)
                {
                    Point across = Maze.Ways[first ^ trial], along = across.Right;
                    if (!runs.TryGetValue(bay.At - across * half, out Block left) ||
                        !runs.TryGetValue(bay.At + across * half, out Block right) ||
                        left.Half.Dot(across) != Stonework.Thickness / 2 ||
                        right.Half.Dot(across) != Stonework.Thickness / 2) continue;
                    int before = ribs.Count;
                    // Opposite the only exit a tall relief takes the back of
                    // the court. Start at the mouth and leave the last third
                    // open to light. Through galleries divide in two.
                    bool blind = bay.Exits == 1;
                    if (blind)
                        for (int d = 0; d < Maze.Ways.Length; ++d)
                            if ((bay.Links & (1 << d)) != 0 && Maze.Ways[d].Dot(along) < 0) along = -along;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float offset = blind ? (side > 0 ? 3.68f : -.65f) : side * pitch / 4;
                        Point at = bay.At + along * offset;
                        if (!Room(island, plan, bay.Y, at, along, across, Min(left.Top, right.Top),
                            out float floor, out float spring)) continue;
                        int station = SurveyGrid.Index(map.Frame.ToGeographic(at));
                        ribs.Add(new VaultRib(i, at, across, left, right, spring, floor,
                            map.Atlas.Land[station], map.Atlas.Ruins[station]));
                    }
                    if (ribs.Count != before) break;
                }
            }
            return ribs.AsReadOnly();
        }

        // Check a strip under both edges and the centre of the span.
        // Hold back half the thickness of the wall for its broken coping.
        static bool Room(IIsland island, RunPlan plan, float grade, Point at, Point along, Point across,
            float wallTop, out float floor, out float spring)
        {
            floor = grade;
            for (int x = -5; x <= 5; x++)
                for (int j = -1; j <= 1; j++)
                    floor = Max(floor, island.Sample(at + across * x + along * (j * .72f)).Y);
            spring = Min(wallTop - Stonework.Thickness / 2, floor + 6.86f);
            if (spring < floor + 4.91f) return false;

            // Account for the high end of stairs and the whole travel of
            // moving decks. A timber repair can cost half a vault.
            var axis = new Point(Abs(along.X), Abs(along.Z));
            foreach (var piece in plan.Built.All)
            {
                float reach = piece.Top + Abs(piece.Rise.X) + Abs(piece.Rise.Z);
                if (reach + 3 <= spring) continue;
                Point d = piece.At - at;
                if (Abs(d.Dot(along)) <= piece.Half.Dot(axis) + Abs(piece.Travel.Dot(along)) + Width &&
                    Abs(d.Dot(across)) <= piece.Half.Dot(across) + Abs(piece.Travel.Dot(across)) + Radius) return false;
            }
            for (int spot = 0; spot < plan.Spots.Count; spot++)
            {
                if (plan.Spots[spot].Kind != SpotKind.Ladder || !plan.Ladder(spot, out var flight) ||
                    flight.Bottom + flight.Height + 2 < spring) continue;
                Point d = flight.Foot - at;
                if (Abs(d.Dot(along)) < Width / 2 + .65f + Abs(flight.Lean) &&
                    Abs(d.Dot(across)) < Stonework.Bay / 2 + 1 + Abs(flight.Lean)) return false;
            }
            return true;
        }
    }
}

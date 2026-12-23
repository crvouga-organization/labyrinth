using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Rendering;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // The shader lays the courses of the old works and knows nothing of the
        // mesh below them. An edge cut into a wall therefore runs level or
        // upright. Any other goes straight across the stones that are drawn on
        // it. The broken head of a wall and a heap of rubble may lie as they fell,
        // and the cheek of a gate leans back steeply from its foot.
        internal readonly struct Ledge
        {
            public readonly int Wall;
            public readonly Vector3 From, To;
            public Ledge(int wall, Vector3 from, Vector3 to) { Wall = wall; From = from; To = to; }
            public float Length => Vector3.Distance(From, To);
        }

        internal static List<Ledge> SlantedLedges(IIsland island, Chunk works, out int standing)
        {
            const float least = .35f, radius = Stonework.Thickness / 2, near = .13f, head = 1;
            var walls = island.FittedWalls();
            var sites = ((ILayeredIsland)island).Atlas.Ruins.Sites.Where(s => s.Kind is Feature.Ruin or Feature.Rubble).ToArray();
            Require(sites.Length == walls.Count, $"seed {island.Seed}: {sites.Length} ruins for {walls.Count} walls");
            standing = sites.Count(s => s.Kind == Feature.Ruin);
            var bays = new Dictionary<(int, int), List<int>>();
            for (int i = 0; i < walls.Count; i++)
            {
                if (sites[i].Kind != Feature.Ruin) continue;
                var b = walls[i];
                for (int x = (int)MathF.Floor((b.Center.X - b.Half.X - 1) / 4); x <= (b.Center.X + b.Half.X + 1) / 4; x++)
                    for (int z = (int)MathF.Floor((b.Center.Z - b.Half.Z - 1) / 4); z <= (b.Center.Z + b.Half.Z + 1) / 4; z++)
                    {
                        if (!bays.TryGetValue((x, z), out var here)) bays[(x, z)] = here = new List<int>();
                        here.Add(i);
                    }
            }
            var fallen = walls.Where((b, i) => sites[i].Kind == Feature.Rubble).ToArray();
            var gates = new[] { island.Works.Entrance, island.Works.Lock, island.Works.Shortcut, island.Works.Sluice };
            bool Jamb(Block b) => gates.Any(g => b.Contains(g.Center + g.Outward.Right * (g.HalfWidth + .2f)) || b.Contains(g.Center - g.Outward.Right * (g.HalfWidth + .2f)));
            // The wall whose face a place lies on, below its broken head and above the ground.
            int On(Vector3 p)
            {
                if (fallen.Any(b => b.Contains(new Point(p.X, p.Z), 1))) return -1;
                if (!bays.TryGetValue(((int)MathF.Floor(p.X / 4), (int)MathF.Floor(p.Z / 4)), out var here)) return -1;
                foreach (int i in here)
                {
                    var b = walls[i];
                    bool wide = b.Half.X > b.Half.Z;
                    float along = MathF.Abs(wide ? p.X - b.Center.X : p.Z - b.Center.Z), across = MathF.Abs(wide ? p.Z - b.Center.Z : p.X - b.Center.X);
                    if (along < MathF.Max(b.Half.X, b.Half.Z) && MathF.Abs(across - radius) < near && p.Y < b.Top - head && p.Y > island.Sample(new Point(p.X, p.Z)).Y) return i;
                }
                return -1;
            }
            static (int, int, int) Place(Vector3 p) => ((int)MathF.Round(p.X * 512), (int)MathF.Round(p.Y * 512), (int)MathF.Round(p.Z * 512));
            var edges = new Dictionary<((int, int, int), (int, int, int)), Vector3>();
            var found = new List<Ledge>();
            var v = works.Vertices;
            var f = works.Indices;
            for (int i = 0; i + 2 < f.Length; i += 3)
            {
                if (v[f[i]].Material != 0) continue;
                Vector3 Corner(int k) { ref readonly var c = ref v[f[i + k % 3]]; return new Vector3(c.X, c.Y, c.Z); }
                var n = Vector3.Normalize(Vector3.Cross(Corner(1) - Corner(0), Corner(2) - Corner(0)));
                if (MathF.Abs(n.Y) > .7f) continue;
                for (int k = 0; k < 3; k++)
                {
                    Vector3 a = Corner(k), b = Corner(k + 1);
                    float length = Vector3.Distance(a, b), rise = MathF.Abs(a.Y - b.Y) / MathF.Max(1e-6f, length);
                    if (length < least || rise < .052f || rise > .9986f) continue;
                    var from = Place(a); var to = Place(b);
                    var key = from.CompareTo(to) < 0 ? (from, to) : (to, from);
                    if (!edges.Remove(key, out var other)) { edges[key] = n; continue; }
                    if (Vector3.Dot(n, other) > .999f) continue;
                    int wall = On((a + b) / 2);
                    if (wall >= 0 && !(rise > .8f && Jamb(walls[wall]))) found.Add(new Ledge(wall, a, b));
                }
            }
            return found;
        }

        static void CheckLedges(IIsland island, Chunk works)
        {
            var found = SlantedLedges(island, works, out int standing);
            var worst = found.OrderByDescending(l => l.Length).FirstOrDefault();
            Require(found.Count == 0, $"seed {island.Seed}: {found.Select(l => l.Wall).Distinct().Count()} of {standing} old walls have an edge that runs askew through their courses, the longest {worst.Length:F1} m from {worst.From} to {worst.To}");
            Console.WriteLine($"Seed {island.Seed}: {standing} old walls, every edge in them level or upright");
        }
    }
}

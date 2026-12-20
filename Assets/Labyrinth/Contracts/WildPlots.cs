using System;
using System.Collections.Generic;
using static System.MathF;

namespace Labyrinth.Contracts
{
    public sealed partial class WildlifeRoutes
    {
        sealed partial class Fitting
        {
            // Follow a surviving approach past the walls that displaced
            // an occupied entrance. Historical waypoints cleared by the
            // building cannot form a relay. Keep both addresses and use
            // the same occupied walk test for each side of a building.
            bool ByHouse(AnimalSpecies s, int cell, TrailPoint home, bool drinking)
            {
                if (surveyed.Count < 2) return false;
                var old = steps.ToArray();
                var trail = surveyed.ToArray();
                if (TraceCorners(s, cell, home, trail, drinking)) return true;
                steps.Clear();
                steps.AddRange(old);
                return false;
            }

            bool TraceCorners(AnimalSpecies s, int cell, TrailPoint home, Point[] trail, bool drinking)
            {
                float pad = .52f * s.Length;
                var path = new List<TrailPoint> { home };
                for (int i = 1; i < trail.Length; ++i)
                {
                    var goal = trail[i];
                    var start = path[path.Count - 1];
                    float h = TrailLevel(s, goal, out float w);
                    var t = Footing(s, goal, h, w);
                    bool stem = MeetsTree(t, t, pad, out var trunk);
                    if (stem || Blocked(t, t, pad))
                    {
                        bool occupied = BuiltOver(goal, pad) || Occupied(t, pad);
                        if (i + 1 < trail.Length && occupied) continue;
                        if (!stem && !occupied || i + 1 == trail.Length && drinking) return false;
                        int owner = SurveyGrid.Index(frame.ToGeographic(goal));
                        if (i + 1 == trail.Length && owner != cell) return false;
                        if (!Entrance(s, owner, (start.At - goal).Unit, pad, trunk, ref t,
                                      stem ? start.At : (Point?)null)) return false;
                    }
                    if (Trace(start, t.At))
                    {
                        Append();
                        continue;
                    }
                    // Test actual corners in order of the shortest
                    // possible remaining walk. Never search across a
                    // whole settlement for an isolated local detour.
                    const float BlockRadius = 6, Extra = 20;
                    var options = new List<Point> { start.At, t.At };
                    foreach (var building in island.Plots)
                        Corners(building.Walls.Center, new Point(1, 0), building.Walls.Half);
                    foreach (var slab in relief.Masonry)
                        Corners(slab.Center, slab.Along, slab.Half);
                    if (fold.Count > 0)
                    {
                        Corners(fold.Center, fold.Forward, new Point(Farmstead.Gable + .08f, Farmstead.Eave + .08f));
                        var field = fold.Field;
                        if (field.Raised) Corners(field.Center, field.Row.Right, FieldMargin.Half);
                    }

                    void Corners(Point center, Point axis, Point half)
                    {
                        float extent = half.Length + BlockRadius;
                        if (center.X < Min(start.At.X, t.At.X) - extent ||
                            center.Z < Min(start.At.Z, t.At.Z) - extent ||
                            center.X > Max(start.At.X, t.At.X) + extent ||
                            center.Z > Max(start.At.Z, t.At.Z) + extent) return;
                        float room = pad + .06f;
                        for (int j = 0; j < 4; ++j)
                        {
                            var a = axis * ((j < 2 ? -1 : 1) * (half.X + room));
                            var b = axis.Right * ((j % 2 == 0 ? -1 : 1) * (half.Z + room));
                            options.Add(center + a + b);
                        }
                    }

                    int n = options.Count;
                    float[] distances = new float[n];
                    Array.Fill(distances, float.PositiveInfinity);
                    distances[0] = 0;
                    var done = new bool[n];
                    var prev = new int[n];
                    var sole = new TrailPoint[n];
                    sole[0] = start;
                    while (true)
                    {
                        int at = -1;
                        float score = float.PositiveInfinity;
                        for (int j = 0; j < n; ++j)
                        {
                            float value = distances[j] + options[j].Distance(options[1]);
                            if (done[j] || value >= score) continue;
                            at = j;
                            score = value;
                        }
                        if (at < 0 || score > start.At.Distance(t.At) + Extra) return false;
                        if (at == 1) break;
                        done[at] = true;
                        for (int j = 1; j < n; ++j)
                        {
                            float run = distances[at] + options[at].Distance(options[j]);
                            if (done[j] || run >= distances[j] || !Trace(sole[at], options[j])) continue;
                            var tip = steps[steps.Count - 1];
                            float distance = tip.Along - start.Along;
                            if (distance >= distances[j]) continue;
                            distances[j] = distance;
                            prev[j] = at;
                            sole[j] = tip;
                        }
                    }
                    var way = new Stack<int>();
                    for (int k = 1; k != 0; k = prev[k]) way.Push(k);
                    while (way.Count > 0)
                    {
                        int k = way.Pop();
                        if (!Trace(sole[prev[k]], options[k])) return false;
                        Append();
                    }
                }
                steps.Clear();
                steps.AddRange(path);
                return true;

                void Append()
                {
                    for (int j = 1; j < steps.Count; ++j) path.Add(steps[j]);
                }

                bool Trace(TrailPoint at, Point to)
                {
                    steps.Clear();
                    steps.Add(at);
                    corners.Clear();
                    corners.Add(at.At);
                    corners.Add(to);
                    surveyed.Clear();
                    surveyed.AddRange(corners);
                    // Trace the same root detours an ordinary food
                    // journey would take after passing the house.
                    int budget = 6;
                    while (budget-- > 0)
                    {
                        if (steps.Count > 1) steps.RemoveRange(1, steps.Count - 1);
                        var end = Walk(s, false, false, 0, default, 0, at.At, cell, true, out bool retry);
                        if (end == TrailEnd.Resource) return steps[steps.Count - 1].At.Distance(to) < .001f;
                        if (!retry) break;
                    }
                    return false;
                }
            }
        }
    }
}

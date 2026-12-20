using System.Collections.Generic;
using static System.MathF;

namespace Labyrinth.Contracts
{
    public sealed partial class WildlifeRoutes
    {
        sealed partial class Fitting
        {
            // These are the surviving stems at installation. Keep the actual
            // gaps between toe roots open to smaller animals. An arm lost to
            // erosion or a building can still claim its planned soil here.
            sealed class Stem
            {
                internal readonly SiteRecord Site;
                internal readonly Point At;
                internal readonly float Bounds, Roots;
                readonly PlantSupport.RootFan fan;
                PlantSupport.RootArm[] arms;

                internal Stem(IIsland island, in SiteRecord site)
                {
                    Site = site;
                    fan = new PlantSupport.RootFan(island, site);
                    At = fan.Origin;
                    Roots = PlantSupport.RootReach(site);
                    Bounds = Max(PlantSupport.RootReach(site, site.Height),
                                 PlantSupport.TrunkReach(site, site.Height));
                }

                internal bool Touches(Point a, Point b, float y1, float y2, float pad,
                                      out Intercept hit, bool ground = false)
                {
                    hit = default;
                    float low = Min(y1, y2) - pad;
                    if (low > Site.Y + Site.Height) return false;
                    float limit = Bounds + pad;
                    Point d = b - a;
                    float run = Max(.00000001f, d.Squared);
                    Point offset = a - At;
                    float along = Rules.Clamp(-offset.Dot(d) / run, 0, 1);
                    float gap = (offset + d * along).Squared;
                    if (gap > limit * limit) return false;
                    float level = y1 + (y2 - y1) * along;
                    if (level > Site.Y + Site.Height + pad) return false;
                    float bottom = low - Site.Y, top = level + pad - Site.Y;
                    bool below = ground || bottom <= Max(.3f, .23f * Site.Height);
                    float radius = top < .63f * Site.Height ? PlantSupport.LowerTrunkReach(Site, top) :
                                   PlantSupport.TrunkReach(Site, Min(top, Site.Height));
                    if (below && top < 1.8f && Abs(y2 - y1) < .36f && pad > .09f)
                    {
                        float limbs = PlantSupport.RootReach(Site, top);
                        if (limbs > Roots) radius = Max(radius, limbs);
                    }
                    radius += pad;
                    if (gap < radius * radius)
                    {
                        hit = new Intercept(this, At, radius, y1, y2, level);
                        return true;
                    }
                    if (!below || fan.Count == 0 || gap >= (Roots + pad) * (Roots + pad)) return false;
                    if (arms == null)
                    {
                        arms = new PlantSupport.RootArm[fan.Count];
                        for (int i = 0; i < arms.Length; ++i) arms[i] = fan[i];
                    }
                    foreach (var arm in arms)
                    {
                        if (!ground && bottom > arm.Rise + arm.HeelRadius) continue;
                        float knuckle = (arm.HasSpur ? 1 : .44f) * arm.Rise;
                        if (Meets(At, arm.Bend, arm.HeelRadius, arm.Rise, knuckle, out hit) ||
                            Meets(arm.Bend, arm.Toe, arm.Radius, knuckle, .03f, out hit) ||
                            arm.HasSpur && Meets(arm.Bend, arm.Spur, arm.Radius, knuckle, .03f, out hit)) return true;
                    }
                    return false;

                    // Closest points between the step and a finite arm.
                    bool Meets(Point from, Point to, float width, float startHeight, float endHeight, out Intercept contact)
                    {
                        Point arm = to - from, v = a - from;
                        float e = arm.Squared, dot = d.Dot(arm), c = d.Dot(v), f = arm.Dot(v);
                        float det = run * e - dot * dot;
                        float s = det > 0 ? Rules.Clamp((dot * f - c * e) / det, 0, 1) : 0;
                        float t = Rules.Clamp((dot * s + f) / Max(.0000001f, e), 0, 1);
                        s = Rules.Clamp((dot * t - c) / run, 0, 1);
                        float r = width + pad;
                        contact = default;
                        if ((v + d * s - arm * t).Squared >= r * r ||
                            !ground && y1 + (y2 - y1) * s - pad - Site.Y > startHeight + (endHeight - startHeight) * t + width) return false;
                        contact = new Intercept(this, from + arm * t, r, y1, y2, y1 + (y2 - y1) * s);
                        return true;
                    }
                }
            }

            readonly struct Intercept
            {
                internal readonly Stem Stem;
                internal readonly Point Center;
                internal readonly float Radius, StartY, EndY, AtHit;
                internal Intercept(Stem stem, Point center, float radius, float startY, float endY, float atHit)
                {
                    Stem = stem; Center = center; Radius = radius; StartY = startY; EndY = endY; AtHit = atHit;
                }
            }

            int bearing;

            // Leave a cavity by the open side of the fork.
            // Approach a bloom below from its own side of the bole.
            void ClearFork(SiteRecord tree, AnimalSpecies s)
            {
                Point stem = frame.ToWorld(tree.At);
                Point outside = (corners[0] - stem).Unit;
                Point goal = corners[1] - stem;
                float room = PlantSupport.TrunkReach(tree, tree.Height) + WildTrail.FlightRadius(s) * s.Length;
                float run = room * 1.45f + .08f;
                Point turn = goal.Unit;
                int k = 1;
                corners.Insert(k++, stem + outside * run);
                if (turn.Dot(outside) < .03f)
                {
                    Point side = outside.Right;
                    if (turn.Dot(side) < 0) side = -side;
                    corners.Insert(k++, stem + side * run);
                }
                if (goal.Squared > .0001f && turn.Dot(outside) < .98f) corners.Insert(k, stem + turn * run);
            }

            readonly Dictionary<(int, int), List<Stem>> woods = new Dictionary<(int, int), List<Stem>>();
            static int Grove(float n) => (int)Floor(n / 8);

            void Index(Stem tree)
            {
                float span = tree.Bounds;
                for (int z = Grove(tree.At.Z - span); z <= Grove(tree.At.Z + span); ++z)
                for (int x = Grove(tree.At.X - span); x <= Grove(tree.At.X + span); ++x)
                {
                    if (!woods.TryGetValue((x, z), out var list)) woods.Add((x, z), list = new List<Stem>());
                    list.Add(tree);
                }
            }

            bool MeetsTree(in TrailPoint from, in TrailPoint to, float pad, out Intercept hit)
            {
                Point a = from.At, b = to.At;
                float low = from.Y, high = to.Y;
                bool ground = from.Support == WildSupport.Ground && to.Support == WildSupport.Ground;
                for (int z = Grove(Min(a.Z, b.Z) - pad); z <= Grove(Max(a.Z, b.Z) + pad); ++z)
                for (int x = Grove(Min(a.X, b.X) - pad); x <= Grove(Max(a.X, b.X) + pad); ++x)
                {
                    if (!woods.TryGetValue((x, z), out var list)) continue;
                    foreach (var tree in list)
                    {
                        if (tree.Site.Cell == bearing)
                        {
                            // The perch and its release corridor have their
                            // own fit. Below the fork the same bole is solid.
                            float limit = tree.Site.Y + .46f * tree.Site.Height;
                            if (Min(low, high) > limit || from.Support == WildSupport.Perch) continue;
                            Point start = low > limit ? a + (b - a) * ((low - limit) / (low - high)) : a;
                            Point end = high > limit ? b + (a - b) * ((high - limit) / (high - low)) : b;
                            if (tree.Touches(start, end, Min(low, limit), Min(high, limit), pad, out hit, ground))
                                return true;
                            continue;
                        }
                        if (tree.Touches(a, b, low, high, pad, out hit, ground)) return true;
                    }
                }
                hit = default;
                return false;
            }

            // Resolve a cell address to a usable entrance. The old and new
            // points must agree on ownership and on the kind of support.
            bool Entrance(AnimalSpecies s, int cell, Point facing, float pad, Intercept hit, ref TrailPoint foot, Point? approach = null)
            {
                Point from = foot.At;
                var support = foot.Support;
                float level = foot.Y;
                float best = float.PositiveInfinity;
                TrailPoint winner = default;
                var radial = (from - hit.Center).Unit;
                if (hit.Stem != null && radial.Squared > .99f) Try(hit.Center + radial * (hit.Radius + .018f));
                for (int ring = 1; ring <= 5; ++ring)
                {
                    float run = .398f * ring;
                    if (run * run > best) break;
                    for (int j = -ring; j < ring; ++j)
                    {
                        Point p = frame.North * run + frame.North.Right * (.398f * j);
                        Try(from + p); Try(from - p);
                        Try(from + p.Right); Try(from - p.Right);
                    }
                }
                if (float.IsPositiveInfinity(best)) return false;
                foot = winner;
                return true;

                void Try(Point p)
                {
                    Point delta = p - from;
                    float score = delta.Squared * (1.18f - .18f * delta.Unit.Dot(facing));
                    if (score >= best || SurveyGrid.Index(frame.ToGeographic(p)) != cell) return;
                    float bed = TrailLevel(s, p, out float water);
                    var point = Footing(s, p, bed, water);
                    if (WildRange.Flies(s.Form) && water > bed && point.Support == WildSupport.Ground)
                        point = new TrailPoint(p, water + WildTrail.Hover * s.Length, WildSupport.Air);
                    if (support == WildSupport.Air) point = new TrailPoint(p, Max(level, Max(bed, water)), WildSupport.Air);
                    if (support != point.Support || (!WildRange.Flies(s.Form) &&
                        Passage(s, water - bed) != TrailEnd.Resource)) return;
                    if (MeetsTree(point, point, pad, out _) || Blocked(point, point, pad)) return;
                    if (approach.HasValue)
                    {
                        Point a = approach.Value;
                        float y = Min(hit.Stem.Site.Y, Min(point.Y, hit.StartY));
                        if (hit.Stem.Touches(a, p, y, y, pad, out _)) score += 6.1f;
                        score += .35f * Max(0, p.Distance(a) - from.Distance(a));
                        if (score >= best) return;
                    }
                    best = score;
                    winner = point;
                }
            }

            bool avoidWater;
            bool SamePool(Point wet, Point target)
            {
                Point span = target - wet;
                if (span.Squared > SurveyGrid.Step * SurveyGrid.Step) return false;
                int n = (int)Ceiling(span.Length / .12f);
                for (int i = 1; i < n; ++i)
                {
                    float bed = Level(wet + span * (i / (float)n), out float water);
                    if (water <= bed) return false;
                }
                return true;
            }

            // Keep a detour on the same side of a wet bank. Check the
            // actual legs again at their walking step before accepting.
            bool OnBank(AnimalSpecies s, Point a, Point b)
            {
                if (!avoidWater) return true;
                Point span = b - a;
                int n = System.Math.Max(1, (int)Ceiling(span.Length / .57f));
                for (int i = 1; i <= n; ++i)
                {
                    float bed = TrailLevel(s, a + span * (i / (float)n), out float water);
                    if (Passage(s, water - bed) != TrailEnd.Resource) return false;
                }
                return true;
            }

            bool Around(Intercept hit, AnimalSpecies species, Point from, int k, float pad, int cell, bool movable)
            {
                Point to = corners[k];
                var tree = hit.Stem;
                bool fly = WildRange.Flies(species.Form);
                bool climbing = species.Form != Creature.Fish && hit.EndY > hit.StartY && hit.Radius > tree.Roots + pad;
                if (fly || climbing)
                {
                    // Climbing can put a detour under a low branch. Refit
                    // the obstructed bends at shoulder height, retaining
                    // every surveyed stop and the original source.
                    float levelAtHit = fly ? Min(hit.StartY, hit.EndY) : hit.AtHit;
                    int a = k - 1, b = k;
                    while (a > 0 && Inside(a)) --a;
                    while (b + 1 < corners.Count && Inside(b)) ++b;
                    if (b > a + 1 && Ring(hit, corners[a], corners[b], b, pad, levelAtHit, species))
                    {
                        corners.RemoveRange(a + 1, b - a - 1);
                        return true;
                    }
                    bool Inside(int i) => !surveyed.Contains(corners[i]) &&
                        tree.Touches(corners[i], corners[i], levelAtHit, levelAtHit, pad, out _);
                }
                bool last = k == corners.Count - 1;
                if (!last || movable)
                {
                    float bed = TrailLevel(species, to, out float water);
                    var foot = Footing(species, to, bed, water);
                    if (WildRange.Flies(species.Form) && water > bed && foot.Support == WildSupport.Ground)
                        foot = new TrailPoint(to, water + WildTrail.Hover * species.Length, WildSupport.Air);
                    if (!last && WildRange.Flies(species.Form))
                    {
                        foot = new TrailPoint(to, Max(foot.Y, hit.EndY), WildSupport.Air);
                    }
                    if (MeetsTree(foot, foot, pad, out var stop))
                    {
                        int owner = last ? cell : SurveyGrid.Index(frame.ToGeographic(to));
                        if (!Entrance(species, owner, (from - to).Unit, pad, stop, ref foot, from)) return false;
                        if (foot.At.Distance(to) < .001f) return false;
                        corners[k] = foot.At;
                        return true;
                    }
                }
                if (k == 1 && bearing == tree.Site.Cell)
                {
                    ClearFork(tree.Site, species);
                    return true;
                }
                float level = (hit.StartY + hit.EndY) * .5f;
                if (!WildRange.Flies(species.Form) && species.Form != Creature.Fish)
                    level = Min(level, tree.Site.Y);

                Point line = (to - from).Unit;
                if (line.Squared < .99f) return false;
                Point aim = default;
                float best = float.PositiveInfinity;
                bool clear = false;
                for (int side = -1; side <= 1; side += 2)
                {
                    Point axis = line.Right * side;
                    for (float gap = hit.Radius * 1.12f + .075f; gap < 2 * tree.Bounds + pad + 1; gap += .31f)
                    {
                        Point p = hit.Center + axis * gap;
                        float score = p.Distance(from) + p.Distance(to);
                        if (p.Distance(from) < .05f || p.Distance(to) < .05f) continue;
                        if (score > best || tree.Touches(p, p, level, level, pad, out _)) continue;
                        bool spans = !tree.Touches(from, p, level, level, pad, out _) &&
                                     !tree.Touches(p, to, level, level, pad, out _);
                        if (!spans) score += 2;
                        if (score >= best || score > from.Distance(to) + 2 * (tree.Roots + pad) + .75f) continue;
                        if (!OnBank(species, from, p) || !OnBank(species, p, to)) continue;
                        clear = spans;
                        aim = p;
                        best = score;
                    }
                }
                if (!clear && Ring(hit, from, to, k, pad, level, species)) return true;
                if (float.IsPositiveInfinity(best)) return false;
                corners.Insert(k, aim);
                return true;
            }

            // The hips clear a trunk before the tail does. Keep the
            // ordinary arc unless the brush would snag on that side.
            bool TurnLeft(AnimalSpecies s, WildTrail inbound)
            {
                int last = steps.Count - 1;
                if (last < 1 || WildTrail.CanineBrush(s.Form) == 0) return false;
                var end = steps[last];
                Point heading = (end.At - steps[last - 1].At).Unit;
                float arc = PI;
                if (inbound != null)
                    arc = WildTrail.ReturnAngle(heading, (end.At - inbound[last - 1].At).Unit);
                return Snags(s, end, heading, arc) && !Snags(s, end, heading, arc - 2 * PI);
            }

            // When the resting tail crosses timber, turn the mouth of
            // the den to the nearest free bearing at the same point.
            Point HomeFacing(AnimalSpecies s, TrailPoint home, Point facing)
            {
                if (!Snags(s, home, facing, 0)) return facing;
                for (int i = 1; i <= 12; ++i)
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        var next = Point.Forward(facing.Yaw + sign * (PI / 12 * i));
                        if (!Snags(s, home, next, 0)) return next;
                    }
                return facing;
            }

            bool Snags(AnimalSpecies s, TrailPoint pivot, Point aim, float arc)
            {
                float length = s.Length;
                float reach = (WildTrail.Hip + WildTrail.CanineBrush(s.Form)) * length;
                float y = pivot.Y + .30f * length;
                var basePoint = new TrailPoint(pivot.At, y, WildSupport.Air);
                // Six samples per radian leave at most .09 lengths
                // to a ray. The swept half-width includes the fur.
                int samples = (int)Ceiling(Abs(arc) * 6);
                float yaw = aim.Yaw;
                for (int i = 0; i <= samples; ++i)
                {
                    Point direction = i == 0 ? aim : Point.Forward(yaw + arc * i / samples);
                    Point tip = pivot.At - direction * reach;
                    var end = new TrailPoint(tip, y, WildSupport.Air);
                    if (MeetsTree(basePoint, end, .18f * length, out _)) return true;
                }
                return false;
            }

            // Several failed turns past a root can leave a needless
            // loop. Pull the line taut between the original waypoints.
            // Accept a shorter passage only after a complete walk.
            readonly List<Point> surveyed = new List<Point>();
            readonly List<Point> omitted = new List<Point>();
            void Shorten(AnimalSpecies s, bool drink, bool bloom, float head, Point outward,
                         float throat, Point root, int cell)
            {
                int tests = 12;
                for (int a = 0; a + 2 < corners.Count && tests > 0; ++a)
                {
                    int last = a + 1;
                    while (last + 1 < corners.Count && !surveyed.Contains(corners[last])) ++last;
                    for (int b = last; b > a + 1 && tests-- > 0; --b)
                    {
                        omitted.Clear();
                        for (int j = a + 1; j < b; ++j) omitted.Add(corners[j]);
                        corners.RemoveRange(a + 1, omitted.Count);
                        returning.Clear();
                        returning.AddRange(steps);
                        steps.RemoveRange(1, steps.Count - 1);
                        var end = Walk(s, drink, bloom, head, outward, throat, root, cell, false, out _);
                        var old = returning[returning.Count - 1];
                        var next = steps[steps.Count - 1];
                        if (end == TrailEnd.Resource && next.Along < old.Along && next.At.Distance(old.At) < .001f)
                            break;
                        corners.InsertRange(a + 1, omitted);
                        steps.Clear();
                        steps.AddRange(returning);
                    }
                }
            }

            const int Sectors = 16;
            readonly Point[] arc = new Point[Sectors + 1];
            readonly float[] length = new float[Sectors + 1];
            readonly int[] link = new int[Sectors + 1];
            readonly bool[] done = new bool[Sectors + 1];

            bool Ring(Intercept hit, Point a, Point b, int k, float pad, float y, AnimalSpecies s)
            {
                var stem = hit.Stem;
                if (stem.Touches(a, a, y, y, pad, out _) || stem.Touches(b, b, y, y, pad, out _))
                    return false;
                Point dir = (a - stem.At).Unit;
                float span = Max(stem.Roots + pad, hit.Radius);
                dir *= 1.025f * span + .036f;
                for (int i = 0; i < Sectors; ++i)
                {
                    arc[i] = stem.At + dir;
                    dir = dir * .92387953f + dir.Right * .38268343f;
                    link[i] = -1;
                    length[i] = stem.Touches(a, arc[i], y, y, pad, out _) || !OnBank(s, a, arc[i]) ?
                              float.PositiveInfinity : arc[i].Distance(a);
                    done[i] = false;
                }
                arc[Sectors] = b;
                done[Sectors] = false;
                length[Sectors] = float.PositiveInfinity;
                while (true)
                {
                    float cost = float.PositiveInfinity;
                    int next = -1;
                    for (int i = 0; i <= Sectors; ++i)
                        if (!done[i] && length[i] < cost)
                        {
                            cost = length[i];
                            next = i;
                        }
                    if (next < 0) return false;
                    if (next == Sectors) break;
                    done[next] = true;
                    for (int i = 0; i <= Sectors; ++i)
                    {
                        if (done[i]) continue;
                        float travel = cost + arc[next].Distance(arc[i]);
                        if (travel >= length[i] || stem.Touches(arc[next], arc[i], y, y, pad, out _) ||
                            !OnBank(s, arc[next], arc[i])) continue;
                        length[i] = travel;
                        link[i] = next;
                    }
                }
                for (int i = link[Sectors]; i >= 0; i = link[i]) corners.Insert(k, arc[i]);
                return true;
            }
        }
    }
}

using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // Index by the surveyed root, including when a branch reaches
        // over a tile edge. Draw with the opaque undergrowth on the same
        // measured ground facets. The path and its home share one fit.
        sealed class RefugeTile
        {
            internal readonly List<WildRange> Homes = new List<WildRange>();
            internal readonly List<Print> Pressed = new List<Print>();
        }

        readonly struct Print
        {
            internal readonly Point Center, Forward;
            internal readonly float Length;
            internal readonly bool Cloven;
            internal readonly byte Use;
            internal Print(Point at, Point forward, float length, bool cloven, byte use)
            {
                Center = at; Forward = forward; Length = length; Cloven = cloven; Use = use;
            }
        }

        RefugeTile[] refuges;
        WildSupports supports;

        // Reserve the folded adult and nest radius at the surviving
        // tree. Its use persists through every absence of the occupants.
        float PerchSpace(in SiteRecord tree, out float cavity, out float lining)
        {
            lining = cavity = 0;
            var tile = refuges?[SurveyGrid.Owner(tree.At)];
            if (tile == null) return 0;
            float span = 0;
            bool bare = false;
            foreach (var r in tile.Homes)
            {
                if (r.Food[0].Support != WildSupport.Perch || !r.Colony.Root.Equals(tree.At)) continue;
                span = Max(span, Max(r.Site.Radius, .69f * r.Species.Length));
                if (r.Colony.Home == Refuge.Hollow) cavity = Max(cavity, .26f * r.Species.Length);
                if (r.Colony.Home == Refuge.Nest && r.Species.Form != Creature.Ant)
                    lining = Max(lining, NestDepth(r.Site.Radius));
                else if (r.Colony.Home != Refuge.Roost) bare = true;
            }
            // A shared upper surface must also carry bare feet.
            if (bare) lining = 0;
            return span;
        }

        // A worn fork has a broad bearing at the upper and lower bark.
        // Keep the span level through the perch and close the broken end.
        void PerchLimb(in Trunk tree, int bark)
        {
            V axis = V.Normalize(tree.Perch - tree.Fork), side = V.Cross(Y, axis);
            float radius = tree.Throat;
            // Bear the floor on the wood instead of sending the upper
            // bark through the lining. Compress bedding on a thin limb.
            float top = 1 - Min(.64f, tree.Lining / radius);
            V tip = tree.Perch + axis * (.72f * radius);
            const int n = 6;
            V Ray(int i) => i switch
            {
                0 => side,  1 => side * .72f + Y * top,  2 => -side * .72f + Y * top,
                3 => -side, 4 => -side * .72f - Y, 5 => side * .72f - Y,
                _ => side
            };
            // Weather tears along the grain, leaving longer fibres on
            // the underside. Preserve the level bearing at both poles.
            float shear = V.Dot(tree.Lee, side);
            V Break(V ray)
            {
                float flank = V.Dot(side, ray);
                float tear = .32f - .21f * ray.Y + (.14f - .064f * shear) * flank;
                return tip + (ray + axis * tear) * radius;
            }
            int ring = vertices.Count;
            for (int i = 0; i < n; ++i)
            {
                V ray = Ray(i);
                V baseEdge = tree.Fork + (ray + side * (.37f * V.Dot(ray, side) + .12f * shear)) * radius;
                Add(baseEdge, V.Normalize(ray), Tint(bark, .74f + .21f * ray.Y), Wood);
            }
            for (int i = 0; i < n; ++i)
            {
                V ray = Ray(i);
                float worn = 1.04f + .11f * ray.Y + .11f * V.Dot(ray, side);
                Add(Break(ray), V.Normalize(ray), Tint(bark, worn), Wood);
            }
            for (int i = 0; i < n; ++i)
            {
                int a = ring + i, b = ring + (i + 1) % n;
                Face(a, b, b + n);
                Face(a, b + n, a + n);
            }
            if (tree.Cavity == 0)
            {
                // The exposed end grain faces along the branch. It
                // cannot share the radial normals of the bark.
                V end = tip + (axis * .355f - Y * .29f - side * .16f) * radius;
                for (int i = 0; i < n; ++i)
                    Tri(Break(Ray(i)), Break(Ray((i + 1) % n)), end, axis, bark, Wood, Tint(bark, 1.41f));
                return;
            }
            // Owls enter under the bearing. Recess the throat into the
            // broken end so its rim cannot protrude through the feet.
            float mouth = Min(.79f * radius, tree.Cavity);
            V inner = tip - axis * (.78f * radius);
            for (int i = 0; i < n; ++i)
            {
                V a = Ray(i), b = Ray((i + 1) % n);
                V lip = tip + a * mouth, next = tip + b * mouth;
                Lining(Break(a), Break(b), next, lip, axis, Tint(bark, 1.17f), Wood, 0x60452a);
                Tri(lip, next, inner, axis, 0x261b15, Wood, 0x0c0a09);
            }
        }

        internal void SurveyRefuges(WildlifeRoutes routes, WildSupports supports = null)
        {
            this.supports = supports;
            var map = (island as ILayeredIsland)?.Atlas?.Wildlife;
            if (map == null || map.Homes.Count == 0) return;
            routes ??= new WildlifeRoutes(island);
            refuges = new RefugeTile[SurveyGrid.Chunks * SurveyGrid.Chunks];
            var frame = island.Frame;
            foreach (var r in routes.Ranges)
            {
                if (r.HomeStatus != TrailEnd.Resource) continue;
                // A ground entrance can occupy the other half of a
                // quadrat that straddles a tile edge. Keep a perch with
                // its bearing tree and avoid a round trip on exact lines.
                Point root = r.Colony.Root;
                var start = r.Food[0];
                if (start.Support != WildSupport.Perch && !start.At.Equals(frame.ToWorld(root)))
                    root = frame.ToGeographic(start.At);
                int tile = SurveyGrid.Owner(root);
                if (tile < 0) continue;
                (refuges[tile] ??= new RefugeTile()).Homes.Add(r);
                float length = r.Species.Length;
                var form = r.Species.Form;
                if (r.Flying || length < .17f || form == Creature.Fish || form == Creature.Snake ||
                    form == Creature.Turtle) continue;
                bool hoof = form == Creature.Deer || form == Creature.Goat || form == Creature.Boar;
                Mark(r.Food, length, hoof);
                Mark(r.Water, length, hoof);
            }

            // Preserve intermittent marks on dry sections with measured
            // passage. There are no prints beyond a later obstruction.
            void Mark(WildTrail trail, float length, bool hoof)
            {
                float next = length;
                int side = 1;
                for (int j = 1; j < trail.Count; ++j)
                {
                    if (trail[j].Along < next) continue;
                    // Sample alternate passages on the actual outbound
                    // and returning banks. Both have the same root and
                    // corner count, but can differ in height and length.
                    bool inward = side < 0;
                    var way = inward ? trail.Inbound : trail;
                    var a = way[j - 1];
                    var b = way[j];
                    if (b.Support != WildSupport.Ground || a.Support != b.Support) continue;
                    Point axis = (b.At - a.At).Unit;
                    Point p = b.At + axis.Right * (side * .094f * length);
                    if (inward) axis = -axis;
                    Point geo = frame.ToGeographic(p);
                    int cell = SurveyGrid.Index(geo), tile = SurveyGrid.Owner(geo);
                    if (cell < 0 || tile < 0 || axis.Squared < .99f) continue;
                    byte use = map.Map[cell].Trail;
                    if (use < 2) continue;
                    (refuges[tile] ??= new RefugeTile()).Pressed.Add(new Print(p, axis, length, hoof, use));
                    next = trail[j].Along + Max(.37f * length, 3.6f / Sqrt(use));
                    side = -side;
                }
            }
        }

        void RefugeBed(int tile)
        {
            var close = refuges?[tile];
            if (close == null) return;
            foreach (var r in close.Homes)
            {
                var start = r.Food[0];
                bool limb = start.Support == WildSupport.Perch;
                V at = At(start.At, start.Y), up = Y;
                float water = 0;
                if (!limb && !roots.Bearing(start.At, out at, out up, out water)) continue;
                HomeSign(r, at, up, water);
                CrossFlags(r);
            }
            foreach (var print in close.Pressed)
            {
                if (!roots.Bearing(print.Center, out var p, out var up, out float water) ||
                    water > .006f || up.Y < .62f) continue;
                Tread(print, p, up);
            }
        }

        static V ForwardOn(Point facing, V up) => V.Normalize(V.Cross(V.Cross(up, At(facing, 0)), up));

        void Tread(in Print print, V p, V up)
        {
            float r = print.Length * .048f;
            V v = ForwardOn(print.Forward, up) * r, u = V.Cross(up, v);
            V front = p + v + up * .003f, back = p - v + up * .002f;
            float pressure = Min(1, .25f + print.Use / 32f);
            int soil = Mix(0x836341, 0x49362a, pressure);
            if (print.Cloven)
            {
                foreach (int side in Sides)
                {
                    V edge = u * (side * .54f);
                    Panel(back + edge, back + edge * .18f, front + edge * .07f,
                          front + edge * .66f, up, soil, Matte, Tint(soil, .77f));
                }
            }
            else
            {
                V pad = p + up * .003f;
                Panel(back, pad - u * .78f, pad + v * .33f, pad + u * .78f, up, soil, Matte);
                foreach (int side in Sides)
                {
                    V toe = front + u * (side * .39f);
                    Tri(toe, toe - v * .6f - u * .31f, toe - v * .6f + u * .31f, up, soil, Matte);
                }
            }
        }

        // A refuge is occupied at the measured support. Entrance diameter
        // follows the adult's width. A bee comb has to carry a whole colony.
        internal void HomeSign(WildRange r, V at, V up, float water)
        {
            V facing = ForwardOn(r.Facing, up);
            V right = V.Cross(up, facing);
            bool branch = r.Food[0].Support == WildSupport.Perch;
            float span = r.Site.Radius;
            float length = r.Species.Length;
            float body = Max(.011f, .26f * length);
            float bearing = branch ? float.NaN : StoneBed(r, ref at, up, span, body);
            if (!float.IsNaN(bearing)) supports?.Rest(r, r.Food[0], at.Y, span);
            byte moisture = ((ILayeredIsland)island).Atlas.Land[r.Colony.Cell].Moisture;
            int loam = Mix(0x99744b, 0x453329, moisture / 255f);
            float turn = r.Facing.Yaw;
            switch (r.Colony.Home)
            {
                case Refuge.Hive:
                    if (!branch) break;
                    float radius = Max(span, .36f * length * Sqrt(r.Colony.Population));
                    Comb(at, up, facing, right, radius);
                    return;
                case Refuge.Nest:
                    if (r.Species.Form == Creature.Ant) break;
                    NestCup(at, up, r.Facing, span, branch, r.Species.Activity == Behaviour.Fish, bearing);
                    return;
                case Refuge.Roost:
                    // On the fork itself. No second platform hanging in air.
                    return;
                case Refuge.Pool:
                    if (water > 1.8f) return;
                    Bedding(at, up, facing, right, span, turn, true);
                    return;
                case Refuge.Lair:
                    PressedGrass(r, at, up, loam);
                    return;
                case Refuge.ReedBed:
                    Bedding(at, up, facing, right, span, turn, false);
                    return;
                case Refuge.Burrow:
                case Refuge.Den:
                case Refuge.Hollow:
                    break;
                default:
                    return;
            }
            if (!branch) Opening(at, up, facing, right, body, span, loam);
        }
    }
}

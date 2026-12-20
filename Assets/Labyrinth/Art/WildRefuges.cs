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

        internal void SurveyRefuges(WildlifeRoutes routes)
        {
            var map = (island as ILayeredIsland)?.Atlas?.Wildlife;
            if (map == null || map.Homes.Count == 0) return;
            routes ??= new WildlifeRoutes(island);
            refuges = new RefugeTile[SurveyGrid.Chunks * SurveyGrid.Chunks];
            var frame = island.Frame;
            foreach (var r in routes.Ranges)
            {
                if (r.HomeStatus != TrailEnd.Resource) continue;
                int tile = SurveyGrid.Owner(r.Colony.Root);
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
                    NestCup(at, up, facing, right, span, branch, turn);
                    return;
                case Refuge.Roost:
                    // On the fork itself. No second platform hanging in air.
                    return;
                case Refuge.Pool:
                    if (water > 1.8f) return;
                    Bedding(at, up, facing, right, span, turn, true, false);
                    return;
                case Refuge.Lair:
                case Refuge.ReedBed:
                    bool reeds = r.Colony.Home == Refuge.ReedBed;
                    Bedding(at, up, facing, right, span, turn, false, reeds);
                    return;
                case Refuge.Burrow:
                case Refuge.Den:
                case Refuge.Hollow:
                    break;
                default:
                    return;
            }
            float mouth = branch ? Min(.096f, body) : body;
            if (branch)
            {
                // Hollow beneath a snapped limb. Blend the back of the
                // bark lip into the branch rather than floating a dark disc.
                at -= up * (.74f * mouth);
                loam = 0x664833;
            }
            Opening(at, up, facing, right, mouth, span, loam, branch);
        }
    }
}

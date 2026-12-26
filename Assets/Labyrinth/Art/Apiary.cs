using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    // The keeper's skeps are separate from wild bees nesting in trees.
    // Fit the surviving foraging flights once to the occupied island.
    public sealed class Apiary
    {
        public const int Skeps = 3, Workers = 5;
        public const float Board = .454f, Lip = .395f, Mouth = .235f;
        public static float Side(int skep) => (skep - 1) * .55f;
        public readonly int Index;
        public readonly bool HoneyShelf;
        public readonly Spot Stand;
        public readonly AnimalSpecies Bee;
        public readonly float Temperature, Shelter;
        public readonly IReadOnlyList<Flight> Flights;
        public readonly float Reach;

        public sealed class Flight
        {
            public readonly int Skep;
            public readonly SiteRecord Head;
            public readonly float Length;
            public readonly V Entrance, Landing;
            public readonly Point Facing, Visit;
            public V Flower => way[way.Length - 1];
            readonly V[] way;
            readonly float[] distance;

            internal Flight(int skep, in SiteRecord head, V entrance, V[] way)
            {
                Skep = skep; Head = head; Entrance = entrance; Landing = way[0];
                this.way = way;
                Facing = new Point(Landing.X - entrance.X, Landing.Z - entrance.Z).Unit;
                V final = Flower - way[way.Length - 3];
                Visit = new Point(final.X, final.Z).Unit;
                distance = new float[way.Length];
                for (int i = 1; i < way.Length; ++i)
                    distance[i] = distance[i - 1] + V.Distance(way[i - 1], way[i]);
                Length = distance[distance.Length - 1];
            }

            public V At(float metres, out V along)
            {
                int low = 0, high = way.Length - 1;
                while (high - low > 1)
                {
                    int mid = (high + low) / 2;
                    if (metres < distance[mid]) high = mid;
                    else low = mid;
                }
                along = (way[high] - way[low]) / (distance[high] - distance[low]);
                return way[low] + along * (Rules.Clamp(metres, 0, Length) - distance[low]);
            }
        }

        sealed class Mounted { internal Apiary Yard; internal bool Read; }
        static readonly ConditionalWeakTable<RunPlan, Mounted> keep = new ConditionalWeakTable<RunPlan, Mounted>();
        public static Apiary For(IIsland island, RunPlan plan)
        {
            if (plan == null || !(island is ILayeredIsland { Atlas: { Regrowth: { } } atlas })) return null;
            var entry = keep.GetOrCreateValue(plan);
            lock (entry)
            {
                if (entry.Read) return entry.Yard;
                for (int i = 0; i < plan.Spots.Count; ++i)
                    if (plan.Place(i) == PlaceKind.Hives)
                    {
                        entry.Yard = new Apiary(island, atlas, plan, i);
                        break;
                    }
                entry.Read = true;
                return entry.Yard;
            }
        }

        Apiary(IIsland island, IslandAtlas atlas, RunPlan plan, int index)
        {
            Index = index;
            Stand = plan.Spots[index];
            HoneyShelf = plan.Edition >= 3 && Scavenger.Table(Stand) && Stand.A.Ware == Ware.Honey;
            for (int id = 1; id <= FieldGuide.AnimalCount; ++id)
            {
                var s = FieldGuide.Animal(id);
                if (s.Form == Creature.Bee && s.Home == Refuge.Hive) { Bee = s; break; }
            }
            int cell = SurveyGrid.Index(island.Frame.ToGeographic(Stand.At));
            var trips = new List<Flight>(Skeps);
            Flights = trips.AsReadOnly();
            if (cell < 0 || Bee.Id == 0) return;
            Temperature = atlas.Land[cell].Temperature10 * .1f;
            var wood = Woods.For(island, plan);
            Shelter = wood.Canopy(Stand.At);
            if (!Bee.Temperature.Allows(Temperature) || plan.Theme == Theme.Frozen) return;

            // A patch that has been paved, buried or cut may have nectar
            // on the old survey but no longer carries the measured head.
            // Only fit local flights, at most one neighbouring 64 m block.
            float limit = Min(SurveyGrid.Chunk, Bee.Radius);
            var options = new List<(float Cost, int Cell)>();
            int half = (int)Ceiling(limit / SurveyGrid.Step) + 1;
            for (int row = -half; row <= half; ++row)
            for (int col = -half; col <= half; ++col)
            {
                int id = cell + row * SurveyGrid.Side + col;
                if ((uint)id >= SurveyGrid.Count || atlas.Regrowth[id].Nectar == 0) continue;
                float range = island.Frame.ToWorld(SurveyGrid.At(id)).Distance(Stand.At);
                if (range < Stand.Solid + .55f || range > limit) continue;
                options.Add((range / (1 + .003f * atlas.Regrowth[id].Nectar), id));
            }
            options.Sort((a, b) => a.Cost != b.Cost ? a.Cost.CompareTo(b.Cost) : a.Cell.CompareTo(b.Cell));

            int tested = 0;
            foreach (var pick in options)
            {
                if (++tested > 32 || trips.Count == Skeps) break;
                if (!PlantSupport.VisibleFlower(island, atlas, pick.Cell, out var flower)) continue;
                PlantSupport.Bloom(flower, out Point open, out float level);
                Point tip = island.Frame.ToWorld(open);
                if (tip.Distance(Stand.At) < Stand.Solid + .55f) continue;
                int side = Stand.Facing.Right.Dot(tip - Stand.At) < 0 ? 0 : 2;
                for (int i = 0; i < Skeps; ++i)
                {
                    int skep = i == 0 ? side : i == 1 ? 2 - side : 1;
                    bool taken = false;
                    foreach (var trip in trips) taken |= trip.Skep == skep;
                    if (taken) continue;
                    var fit = Fit(island, plan, wood, flower, tip, level, skep);
                    if (fit == null) continue;
                    trips.Add(fit);
                    Reach = Max(Reach, fit.Length + 1);
                    break;
                }
            }
        }

        public V Local(float across, float up, float forward)
        {
            Point p = Stand.At + Stand.Facing.Right * across + Stand.Facing * forward;
            return new V(p.X, Stand.Y + up, p.Z);
        }

        Flight Fit(IIsland island, RunPlan plan, Woods wood, SiteRecord head, Point tip, float level, int skep)
        {
            float x = Side(skep);
            V lip = Local(x, Board, Lip - .02f);
            // Rise in front of the mouth before crossing the honey shelf.
            V launch = Local(x, 1.28f, Lip + .05f);
            Point from = new Point(launch.X, launch.Z);
            Point to = tip - from;
            Point right = to.Unit.Right;
            float run = to.Length;
            int steps = Math.Max(4, (int)Ceiling(run / .45f));
            var relief = IslandRelief.For(island);
            var way = new V[steps + 3];
            way[0] = lip;
            way[1] = launch;
            way[way.Length - 1] = new V(tip.X, level, tip.Z);
            for (int choice = 0; choice < 3; ++choice)
            {
                // Try the direct flight first. Two short bends allow for
                // a trunk between the landing board and the feeding bed.
                float bend = (choice == 0 ? 0 : choice == 1 ? 1 : -1) * Min(1.55f, .35f * run);
                bool clear = true;
                for (int k = 1; k <= steps; ++k)
                {
                    float t = (float)k / steps;
                    Point p = from + to * t + right * (bend * 4 * t * (1 - t));
                    var ground = island.Sample(p);
                    float high = launch.Y + (level + .39f - launch.Y) * t;
                    float y = Max(ground.Y + ground.Depth + .36f, high + .31f * Sin(PI * t));
                    float gap = Min(.18f, .42f * Min(t, 1 - t) * run);
                    if ((p - Stand.At).Squared < 1.45f) y = Max(launch.Y, y);
                    if (ground.Y > y || k == steps && y - level > 1.5f ||
                        wood.Meets(k > 1 ? new Point(way[k].X, way[k].Z) : from, p, gap + .04f, out _) ||
                        relief.Obscures(p, y, ground.Y, gap + .035f) || !Open(island, plan, p, y, gap))
                    { clear = false; break; }
                    way[k + 1] = new V(p.X, y, p.Z);
                }
                if (!clear) continue;
                return new Flight(skep, head, Local(x, Board, Mouth - .025f), way);
            }
            return null;
        }

        bool Open(IIsland island, RunPlan plan, Point p, float y, float pad)
        {
            // A downhill route must first clear the adjacent crowns. The
            // knees of the stand and its counter are below that envelope.
            float room = Stand.Solid + pad;
            if (y < Stand.Y + 1.19f && (p - Stand.At).Squared < room * room) return false;
            for (int i = 0; i < island.Walls.Count; ++i)
            {
                var wall = island.Walls[i];
                if (wall.Top + pad > y && wall.Contains(p, pad + .22f)) return false;
            }
            for (int i = 0; i < plan.Spots.Count; ++i)
            {
                if (i == Index) continue;
                var s = plan.Spots[i];
                if (s.Ring != Ring.None || s.Solid <= 0) continue;
                float reach = s.Solid + pad + .35f;
                if ((p - s.At).Squared < reach * reach) return false;
            }
            return true;
        }
    }
}

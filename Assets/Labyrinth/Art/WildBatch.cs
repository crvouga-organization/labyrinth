using System;
using System.Collections.Generic;
using System.Threading;
using Labyrinth.Contracts;
using V = System.Numerics.Vector3;
using static System.MathF;

namespace Labyrinth.Art
{
    // Ordinary wildlife has a single live mesh. The index covers the
    // entire trip, including the portion away from the home square.
    // Angles and distance choose only the uploaded detail. The observer
    // never starts, pauses or changes an animal's route.
    public sealed partial class WildBatch
    {
        const int Grid = SurveyGrid.Chunks;
        const int DetailBudget = 12288;
        const int Budget = 20480; // leave room for a shoal beyond the detailed animals
        const int CloseBands = 4;
        const int Buckets = CloseBands + 4;
        readonly Geography frame;
        readonly WildSupports supports;
        readonly Flock[] all;
        readonly Flock workers;
        readonly List<Flock>[] nearby = new List<Flock>[Grid * Grid];
        readonly Visitor[] visitors;
        float heardAt = float.NegativeInfinity;
        readonly WildBody[] previous;
        readonly int[] heads = new int[Buckets];
        readonly int[] tails = new int[Buckets];

        public readonly AnimalSkin.Frame[] Frames;
        public readonly AnimalSkin.Coating[] Coats;
        public readonly ushort[] Indices;
        public int Count { get; private set; }
        public int IndexCount { get; private set; }
        public int Bodies { get; private set; }
        public int Detailed { get; private set; }
        public int Omitted { get; private set; }
        public bool Changed { get; private set; }
        public V Minimum { get; private set; }
        public V Maximum { get; private set; }

        readonly struct Flock
        {
            public readonly WildRange Route;
            public readonly WildBody Near, Far, Tiny;
            public readonly float Radius, Limit, Unit;
            public readonly int Outline;
            public Flock(WildRange route, WildBody near, WildBody far, WildBody tiny)
            {
                Route = route; Near = near; Far = far; Tiny = tiny;
                float length = near.Species.Length;
                // Keep wing tips and the full arch of a leaping animal.
                Radius = 3 * length;
                Limit = Min(120, (length < .013f ? 295 : WildRange.Flies(near.Species.Form) ? 244 : 176) * length);
                Unit = 1 / (length * length);
                // A mammal can keep all four load-bearing legs beyond
                // 28 lengths. Reserve the insect outline for 120.
                Outline = near.Mammal ? CloseBands + 1 : Buckets - 1;
            }
        }

        struct Visitor
        {
            public WildPose Pose;
            public WildBody Near, Far;
            public int Member, Next;
        }

        // Whoever is drawn elsewhere is left out.
        public WildBatch(Geography frame, WildlifeRoutes routes, CancellationToken token = default,
                         WildSupports supports = null, Predicate<AnimalSpecies> elsewhere = null,
                         Apiary yard = null)
        {
            this.frame = frame;
            this.supports = supports;
            var fine = new WildBody[FieldGuide.AnimalCount + 1];
            var coarse = new WildBody[fine.Length];
            var tiny = new WildBody[fine.Length];
            var flocks = new List<Flock>();
            int occupants = 0, vertices = 0;
            foreach (var r in routes.Ranges)
            {
                token.ThrowIfCancellationRequested();
                if (r.HomeStatus != TrailEnd.Resource || elsewhere != null && elsewhere(r.Species)) continue;
                int id = r.Species.Id;
                fine[id] ??= new WildBody(r.Species, true);
                coarse[id] ??= new WildBody(r.Species, false);
                tiny[id] ??= coarse[id].Silhouette();
                var flock = new Flock(r, fine[id], coarse[id], tiny[id]);
                flocks.Add(flock);
                occupants += r.Slots;
                vertices = Math.Min(Budget, vertices + r.Slots * fine[id].Coat.Length);
                Index(flock);
            }
            // Managed bees share the native rig, culling and draw budget.
            // Their journey is to the hive stand rather than a tree hollow.
            if (yard != null && yard.Flights.Count > 0)
            {
                int id = yard.Bee.Id, count = yard.Flights.Count * Apiary.Workers;
                fine[id] ??= new WildBody(yard.Bee, true);
                coarse[id] ??= new WildBody(yard.Bee, false);
                tiny[id] ??= coarse[id].Silhouette();
                workers = new Flock(null, fine[id], coarse[id], tiny[id]);
                occupants += count;
                vertices = Math.Min(Budget, vertices + count * fine[id].Coat.Length);
            }
            all = flocks.ToArray();
            visitors = new Visitor[occupants];
            previous = new WildBody[occupants];
            Frames = new AnimalSkin.Frame[vertices];
            Coats = new AnimalSkin.Coating[vertices];
            Indices = new ushort[vertices * 6];
        }

        void Index(in Flock f)
        {
            Point a = f.Route.Minimum, b = f.Route.Maximum;
            Point center = frame.ToGeographic((a + b) * .5f);
            Point d = (b - a) * .5f;
            Point x = frame.North.Right, z = frame.North;
            float w = Abs(x.X) * d.X + Abs(x.Z) * d.Z + f.Limit;
            float h = Abs(z.X) * d.X + Abs(z.Z) * d.Z + f.Limit;
            static int Bin(float v) => ((int)Floor(v) + SurveyGrid.Span) / SurveyGrid.Chunk;
            int x0 = Math.Max(0, Bin(center.X - w)), x1 = Math.Min(Grid - 1, Bin(center.X + w));
            int z0 = Math.Max(0, Bin(center.Z - h)), z1 = Math.Min(Grid - 1, Bin(center.Z + h));
            for (int j = z0; j <= z1; ++j)
            for (int i = x0; i <= x1; ++i)
                (nearby[j * Grid + i] ??= new List<Flock>()).Add(f);
        }

        // A marine route measures the still waterline. The skin rides the
        // wave under it. As the sea ebbs the belly can settle on the bed.
        // The swim rig lowers the feet by exactly one draft in either case.
        internal static WildPose Afloat(in WildPose pose, float draft, in Water water)
        {
            if (pose.Support != WildSupport.Water || draft <= 0 || !water.Marine) return pose;
            return pose.WithHeight(Max(water.Level,water.Bed+draft));
        }

        // Stable angular size bands give nearby animals priority at the
        // vertex budget without sorting a crowd or reshuffling its coat
        // buffer every time two members pass one another.
        public delegate WildPose FlightObservation(WildRange route, int member, in WildPose pose, float prior, float now);

        public void Show(Point eye, float y, float yaw, float pitch, float clock, float seconds,
                         float diagonalCosine = 0, in WildPassage passage = default,
                         in WildSurface surface = default, WildFeet feet = null,
                         Action<Point, float, ulong> rooting = null,
                         IReadOnlyList<(int Member, WildPose Pose)> bees = null, FlightObservation flight = null)
        {
            float previousSound = heardAt;
            heardAt = rooting == null && flight == null ? float.NegativeInfinity : seconds;
            if (feet != null) feet.Count = 0;
            int last = Bodies;
            Count = IndexCount = Bodies = Detailed = Omitted = 0;
            Changed = false;
            for (int i = 0; i < heads.Length; i++) heads[i] = -1;
            int chunk = SurveyGrid.Owner(frame.ToGeographic(eye));
            var bank = chunk < 0 ? null : nearby[chunk];
            int n = chunk < 0 ? all.Length : bank?.Count ?? 0;
            int used = 0, remaining = Math.Min(DetailBudget, Frames.Length);
            Point forward = Point.Forward(yaw) * Cos(pitch);
            float lift = Sin(pitch);
            for (int i = 0; i < n; i++)
            {
                var f = chunk < 0 ? all[i] : bank[i];
                var r = f.Route;
                float range = f.Limit;
                if (eye.X + range < r.Minimum.X || eye.X - range > r.Maximum.X ||
                    eye.Z + range < r.Minimum.Z || eye.Z - range > r.Maximum.Z) continue;
                for (int j = 0; j < r.Slots; ++j)
                {
                    if (!passage.Observe(r, j, clock, out int member, out var p)) continue;
                    if (supports != null) p = supports.Place(r, p);
                    // A nearby bird is audible behind the listener too.
                    if (flight != null && p.Support == WildSupport.Air &&
                        WildRange.HasWingBones(r.Species.Form) && (p.At - eye).Squared < 24 * 24)
                        p = flight(r, member, p, previousSound, seconds);
                    Offer(f, p, member);
                }
            }
            if (workers.Near != null && bees != null)
                for (int i = 0; i < bees.Count && used < visitors.Length; ++i)
                {
                    var visitor = bees[i];
                    Offer(workers, visitor.Pose, visitor.Member);
                }

            void Offer(in Flock f, in WildPose p, int member)
            {
                var d = p.At - eye;
                float dy = p.Y - y;
                float square = d.Squared + dy * dy;
                // Conservative cone around all four frustum corners.
                // Roll leaves this angle unchanged.
                if (square > f.Limit * f.Limit) return;
                if (rooting != null && f.Near.Species.Form == Creature.Boar && square < 12 * 12)
                    f.Near.Scratch(p, f.Route.Index, member, previousSound, seconds, rooting);
                float depth = d.Dot(forward) + dy * lift + f.Radius;
                if (depth < 0 || depth * depth < square * diagonalCosine * diagonalCosine) return;
                float size = square * f.Unit;
                // Resolve a full-body turn at four lengths before
                // sharing detail with more distant animals. Stable
                // bands keep companions from exchanging skins as
                // their shoulder positions cross.
                int k = size < 16 ? 0 : size < 36 ? 1 : size < 100 ? 2 : size < 196 ? 3 :
                        size < 784 ? 4 : size < 3600 ? 5 : size < 14400 ? 6 : 7;
                var coarse = k >= f.Outline ? f.Tiny : f.Far;
                visitors[used] = new Visitor { Near = f.Near, Far = coarse, Member = member, Pose = p, Next = -1 };
                remaining -= coarse.Coat.Length;
                if (heads[k] < 0) heads[k] = used;
                else visitors[tails[k]].Next = used;
                tails[k] = used++;
            }

            var low = new V(float.MaxValue);
            var high = new V(float.MinValue);
            for (int k = 0; k < heads.Length; ++k)
            for (int i = heads[k]; i >= 0; i = visitors[i].Next)
            {
                ref readonly var v = ref visitors[i];
                // Reserve a silhouette for every animal before spending
                // the rest of the batch on fine joints and flight feathers.
                int extra = v.Near.Coat.Length - v.Far.Coat.Length;
                bool fine = k < CloseBands && extra <= remaining;
                if (fine) { remaining -= extra; ++Detailed; }
                var body = fine ? v.Near : v.Far;
                int count = body.Coat.Length;
                if (Count + count > Frames.Length) { ++Omitted; continue; }
                if (previous[Bodies] != body)
                {
                    previous[Bodies] = body;
                    Changed = true;
                }
                if (Changed)
                {
                    Array.Copy(body.Coat, 0, Coats, Count, count);
                    for (int t = 0; t < body.Indices.Length; ++t)
                        Indices[IndexCount + t] = (ushort)(Count + body.Indices[t]);
                }
                var pose = surface.Place(v.Pose, body.Species, seconds, out var floating);
                body.Pose(pose, seconds, v.Member, Frames, Count, floating);
                feet?.Record(body, pose, eye, y);
                var at = new V(pose.At.X, pose.Y, pose.At.Z);
                var margin = new V(3 * body.Species.Length);
                low = V.Min(low, at - margin);
                high = V.Max(high, at + margin);
                Count += count;
                IndexCount += body.Indices.Length;
                ++Bodies;
            }
            // Invalidate the next unused slot, since a previously longer
            // prefix could have left its bytes at another vertex offset.
            if (last != Bodies) Changed = true;
            if (Bodies < previous.Length) previous[Bodies] = null;
            Minimum = Count == 0 ? default : low;
            Maximum = Count == 0 ? default : high;
        }
    }
}

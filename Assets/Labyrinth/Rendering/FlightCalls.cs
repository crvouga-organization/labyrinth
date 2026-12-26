using Labyrinth.Art;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    public readonly struct FlightCall
    {
        public enum Sound : byte { Feathers, Finch, Gull }

        public readonly Sound Kind;
        public readonly Point At;
        public readonly float Y, Strength, Length;
        public readonly ulong Id;

        internal FlightCall(Sound kind, in WildPose pose, float length, float strength, ulong id)
        {
            Kind = kind;
            At = kind == Sound.Feathers ? pose.At : pose.At + pose.Forward * (.43f * length);
            Y = pose.Y + .44f * length;
            Strength = strength;
            Length = length;
            Id = id;
        }
    }

    // Listen to the same birds crossing the survey, even as they pass
    // behind a walker. An alarm needs a real bystander in sight. Moving
    // the listener alone changes propagation, never the bird's decision.
    public sealed class FlightCalls
    {
        readonly IIsland island;
        readonly AnimalNews news;
        readonly QuayFlight quay;
        readonly IslandRelief relief;
        readonly float[] called;
        readonly int[] singer;
        readonly FlightCall[] calls = new FlightCall[16];
        public int Count { get; private set; }
        public ref readonly FlightCall this[int index] => ref calls[index];
        public readonly WildBatch.FlightObservation Observe;

        internal FlightCalls(IIsland island, AnimalNews news, QuayFlight quay, WildlifeRoutes routes)
        {
            this.island = island;
            this.news = news;
            this.quay = quay;
            relief = IslandRelief.For(island);
            called = new float[routes.Ranges.Count];
            singer = new int[called.Length];
            Observe = Pass;
        }

        ulong lastTick;

        internal void Clear()
        {
            Count = 0;
            // Rewinding a recording must not suppress its first alarm.
            if (news.Tick < lastTick) System.Array.Clear(singer, 0, singer.Length);
            lastTick = news.Tick;
        }

        static bool Intercepts(in Block wall, Point a, float low, Point b, float high)
        {
            if (wall.Top <= Min(low, high)) return false;
            if (low > wall.Top) a += (b - a) * ((low - wall.Top) / (low - high));
            if (high > wall.Top) b += (a - b) * ((high - wall.Top) / (high - low));
            Point mid = (a + b) * .5f - wall.Center, half = (b - a) * .5f;
            float x = Abs(half.X), z = Abs(half.Z);
            return Abs(mid.X) <= wall.Half.X + x && Abs(mid.Z) <= wall.Half.Z + z &&
                   Abs(mid.Dot(half.Right)) <= wall.Half.X * z + wall.Half.Z * x;
        }

        bool Seen(in WildPose bird, float length, int who)
        {
            Point a = bird.At, b = news.At[who];
            float low = bird.Y + .55f * length, high = news.Y[who] + 1.12f;
            if (quay != null && !quay.ClearSight(new System.Numerics.Vector3(a.X, low - .285f, a.Z), b, high))
                return false;
            if (relief.Blocked(a, low, b, high, 0, 0)) return false;
            if (island.EntranceShelter()?.Crosses(a, low, b, high) == true) return false;
            for (int j = 0; j < island.Plots.Count; ++j)
                if (Intercepts(island.Plots[j].Walls, a, low, b, high)) return false;
            var walls = island.FittedWalls();
            for (int j = 0; j < walls.Count; ++j)
            {
                var span = walls.Profile(j);
                for (int k = 0; k <= span.Steps; ++k)
                    if (Intercepts(span.Course(k), a, low, b, high)) return false;
            }
            int n = (int)Ceiling(2 * a.Distance(b));
            for (int i = 1; i < n; ++i)
            {
                float t = i / (float)n;
                Point p = a + (b - a) * t;
                float y = low + t * (high - low);
                if (relief.Obscures(p, y, island.Sample(p).Y, 0)) return false;
            }
            return true;
        }

        internal WildPose Attend(in AnimalSpecies species, in WildPose body)
        {
            if (body.Support != WildSupport.Air || body.Speed < .4f ||
                body.Action is not (WildAction.Outward or WildAction.Return)) return body;

            float length = species.Length;
            float reach = (3.8f + 5 * length) * (1 - .32f * news.Rain);
            float pressure = 0, turn = 0;
            for (int i = 0; i < news.Count; ++i)
            {
                Point to = news.At[i] - body.At;
                if (to.Squared > 2 * reach * reach) continue;
                float rise = news.Y[i] + 1.12f - body.Y;
                float r = reach * (.76f + .14f * Min(4, news.Pace[i]));
                float level = 1 - (to.Squared + rise * rise) / (r * r);
                float ahead = to.Dot(body.Forward);
                if (level <= pressure || ahead < -length || !Seen(body, length, i)) continue;
                pressure = level;
                turn = Rules.Clamp(Atan2(to.Dot(body.Forward.Right), Max(.3f, ahead)),
                                   -WildPose.LookLimit, WildPose.LookLimit);
            }
            return pressure > 0 ? body.WithAttention(Rules.Ease(pressure), turn, body.Speed) : body;
        }

        WildPose Pass(WildRange route, int member, in WildPose body, float prior, float now)
        {
            var pose = Attend(route.Species, body);
            if (WildBody.Downstroke(route.Species, pose, member, prior, now, out int cycle, out float drive))
                Loaded(route, member, pose, cycle, drive, now);
            return pose;
        }

        // The sheet birds carry a cosine phase in cycles. A downstroke
        // starts at the top and loads the primaries on the way past it.
        internal void Sheet(WildRange route, int member, in WildPose pose, float prior, float now, ref Mood mood)
        {
            float hz = AnimalWild.Beats(route.Species.Form);
            int cycle = (int)Floor(mood.Beat - .07f);
            float drive = mood.Power * mood.Fly;
            if (drive > .19f && prior < now && now - prior <= .2f &&
                mood.Beat - (now - prior) * hz - .07f < cycle)
                Loaded(route, member, pose, cycle, drive, now);
            if (singer[route.Index] == member + 1)
            {
                float t = now - called[route.Index];
                mood.Call = Rules.Ease(t / .06f) * Rules.Ease((.39f - t) / .17f);
            }
        }

        void Loaded(WildRange route, int member, in WildPose pose, int cycle, float drive, float now)
        {
            var species = route.Species;
            float length = species.Length;
            ulong id = Rules.Stream(((ulong)route.Index << 32) | (uint)member, (ulong)cycle);
            // Small wings stir a smaller volume of air. Owls' soft
            // primaries suppress this short high-frequency component.
            float speed = Max(0, pose.Speed - news.Wind.Dot(pose.Forward));
            float rush = drive * Min(1, length * 1.3f) * (.52f + .055f * Min(9, speed));
            if (species.Form == Creature.Owl) rush *= .16f;
            if (rush > .025f && Count < calls.Length)
                calls[Count++] = new FlightCall(FlightCall.Sound.Feathers, pose, length, rush, id);

            // A single warning to the rest of this flock on a loaded
            // stroke. Keep ordinary passage and distant gliding quiet.
            if (pose.Alert > .36f && drive > .55f && route.Slots > 1 && (singer[route.Index] == 0 ||
                now - called[route.Index] >= 2.6f) &&
                species.Form is Creature.Songbird or Creature.Gull && Count < calls.Length)
            {
                called[route.Index] = now;
                singer[route.Index] = member + 1;
                var kind = species.Form == Creature.Gull ? FlightCall.Sound.Gull : FlightCall.Sound.Finch;
                calls[Count++] = new FlightCall(kind, pose, length, .56f * pose.Alert, id ^ 0xac75UL);
            }
        }
    }
}

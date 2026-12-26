using System;
using System.Linq;
using System.Numerics;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Rendering;
using Labyrinth.Simulation;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckPierSeats(AnimalPlaces places)
        {
            var quay = places.Quay;
            if (quay == null) return;
            var harbor = places.Island.Port.Harbor;
            for (int i = 0; i < harbor.Wharf.Count; ++i)
            {
                var house = harbor.Wharf.House(harbor, i);
                float top = StageRoof.Top(house);
                for (int post = house.First; post < house.First + 4; ++post)
                {
                    int index = post + (house.Side < 0 ? 0 : harbor.Bays + 1);
                    var seat = places.Gulls[index];
                    Require(seat.At.Y == top && seat.Level.Z == house.Rail.Z && house.Floor.Contains(seat.Level),
                        $"seed {places.Island.Seed} leaves a perch under the fish house");
                }
                var mid = house.Floor.Center;
                var through = new Vector3(mid.X, top - .4f, mid.Z);
                Require(!quay.Clear(new GullApproach(through, default, places.Gulls[0], 0)),
                    "a gull could fly through a roof");
            }
        }

        // A worker and the exposed seaward half of the pier. Change
        // only the cause under test, including the direction of sight.
        static void CheckBasketSight(AnimalPlaces places, int id)
        {
            var island = places.Island;
            var quay = places.Quay;
            var at = island.Port.Harbor.Landing - new Point(0, 4);
            var news = new AnimalNews();
            void Carry(float kg, bool tideglass = false)
            {
                news.Clear();
                news.Resident(island, new ActorPose(id, ActorKind.Resident,
                    new PropPose(at, Harbor.Deck, MathF.PI), default, default, kg), tideglass);
            }
            Carry(0);
            Require(news.Count == 1 && news.Loaded == 0, "an empty hand offers a meal");
            Carry(Harbor.CargoKg, true);
            Require(news.Count == 1 && news.Loaded == 0, "the Tideglass looks like catch");
            Carry(Harbor.CargoKg);
            Require(news.Loaded == 1, "weight alone identified the Tideglass");
            Carry(4);
            Require(news.Loaded == 1 && news.Baskets[0].Fisher == id, "no signal from a working fisher");
            var basket = news.Baskets[0];
            bool Seen(float metres) => quay.Sees(news,
                new Vector3(at.X, basket.Y - .285f, basket.Rim.Z - metres), basket);
            Require(Seen(18) && !Seen(20) && !Seen(-2), "the rim is invisible, too clear or visible through its bearer");
            news.Night = 1;
            Require(!Seen(3), "a bird reads a basket in darkness");
            news.Night = 0; news.Rain = 1;
            Require(Seen(6) && !Seen(14), "driving rain made no difference to a distant basket");
            news.Rain = 0;
            news.Add(Presence.Crew, at - new Point(0, 1.5f), Harbor.Deck, 0);
            Require(!Seen(4), "a gull sees through a crew member");
        }

        // Follow the village without player input. The second view
        // receives every observation save the loads. The third repeats
        // the first from a checkpoint. The fourth blocks one arrival.
        static void WatchPier(IIsland island, int minutes)
        {
            var plan = RunPlan.For(island);
            AnimalField New() => new AnimalField(island, plan, null, null, null);
            var actual = New();
            var harbor = island.Port.Harbor;
            if (actual.Places.Quay == null)
            {
                Console.WriteLine($"seed {island.Seed} has no roofed quay");
                return;
            }
            CheckPierSeats(actual.Places);
            var village = new Village(island, families: true);
            var other = Village.Restore(island, village.Save());
            foreach (ref readonly var worker in village.Residents)
                if (worker.Role == MarketRole.Fisher) { CheckBasketSight(actual.Places, worker.Id); break; }
            var blind = New();
            var copy = New();
            var stopped = New();
            var crew = new Sailor[Rules.Crew];
            var parts = Wharf.Parts(harbor).ToList();
            for (int i = 0; i < harbor.Wharf.Count; ++i)
            {
                var room = harbor.Wharf.House(harbor, i);
                var mid = room.At(.5f * (StageRoof.Start + StageRoof.End));
                var half = new Point(.5f * (StageRoof.End - StageRoof.Start), StageRoof.Edge);
                parts.Add((new Block(mid, half, StageRoof.Top(room)), Harbor.Deck + room.Eaves));
            }
            int contacts = 0, landings = 0, baskets = 0, changed = 0, ticks = minutes * 60 * Rules.Hz;
            long bytes = 0;
            var flock = actual.Gulls;
            var before = new Vector3[flock.Count];
            float fastest = 0, landing = 0, low = float.PositiveInfinity, far = 0;
            bool obstructed = false;
            void Advance(Village v, ulong tick) =>
                v.Step(tick, Crew.NextClock(v.Clock, tick, island.Climate.DaylightHours), crew);
            void Observe(AnimalField field, Village v, bool withhold = false, Point? block = null)
            {
                var news = field.News;
                news.Clear();
                news.Tick = v.Tick; news.Seconds = v.Tick / (double)Rules.Hz; news.Clock = v.Clock; news.Alpha = 1;
                news.Rain = v.Weather.Rain; news.Wind = v.Weather.WindVelocity;
                news.Night = AnimalNews.Dark(v.Clock, island.Frame.North, island.Climate, news.Rain);
                foreach (ref readonly var r in v.Residents)
                {
                    var who = r.Identity;
                    var face = new ResidentAppearance(who.Face, who.People, who.Age, who.Height, who.Complexion, r.Occupation);
                    news.Resident(island, new ActorPose(r.Id, ActorKind.Resident,
                        new PropPose(r.Position, r.Y, r.Yaw), r.Velocity, r.Gaze, withhold ? 0 : r.LoadKg, appearance: face), r.Load == Goods.Tideglass);
                }
                if (block.HasValue) news.Add(Presence.Crew, block.Value, Harbor.Deck, 0);
                field.Step();
            }
            for (int n = 1; n <= ticks; ++n)
            {
                Advance(village, (ulong)n);
                Advance(other, (ulong)n);
                if (n == Math.Min(60 * Rules.Hz, ticks / 2)) other = Village.Restore(island, other.Save());
                int watching = flock.Visitor;
                var memory = GC.GetAllocatedBytesForCurrentThread();
                Observe(actual, village);
                if (n > Rules.Hz) bytes += GC.GetAllocatedBytesForCurrentThread() - memory;
                Observe(blind, village, true);
                Observe(copy, other);
                Require(blind.Gulls.Visitor < 0, "a gull inspects an empty-handed carrier");
                Require(flock.Visitor == copy.Gulls.Visitor && actual.Cries == copy.Cries, "the recovered watch diverged");
                for (int c = 0; c < actual.Cries; ++c)
                    Require(actual.Cry(c).At == copy.Cry(c).At && actual.Cry(c).Kind == copy.Cry(c).Kind,
                        "a cry moved on recovery");
                for (int i = 0; i < actual.Crows.Count; ++i)
                    Require(actual.Crows.At(i, actual.News, out _) == blind.Crows.At(i, blind.News, out _),
                        "covering a basket changed a crow");
                if (!obstructed)
                {
                    bool occupied = watching >= 0 && flock.Visitor == watching && n > flock.Approach.Start * Rules.Hz + 2;
                    Observe(stopped, village, block: occupied ? flock.Approach.Seat.Level : null);
                    if (occupied)
                    {
                        Require(stopped.Gulls.Visitor < 0, "a gull landed through a crew member");
                        obstructed = true;
                    }
                }
                baskets += actual.News.Loaded;
                if (flock.Visitor >= 0 && watching < 0)
                {
                    var leg = flock.Approach;
                    bool visible = false, called = false;
                    for (int i = 0; i < actual.News.Loaded; ++i)
                    {
                        var load = actual.News.Baskets[i];
                        if (load.Fisher != flock.Fisher || !actual.Places.Quay.Sees(actual.News, leg.From, load)) continue;
                        visible = true;
                        float distance = Vector3.Distance(leg.From + Vector3.UnitY * .285f, new Vector3(load.Rim.X, load.Y, load.Rim.Z));
                        low = MathF.Min(low, distance); far = MathF.Max(far, distance);
                    }
                    for (int i = 0; i < actual.Cries; ++i)
                        called |= actual.Cry(i).At == leg.From && actual.Cry(i).Kind == AnimalKind.Gull;
                    Require(visible && called && actual.Places.Quay.Clear(leg), "an approach lacks a sighting, call or clear route");
                    contacts++;
                }
                for (int i = 0; i < flock.Count; ++i)
                {
                    var p = flock.At(i, actual.News, out float air);
                    Require(p == copy.Gulls.At(i, copy.News, out _), "a flight moved on recovery");
                    if (n > 1) fastest = MathF.Max(fastest, Vector3.Distance(p, before[i]) * Rules.Hz);
                    if (p != blind.Gulls.At(i, blind.News, out _)) changed++;
                    Require(changed == 0 || contacts > 0, "covering a load changed flight before a sighting");
                    if (i == flock.Visitor && air == 0 && p == flock.Approach.Seat.At && before[i] != p)
                    {
                        landing = MathF.Max(landing, Vector3.Distance(p, before[i]) * Rules.Hz);
                        landings++;
                    }
                    before[i] = p;
                    if (p.Y > actual.Places.Quay.Top) continue;
                    var q = new Point(p.X, p.Z);
                    foreach (var part in parts)
                        if (p.Y + .22f > part.Bottom && p.Y + .22f < part.Box.Top && part.Box.Contains(q, .08f))
                            throw new InvalidOperationException($"seed {island.Seed} tick {n} gull {i} flies inside the wharf at {p}");
                }
            }
            Require(village.Save().SequenceEqual(other.Save()), "the village changed on checkpoint replay");
            Require(contacts == 0 || changed > 0 && obstructed, "an interested gull ignored an obstruction or a hidden basket");
            Require(landing < 1.5f, $"a gull hits its perch at {landing} m/s");
            Require(fastest < 30, $"seed {island.Seed} gull moved at {fastest} m/s");
            Require(bytes == 0, $"the gull watch allocated {bytes} bytes after warming");
            string sight = contacts > 0 ? $"{low:F1} to {far:F1} m" : "no sighting";
            Console.WriteLine($"seed {island.Seed} in {minutes} min, {baskets / (float)Rules.Hz:F1} basket seconds, " +
                $"approaches {contacts} from {sight}, landings {landings} at up to {landing:F2} m/s, peak {fastest:F1} m/s, {changed} changed samples, " +
                $"obstructed {obstructed}, checkpoint matched, no allocation");
        }
    }
}

using System;
using System.Collections.Generic;
using static System.MathF;

namespace Labyrinth.Contracts
{
    // A read-only observation. The same clock and chart produce the same
    // journey whether or not a client has ever seen this animal.
    public enum WildAction : byte { Rest, Outward, Feed, Drink, Search, Return }
    public enum WildSupport : byte { Ground, Air, Perch, Water }
    public enum TrailEnd : byte { Resource, Obstacle, Grade, Dry, Flooded, Cleared, Missing }

    public readonly struct WildPose
    {
        public readonly Point At, Forward;
        public readonly float Y, Slope, Speed, Travel, Effort;
        // Exactly one contact applies to a pose. The feet carry a
        // signed pivot angle in grounded rest, a waterline in metres
        // when drinking or a roost fraction in flight or on a perch.
        readonly float contact;
        bool Perching => Support == WildSupport.Air || Support == WildSupport.Perch;
        // Rotation from the settled heading to the standing one, in
        // radians. Effort walks this arc backwards when settling.
        public float Pivot => Support == WildSupport.Ground && Action == WildAction.Rest ? contact : 0;
        public float Roost => Perching ? contact : 0;
        // Signed metres relative to the root. A manually constructed
        // pose without a measured bank retains its feeding plane.
        public float Waterline => !Perching && Action == WildAction.Drink ? contact : float.NaN;

        // Radians around the local X axis, positive nose down.
        public float Pitch => Incline(Slope, Buoyancy, Support == WildSupport.Air);
        // The feet and torso can occupy different headings on one
        // slope. Keep the same limits when the rig changes frame.
        public static float Incline(float slope, float buoyancy, bool air = false)
        {
            float limit = air ? .39f : .73f;
            return -(1 - buoyancy) * Atan(Rules.Clamp(slope, -limit, limit));
        }
        // Three action bits and two support bits leave room for a
        // five-bit alert and six-bit signed glance in this same word.
        readonly ushort bearing;
        public WildAction Action => (WildAction)(bearing & 7);
        public WildSupport Support => (WildSupport)((bearing >> 3) & 3);
        public float Alert => ((bearing >> 5) & 31) / 31f;
        // Signed radians about +Y relative to Forward, positive right.
        public const float LookLimit = .72f;
        public float Glance => (unchecked((short)bearing) >> 10) * (LookLimit / 31);
        // Wing tuck and side slope need distinct supports. Reuse one
        // contact byte and keep the original 44-byte frame.
        readonly byte carried, posture;
        // Rise per metre to the actor's right, measured at the stance.
        public float CrossSlope => Support == WildSupport.Ground ? unchecked((sbyte)posture) / 127f : 0;
        public float Buoyancy => carried / 255f;
        public float WingRoom => Support == WildSupport.Air ? 1 - posture / 255f : 0;

        // Metres above datum, rise/run, m/s and metres travelled. Effort
        // ramps into a stationary action as the feet come to rest.
        // Roost is the fraction of a bat's inverted landing rotation.
        // Buoyancy frees the feet gradually as the water deepens.
        // Leave feathers folded while the feet are on the branch.
        public WildPose(Point at, float y, Point forward, float slope, float speed, float travel,
                        WildAction action, WildSupport support, float effort, float roost = 0, byte? buoyancy = null,
                        byte tucked = 0, float crossSlope = 0, float waterline = float.NaN,
                        float pivot = 0)
        {
            posture = support == WildSupport.Ground ?
                unchecked((byte)(sbyte)(127 * Rules.Clamp(crossSlope, -1, 1))) : tucked;
            At = at; Y = y; Forward = forward; Slope = slope; Speed = speed; Travel = travel;
            bearing = (ushort)((int)action | ((int)support << 3));
            Effort = effort;
            contact = support == WildSupport.Air || support == WildSupport.Perch ? roost :
                      action == WildAction.Drink ? waterline :
                      support == WildSupport.Ground && action == WildAction.Rest ? pivot : 0;
            carried = buoyancy ?? TrailPoint.Afloat(support);
        }

        public WildPose WithAttention(float alert, float glance, float speed) =>
            new WildPose(this, alert, glance, speed);

        WildPose(in WildPose source, float alert, float glance, float speed)
        {
            this = source;
            Speed = speed;
            int lift = (int)Round(31 * Rules.Clamp(alert, 0, 1));
            int yaw = (int)Round((31 / LookLimit) * Rules.Clamp(glance, -LookLimit, LookLimit));
            bearing = unchecked((ushort)((source.bearing & 31) | (lift << 5) | (yaw << 10)));
        }

        // Keep the measured water surface fixed when a solid under
        // the feet raises the root. A roost fraction has no length.
        public WildPose WithHeight(float y) => new WildPose(this, y);

        // Off its lane by so much. It turns half way round to where it goes,
        // so that it walks there more than it slides, and does nothing else.
        internal WildPose Beside(Point shift, float rise, float up) => new WildPose(this, shift, rise, up);

        WildPose(in WildPose source, Point shift, float rise, float up)
        {
            this = source;
            float far = shift.Length;
            At = source.At + shift;
            Y = source.Y + rise;
            if (!float.IsNaN(source.Waterline)) contact = source.contact - rise;
            Effort = source.Effort * (1 - Rules.Ease(up));
            Travel = source.Travel + far;
            if (far > 0)
                Forward = Point.Forward(source.Forward.Yaw + .6f * Rules.Ease(Min(1, far * 2)) * (source.Forward.Right.Dot(shift) / far));
        }

        WildPose(in WildPose source, float y)
        {
            this = source;
            Y = y;
            if (!float.IsNaN(source.Waterline)) contact = source.contact + (source.Y - y);
        }
    }

    public readonly struct TrailPoint
    {
        public readonly Point At;
        public readonly float Y, Along;
        public readonly WildSupport Support;

        // A byte in the existing alignment gap carries the fraction
        // of the animal's weight supported by water along this bank.
        internal readonly byte Buoyancy;
        internal static byte Afloat(WildSupport support) => support == WildSupport.Water ? (byte)255 : (byte)0;

        internal TrailPoint(Point at, float y, WildSupport support, float along = 0, byte? buoyancy = null)
        {
            At = at; Y = y; Support = support; Along = along;
            Buoyancy = buoyancy ?? Afloat(support);
        }

        internal TrailPoint Travel(float along) => new TrailPoint(At, Y, Support, along, Buoyancy);
    }

    public sealed class WildTrail
    {
        // Clearance above open water, in adult lengths, for a hovering
        // animal whose feet have no solid or buoyant support.
        public const float Hover = .16f;

        // Half the span of a stance, including the leading foot, in
        // adult lengths. Sample both sides of the loaded footprint.
        internal const float HalfStance = .262f;

        // Distances in adult lengths along the flight, from the feet.
        // The two lanes share the opening in the fork. Tuck the wings
        // until the toes lift clear, then spread through the first beat.
        public const float Release = 5.1f;
        public static float WingRoom(float lengths) => Rules.Ease((lengths - .19f) / .96f);

        readonly TrailPoint[] way;
        readonly float draft;

        // From the centreline to extended fingers or primaries in
        // adult lengths. A beat can take the tips farther from the
        // flight line as the body banks, so fit the whole stroke.
        public static float SemiSpan(AnimalSpecies s) => s.Form switch
        {
            Creature.Bat => s.Activity == Behaviour.Hunt ? 2.22f : 1.84f,
            Creature.Owl => 1.193f,
            Creature.Raptor => s.Activity == Behaviour.Fish ? 1.41f : 1.12f,
            Creature.Gull => 1.291f,
            Creature.Waterbird => s.Activity == Behaviour.Fish ? 1.075f : .90f,
            Creature.Songbird => .889f,
            _ => 0
        };

        public static float FlightRadius(AnimalSpecies s) => Max(1.42f, SemiSpan(s) + .125f);

        // In adult lengths from the root to the hip and from hip to tip.
        public const float Hip = .397f;
        public static float CanineBrush(Creature form) =>
            form == Creature.Wolf ? .507f : form == Creature.Fox ? .683f : 0;

        // Fraction of body length between the feet and the waterline
        // when afloat. The joint rig and survey use the same immersion.
        // A fish's route already measures the centre below the surface.
        public static float Immersion(Creature form) => form switch
        {
            Creature.Otter => .222f,
            Creature.Frog or Creature.Turtle => .166f,
            Creature.Waterbird or Creature.Gull => .211f,
            _ => 0
        };

        internal static float Height(in TrailPoint point, float draft) =>
            point.Support == WildSupport.Water ? point.Y - draft : point.Y;

        public int Count => way.Length;
        public TrailPoint this[int i] => way[i];
        public float Length => way[Count - 1].Along;
        public TrailEnd End { get; }

        // Both polylines run from the shelter to the same resource.
        // Traverse the second backwards for the return. They coincide
        // where the bank or passage has no room to pass.
        public WildTrail Inbound { get; }

        internal readonly bool TurnLeft;

        internal static float ReturnAngle(Point outward, Point inbound) =>
            PI + Atan2(outward.Right.Dot(inbound), outward.Dot(inbound));

        internal WildTrail(List<TrailPoint> points, TrailEnd end, float draft = 0, WildTrail inbound = null,
                           bool turnLeft = false)
        {
            way = points.ToArray();
            this.draft = draft;
            End = end;
            Inbound = inbound ?? this;
            TurnLeft = turnLeft;
        }

        // Return the lower station of the segment by accumulated 3D
        // distance so the stance and the movement interpolate the same
        // grade and keep the actual corner even on a change of slope.
        internal int At(float along, out TrailPoint point, out Point heading, out float grade, float turn = 0)
        {
            int a = 0, b = Count - 1;
            while (b - a > 1)
            {
                int m = (a + b) / 2;
                if (way[m].Along > along) b = m;
                else a = m;
            }
            TrailPoint from = way[a], to = way[b];
            float t = Rules.Clamp((along - from.Along) / (to.Along - from.Along), 0, 1);
            Point leg = to.At - from.At;
            // A swimming pose uses the surface, a walking one its feet.
            // Interpolate one continuous body level through the shallows.
            float y = Height(from, draft), dy = Height(to, draft) - y;
            float run = Max(.0001f, leg.Length);
            grade = dy / run;
            heading = leg * (1 / run);
            if (heading.Squared < .99f) heading = new Point(0, 1);
            var contact = t == 0 ? from.Support : t == 1 ? to.Support :
                from.Support == WildSupport.Air || to.Support == WildSupport.Air ? WildSupport.Air :
                t < .5f ? from.Support : to.Support;
            if (contact == WildSupport.Water) y += draft;
            byte buoyancy = (byte)(from.Buoyancy + t * (to.Buoyancy - from.Buoyancy) + .5f);
            point = new TrailPoint(from.At + leg * t, y + t * dy, contact, along, buoyancy);
            if (turn > 0 &&
                (a > 0 && along - from.Along < turn || b + 1 < Count && to.Along - along < turn))
                Bearing(along, a, turn, ref heading, ref grade);
            return a;
        }

        // Turn the body into the bend without rounding off the cleared
        // path. Blend signed changes of heading, even when a turn
        // goes past due south. The feet meet the original end tangents.
        void Bearing(float along, int leg, float reach, ref Point heading, ref float grade)
        {
            int first = leg + 1;
            while (first > 1 && way[first - 1].Along > along - reach) --first;
            float yaw = 0, pitch = 0;
            for (int i = first; i + 1 < Count && way[i].Along < along + reach; i++)
            {
                var p = way[i];
                float width = Min(reach, Min(p.Along, Length - p.Along));
                float w = Rules.Ease(.5f + .5f * (along - p.Along) / width);
                if (i <= leg) w -= 1;
                if (w == 0) continue;
                var before = way[i - 1];
                var after = way[i + 1];
                Point a = p.At - before.At, b = after.At - p.At;
                yaw += w * Atan2(a.Right.Dot(b), a.Dot(b));
                float y = Height(p, draft);
                pitch += w * (Atan2(Height(after, draft) - y, b.Length) -
                              Atan2(y - Height(before, draft), a.Length));
            }
            heading = Point.Forward(heading.Yaw + yaw);
            grade = Tan(Rules.Clamp(Atan(grade) + pitch, -1.56f, 1.56f));
        }
    }

    // A trip ends at the last reachable support. The survey's historical
    // route remains intact when a later wall blocks the occupied route.
    public sealed partial class WildRange
    {
        public readonly int Index;
        public readonly Colony Colony;
        public readonly SiteRecord Site;
        public readonly AnimalSpecies Species;
        public readonly WildTrail Food, Water;
        public readonly TrailEnd HomeStatus;
        public readonly Point Facing, Minimum, Maximum;
        public readonly float Pace;
        public readonly bool Flying;
        readonly bool open, hanging;
        readonly float sip;
        // One more normal drink at most for a full foraging circuit
        // walked in unshaded heat. This is a travel cost proxy, not a
        // prediction of water volume. Fit once before reserving traffic.
        static float DrinkTime(IIsland island, in AnimalSpecies species, WildTrail food, WildTrail water)
        {
            if (!Walker(species) || water.End != TrailEnd.Resource ||
                island is not ILayeredIsland { Atlas: { RegionalFlora: true } atlas }) return OrdinarySip;
            var band = species.Temperature;
            if (band.Max <= band.Min || species.Radius <= 0) return OrdinarySip;
            var frame = island.Frame;
            float Heat(WildTrail leg)
            {
                float cost = 0;
                for (int i = 1; i < leg.Count; ++i)
                {
                    var a = leg[i - 1];
                    var b = leg[i];
                    int cell = SurveyGrid.Index(frame.ToGeographic((a.At + b.At) * .5f));
                    if (cell < 0) continue;
                    var l = atlas.Land[cell];
                    float hot = Rules.Clamp((l.Temperature10 * .2f - band.Min - band.Max) /
                                            (band.Max - band.Min), 0, 1);
                    float sun = l.Sun / 255f * (1 - atlas.Regrowth[cell].Canopy / 255f);
                    cost += (b.Along - a.Along) * sun * hot;
                }
                return cost;
            }
            float metres = Heat(food) + Heat(food.Inbound) + Heat(water);
            return OrdinarySip * (1 + Min(1, metres / (2 * species.Radius + species.WaterRange)));
        }
        // Reserve passing space at shoulder scale. Mice and insects
        // stay on their own smaller tracks.
        internal static bool Walker(AnimalSpecies s) =>
            s.Length >= .13f && s.Form != Creature.Fish && !Flies(s.Form);

        // A burrow or den can rotate occupants through one entrance.
        // At an exposed lair each member needs a permanent exterior body.
        public readonly int Slots;
        public bool Walking => HomeStatus == TrailEnd.Resource && Walker(Species);
        internal readonly BankContact? Bank;
        public Point? DrinkingAt => Bank?.At;
        public Point? DrinkingSource => Bank?.Source;
        readonly float wake, span, meal, forage, drink, fromFood, fromWater, first, cycle, spacing;
        const float Day = (float)Rules.Day / Rules.Hz;

        internal WildRange(int index, Colony colony, SiteRecord site, AnimalSpecies species, Point facing,
                           WildTrail food, WildTrail water, TrailEnd homeStatus, Departures survey = null,
                           WildTrail[] places = null, IIsland island = null, BankContact? bank = null)
        {
            Index = index; Colony = colony; Site = site; Species = species;
            Food = food; Water = water; Facing = facing; HomeStatus = homeStatus;
            Bank = bank;
            Flying = Flies(species.Form);
            hanging = species.Form == Creature.Bat && food[0].Support == WildSupport.Perch;
            // The swept envelope includes the whole walk, not only the
            // home chunk. A long-range hunter remains visible at its prey.
            Point low = food[0].At, high = low;
            void Include(WildTrail trail)
            {
                for (int j = 1; j < trail.Count; j++)
                {
                    var p = trail[j].At;
                    low = new Point(Min(low.X, p.X), Min(low.Z, p.Z));
                    high = new Point(Max(high.X, p.X), Max(high.Z, p.Z));
                }
            }
            Include(food); Include(water);
            if (food.Inbound != food) Include(food.Inbound);
            if (water.Inbound != water) Include(water.Inbound);
            beds = places;
            if (beds != null)
                foreach (var path in beds) Include(path);
            Minimum = low; Maximum = high;
            float length = species.Length;
            Pace = Commute(species);
            wake = Hour(species.Awake);
            span = Active(species, wake);
            meal = Meal(species);
            sip = DrinkTime(island, species, food, water);
            float rest = Pause(meal);
            if (beds != null)
            {
                outFood = new Grade(island, food, length, true,
                                    meal: food.End == TrailEnd.Resource && colony.Prey == 0);
                outBank = new Grade(island, water, length, true);
                backFood = food.Inbound == food ? outFood : new Grade(island, food.Inbound, length, true);
                backBank = water.Inbound == water ? outBank : new Grade(island, water.Inbound, length, true);
                sleeping = new WildPose[beds.Length];
                bedding = new Grade[beds.Length];
                for (int i = 0; i < beds.Length; ++i)
                {
                    lead = Max(lead, Duration(beds[i]) + Rise);
                    bedding[i] = new Grade(island, beds[i], length, false);
                    sleeping[i] = Lie(i);
                }
                rest = Max(rest, 2 * lead + 1.09f);
            }
            forage = Duration(Food);
            drink = Duration(Water);
            fromFood = Duration(Food.Inbound);
            fromWater = Duration(Water.Inbound);
            first = forage > 0 || Food.End == TrailEnd.Resource ? forage + fromFood + meal + rest : 0;
            cycle = first + (drink > 0 || Water.End == TrailEnd.Resource ? drink + fromWater + sip + rest : 0);
            // Leave enough time for the previous visitor to feed and
            // clear the site by a body length. Even a populous insect
            // colony never puts its entire population onto one blossom.
            float interval = Min(cycle, span);
            // Include acceleration and braking at the tip. Both visits
            // can also end at one bank. Keep the two queues out of each
            // other's way there and at the shelter entrance.
            float clearance = RampSeconds + length / Pace;
            open = colony.Home == Refuge.Roost || colony.Home == Refuge.Pool || colony.Home == Refuge.ReedBed ||
                   (colony.Home == Refuge.Nest && species.Form != Creature.Ant);
            float entrance = open ? rest + clearance : clearance;
            bool sharedTrail = survey != null && Walker(species) && !open && cycle > 0 &&
                               cycle <= span && homeStatus == TrailEnd.Resource;
            float capacity = interval / Max(entrance, meal + clearance);
            int visitors = sharedTrail ? (int)Ceiling(capacity) :
                (forage == 0 && drink == 0) || forage + fromFood + meal > span ? 1 : (int)Floor(capacity);
            int slots = Math.Min(beds?.Length ?? colony.Population, Math.Max(1, visitors));
            if (!sharedTrail && first > 0 && cycle > first)
            {
                bool shared = food[food.Count - 1].At.Distance(water[water.Count - 1].At) < length;
                while (slots > 1)
                {
                    float step = interval / slots;
                    float next = first % step;
                    float overlap = (first + drink - forage) % step;
                    if (Min(next, step - next) >= entrance &&
                        (!shared || overlap >= meal + clearance && step - overlap >= sip + clearance))
                        break;
                    --slots;
                }
            }
            // Departures from distinct beds can begin as soon as the
            // feeding place is free. Swept traffic can still delay them.
            streams = slots;
            Slots = beds?.Length ?? slots;
            spacing = sharedTrail && beds != null ?
                Min(interval / slots, meal + clearance) : interval / slots;
            if (sharedTrail) starts = survey.Fit(this);
        }

        public static bool Flies(Creature f) =>
            f == Creature.Bee || f == Creature.Moth || f == Creature.Butterfly || f == Creature.Fly ||
            f == Creature.Dragonfly || HasWingBones(f);

        public static bool HasWingBones(Creature f) =>
            f == Creature.Songbird || f == Creature.Waterbird || f == Creature.Raptor || f == Creature.Owl ||
            f == Creature.Bat || f == Creature.Gull;

        const float OrdinarySip = 2.2f, RampSeconds = .42f;

        // Metres per second at the travelling gait. The survey and
        // individual visits use the same pace and waking period.
        static float Commute(in AnimalSpecies s) => s.Form switch
        {
            Creature.Snail => .004f, Creature.Ant => .047f,
            Creature.Beetle or Creature.Spider => .093f,
            Creature.Cricket or Creature.Crab => .23f,
            Creature.Turtle => .13f, Creature.Fish => 1.58f * s.Length,
            Creature.Snake or Creature.Lizard => .44f,
            _ => Flies(s.Form) ? Min(10, .61f + 8 * Sqrt(s.Length)) : .56f + .96f * Sqrt(s.Length)
        };

        static float Active(in AnimalSpecies s, float from)
        {
            float span = Hour(s.Sleep) - from;
            return span <= 0 ? span + Day : span;
        }

        static float Meal(in AnimalSpecies s) => s.Activity == Behaviour.Pollinate ? 2.3f : 5 + 2 * s.Length;
        static float Pause(float meal) => 2.4f + .33f * meal;

        // One-way metres. The second budget is shared between two
        // return trips, first to eat, then to drink. The occupied island
        // will resolve weather, crossing delays and each individual bed.
        public static (float Food, float Both) ForagingReach(in AnimalSpecies s)
        {
            float pace = Commute(s);
            float meal = Meal(s);
            float time = Active(s, Hour(s.Awake)) - meal - 2 * RampSeconds;
            return (Max(0, time) * .5f * pace,
                    Max(0, time - Pause(meal) - OrdinarySip - 2 * RampSeconds) * .5f * pace);
        }

        // Six at dawn, eighteen at the same warning midpoint as the sun.
        static float Hour(int h)
        {
            const float sunset = (Rules.Dusk + Rules.Night) * .5f / Rules.Hz;
            int rel = (h + 18) % 24;
            return rel <= 12 ? rel * sunset / 12 : sunset + (rel - 12) * (Day - sunset) / 12;
        }

        static float Ramp(float duration) => Min(RampSeconds, duration * .25f);

        // A short acceleration and brake leave most of a long leg at
        // cruising speed. Integrate the same curve for distance and speed.
        static float Leg(float t, float duration, float distance, out float speed)
        {
            float ramp = Ramp(duration);
            float v = distance / (duration - ramp);
            if (t < ramp) { speed = v * t / ramp; return .5f * t * speed; }
            float left = duration - t;
            if (left < ramp) { speed = v * left / ramp; return distance - .5f * left * speed; }
            speed = v;
            return (t - .5f * ramp) * v;
        }

        float Duration(WildTrail trail) => trail.Length > 0 ? trail.Length / Pace + RampSeconds : 0;

        // A trail can reach food on the map and still take too long for
        // a return before sleep. Ask for the first visitor halfway through
        // its meal, including any wait at the entrance. As in ObserveSlot,
        // this is the ordinary day without live interruptions.
        public bool TryFirstMeal(out WildPose feeding)
        {
            if (Slots > 0 && HomeStatus == TrailEnd.Resource && Food.End == TrailEnd.Resource && Colony.Prey == 0)
            {
                float centre = (starts == null ? 0 : starts[0]) + lead + forage + .5f * meal;
                if (centre < span && ObserveSlot((wake + centre) % Day * Rules.Hz,0,out _,out var pose) &&
                    pose.Action == WildAction.Feed)
                {
                    feeding = pose;
                    return true;
                }
            }
            feeding = default;
            return false;
        }

        // The local clock is in simulation ticks including its interpolation
        // fraction. Re-entering a chunk never restarts a trip. Occupants
        // inside a burrow or hollow have a position but no exterior body.
        public bool Observe(float clock, int member, out WildPose body)
        {
            if ((uint)member >= Colony.Population) throw new ArgumentOutOfRangeException(nameof(member));
            if (beds != null && member >= BedCount) { body = Rest(); return false; }
            bool visible = ObserveSlot(clock, member % Slots, out int visitor, out body);
            if (visitor == member) return visible;
            body = Rest();
            return false;
        }

        int Visitor(int slot, int rounds)
        {
            int occupants = 1 + ((beds?.Length ?? Colony.Population) - 1 - slot) / streams;
            return slot + (rounds % occupants) * streams;
        }

        WildPose Rest()
        {
            var home = Food[0];
            return new WildPose(home.At, home.Y, Facing, 0, 0, 0, WildAction.Rest, home.Support, 0,
                                hanging ? 1 : 0, home.Buoyancy);
        }

        // An open-air member keeps its slot while it waits and sleeps.
        // Only the shared stretch of trail serves changing visitors.
        public bool ObserveSlot(float clock, int slot, out int member, out WildPose body)
        {
            if ((uint)slot >= Slots) throw new ArgumentOutOfRangeException(nameof(slot));
            member = slot;
            body = beds == null ? Rest() : sleeping[member];
            if (HomeStatus != TrailEnd.Resource) return false;
            bool outside = beds != null || slot == 0 && open;
            slot %= streams;
            float local = clock / Rules.Hz - wake;
            if (local < 0) local += Day;
            if (local >= span || cycle == 0) return outside;
            float start = slot * spacing;
            float t = local - start;
            if (t < 0) return outside;
            int rounds = (int)Floor(t / cycle);
            bool drinking;
            if (starts != null)
            {
                // A visitor can still be out when its successor is
                // normally due. Look back to the last actual departure,
                // including when only the water journey was possible.
                int k = 2 * (rounds * streams + slot);
                int leg = first == 0 ? 1 : 0;
                while (rounds > 0 && (k >= starts.Length || starts[k + leg] > local))
                {
                    --rounds;
                    k -= 2 * streams;
                }
                if (starts[k + leg] > local) return outside;
                drinking = first == 0 || cycle > first && local >= starts[k + 1];
                start = starts[drinking ? k + 1 : k];
                t = local - start;
            }
            else
            {
                start += rounds * cycle;
                t -= rounds * cycle;
                drinking = t >= first;
                if (drinking) { start += first; t -= first; }
            }
            int visitor = Visitor(slot, rounds);
            if (beds != null && visitor != member) return outside;
            member = visitor;
            var home = Food[0];
            WildTrail trail = drinking ? Water : Food;
            float duration = drinking ? drink : forage;
            float visit = drinking ? sip : meal;
            float inbound = drinking ? fromWater : fromFood;
            if (beds != null)
            {
                float end = duration + visit + inbound;
                if (start + end + 2 * lead > span) return outside;
                t -= lead;
                if (t < 0 || t >= end)
                {
                    body = Approach(member, t < 0 ? -t : t - end, t >= end);
                    return true;
                }
            }
            if (trail.Length == 0)
            {
                if (t >= visit || beds == null && slot != 0) return outside;
                var atHome = drinking ? WildAction.Drink : Colony.Prey > 0 ? WildAction.Search : WildAction.Feed;
                float contact = Rules.Ease(Min(t, Min(span - local, visit - t)) / .54f);
                Point hill = beds == null ? default : (drinking ? outBank : outFood).Last;
                var aim = Facing;
                if (drinking && Bank.HasValue && Bank.Value.Turn != 0)
                    aim = Point.Forward(Facing.Yaw + Bank.Value.Turn * contact);
                body = new WildPose(home.At, home.Y, aim, aim.Dot(hill), 0, 0, atHome, home.Support, contact,
                                    hanging ? 1 : 0, home.Buoyancy, crossSlope: aim.Right.Dot(hill),
                                    waterline: Bank?.Level ?? float.NaN);
                return true;
            }
            float available = span - start;
            // Do not shorten every late trip to fit the remaining light.
            // That would send an entire colony back through the same
            // point at one instant. The last visitor needs a full return
            // window. A site too far even at waking can only be searched
            // for, once, from the start of the active period.
            bool partial = duration + inbound + visit > span;
            if (partial && start > 0) return outside;
            float time = partial ? Min(duration, (span - visit) * .5f) : duration;
            float leave = time + visit;
            float arrive = leave + (partial ? time : inbound);
            if (time < .05f || (!partial && available < arrive) || t >= arrive) return outside;
            float back = arrive - t;
            bool returning = t >= leave;
            bool stopped = t >= time && !returning;
            float distance = partial ? Pace * (time - Ramp(time)) : trail.Length;
            var path = returning && !partial ? trail.Inbound : trail;
            float reach = partial ? distance : path.Length;
            float speed = 0, effort = 0;
            float along = stopped ? distance : Leg(returning ? back : t,
                returning && !partial ? inbound : time, reach, out speed);
            bool onFoot = Walker(Species);
            float turnRoom = onFoot ? Min(.82f * Species.Length, .36f * Pace) :
                home.Support == WildSupport.Perch && HasWingBones(Species.Form) ?
                Min(2.4f * Species.Length, .15f * Pace) : 0;
            int section = path.At(along, out var point, out var forward, out float slope, turnRoom);
            WildAction action = WildAction.Outward;
            if (stopped)
            {
                action = partial || trail.End != TrailEnd.Resource ? WildAction.Search :
                         drinking ? WildAction.Drink :
                         Colony.Prey > 0 ? WildAction.Search : WildAction.Feed;
                effort = Rules.Ease(Min(t - time, leave - t) / .54f);
                float turn = Rules.Ease(1 - (leave - t) / .54f);
                if (turn > 0)
                {
                    float angle = PI, backSlope = -slope;
                    if (!partial && trail.Inbound != trail)
                    {
                        trail.Inbound.At(trail.Inbound.Length, out _, out var reverse, out float rise);
                        angle = WildTrail.ReturnAngle(forward, reverse);
                        backSlope = -rise;
                    }
                    if (!partial && trail.TurnLeft) angle -= 2 * PI;
                    forward = Point.Forward(forward.Yaw + angle * turn);
                    slope += (backSlope - slope) * turn;
                }
            }
            else if (returning)
            {
                action = WildAction.Return;
                forward = -forward;
                slope = -slope;
            }
            float settle = Rules.Ease(Min(t, back) / Min(.4f, time));
            if (settle < 1)
            {
                if (turnRoom > 0)
                {
                    // Anchor the settling rotation to one tangent so a
                    // corner crossing the opposite heading cannot flip it.
                    Point axis = (path[1].At - home.At) * (returning ? -1 : 1);
                    float angle = Atan2(Facing.Right.Dot(axis), Facing.Dot(axis));
                    forward = Point.Forward(forward.Yaw - angle * (1 - settle));
                }
                else
                {
                    float angle = Atan2(Facing.Right.Dot(forward), Facing.Dot(forward));
                    forward = Point.Forward(Facing.Yaw + angle * settle);
                }
            }
            if (action == WildAction.Drink && Bank.HasValue && Bank.Value.Turn != 0)
                forward = Point.Forward(forward.Yaw + Bank.Value.Turn * effort);
            float side = 0;
            if (beds != null && along < 3 * Species.Length)
            {
                bool inboundPath = returning && !partial;
                var soil = drinking ? (inboundPath ? backBank : outBank) : (inboundPath ? backFood : outFood);
                side = soil.Fit(path, section, along, forward, ref slope);
            }
            if (action == WildAction.Drink && Bank.HasValue && point.Support == WildSupport.Ground)
                side += (Bank.Value.CrossSlope - side) * effort;
            if (action == WildAction.Feed && beds != null && point.Support == WildSupport.Ground)
                side += (forward.Right.Dot(outFood.Last) - side) * effort;
            byte tucked = 0;
            if (!onFoot && turnRoom > 0 && along < WildTrail.Release * Species.Length)
                tucked = (byte)(255 * (1 - WildTrail.WingRoom(along / Species.Length)) + .5f);
            body = new WildPose(point.At, point.Y, forward, slope, speed,
                returning ? distance + reach - along : along, action, point.Support, effort,
                hanging ? 1 - settle : 0, point.Buoyancy, tucked, side, Bank?.Level ?? float.NaN);
            return true;
        }
    }
}

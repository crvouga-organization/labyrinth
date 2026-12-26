using System;
using System.Runtime.CompilerServices;

namespace Labyrinth.Contracts
{
    // What the water does at one place and one moment. The authority moves
    // hunters, foes and whatever floats by it, and every host works out the
    // same from the shared clock, so none of it is ever sent.
    public readonly struct Water
    {
        public readonly float Level, Bed;       // metres, as every height
        public readonly Point Current;          // m/s near the surface
        public readonly float White;            // share of it that is broken
        public readonly bool Marine, Frozen;    // salt water, and ice that bears a body
        internal Water(float level, float bed, Point current, float white, bool marine, bool frozen = false)
        {
            Level = level; Bed = bed; Current = current; White = white; Marine = marine; Frozen = frozen;
        }
        public float Depth => MathF.Max(0, Level - Bed);
        public bool Dry => Level <= Bed;
    }

    // How a hull lies on the water. Metres and radians, bow up and starboard
    // down are positive.
    public readonly struct Ride
    {
        public readonly float Heave, Pitch, Roll;
        public Ride(float heave, float pitch, float roll) { Heave = heave; Pitch = pitch; Roll = roll; }
        // Metres a place on the deck is lifted, from its offset to the middle.
        public float Lift(Point offset) => Heave + Pitch * offset.Z - Roll * offset.X;
        public static Ride Between(in Ride a, in Ride b, float t) =>
            new Ride(a.Heave + (b.Heave - a.Heave) * t, a.Pitch + (b.Pitch - a.Pitch) * t, a.Roll + (b.Roll - a.Roll) * t);
    }

    // Sea, brooks and pools of one island behind one question.
    public sealed class Waters
    {
        static readonly ConditionalWeakTable<IIsland, Waters> charts = new ConditionalWeakTable<IIsland, Waters>();
        static readonly ConditionalWeakTable<IIsland, Waters>.CreateValueCallback mount = island => new Waters(island);
        public static Waters For(IIsland island) => charts.GetValue(island, mount);

        readonly IIsland island;
        public Swell Swell { get; }
        public Brook Brook { get; }

        Waters(IIsland island)
        {
            this.island = island;
            Swell = Swell.For(island);
            Brook = Brook.For(island);
        }

        // Metres from trough to crest of the open swell.
        public static float Size(float rain) => .85f + .7f * rain;

        // Fresh water freezes where it is cold: still water from bank to bank,
        // quick water only along its sides. The sea never does.
        public Water At(Point p, float seconds, float rain, bool cold = false)
        {
            Surface s = island.Sample(p);
            float level = s.Depth > 0 ? s.Water : -1e3f, white = 0;
            Point current = s.Depth > 0 ? s.Flow : default;
            bool marine = s.Water <= Harbor.Sea + .06f, closed = cold;
            if (!marine && s.Depth > 0 && s.Flow.Squared > .01f && Brook.Abreast(p, out var run, out float across) && run.Share > .5f)
            {
                // Beside the water lies the gravel it leaves dry.
                level = MathF.Abs(across) <= 1 ? Brook.Surface(run, across, run.Level, s.Y) : -1e3f;
                current = Brook.Current(run, across);
                white = run.White;
                closed &= MathF.Abs(across) > Swell.BrookOpen(run.Speed);
            }
            if (Swell.Charted && s.Y < Harbor.Sea + 1.6f)
            {
                var at = Swell.At(p);
                if (at.Shore > -14)
                {
                    float sea = Harbor.Sea + Swell.Rush(at, p, s.Y - Harbor.Sea, seconds, Size(rain), out float push, out float broken);
                    if (sea > level || marine)
                    {
                        level = sea;
                        current = sea > s.Y ? Swell.Way(p) * push : default;
                        white = broken;
                        marine = true;
                    }
                }
            }
            if (closed && !marine && level > s.Y && level - s.Y <= IslandRules.IceDepth) return new Water(level, s.Y, default, 0, false, true);
            return new Water(level, s.Y, current, white, marine);
        }

        // Only the height of the sea, for hulls and for the check against the picture.
        public float Sea(Point p, float seconds, float rain) => Harbor.Sea + Swell.Height(p, seconds, Size(rain));

        // A hull spans the waves shorter than itself and rides the long ones.
        // Where the keel touches the bed it lies still, and lines and fenders
        // hold it at a berth.
        public Ride Aboard(Point middle, float halfLength, float halfWidth, float seconds, float rain, float held = 0)
            => Aboard(middle, new Point(0,1), halfLength, halfWidth, seconds, rain, held);

        public Ride Aboard(Harbor harbor, in BoatPose boat, float seconds, float rain)
        {
            // The hoisting tackles share the ship's motion. The boat is
            // allowed to ride freely as it draws clear of the hooks.
            if (boat.Gathered == 0) return default;
            float free = boat.Gathered * Rules.Ease((boat.Center.Z-harbor.Ship.Z-Tender.Station)/3);
            float held = 1 - Rules.Ease(boat.Center.Distance(harbor.Berth)/2.7f);
            var ride = Aboard(boat.Center, boat.Forward, Tender.HalfLength, Tender.HalfBeam, seconds, rain, held);
            return Ride.Between(default,ride,free);
        }

        Ride Aboard(Point middle, Point forward, float halfLength, float halfWidth, float seconds, float rain, float held)
        {
            float size = Size(rain), sum = 0, bow = 0, side = 0;
            const int along = 5;
            for (int i = 0; i < along; i++)
            {
                float z = (i / (along - 1f) * 2 - 1) * .8f;
                for (int k = -1; k <= 1; k += 2)
                {
                    float h = Swell.Height(middle + forward.Right*(k * halfWidth) + forward*(z * halfLength), seconds, size);
                    sum += h;
                    bow += h * z;
                    side += h * k;
                }
            }
            const int n = 2 * along;
            float spread = 0;
            for (int i = 0; i < along; i++) { float z = (i / (along - 1f) * 2 - 1) * .8f; spread += 2 * z * z; }
            float deep = Swell.At(middle).Depth, free = Rules.Clamp((deep - .35f) / .7f, .12f, 1) * (1 - .6f * held);
            // The wind makes a small roll of its own.
            float rock = .012f + .02f * rain;
            float roll = -side / (n * halfWidth) + rock * MathF.Sin(seconds * 1.7f + middle.X * .1f) * .6f + rock * .5f * MathF.Sin(seconds * 2.63f);
            float pitch = bow / (spread * halfLength) + rock * .3f * MathF.Sin(seconds * 1.31f + 1);
            return new Ride(sum / n * free * .8f, Rules.Clamp(pitch, -.16f, .16f) * free, Rules.Clamp(roll, -.16f, .16f) * free);
        }

        // How loud the water is where somebody listens, 0 to about 1.
        public readonly struct Voice
        {
            // The roar of the whole beach, the wave that breaks just now, the
            // hiss of its run up the sand, running water, rain on water.
            public readonly float Surf, Break, Wash, Brook, Rain;
            // Where the nearest of each comes from.
            public readonly Point Shore, Bank;
            internal Voice(float surf, float crash, float wash, float brook, float rain, Point shore, Point bank)
            {
                Surf = surf; Break = crash; Wash = wash; Brook = brook; Rain = rain; Shore = shore; Bank = bank;
            }
        }

        public Voice Heard(Point ear, float seconds, float rain, bool cold = false)
        {
            float surf = 0, crash = 0, wash = 0, size = Size(rain), weight = 0;
            Point shore = default;
            if (Swell.Charted)
                // A ring of places near and far. Each answers for its patch of sea.
                for (int ring = 0; ring < 4; ring++)
                for (int k = 0; k < 8; k++)
                {
                    float far = 4 * MathF.Pow(2.1f, ring);
                    Point p = ear + Point.Forward((k + .5f * (ring & 1)) * MathF.PI / 4) * far;
                    var at = Swell.At(p);
                    if (at.Depth < -.3f || at.Depth > 4 || at.Shore < -10) continue;
                    Swell.Rush(at, p, -at.Depth, seconds, size, out float push, out float white);
                    float near = 1 / (1 + far * far * .004f), breaks = at.Open * size * (at.Depth < 2.2f ? 1 : .25f);
                    surf += near * breaks;
                    if (at.Depth > .4f) crash += near * breaks * white;
                    else wash += near * MathF.Abs(push) * .4f * at.Open;
                    shore += p * (near * breaks);
                    weight += near * breaks;
                }
            shore = weight > 0 ? shore * (1 / weight) : ear;
            // Ice shuts most of a brook's voice in.
            float brook = Brook.Heard(ear, out Point bank) * (cold ? .45f : 1);
            Surface under = island.Sample(ear);
            return new Voice(Loud(surf * .16f), Loud(crash * .5f), Loud(wash * .4f), brook,
                             rain * (.25f + .75f * Rules.Clamp(weight * .2f + (under.Depth > 0 ? .5f : 0), 0, 1)), shore, bank);
        }

        static float Loud(float x) => x / (1 + x) * 1.25f;
    }
}

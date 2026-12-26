using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Art
{
    // A swimmer's attitude about its waterline and the available stroke
    // depth in metres. Only a shoal needs a second bearing at the tips.
    public readonly struct Buoyancy
    {
        public readonly Ride Attitude;
        public float Depth => depth ?? float.PositiveInfinity;
        readonly float? depth;
        internal readonly IIsland Shoal;

        internal Buoyancy(Ride attitude, float depth, IIsland shoal = null)
        {
            Attitude = attitude;
            this.depth = depth;
            Shoal = shoal;
        }
    }

    // A rendering frame supplies the same connected sea, rain and wind
    // to the live mesh and to an occasional exact survey pick. No sample
    // is needed until a real animal is selected from the local ranges.
    public readonly struct WildSurface
    {
        public delegate Ride Footprint(Waters sea, in WildPose pose, float length, float seconds,
                                       Point wind, float rain, in Water center);
        readonly IIsland island;
        readonly float rain;
        readonly Point wind;
        readonly Footprint read;

        public WildSurface(IIsland island, Point wind, float rain, Footprint read)
        {
            this.island = island;
            this.wind = wind;
            this.rain = rain;
            this.read = read;
        }

        public WildPose Place(in WildPose pose, in AnimalSpecies species, float seconds,
                              out Buoyancy floating)
        {
            floating = default;
            if (pose.Support != WildSupport.Water || pose.Y > Harbor.Sea + .06f ||
                island == null) return pose;
            float draft = WildTrail.Immersion(species.Form) * species.Length;
            if (draft <= 0) return pose;
            var sea = Waters.For(island);
            if (!sea.Swell.Charted) return pose;
            var water = sea.At(pose.At, seconds, rain);
            if (!water.Marine || species.Form != Creature.Turtle || (species.Habitat & Rooting.Sea) == 0 || read == null)
                return WildBatch.Afloat(pose, draft, water);

            var seat = read(sea, pose, species.Length, seconds, wind, rain, water);
            float level = Harbor.Sea + seat.Heave;
            float depth = Max(0, level - water.Bed);
            // As the underside rests on the bed, relieve the same joints
            // which normally scull and carry the body over the swell.
            float free = Rules.Ease((depth - draft) / (.15f * species.Length));
            var ride = new Ride(seat.Heave, free * seat.Pitch, free * seat.Roll);
            floating = new Buoyancy(ride, depth, depth < WildBody.ForeReach * species.Length ? island : null);
            return pose.WithHeight(Max(level, water.Bed + draft));
        }
    }
}

using System;
using System.Numerics;
using Labyrinth.Contracts;

namespace Labyrinth.Motion
{
    // An unladen resident's local gesture, derived from the existing room
    // pose and the mounted workplace. No extra action clock or inventory.
    public readonly struct HandWork
    {
        const byte Tending = 3; // resident pose in ActorPose, checked against Life.Job
        public readonly bool Active;
        public readonly MarketRole Role;
        public readonly float Phase;
        readonly float stroke, lift;
        readonly bool lookingDown;

        internal HandWork(MarketRole role, float phase, bool low)
        {
            Active = true;
            Role = role;
            Phase = phase;
            lookingDown = low;
            float angle = phase * (2 * MathF.PI);
            stroke = MathF.Sin(angle);
            lift = MathF.Cos(angle);
        }

        public static HandWork Observe(IIsland island, in ActorPose actor, in ActorPose previous, float alpha)
        {
            if (actor.Kind != ActorKind.Resident || actor.Pose != Tending || actor.LoadKg != 0 ||
                actor.Velocity.Squared != 0 || !actor.Body.Visible || !(island is ISettlement town) ||
                (uint)actor.Id >= town.Homes.Count) return default;
            MarketRole role = Market.For(island).Role(actor.Id);
            if (role == MarketRole.None) return default;
            Point at = actor.Body.At;
            Point station = town.Homes[actor.Id].Workplace;
            float reach = actor.Id == town.Attendant ? 0.17f : actor.Id == town.Farm.Farmer ? 0.39f : 0.82f;
            // Distant actor positions may be rounded by 1/1024 m per axis.
            if (at.Distance(station) > reach + 0.002f &&
                !(role == MarketRole.Sailor && new Harbor(town.Port.Landing).OnPier(at))) return default;

            float cycle = previous.Id == actor.Id && previous.Kind == actor.Kind && previous.Pose == Tending &&
                          previous.LoadKg == 0 && previous.Velocity.Squared == 0
                ? Walking.Blend(previous.Phase, actor.Phase, alpha) : actor.Phase % 1;
            return new HandWork(role, cycle, actor.Attention.Distance(at) < 1);
        }

        internal float Pitch => Role switch
        {
            MarketRole.Hunter => lookingDown ? -0.76f : 0.03f,
            MarketRole.Forester => lookingDown ? -0.50f : 0.16f + 0.13f * lift,
            MarketRole.Sailor => -0.16f + 0.15f * lift,
            MarketRole.Shopkeeper or MarketRole.Merchant => -0.22f + 0.17f * lift,
            MarketRole.Farmer or MarketRole.Gardener => -0.78f + 0.08f * lift,
            _ => -0.48f + 0.06f * lift
        };

        // Fraction of stature. Knees yield before each low gathering stroke.
        internal float Bend => Role switch
        {
            MarketRole.Farmer => 0.047f + 0.015f * stroke,
            MarketRole.Gardener => 0.035f + 0.010f * stroke,
            MarketRole.Hunter when lookingDown => 0.045f,
            MarketRole.Fisher => 0.017f + 0.009f * stroke,
            _ => 0
        };

        // Metres laterally out from the root and forward, drop as a
        // fraction of stature below the chest. Both palms stay inside the
        // same shoulder clearance as the approach. Mirror the leading hand
        // with the person's natural preference.
        internal Vector3 Palm(bool leading, float height)
        {
            float s = leading ? stroke : -stroke;
            float c = leading ? lift : -lift;
            Vector3 Aim(float across, float down, float forward) => new Vector3(across, -height * down, forward);
            return Role switch
            {
                // Sift across both hands, keeping the same span.
                MarketRole.Miller => Aim(.076f + .030f * s, .040f + .009f * lift, .202f),
                // Hold a serving steady while the other hand portions it.
                MarketRole.Innkeeper => leading
                    ? Aim(.071f + .028f * s, .027f - .024f * c, .197f + .008f * s)
                    : Aim(.066f, .061f, .213f),
                // Sort hand over hand. The pull and return pass at different heights.
                MarketRole.Fisher => Aim(.072f + .023f * s, .034f + .031f * c, .199f + .008f * s),
                // One arm holds the growing coil while the other feeds line.
                MarketRole.Sailor => leading
                    ? Aim(.082f + .027f * s, .027f - .041f * c, .191f - .011f * c)
                    : Aim(.077f, .049f + .010f * lift, .207f + .006f * stroke),
                // Raise one hand on a scan and drop it to read sign.
                MarketRole.Hunter when leading && !lookingDown =>
                    Aim(.056f + .010f * s, -.011f + .009f * c, .215f),
                MarketRole.Hunter when leading => Aim(.056f, .310f + .012f * c, .217f),
                MarketRole.Hunter => Aim(.113f, .321f + .017f * s, .161f + .018f * c),
                // Sight along the trunk against the other thumb.
                MarketRole.Forester when !lookingDown =>
                    Aim(.063f + .012f * s, .016f - .037f * c, .216f),
                MarketRole.Forester => Aim(.068f, .310f + .017f * s, .216f),
                // Gather low and draw back, versus teasing soil between both palms.
                MarketRole.Farmer => Aim(.092f + .021f * lift, .316f + .023f * stroke, .174f + .018f * lift),
                MarketRole.Gardener => Aim(.064f + .012f * lift, .298f + .016f * c, .194f + .015f * s),
                MarketRole.Shopkeeper => Aim(.102f, .026f + .025f * s, .197f + .008f * c),
                // Fold a parcel inwards from alternating sides.
                MarketRole.Merchant => Aim(.081f + .034f * s, .033f - .023f * c, .199f - .005f * s),
                _ => default
            };
        }
    }
}

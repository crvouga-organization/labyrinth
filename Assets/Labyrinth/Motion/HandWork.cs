using System;
using System.Numerics;
using Labyrinth.Contracts;

namespace Labyrinth.Motion
{
    // An unladen resident's local gesture, derived from the existing room
    // pose and the mounted workplace. No extra action clock or inventory.
    public readonly struct HandWork
    {
        public readonly bool Active;
        public readonly MarketRole Role;
        public readonly float Phase;
        readonly float stroke, lift, reach, grip;
        internal float Across => stroke;
        internal float Forward => lift;
        public bool Drawing => reach > 0;
        readonly bool lookingDown;
        public readonly Person? Seller;
        public readonly int Leading;
        internal readonly Point Edge, Face;
        internal readonly float Surface;
        internal bool AtBar => Face.Squared > 0;
        public bool LookingUp => AtBar && !lookingDown;

        public static int LeadingSide(ulong identity) => Rules.Unit(identity, 0x81) < .5f ? -1 : 1;

        public HandWork(MarketRole role, float phase, bool low)
        {
            Seller = null;
            Edge = Face = default;
            Surface = 0;
            Leading = 0;
            reach = grip = 0;
            Active = role != MarketRole.None;
            Role = role;
            Phase = phase;
            lookingDown = low;
            float angle = phase * (2 * MathF.PI);
            stroke = MathF.Sin(angle);
            lift = MathF.Cos(angle);
        }

        public HandWork(in Interior hall, float phase, bool scrubbing) :
            this(MarketRole.Innkeeper, phase, scrubbing)
        {
            var board = hall.Counter;
            Face = board.Face;
            Edge = board.Center - Face * (.5f * board.Depth);
            Surface = hall.Floor + board.Height;
            Leading = hall.Table.Face.Dot(Face.Right) < 0 ? -1 : 1;
        }

        // The off hand keeps the workpiece while a customer has the
        // other hand's attention. A pause never disposes of a tool.
        public HandWork(Person seller, ulong face, float phase, bool tending)
            : this(MarketRole.None, phase, tending)
        {
            Seller = seller;
            Leading = LeadingSide(face);
            Active = true;
        }

        // The turn belongs to the occupied well. Its direction and pause
        // come from the worker's remaining draw, in the same cycle as Life.
        public static HandWork Draw(float phase, float distance, float height) =>
            new HandWork(phase, distance, height);

        HandWork(float phase, float distance, float height) : this(MarketRole.None, phase, true)
        {
            Active = true;
            reach = distance;
            grip = height;
        }

        internal float Pitch => Seller.HasValue ? (lookingDown ? -.59f + .067f * lift : -.06f) :
            Drawing ? -.52f + .035f * lift : Role switch
        {
            MarketRole.Hunter => lookingDown ? -0.76f : 0.03f,
            MarketRole.Forester => lookingDown ? -0.50f : 0.16f + 0.13f * lift,
            MarketRole.Sailor => -0.16f + 0.15f * lift,
            MarketRole.Shopkeeper or MarketRole.Merchant => -0.22f + 0.17f * lift,
            MarketRole.Farmer or MarketRole.Gardener => -0.78f + 0.08f * lift,
            _ => -0.48f + 0.06f * lift
        };

        // Fraction of stature. Knees yield before each low gathering stroke.
        internal float Bend => Seller.HasValue ? (lookingDown ? .022f : 0) :
            Drawing ? .02f + .004f * lift : Role switch
        {
            MarketRole.Farmer => 0.047f + 0.015f * stroke,
            MarketRole.Gardener => 0.035f + 0.010f * stroke,
            MarketRole.Hunter when lookingDown => 0.045f,
            MarketRole.Fisher => 0.017f + 0.009f * stroke,
            _ => 0
        };

        // Metres laterally out from the root and forward, drop as a
        // fraction of stature below the chest. Only the well has a reserved
        // reach beyond the standing footprint. Mirror the leading hand
        // with the person's natural preference.
        internal Vector3 Palm(bool leading, float height)
        {
            float s = leading ? stroke : -stroke;
            float c = leading ? lift : -lift;
            // Alternate hands on the working side of the windlass. The
            // palms circle ahead of the chest at the surveyed grip height.
            if (Drawing) return new Vector3(.082f, grip - .768f * height + .056f * c,
                                            reach - .042f + .036f * s);
            Vector3 Aim(float across, float down, float forward) => new Vector3(across, -height * down, forward);
            if (Seller is Person seller)
            {
                if (!lookingDown) return leading ? Aim(.175f, .219f, .122f) : Aim(.162f, .137f, .244f);
                if (!leading) return Aim(.087f, .092f, .30f);
                // Brush down the blade, pluck the bundled stem, draw a
                // length from the reel, or wipe round the mug's rim.
                return seller switch
                {
                    Person.Smith => Aim(.099f + .067f * s, .066f - .012f * c, .306f),
                    Person.Healer => Aim(.018f + .043f * s, .029f - .019f * c, .31f + .014f * c),
                    Person.Builder => Aim(.104f + .080f * s, .069f - .029f * c, .31f + .049f * s),
                    _ => Aim(-.050f + .033f * s, .042f, .30f + .039f * c)
                };
            }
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

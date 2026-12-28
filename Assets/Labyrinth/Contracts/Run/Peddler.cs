using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    // The cart stays where the free pitch was measured. A keeper may
    // leave it for the nearest fire in this court if the ground permits.
    // All distances here are metres in the pitch frame, with the sack on
    // the keeper's right. Its two bindings are on the neck of the canvas.
    public sealed class Peddler
    {
        public const float SackX = .420f, SackY = .774f, SackZ = -.05f, SackSize = .226f;
        public const float RailX = .088f, RailY = .88f;
        public readonly float Crib;
        public bool Flood => Crib > 0;
        public const float Radius = .29f, Coals = 1.54f;
        public readonly int Index, Fire;
        public readonly Spot Cart;
        public readonly Point Coalside, Front;
        readonly IIsland island;
        readonly float pitchY, seatY;
        internal Peddler(IIsland island, int index, in Spot cart, int fire, Point coalside, float crib)
        {
            this.island = island; Index = index; Cart = cart; Fire = fire;
            Coalside = coalside; Crib = crib;
            pitchY = island.Sample(cart.PersonAt).Y;
            seatY = island.Sample(coalside).Y;
            Front = fire < 0 ? cart.Facing : (Coalside - Cart.PersonAt).Unit;
        }

        public static bool Keeps(in Spot s) => s.Kind == SpotKind.Person && (Person)s.Arg is Person.Peddler or Person.Quint;
        public Point At(byte value) => Cart.PersonAt + (Coalside - Cart.PersonAt) * Along(value);
        // Both long stays are on the surveyed floor. Take fresh heights
        // between them, including every fractional pose on a stride.
        public float Floor(Point at) => at.Equals(Cart.PersonAt) ? pitchY :
            at.Equals(Coalside) ? seatY : island.Sample(at).Y;
        public bool Binding(int clock) => clock < Rules.Night &&
            (clock + Cart.Arg * 133) % (Rules.Hz * 9) < Rules.Hz * 5;

        public Point Facing(byte value, int clock, int surge = 0)
        {
            if (!Home(value)) return Step(value) == Steps || !Returning(value) ? Front : -Front;
            if (Flood && surge != 0) return Cart.Facing.Right;
            if (value != 0 || !Binding(clock)) return Cart.Facing;
            return (Cart.Facing.Right * SackX + Cart.Facing * SackZ + Cart.At - Cart.PersonAt).Unit;
        }
        public static float Eye(byte value) => Kneeling(value) ? 1.2f :
            value > Back + Steps ? 1.2f + .36f * Rules.Ease((Back + Watch - value) / 15f) : 1.56f;

        // These two person spots used to carry only the departure bit.
        // Zero is still the normal trading position. Keep bit 6 (Left)
        // free. Bit 7 records the commitment to come back, even after
        // losing sight of a caller. On the way back, first rise from the
        // coals. On arrival look down the passage before resuming work.
        public const int Steps = 48;
        const byte Back = 128, Watch = 63;
        public static bool Returning(byte value) => (value & Back) != 0;
        public static bool Watching(byte value) => !Returning(value) && value > Steps;
        public static int Step(byte value) => Watching(value) ? 0 : Math.Min(Steps, value & Watch);
        public static bool Kneeling(byte value) => value == Steps;
        public static bool Home(byte value) => Step(value) == 0;

        static float Along(byte value)
        {
            // Five ticks each to find a footing and to come to rest.
            int step = Step(value), n = Math.Min(step, Steps - step);
            float part = (n < 5 ? n * n * .1f : n - 2.5f) / (Steps - 5);
            return step == n ? part : 1 - part;
        }

        // Two strides or four audible foot plants either way. The turn
        // alone cannot trigger a plant.
        public static float Cycle(byte value, bool back) => (back ? 1 - Along(value) : Along(value)) * 2;
        public static bool Plants(byte value, byte next)
        {
            bool back = Returning(next) || Watching(next);
            return (int)(Cycle(value, back) * 2) != (int)(Cycle(next, back) * 2);
        }

        public bool Cold(RunState run, int clock) => clock >= Rules.Night && (!Flood || run.Surge == 0) &&
            Fire >= 0 && run.Burning(Fire);

        public byte Next(byte value, bool cold, bool interrupted)
        {
            int step = Step(value);
            if (step == 0)
            {
                if (interrupted) return Watch;
                if (Watching(value)) return value > Steps + 1 ? (byte)(value - 1) : (byte)0;
                return Fire >= 0 && cold ? (byte)1 : (byte)0;
            }
            if (!Returning(value) && cold && !interrupted) return (byte)Math.Min(Steps, step + 1);
            if (Kneeling(value)) return Back + Watch;
            if (value > Back + Steps) return (byte)(value - 1);
            return step == 1 ? Watch : (byte)(Back + step - 1);
        }
    }

    public sealed partial class RunPlan
    {
        public Peddler[] Carts { get; private set; } = Array.Empty<Peddler>();

        Peddler[] FitCarts(Pitches land)
        {
            var carts = new List<Peddler>(2);
            for (int index = 0; index < spots.Count; index++)
            {
                Spot cart = spots[index];
                if (!Peddler.Keeps(cart)) continue;
                Point start = cart.PersonAt, end = start;
                int fire = -1;
                foreach (int i in Fires)
                {
                    var hearth = spots[i];
                    if (hearth.Kind != SpotKind.Hearth || hearth.Ring != cart.Ring) continue;
                    Point toward = hearth.At - start;
                    // A fire in another chamber or beyond the cart is
                    // no reason to leave the wares unattended.
                    if (toward.Length < 2 || toward.Length > 4.2f || toward.Unit.Dot(cart.Facing.Right) > 0 ||
                        Maze.Find(hearth.At) != Maze.Find(start)) continue;
                    Point rest = hearth.At - toward.Unit * Peddler.Coals;
                    if (!land.Walk(start, hearth.At, Peddler.Radius)) continue;
                    bool clear = true;
                    float last = island.Sample(start).Y;
                    for (int k = 1; k <= 12 && clear; k++)
                    {
                        Point p = start + (rest - start) * (k / 12f);
                        var patch = island.Sample(p);
                        if (patch.Depth > 0 || MathF.Abs(last - patch.Y) > .09f) clear = false;
                        last = patch.Y;
                        for (int j = 0; j < spots.Count; j++)
                            if (j != index && spots[j].Solid > 0 && p.Distance(spots[j].At) < spots[j].Solid + Peddler.Radius)
                                clear = false;
                    }
                    if (!clear) continue;
                    end = rest; fire = i;
                    break;
                }
                float crib = AreaAt(cart.At) == AreaKind.Flood ?
                    new FireSupport(island, cart).Lift - Peddler.SackY : 0;
                carts.Add(new Peddler(island, index, cart, fire, end, crib));
            }
            return carts.ToArray();
        }

        public Peddler Keeper(in Spot spot)
        {
            if (Peddler.Keeps(spot))
                foreach (var cart in Carts) if (cart.Cart.Arg == spot.Arg) return cart;
            return null;
        }
    }

    public sealed partial class RunState
    {
        // The speaking person may be a few paces from the pitch. The
        // cart keeps its own separate contact at the original placement.
        public Point Address(in Spot s, out float y)
        {
            if (plan.Keeper(s) is Peddler cart)
            {
                Point at = cart.At(Spots[cart.Index]);
                y = cart.Floor(at);
                return at;
            }
            y = s.Y;
            return Location(s);
        }
    }
}

using System.Collections.Generic;
using static System.MathF;

namespace Labyrinth.Contracts
{
    public readonly partial struct Interior
    {
        // Test both legs of the loaded walk against each solid at build
        // and mount, before either physics or the local route index exists.
        public static bool Clear(Residence h, IReadOnlyList<Plot> plots, MillDrive drive) =>
            Clear(h, plots, drive, new Interior(h, plots[h.Plot].Walls));

        // A specialist can rent a bay after the household was surveyed.
        // Check the fitted lease against the very same traffic and reach.
        internal static bool Clear(Residence h, IReadOnlyList<Plot> plots, MillDrive drive, Interior room)
        {
            Plot plot = plots[h.Plot];
            Block mat = room.Bedding;
            if (!plot.Walls.Contains(mat.Center + mat.Half, -.25f) ||
                !plot.Walls.Contains(mat.Center - mat.Half, -.25f) ||
                Abs((h.Bed - h.Door).Dot(h.Outward.Right)) <
                Interior.HalfOpening + Abs(mat.Half.Dot(h.Outward.Right))) return false;

            static bool Cuts(Point a, Point b, Block solid)
            {
                Point d = (b - a) * .5f;
                Point mid = a + d - solid.Center;
                float x = solid.Half.X + .315f, z = solid.Half.Z + .315f;
                return Abs(mid.X) < x + Abs(d.X) && Abs(mid.Z) < z + Abs(d.Z) &&
                       Abs(mid.X * d.Z - mid.Z * d.X) <= x * Abs(d.Z) + z * Abs(d.X);
            }

            static bool Overlap(Block a, Block b) =>
                Abs(a.Center.X - b.Center.X) < a.Half.X + b.Half.X &&
                Abs(a.Center.Z - b.Center.Z) < a.Half.Z + b.Half.Z;

            Block bench = room.Bench.On(h.Floor), seat = room.Seat.On(h.Floor), store = room.Cupboard.On(h.Floor);
            var shop = room.Service;
            bool Fits(Block part) =>
                !Cuts(h.Approach, room.Turn, part) && !Cuts(room.Turn, h.Bed, part) &&
                (!shop.Fitted || !Cuts(shop.Turn, shop.Aisle, part) && !Cuts(shop.Aisle, shop.Caller, part) &&
                 !Cuts(shop.Turn, shop.StaffTurn, part) && !Cuts(shop.StaffTurn, shop.Host, part)) &&
                !Overlap(part, mat) && (!Overlap(part, bench) || part.Equals(bench)) &&
                (!Overlap(part, seat) || part.Equals(seat)) && (!Overlap(part, store) || part.Equals(store));
            if (shop.Fitted)
            {
                // A seller can stay behind the counter while customers
                // pass, the resident goes home or the miller handles grain.
                Block seller = shop.Standing;
                if (Cuts(room.Turn, h.Bed, seller) || Cuts(shop.Turn, shop.Aisle, seller) ||
                    Cuts(shop.Aisle, shop.Caller, seller) || shop.Host.Distance(shop.Caller) > Harbor.Reach) return false;
                if (room.Loft.Built && (Cuts(room.ServiceTurn, room.Host, seller) ||
                    Cuts(room.Turn, room.Caller, seller) || Cuts(room.Caller, room.Loft.Turn, seller))) return false;
            }
            if (room.Loft.Built)
            {
                Block stair = room.Loft.Flight;
                if (!Fits(stair)) return false;
                foreach (var fit in room.PublicFittings())
                    if (Overlap(stair, fit.On(h.Floor))) return false;
            }
            foreach (var part in room.Solids(plot.Walls))
            {
                if (!Fits(part)) return false;
                if (room.Counter.Length > 0 && (Cuts(room.Turn, room.Caller, part) ||
                    Cuts(room.Turn, room.ServiceTurn, part) ||
                    Cuts(room.ServiceTurn, room.Host, part) ||
                    room.Loft.Built && (Cuts(room.Caller, room.Loft.Turn, part) ||
                                        Cuts(room.Loft.Turn, room.Loft.Apron, part)))) return false;
                foreach (var fit in room.PublicFittings())
                {
                    Block footprint = fit.On(h.Floor);
                    if (Overlap(part, footprint) && !part.Equals(footprint)) return false;
                }
            }
            // Reserve the miller's seat before installation. The machinery
            // owns its own supports, including the pedestal inside the mill.
            if (h.Work == Trade.Mill)
            {
                var shaft = MillShaft.Find(drive, plots, sill: h.Sill);
                // Older banks can end in a socket, or have only a journal
                // on the wheel. HousePads requires a seat at a new mill.
                if (shaft.Connected && !Fits(shaft.Sleeve.Box)) return false;
                if (shaft.Bearing && !Fits(shaft.Pedestal.Box)) return false;
                if (shaft.Grist.Fitted && (!Fits(shaft.Grist.Pit.Box) || !Fits(shaft.Grist.Frame.Box))) return false;
                if (shaft.Grist.Fitted)
                {
                    var mill = shaft.Grist;
                    Point turn = mill.Turn(room), stance = mill.Stance(room);
                    if (stance.Distance(mill.Outlet) > Harbor.Reach) return false;
                    if (shop.Fitted && (Cuts(room.Turn, turn, shop.Standing) ||
                                        Cuts(turn, stance, shop.Standing))) return false;
                    foreach (var part in room.Solids(plot.Walls))
                        if (Cuts(room.Turn, turn, part) || Cuts(turn, stance, part)) return false;
                }
            }
            return true;
        }
    }
}

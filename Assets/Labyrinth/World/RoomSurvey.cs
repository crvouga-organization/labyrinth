using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.World
{
    // Small houses have three useful work windows. Compare the bays
    // before laying the bed, accounting for the working edge each frees.
    internal readonly struct RoomSurvey
    {
        readonly struct Bay
        {
            internal readonly float Damp, Light;
            internal Bay(float damp, float light) { Damp = damp; Light = light; }
        }

        readonly Bay left, right, back, front;
        readonly float half, depth;
        readonly Point door, outward, wheel;
        readonly Trade work;

        internal RoomSurvey(Terrain land, Geography frame, IReadOnlyList<Plot> plots, Plot plot,
                            Point door, Point outward, Point wheel)
        {
            this.door = door;
            this.outward = outward;
            this.wheel = wheel;
            work = plot.Use;
            Block shell = plot.Walls;
            float w = half = Abs(shell.Half.Dot(outward.Right));
            float d = depth = Abs(shell.Half.Dot(outward));
            Point wind = frame.North.Right * land.Wind.X + frame.North * land.Wind.Z;
            // Morning sun dries a damp sill. Equator-facing windows receive
            // more light at midday, especially far from the equator.
            Point sun = frame.North.Right * .46f - frame.North * Sin(land.Climate.Latitude);
            float rain = Rules.Clamp(land.Climate.RainMm / 150f, 0, 1);
            Bay At(Point n, float run, float width)
            {
                Point sill = shell.Center + n * run;
                float Damp(float offset)
                {
                    Surface s = land.Sample(frame, sill + n * .24f + n.Right * offset);
                    return .58f * s.Flood + .42f * s.Moisture;
                }
                float damp = (Damp(-width + .45f) + Damp(width - .45f)) * .5f;
                float squall = Max(0, -n.Dot(wind)) * rain;
                float sky = 1;
                foreach (Plot other in plots)
                {
                    Block b = other.Walls;
                    Point delta = b.Center - sill;
                    float gap = delta.Dot(n) - Abs(b.Half.Dot(n));
                    if (gap <= 0 || gap >= 12 || Abs(delta.Dot(n.Right)) > Abs(b.Half.Dot(n.Right))) continue;
                    float height = b.Top - land.Sample(frame, sill).Y - 1.45f;
                    if (height > 0) sky = Min(sky, gap / (gap + height));
                }
                return new Bay(damp + .44f * squall, sky * (.63f + .37f * n.Dot(sun)));
            }

            left = At(-outward.Right, w, d);
            right = At(outward.Right, w, d);
            back = At(-outward, d, w);
            front = At(outward, d, w);
        }

        // Test both legs of the loaded walk against each solid at build
        // and mount, before either physics or the local route index exists.
        internal static bool Clear(Residence h, IReadOnlyList<Plot> plots, MillDrive drive)
        {
            Plot plot = plots[h.Plot];
            var room = new Interior(h, plot.Walls);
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

        internal Point Bed(int mouths, int trips)
        {
            // A door-facing shop must take callers. Extra mouths and
            // a long run of wet footwear favour a separate working bay.
            bool publicRoom = work == Trade.Inn || work == Trade.Market;
            float traffic = Min(1, trips / 10f);
            float daylight = work == Trade.Fish || work == Trade.Garden ? 1.3f : .9f;
            float score = float.NegativeInfinity;
            Point bed = default;
            Point across = outward.Right;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                Point side = across * sign;
                Bay near = sign < 0 ? left : right, far = sign < 0 ? right : left;
                if (work == Trade.Mill && (wheel - door).Dot(side) > 0) continue;
                float gap = .30f + .16f * near.Damp;
                float inset = .36f + .19f * back.Damp;
                float x = half - gap - Interior.MatWidth * .5f;
                float z = 2 * depth - inset - Interior.MatLength * .5f;
                float rear = daylight * back.Light - near.Damp - .35f * back.Damp;
                if (rear > score)
                {
                    score = rear;
                    bed = door + side * x - outward * z;
                }
                if (work == Trade.Mill) continue;
                // A crosswise mattress only fits if the foot still leaves
                // the entire 1.132 m aisle open, including at the far wall.
                float room = half - Interior.HalfOpening - Interior.MatLength - .012f;
                float sideLight = daylight * far.Light;
                float cross = sideLight - back.Damp - .35f * near.Damp + .045f * (mouths - 1);
                if (room >= .28f && cross > score)
                {
                    score = cross;
                    bed = door + side * (half - Min(room, gap) - Interior.MatLength * .5f)
                          - outward * (2 * depth - inset - Interior.MatWidth * .5f);
                }
                // The door leaf screens its own return. Never use it as
                // sleeping space if there is no room to stand beside it.
                float sheltered = sideLight - near.Damp - .55f * front.Damp - .17f * traffic;
                if (!publicRoom && sign < 0 && x - Interior.MatWidth * .5f > 1.41f && sheltered > score)
                {
                    score = sheltered;
                    bed = door + side * x - outward * (Interior.MatLength * .5f + .59f + .19f * front.Damp);
                }
            }
            return bed;
        }
    }
}

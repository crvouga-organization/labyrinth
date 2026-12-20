using Labyrinth.Contracts;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // A rear truss leaves the measured approach between buyer and
        // seller open. A beam lands in each post, with a knee taking the
        // cantilever load. The two feet meet the hillside independently.
        void StreetStand(TradeStand stand, IslandAtlas atlas)
        {
            V n = At(stand.Forward, 0), u = V.Cross(Y, n);
            V origin = Ground(stand.Center);
            V ridge = origin + Y * (TradeStand.Ridge - .07f);
            bool shop = island.Port.Supplier == Supplier.Shop;
            int canvas = shop ? Pine : Red;
            foreach (int side in Sides)
            {
                Point foot = stand.Post(side);
                V sill = Ground(foot);
                V head = At(foot, origin.Y + TradeStand.Eave);
                Beam(sill - Y * .12f, head + Y * .14f, 2 * TradeStand.PostHalf, Teak);
                V frame = origin + u * (.922f * side) + Y * (TradeStand.Eave + .04f);
                Beam(frame - n * .88f, frame + n * .88f, .093f, Teak);
                Beam(head - Y * .426f, frame + n * .018f, .088f, Oak);
                V peak = ridge + u * (.922f * side);
                Beam(peak - Y * .055f, frame + n * .864f, .071f, Oak);
                Beam(peak - Y * .055f, frame - n * .864f, .071f, Oak);
                foreach (int seam in Sides)
                    Spar(head + u * (seam * .054f), head + u * (seam * .079f), .022f, .018f, Brass, Metal);
                Awning(ridge, n * side, TradeStand.HalfWidth * 2, TradeStand.HalfDepth, canvas, origin.Y);
            }
            Beam(ridge - u * 1.13f - Y * .044f, ridge + u * 1.13f - Y * .044f, .096f, Teak);

            Block table = stand.Table;
            float depth = stand.TableDepth;
            V top = Ground(table.Center) + Y * table.Top;
            V back = top - n * (depth * .43f);
            V front = top + n * (depth * .43f);
            for (int row = 0; row < 4; row++)
            {
                V board = top + n * ((row - 1.5f) * depth * .25f) - Y * .026f;
                Slab(board, u * (2 * TradeStand.HalfCounter), Y * .052f, n * (depth * .25f - .004f),
                     Tint(Oak, .89f + .044f * row));
            }
            foreach (int side in Sides)
            {
                V a = back + u * (side * .42f), b = front + u * (side * .42f);
                Beam(a - Y * .09f - n * .022f, b - Y * .09f + n * .022f, .082f, Umber);
                foreach (var pin in new[] { a, b })
                {
                    V toe = Ground(new Point(pin.X, pin.Z));
                    Beam(toe - Y * .1f, pin - Y * .048f, .072f, Teak);
                    Spar(pin - Y * .007f, pin + Y * .002f, .008f, .008f, Brass, Metal);
                }
                Beam(a - Y * .424f, b - Y * .424f, .04f, Umber);
            }
            Beam(front - u * .42f - Y * .327f, front + u * .42f - Y * .118f, .041f, Oak);
            Slab(front - Y * .117f, u * .842f, Y * .124f, n * .05f, Pine);
            Slab(back - Y * .108f, u * .842f, Y * .107f, n * .05f, Umber);

            // Bake a sample of the local crop and the opening price. Live
            // stock is owned by the simulation and shown at the counter.
            V basket = top + u * .128f;
            Slab(basket + Y * .014f, u * .65f, Y * .028f, n * (depth - .042f), Teak);
            foreach (int side in Sides)
            {
                Slab(basket + n * (side * (depth * .5f - .032f)) + Y * .039f,
                    u * .65f, Y * .077f, n * .024f, Oak);
                Slab(basket + u * (side * .31f) + Y * .056f,
                    u * .023f, Y * .092f, n * (depth - .079f), Oak);
            }
            if (parts != null)
            {
                // Use the farm's growing conditions prior to tillage.
                // Leaf vegetables tolerate more shade than orchard fruit.
                var plot = atlas.Land[SurveyGrid.Index(island.Frame.ToGeographic(island.Farm.Crop))];
                int sample = plot.Sun < 176 ? 2 : plot.Moisture > 148 ? 1 : 0;
                var model = parts.Produce[sample];
                V size = model.Max - model.Min;
                float scale = System.MathF.Min(.581f / size.X, (depth - .096f) / size.Z);
                V baseCenter = basket + Y * (.028f - scale * model.Min.Y) -
                    (u * (model.Max.X + model.Min.X) + n * (model.Max.Z + model.Min.Z)) * (scale * .5f);
                Place(model, baseCenter, u * scale, Y * scale, n * scale);
            }
            V tray = top - u * .305f;
            Slab(tray + Y * .014f, u * .214f, Y * .026f, n * .184f, Pitch);
            foreach (int side in Sides)
            {
                Slab(tray + Y * .029f + u * (side * .1f), u * .016f, Y * .044f, n * .182f, Oak);
                Slab(tray + Y * .029f + n * (side * .086f), u * .19f, Y * .042f, n * .016f, Oak);
            }
            for (int i = 0; i < island.Port.Price; i++)
                Spar(tray + Y * (.027f + i * .005f), tray + Y * (.032f + i * .005f), .024f, .024f, Brass, Metal, 12);
        }
    }
}

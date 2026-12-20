using System;

namespace Labyrinth.Contracts
{
    // The buyer looks across the table from Counter toward Seller.
    // The awning hangs from a rear frame. The front and both ends
    // of the table stay open for approaching hands, faces and loads.
    public readonly struct TradeStand
    {
        public const float PostHalf = .066f, Eave = 2.13f, Ridge = 2.84f;
        public const float HalfWidth = 1.14f, HalfDepth = .925f, HalfCounter = .487f;
        public readonly Point Center, Forward;
        public readonly Block Table;
        public readonly float TableDepth;
        public readonly bool Present;

        public TradeStand(Port port)
        {
            Center = port.Seller;
            Point d = port.Counter - Center;
            Present = port.Supplier != Supplier.TradingBoat && d.Squared > .9f * .9f;
            Forward = Present ? d.Unit : new Point(0, -1);
            bool shop = port.Supplier == Supplier.Shop;
            TableDepth = shop ? .456f : .664f;
            Point u = new Point(MathF.Abs(Forward.X), MathF.Abs(Forward.Z));
            Point size = u * (TableDepth * .5f) + new Point(u.Z, u.X) * HalfCounter;
            Table = new Block(Center + Forward * (shop ? .74f : .65f), size, shop ? .84f : .70f);
        }

        // Swept horizontal clearance for flight under the awning.
        // The table and the two post bases remain the walking contacts.
        public bool Crosses(Point a, Point b, float pad)
        {
            if (!Present) return false;
            Point d = (b - a) * .5f, offset = a + d - Center;
            float w = HalfWidth + pad, h = HalfDepth + pad;
            float x = offset.Dot(Forward.Right), z = offset.Dot(Forward);
            float dx = d.Dot(Forward.Right), dz = d.Dot(Forward);
            return MathF.Abs(x) < w + MathF.Abs(dx) && MathF.Abs(z) < h + MathF.Abs(dz) &&
                   MathF.Abs(x * dz - z * dx) <= w * MathF.Abs(dz) + h * MathF.Abs(dx);
        }

        public Point Post(int side) => Center - Forward * .694f + Forward.Right * (.922f * side);
    }
}

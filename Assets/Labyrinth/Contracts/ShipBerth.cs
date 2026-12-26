using System;

namespace Labyrinth.Contracts
{
    // A sleeper reserves the berth reached from the place they stood.
    // A short ladder at the foot of each pair serves the upper mattress.
    // Looking about or rejoining the room therefore never changes beds.
    public readonly struct ShipBerth
    {
        internal static readonly ShipLayout.Piece Cabin = new ShipLayout.Piece(
            ShipLayout.Part.Cot, .89f, 1.82f, -8.70f, -6.56f, 0, .62f);
        internal static readonly ShipLayout.Piece Port = new ShipLayout.Piece(
            ShipLayout.Part.Bunks, -2.12f, -1.24f, 2.02f, 4.27f, -ShipLayout.Drop, -.34f);
        internal static readonly ShipLayout.Piece Starboard = new ShipLayout.Piece(
            ShipLayout.Part.Bunks, 1.24f, 2.12f, 2.02f, 4.27f, -ShipLayout.Drop, -.34f);

        public const float Frame = .332f, Tier = .907f, Ladder = .620f;
        public const float Cover = .228f, Loft = .063f;
        public const float Bolster = .224f, Radius = .126f, Inset = .357f;
        public readonly int Number;
        public readonly Point Center, Half, Lip, Pillow;
        public readonly float MatY, PillowY;

        ShipBerth(Point origin, ShipLayout.Piece stock, bool upper)
        {
            bool cabin = stock.Kind == ShipLayout.Part.Cot;
            Number = cabin ? 0 : (stock.Center.X < 0 ? 1 : 3) + (upper ? 1 : 0);
            Center = origin + stock.Center;
            Half = stock.Half - new Point(.053f, .10f);
            Pillow = Center - new Point(0, stock.Half.Z - Inset);
            float inward = stock.Center.X > 0 ? -1 : 1;
            Lip = Center + new Point(inward * (stock.Half.X + .07f), cabin ? 0 : upper ? Ladder : -.285f);
            float frame = Harbor.Deck + stock.Bottom + Frame + (upper ? Tier : 0);
            MatY = frame + Cover + Loft;
            PillowY = frame + Bolster + Radius;
        }

        public static bool Beside(Harbor harbor, in Sailor person, out ShipBerth berth)
        {
            Point q = person.Position - harbor.Ship;
            berth = default;
            bool cabin = ShipLayout.InCabin(q);
            if (!cabin && !ShipLayout.InHold(q)) return false;
            var stock = cabin ? Cabin : q.X < 0 ? Port : Starboard;
            if (MathF.Abs(person.Y - (Harbor.Deck + stock.Bottom)) > .16f) return false;
            float side = stock.Center.X > 0 ? 1 : -1;
            float reach = (stock.Center.X - q.X) * side - stock.Half.X;
            float along = q.Z - stock.Center.Z;
            if (reach < .20f || reach > .84f || MathF.Abs(along) > stock.Half.Z - .25f) return false;
            berth = new ShipBerth(harbor.Ship, stock, !cabin && along > .215f);
            return true;
        }
    }
}

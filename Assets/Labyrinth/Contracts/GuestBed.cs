using static System.MathF;

namespace Labyrinth.Contracts
{
    // A pallet belongs to its inn, never to the last sailor to use it.
    // The aisle runs across the feet of the beds. Each approach has the
    // width of one pallet, so turning or losing a connection keeps the
    // same place. The innkeeper's family sleeps on the lower floor.
    public readonly struct GuestBed
    {
        public readonly int Number;
        public readonly Point Center, Headward;
        public readonly float MatY;
        public Point Pillow => Center + Headward * .78f;
        public float PillowY => MatY + .085f;
        public Point Lip => Center - Headward * (Interior.MatLength * .5f - .10f);

        public GuestBed(in InnLoft loft, int number)
        {
            var mat = loft.Berth(number);
            Center = mat.Center;
            MatY = mat.Top;
            Headward = -loft.Across;
            Number = number;
        }

        public static bool Beside(IIsland island, in Sailor p, out GuestBed bed)
        {
            bed = default;
            if (!(island is ISettlement town)) return false;
            for (int id = 0; id < town.Homes.Count; id++)
            {
                var h = town.Homes[id];
                if (h.Work != Trade.Inn || Abs(h.Floor + InnLoft.Rise - p.Y) > .125f ||
                    !town.Plots[h.Plot].Walls.Contains(p.Position) ||
                    !Interior.TryGet(island, id, out var room)) continue;
                var loft = room.Loft;
                for (int i = 0; i < loft.Berths; ++i)
                {
                    var guest = new GuestBed(loft, i);
                    Point offset = p.Position - guest.Center;
                    float foot = loft.Across.Dot(offset);
                    if (Abs(loft.Inward.Dot(offset)) > Interior.MatWidth * .5f ||
                        foot < -Interior.MatLength * .5f || foot > Interior.MatLength * .5f + .90f) continue;
                    bed = guest;
                    return true;
                }
            }
            return false;
        }

        public bool TakenBy(IIsland island, in Sailor other) =>
            other.Occupied && other.Life == Condition.Asleep &&
            Beside(island, other, out var reserved) && reserved.Center.Equals(Center);
    }
}

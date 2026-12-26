namespace Labyrinth.Contracts
{
    // The two patrons approach opposite ends of the same long bench.
    // A low board in the middle keeps the cups within reach of the
    // nearer hand. It takes no space out of the aisle in front.
    public readonly struct TableSetting
    {
        public const float Board = .238f; // above the seat
        public const float Fold = .019f; // thickness of the doubled wiping cloth on the bar
        public const float HalfCup = .055f;
        public const float Handle = .066f;
        public const float Inset = .380f;
        public readonly Point Cup, Inward;
        public readonly float Level;
        public readonly int Hand;

        public TableSetting(in DiningPlace place, float floor)
        {
            Hand = place.Facing.Right.Dot(place.End - place.At) < 0 ? 1 : -1;
            Inward = place.Facing.Right * Hand;
            Cup = place.Seat + Inward * Inset + place.Facing * .011f;
            Level = floor + place.Height + Board;
        }

        // Height relative to the floor at the seated speaker's feet.
        public static float Voice(in DiningPlace place, float height) => place.Height + .414f * height;

        // Sight and gaze use the same two eye levels in world metres.
        public static float Eyes(in DiningPlace place, float floor, float height) => floor + Voice(place, height) + .06f;
        public static float StandingEyes(float floor, float height) => floor + .86f * height;
    }
}

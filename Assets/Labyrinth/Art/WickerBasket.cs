namespace Labyrinth.Art
{
    // Metres on the bearer used for the daily fittings. The rim is
    // oval. Both hands close over the long ends just inside the withy.
    public static class WickerBasket
    {
        public const float Bearer = 1.72f, Radius = .185f, Bow = 1.12f;
        public const float HalfWidth = Radius * Bow, Palm = HalfWidth - .008f;

        // Fractions of the bearer's height. Observers who cannot see
        // the skeleton use this mean hand position over a walking stride.
        public const float Forward = .235f, High = .62f;
    }
}

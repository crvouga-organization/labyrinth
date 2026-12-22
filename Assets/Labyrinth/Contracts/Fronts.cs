namespace Labyrinth.Contracts
{
    // The weather that passes over an island. The seed and the tick are all it
    // takes, so the village, the authority and everybody's sky agree on it
    // without a word being sent.
    public static class Fronts
    {
        // From -1 to 1, easing from one reading to the next.
        public static float Pressure(ulong seed, ulong tick, int seconds, ulong tag)
        {
            ulong span = (ulong)seconds * Rules.Hz;
            ulong index = tick / span;
            float a = Rules.Unit(seed, tag ^ index);
            float b = Rules.Unit(seed, tag ^ (index + 1));
            return 2 * (a + (b - a) * Rules.Ease((float)(tick % span) / span)) - 1;
        }

        // A front takes two minutes to pass, a gust some twenty seconds. Low is damp and clouded.
        public static float Low(ulong seed, ulong tick, out float front, out float gust)
        {
            ulong air = seed ^ Rules.Stream(0, 0x57454154);
            front = Pressure(air, tick, 127, 0x706573);
            gust = Pressure(air, tick, 19, 0x67757374);
            return 0.84f * front + 0.16f * gust;
        }
    }
}

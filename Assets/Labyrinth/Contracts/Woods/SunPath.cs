using System;

namespace Labyrinth.Contracts
{
    public static class SunPath
    {
        // Radians from the zenith at local noon, positive to the south.
        // Voyages are made late in the year, even in the tropics.
        public static float NoonTilt(this Climate climate) =>
            MathF.Min(.86f, .44f + climate.Latitude * .82f);
    }
}

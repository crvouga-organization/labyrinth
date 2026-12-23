using System;
using Labyrinth.Rendering;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Walls and boards look their noise up. It has to be the noise the ground and
        // the plants work out for themselves, without a seam where the sheet comes round.
        static void CheckDice()
        {
            byte[] sheet = DiceSheet.Fill();
            const int side = DiceSheet.Side;
            float Read(float x, float z)
            {
                float i = MathF.Floor(x), j = MathF.Floor(z), u = x - i, v = z - j;
                u = u * u * (3 - 2 * u); v = v * v * (3 - 2 * v);
                int at = 4 * ((((int)j % side + side) % side) * side + ((int)i % side + side) % side);
                float low = sheet[at] + (sheet[at + 1] - sheet[at]) * u, high = sheet[at + 2] + (sheet[at + 3] - sheet[at + 2]) * u;
                return (low + (high - low) * v) / 255;
            }
            float worst = 0, mean = 0, step = 0;
            const int many = 20000;
            for (int k = 0; k < many; k++)
            {
                // Spread evenly over the middle of the sheet.
                float x = (k * .6180340f % 1 - .5f) * (side - 4), z = (k * .7548777f % 1 - .5f) * (side - 4), own = Read(x, z);
                worst = MathF.Max(worst, MathF.Abs(own - LandMottle.Patch(x, z)));
                mean += own / many;
                // Across the seam it goes on as smoothly as anywhere.
                float along = z * 3;
                step = MathF.Max(step, MathF.Abs(Read(side / 2 - .001f, along) - Read(side / 2 + .001f, along)));
            }
            Require(worst < .003f, $"the sheet of noise is off by {worst:F3} from the noise of the ground");
            Require(mean > .47f && mean < .53f, $"the sheet of noise lies around {mean:F2}");
            Require(step < .01f, $"the sheet of noise jumps by {step:F3} where it comes round");
            Console.WriteLine($"Noise: {many} places off by {worst:F4} at most, {step:F4} across the seam");
        }
    }
}

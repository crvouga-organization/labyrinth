namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        internal static IngredientFamily Pigments()
        {
            int[] paint = { Tar, Iron, Pine, Jade, Gold, Brass, Copper, Red, Linen, Hemp, Teak, Oak, Pitch, Umber, Glow };
            const int n = 32;
            var colors = new byte[paint.Length * n * 4];
            for (int y = 0; y < paint.Length; y++)
            for (int x = 0; x < n; x++)
            {
                float wet = x / (n - 1f);
                int c = Tint(Mix(paint[y], Iron, .12f * wet), 1 - .25f * wet);
                int at = (x + y * n) * 4;
                colors[at] = (byte)(c >> 16);
                colors[at + 1] = (byte)(c >> 8);
                colors[at + 2] = (byte)c;
                colors[at + 3] = 255;
            }
            return new IngredientFamily(tiles: new[] { new IngredientTile("wetness", n, paint.Length, false, colors) });
        }
    }
}

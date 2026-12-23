namespace Labyrinth.Rendering
{
    // The smooth noise on everything built comes from a number for each cell of
    // a grid. LabyrinthBuilt.hlsl worked out four of them for every dot, up to
    // six times over. Here they stand ready: a texel holds its own cell's and
    // those of the three next to it, so one look finds a whole square.
    // The numbers are the ones LandMottle.Patch works out. Beyond the middle
    // 256 cells the sheet comes round again.
    internal static class DiceSheet
    {
        public const int Side = 256;

        // The first half of the sheet counts up from zero, the second up to it.
        static float Cell(int at) => at < Side / 2 ? at : at - Side;

        public static byte[] Fill()
        {
            var own = new byte[Side * Side];
            for (int y = 0; y < Side; y++)
                for (int x = 0; x < Side; x++)
                    own[y * Side + x] = (byte)(LandMottle.Hash(Cell(x), Cell(y)) * 255 + .5f);
            var sheet = new byte[4 * own.Length];
            for (int y = 0; y < Side; y++)
                for (int x = 0; x < Side; x++)
                {
                    int right = (x + 1) % Side, up = (y + 1) % Side * Side, at = 4 * (y * Side + x);
                    sheet[at] = own[y * Side + x];
                    sheet[at + 1] = own[y * Side + right];
                    sheet[at + 2] = own[up + x];
                    sheet[at + 3] = own[up + right];
                }
            return sheet;
        }
    }
}

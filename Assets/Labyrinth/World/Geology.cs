using System.Threading;
using Labyrinth.Contracts;

namespace Labyrinth.World
{
    // Contract fixture. This stage is under development.
    internal static class Geology
    {
        internal static LayerMap<LandCell> Measure(Terrain land, CancellationToken token)
        {
            var cells = new LandCell[Terrain.Length];
            for (int i = 0; i < cells.Length; i++)
            {
                if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
                Earth e = land.Cells[i];
                cells[i] = new LandCell
                {
                    BedCm = e.Bed, WaterCm = e.Stage, Catchment = e.Catchment, Vx = e.Vx, Vz = e.Vz,
                    Wind = e.Exposure, Moisture = e.Moisture, Fertility = e.Fertility,
                    Resistance = e.Resistance, Flood = e.Flood, Sun = 255, Downstream = -1,
                    Temperature10 = (short)Geometry.Round(10 * (land.Climate.HeatC - e.Height * 0.0065f))
                };
            }
            return new LayerMap<LandCell>(cells);
        }
    }
}

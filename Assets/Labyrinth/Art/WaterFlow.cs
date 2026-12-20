using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Art
{
    // Water shares the same four bytes as the pigment and attachment
    // flags on dry meshes. Current components retain their survey units
    // (0.025 m/s), now rotated into the landing frame. X=0 is reserved
    // for a chart without these observations.
    public readonly struct WaterFlow
    {
        public readonly byte X, Z, Exposure, Agitation;

        // Interpolate the dry side as well so zero lies on the actual
        // fitted waterline. One step is 1/64 m for a four metre range.
        internal static byte Sounding(float depth) => (byte)Max(0,Min(255,128+Round(depth*64)));

        static byte Speed(float value) => (byte)(128+Max(-127,Min(127,Round(value*40))));

        // Energy per unit mass lost at the receiver is proportional to
        // its drop. A dry bank, a pool and a terminal are never rapids.
        static float Drop(LayerMap<LandCell> land, LandCell s)
        {
            if ((s.Form & Landform.Channel) == 0 || (uint)s.Downstream >= SurveyGrid.Count) return 0;
            return Max(0,s.WaterCm-land[s.Downstream].WaterCm)*.01f;
        }

        public WaterFlow(ILayeredIsland chart, Point world, float stage)
        {
            this = default;
            var land = chart?.Atlas?.Land;
            if (land == null) return;
            var frame = chart.Frame;
            X = Z = 128;
            Exposure = 255;
            if (!LandSurface.Sample(land,frame.ToGeographic(world),out var s)) return;

            // A landlocked or raised pool has little wind fetch. Even on
            // an exposed bank its visible heave stays below five mm.
            float sea = s.Area(Landform.Sea);
            float shelter = .06f+.2f*s.Wind;
            float fetch = .56f+.44f*s.Wind;
            float level = (s.A.WaterCm*s.U+s.B.WaterCm*s.V+s.C.WaterCm*s.W)*.01f;
            if (stage > level+.03f)
            {
                sea = 0;
                shelter *= .23f;
            }
            Exposure = (byte)Round(255*(shelter+(fetch-shelter)*sea));

            Point drift = s.A.Current*s.U+s.B.Current*s.V+s.C.Current*s.W;
            if (drift.Squared < .0001f) return;
            Point current = frame.North.Right*drift.X+frame.North*drift.Z;
            X = Speed(current.X);
            Z = Speed(current.Z);
            float fall = Drop(land,s.A)*s.U+Drop(land,s.B)*s.V+Drop(land,s.C)*s.W;
            Agitation = (byte)Round(255*Rules.Ease(drift.Length*(.12f+.47f*Sqrt(fall))));
        }
    }
}

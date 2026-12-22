using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    // What the survey knows about a spot of ground, as fractions. The colour
    // bytes of a ground vertex hold wear, bare rock and tilled soil, fitted
    // on the fine town grid. These three follow the chart's own cells.
    public readonly struct GroundFacts
    {
        public readonly byte Sand, Litter, Moisture;

        static byte Fraction(float x) => (byte)(Rules.Clamp(x,0,1)*255+.5f);

        // Rock shows where the soil is thin, on a cliff and on a steep face.
        internal static float Bare(in LandSurface bed, V up, float patch) =>
            Rules.Ease((24-bed.Soil)*.045f+.32f*bed.Area(Landform.Cliff | Landform.Canyon | Landform.Ravine)+
                       (1-up.Y)*1.14f+.42f*(patch-.5f));

        public GroundFacts(ILayeredIsland chart, Point world, float height, float rise)
        {
            this = default;
            var atlas = chart?.Atlas;
            if (atlas?.Land == null) return;
            if (!LandSurface.Sample(atlas.Land,chart.Frame.ToGeographic(world),out var s)) { Sand = 255; return; }
            float above = height-Harbor.Sea;
            float beach = s.Area(Landform.Beach);
            // Waves leave sand in any gentle corner of the shore.
            float drift = Rules.Ease((1.15f-above)*.9f)*Rules.Ease((rise-.90f)*14);
            float inland = s.Area(Landform.Lake | Landform.Pond | Landform.Marsh | Landform.Channel);
            Sand = Fraction(Max(Rules.Ease(beach*1.7f),.8f*drift*(1-inland)));
            Moisture = Fraction((s.A.Moisture*s.U+s.B.Moisture*s.V+s.C.Moisture*s.W)/255);
            var plants = atlas.Regrowth ?? atlas.Plants;
            if (plants == null) return;
            Point g = chart.Frame.ToGeographic(world);
            float x = g.X/SurveyGrid.Step+SurveyGrid.Half, z = g.Z/SurveyGrid.Step+SurveyGrid.Half;
            int i = (int)Rules.Clamp(Floor(x),0,SurveyGrid.Side-2), j = (int)Rules.Clamp(Floor(z),0,SurveyGrid.Side-2);
            float u = Rules.Clamp(x-i,0,1), v = Rules.Clamp(z-j,0,1);
            int a = j*SurveyGrid.Side+i;
            float fallen = ((plants[a].Litter*(1-u)+plants[a+1].Litter*u)*(1-v)+
                (plants[a+SurveyGrid.Side].Litter*(1-u)+plants[a+SurveyGrid.Side+1].Litter*u)*v)/255;
            // Leaves lie where the crowns that dropped them stand. A lone
            // tree lets enough light in from the side to keep its grass.
            float crowns = chart is IIsland island ? Woods.For(island).Canopy(world) : plants[a].Canopy/255f;
            Litter = Fraction(Max(fallen,.94f*Rules.Ease(crowns*1.45f-.45f)));
        }
    }
}

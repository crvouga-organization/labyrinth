using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    // Follow the bank's exact three corners, including a river bend.
    // Mixing the three measurements avoids stamping four-metre squares
    // of pigment on a finer fitted bank or a rotated river.
    internal readonly struct LandSurface
    {
        internal readonly LandCell A, B, C;
        internal readonly float U, V, W;

        LandSurface(LayerMap<LandCell> land, int sw, float x, float z)
        {
            SurveyGrid.Facet(sw,x,z,land[sw].CrossBank,out int a,out int b,out int c,
                             out U,out V,out W);
            A = land[a];
            B = land[b];
            C = land[c];
        }

        internal static bool Sample(LayerMap<LandCell> land, Point at, out LandSurface result)
        {
            float x = at.X/SurveyGrid.Step, z = at.Z/SurveyGrid.Step;
            int i = (int)Floor(x), j = (int)Floor(z);
            if ((uint)(i+SurveyGrid.Half) >= SurveyGrid.Side-1 ||
                (uint)(j+SurveyGrid.Half) >= SurveyGrid.Side-1)
            {
                result = default;
                return false;
            }
            int sw = (j+SurveyGrid.Half)*SurveyGrid.Side+i+SurveyGrid.Half;
            result = new LandSurface(land,sw,x-i,z-j);
            return true;
        }

        internal float Area(Landform type) => ((A.Form & type) != 0 ? U : 0) +
            ((B.Form & type) != 0 ? V : 0) + ((C.Form & type) != 0 ? W : 0);

        internal float Height => (A.BedCm*U+B.BedCm*V+C.BedCm*W)*.01f;
        internal float Soil => A.SoilCm*U+B.SoilCm*V+C.SoilCm*W;
        internal float Wind => (A.Wind*U+B.Wind*V+C.Wind*W)/255;
        internal float Sun => (A.Sun*U+B.Sun*V+C.Sun*W)/255;
    }

    internal sealed partial class Workshop
    {
        LayerMap<LandCell> geology;

        internal static int Mineral(Lithology rock) => rock switch
        {
            Lithology.Basalt => 0x48494b, Lithology.Limestone => 0x9a917e,
            Lithology.Sandstone => 0x956949, Lithology.Granite => 0x827e7b,
            Lithology.Tuff => 0x866854, Lithology.Shale => 0x53555d,
            Lithology.Alluvium => 0x75553a, _ => 0xc19760
        };

        // Burial and local grade set the fraction of intact face among
        // colluvium. Shelter and aspect can vary weathering along a bed,
        // but a sandy beach still requires a surveyed depositional coast.
        internal static int BankColor(in LandSurface bed, Surface s, V up, int grass, float grit, float patch)
        {
            int pair = Mix(Mineral(bed.A.Rock),Mineral(bed.B.Rock),bed.V/Max(.0001f,bed.U+bed.V));
            int mineral = Mix(pair,Mineral(bed.C.Rock),bed.W);
            float cliff = bed.Area(Landform.Cliff | Landform.Canyon | Landform.Ravine);
            float salt = (bed.A.Salt*bed.U+bed.B.Salt*bed.V+bed.C.Salt*bed.W)/255;
            float bare = Rules.Ease((24-bed.Soil)*.045f+.32f*cliff+(1-up.Y)*1.14f+.42f*(patch-.5f));
            float shadow = Rules.Ease((1-bed.Sun)*1.12f)*s.Moisture;
            float stain = .57f*shadow+.26f*s.Flood+.17f*salt;
            int face = Mix(mineral,0x41453c,stain*.65f);
            face = Tint(face,.84f+.15f*bed.Wind+.22f*(grit-.5f)-.16f*shadow);
            int earth = Mix(grass,face,bare);
            float channel = bed.Area(Landform.Channel | Landform.Spring);
            float mud = bed.Area(Landform.Marsh | Landform.Pond | Landform.Lake);
            earth = Mix(earth,Mix(0x725941,0x394235,s.Moisture),mud*(.55f+.36f*s.Flood));
            earth = Mix(earth,Mix(face,0x504936,.56f),channel*(.48f+.4f*s.Flood));
            // Follow the measured margin onto soil above the water. A
            // saturated bank darkens where the cut exposes fine sediment,
            // even if the nearest grid point is high and dry.
            float wash = Rules.Ease(2.72f*(mud+channel)+.35f*s.Flood);
            float head = s.Water-s.Y+.68f+.44f*(grit-.5f);
            float wet = wash*Rules.Ease(head*1.65f);
            int silt = Mix(0x534632,0x313a32,.77f*s.Moisture+.15f*patch);
            earth = Mix(earth,Mix(silt,face,.28f*bare),wet);
            float beach = bed.Area(Landform.Beach);
            if (beach > 0)
            {
                float height = s.Y-Harbor.Sea;
                float dry = Rules.Ease((height+.1f-.32f*grit)*2.45f);
                float sand = Rules.Ease((1.64f+.67f*grit-height)*1.35f);
                int shell = Mix(0x896641,0xddb675,dry);
                earth = Mix(earth,shell,sand*Rules.Ease(beach*1.9f));
            }
            return earth;
        }
    }
}

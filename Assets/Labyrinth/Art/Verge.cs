using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // The two wind harmonics in the surface shader peak at 85 and
        // 26 mm. Round the response up by half a UNorm8 step for clearance.
        static float WindReach(float response) => .111f*Min(1,response+.5f/255);

        // Keep neighbouring stems apart. Blades can meet other blades, but
        // their full sweep must miss the surveyed trunks and exposed rock.
        readonly Dictionary<(int,int),int> occupied = new Dictionary<(int,int),int>();
        readonly List<(Point At,float Core,float Reach,int Previous,bool Rock)> patches =
            new List<(Point,float,float,int,bool)>();
        float widest;

        static int Bin(float x) => (int)Floor(x*.5f);

        // The edges of adjacent ledges may interlock along a hard bed.
        // Both reserve their full extent against plants and rigid fixtures.
        void Reserve(Point at, float reach, float core = 0, bool rock = false)
        {
            var bin = (Bin(at.X),Bin(at.Z));
            occupied.TryGetValue(bin,out int previous);
            patches.Add((at,core,reach,previous,rock));
            occupied[bin] = patches.Count;
            widest = Max(widest,reach);
        }

        bool Claim(Point at, float reach, float core = 0, bool rock = false)
        {
            float pad = reach+widest;
            for (int j = Bin(at.Z-pad); j <= Bin(at.Z+pad); j++)
            for (int i = Bin(at.X-pad); i <= Bin(at.X+pad); i++)
            {
                occupied.TryGetValue((i,j),out int link);
                while (link != 0)
                {
                    var other = patches[link-1];
                    float limit = core > 0 && other.Core > 0 && rock == other.Rock ?
                        other.Core+core : other.Reach+reach;
                    if ((other.At-at).Squared < limit*limit) return false;
                    link = other.Previous;
                }
            }
            Reserve(at,reach,core,rock);
            return true;
        }

        bool AtDoor(Point at, float reach) => PlantSupport.AtDoor(island,at,reach);

        bool ClearVerge(Point at, float reach, float wear) =>
            WallDistance(at) >= reach && PlantSupport.Open(island,harbor,at,reach,wear);

        void Frond(V foot, V up, V forward, ulong key, Surface soil)
        {
            var at = new Point(foot.X,foot.Z);
            var choices = parts.Fronds;
            var part = choices[(int)Rules.Clamp(soil.Moisture*choices.Length,0,choices.Length-1)];
            float scale = (.72f+.46f*soil.Fertility)*(.83f+.28f*Rules.Unit(key,72))*(1-.5f*soil.Wear);
            float lift = .19f+.28f*Rules.Unit(key,73);
            V reach = (forward + up*lift)*scale;
            float width = Max(-part.Min.X,part.Max.X);
            float height = Max(-part.Min.Y,part.Max.Y)+lift*part.Max.Z;
            float radius = new V(width,height,part.Max.Z).Length()*scale + WindReach(.34f*scale);
            if (!ClearVerge(at,radius,soil.Wear) || !Claim(at,radius,width*scale)) return;
            int first = vertices.Count;
            int leaf = Mix(0x97a444,0x326553,.67f*soil.Moisture+.33f*soil.Cover);
            Place(part,foot,V.Cross(up,forward)*scale,up*scale,reach,leaf,.18f);
            // The basal ring has a four-millimetre radius. Project along the
            // tangent so its entire cross section stays fixed on this face.
            Bend(first,foot+forward*(.005f*scale),forward,part.Max.Z*scale,.34f*scale);
        }

        void Skerry(V foot, V up, ulong key, float size, Surface site)
        {
            float radius = size*1.15f;
            var at = new Point(foot.X,foot.Z);
            if (!ClearVerge(at,radius,site.Wear) || !Claim(at,radius)) return;
            var part = parts.Outcrops[Rules.Stream(key,91) % (ulong)parts.Outcrops.Length];
            // Follow the local contour. A level shoal inherits the current's
            // bearing. The long axis runs across the fall of the bank.
            var fall = new Point(up.X,up.Z);
            if (fall.Squared < .001f) fall = site.Flow;
            float angle = fall.Squared > .001f ? fall.Yaw+.51f*(Rules.Unit(key,92)-.5f) : Tau*Rules.Unit(key,92);
            V forward = Rad(angle);
            float x = Max(-part.Min.X,part.Max.X), z = Max(-part.Min.Z,part.Max.Z);
            float scale = radius/Sqrt(x*x+z*z);
            // The pivot is the undercut at water level. Keep the buried
            // foot in the bank and the crest within the surveyed relief.
            float crest = .69f*size-.047f, water = Max(Harbor.Sea,site.Water)-foot.Y;
            float ratio = -part.Min.Y/(part.Max.Y-part.Min.Y);
            float stage = Rules.Clamp(water,-.047f,crest*ratio-.012f);
            int stone = Mix(0xad9274,0x436263,Rules.Clamp(.4f*site.Flood+.7f*(water+.3f),0,1));
            Place(part,foot+Y*stage,V.Cross(Y,forward)*scale,Y*((crest-stage)/part.Max.Y),
                  forward*scale,stone,.26f);
        }
    }
}

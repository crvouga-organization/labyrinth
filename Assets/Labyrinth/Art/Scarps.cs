using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // Older pages expose only the remaining soil and occupied height.
        // Keep their local bedding, estimating stripping from the measured
        // grade and shelter from surviving cover on these pages alone.
        Bedrock Stratum(Point p, in Surface soil, V up)
        {
            if (island is IRockSurvey survey) return survey.RockAt(p);
            return new Bedrock(1-soil.Fertility,1-soil.Cover,
                Max(0,(1-up.Y)*2.49f-.27f)*(1-soil.Fertility));
        }

        // Loss of the softer substrate and the local grade loosen the
        // overlying bed. Use this fraction for both soil colour and debris.
        static float Detachment(V up, Bedrock rock, float hard)
        {
            float grade = Rules.Ease((.986f-up.Y)*5.94f);
            float loss = Rules.Ease((rock.Loss+.019f)*3.85f);
            return grade*(.23f+.66f*loss)*(.75f+.32f*rock.Resistance+.18f*hard);
        }

        int ExposedBed(Point p, Surface soil, V up, float district, float edge, out V finish)
        {
            float phase = Tau*Bedding(p,soil.Y,district);
            float hard = .5f+.5f*Cos(phase);
            Bedrock rock = Stratum(p,soil,up);
            float loss = Rules.Ease((rock.Loss-.041f)*3.36f);
            float strip = Rules.Ease(.9f*loss+1.69f*(1-up.Y)-.15f);
            float steep = Rules.Ease((.958f-up.Y)*7.4f)*strip;
            finish = up;
            // The face above a resistant bed falls away into caprock.
            // Tilt its lit normal without shifting a single surveyed point.
            if (steep > 0)
            {
                float tilt = .56f*Sin(phase)+.62f*(edge-.5f);
                float shear = (Colony(p,.37f)-.5f)*.86f;
                V down = new V(up.X,0,up.Z);
                finish = V.Normalize(up+steep*(down*tilt+V.Cross(Y,down)*shear));
            }
            float scree = Rules.Ease(1-soil.Fertility+.83f*(edge-.5f)-.34f);
            int gravel = Mix(0xaa8f6b,0x655e4f,.48f*soil.Moisture+.34f*edge+.18f*district);
            int shale = Mix(0xbaa184,0x41403c,Rules.Ease(.84f*hard+.08f*edge+.41f*rock.Resistance-.196f));
            int weathered = Tint(shale,.79f+.38f*edge+.19f*rock.Exposure);
            int bed = Mix(gravel,weathered,strip*(.48f+.52f*scree));
            float split = Detachment(up,rock,hard);
            if (split <= 0) return bed;
            float fracture = Colony(p,.441f);
            int clay = Mix(0xbda882,0x403a31,Rules.Ease(.54f*soil.Moisture+1.46f*fracture-.43f));
            return Mix(bed,clay,split*(.49f+.42f*edge));
        }

        // A ledge has two buried ends in section. Its head projects out
        // through a weaker bank. A thin broken lip joins the exposed face.
        readonly struct Scarp
        {
            internal readonly V Back, Top, Lip, Toe, Foot;
            internal readonly int Stone;
            internal Scarp(V back, V top, V lip, V toe, V foot, int stone)
            {
                Back = back; Top = top; Lip = lip; Toe = toe; Foot = foot; Stone = stone;
            }
        }
        readonly List<Scarp> cuts = new List<Scarp>();
        readonly List<(int Start,int Count,V Across,V Out)> scarps = new List<(int,int,V,V)>();

        // A joint recedes farther than the centre of a hard block. Retain
        // only the measured cross sections when releasing the terrain grid.
        bool CutBank(GroundGrid grid, Point p, V up, ulong key, Surface soil, Bedrock rock,
                     float band, float district)
        {
            float loss = Rules.Ease((rock.Loss-.039f)*2.82f);
            float steep = Rules.Ease((.92f-up.Y)*6.73f);
            float exposed = (steep+.64f*loss)*(.24f+.97f*rock.Resistance)*(.25f+.89f*band+.41f*district);
            if (Rules.Unit(key,40) >= exposed) return false;
            // Project each site toward the closest resistant bed. The
            // first-order dip uses the grade of the actual ground triangle.
            Point down = new Point(up.X,up.Z).Unit;
            float seam = Bedding(p,soil.Y,district);
            float delta = (seam-Round(seam))*up.Y/(BedsPerMetre*Sqrt(1-up.Y*up.Y));
            p += down*Rules.Clamp(delta,-1.79f,1.79f)*(.68f+.25f*Rules.Unit(key,39));
            float radius = 2.68f+1.84f*Rules.Unit(key,41);
            Surface site = island.Sample(p);
            if (site.Depth > .02f || site.Wear > .2f || site.Y < Harbor.Sea+.19f ||
                LaneDistance(p,8) <= radius+2.25f || WallDistance(p) <= radius+1.15f ||
                !ClearVerge(p,radius,site.Wear)) return false;
            band = HardBed(p,site.Y,Colony(p,.044f));
            Point along = down.Right;
            int count = 3+(int)(Rules.Unit(key,42)*1.7f);
            float skew = .31f*(Rules.Unit(key,43)-.5f);
            float height = (.59f+.68f*rock.Resistance)*(.46f+.74f*band)+.57f*loss;
            float dark = .19f*district+.32f*rock.Resistance+.39f*soil.Moisture;
            int tone = Mix(0xb59b7c,0x3d4a4a,dark);
            int first = cuts.Count;
            for (int i = 0; i <= count; i++)
            {
                ulong id = Rules.Stream(key,(ulong)i+45);
                bool end = i == 0 || i == count;
                float t = (i+(end ? 0 : .61f*(Rules.Unit(id,0)-.5f)))*2/count-1;
                float cleft = Rules.Unit(id,1);
                cleft *= cleft;
                float advance = skew*t+.29f*(Rules.Unit(id,2)-.42f)-.223f*cleft;
                Point lip = p+(along*(t*.824f)+down*advance)*radius;
                float taper = end ? .09f+.51f*Rules.Unit(id,8) : 1;
                float breadth = radius*(.28f+.22f*Rules.Unit(id,3))*taper;
                Point cap = lip-down*(breadth*(.17f+.27f*Rules.Unit(id,9)));
                Point back = lip-down*breadth;
                Point low = lip+down*(.29f*breadth+.26f*radius*Rules.Unit(id,4));
                Point toe = lip+(low-lip)*(.24f+.32f*Rules.Unit(id,10));
                if ((back-p).Squared > radius*radius || (low-p).Squared > radius*radius ||
                    !grid.Bearing(back,out V rear,out _) || !grid.Bearing(low,out V foot,out _) ||
                    !grid.Bearing(toe,out V knee,out _) ||
                    !grid.Bearing(cap,out V top,out V normal) || !grid.Bearing(lip,out V rim,out _)) break;
                float grade = Max(normal.Y,Gradient(cap).Y);
                float relief = Min(.075f+1.107f*Rules.Ease((.858f-grade)*10.15f),height);
                relief *= (1-.53f*cleft)*taper;
                top.Y = Min(top.Y,Level(cap))+relief;
                rim.Y = Min(top.Y-.044f,Min(rim.Y,Level(lip))+relief*.89f);
                knee.Y = Min(rim.Y-.04f,Min(knee.Y,Level(toe))+relief*(.28f+.39f*Rules.Unit(id,7)));
                if (rim.Y <= foot.Y-.14f || top.Y <= rear.Y-breadth*1.4f) break;
                int stone = Tint(tone,(.83f+.32f*Rules.Unit(id,5))*(1-.34f*cleft));
                var cut = new Scarp(rear-Y*.17f,top,rim,knee,foot-Y*.23f,stone);
                if (i > 0)
                {
                    // A gully can pass between two good sections. Reject
                    // bridges, even where both ends are seated correctly.
                    bool Held(V a, V b, float ceiling)
                    {
                        V mid = (a+b)*.5f;
                        var at = new Point(mid.X,mid.Z);
                        return grid.Bearing(at,out V bed,out _) && mid.Y <= bed.Y+ceiling &&
                               mid.Y <= Level(at)+Max(.34f,ceiling);
                    }
                    Scarp last = cuts[cuts.Count-1];
                    if (!Held(last.Back,cut.Back,0) || !Held(last.Foot,cut.Foot,0) ||
                        !Held(last.Top,cut.Top,1.31f) || !Held(last.Lip,cut.Lip,1.31f)) break;
                }
                cuts.Add(cut);
            }
            if (cuts.Count-first != count+1 || !Claim(p,radius,radius*.38f,rock:true))
            {
                cuts.RemoveRange(first,cuts.Count-first);
                return false;
            }
            scarps.Add((first,count,At(along,0),At(down,0)));
            return true;
        }

        // A bedding plane can twist across its width. Shade each end
        // by its own slope and share the inside edge only where both
        // halves face the same way. Splits and overhangs retain a crease.
        void Seam(V a, V b, V c, V d, V outside, int start, int end)
        {
            V first = V.Cross(b-a,c-a), second = V.Cross(c-a,d-a);
            if (V.Dot(first,second) <= 0 || V.Dot(first,outside)*V.Dot(second,outside) <= 0)
            {
                Tri(a,b,c,outside,start,Matte,end);
                Tri(a,c,d,outside,start,Matte,end);
                return;
            }
            int sign = V.Dot(first,outside) > 0 ? 1 : -1;
            V p = sign*V.Normalize(first), q = sign*V.Normalize(second);
            V mid = V.Normalize(p+q);
            int i = Add(a,mid,start,Matte);
            Add(b,p,start,Matte);
            Add(c,mid,end,Matte);
            Add(d,q,end,Matte);
            if (sign == 1) { Face(i,i+1,i+2); Face(i,i+2,i+3); }
            else { Face(i,i+2,i+1); Face(i,i+3,i+2); }
        }

        void ExposedRock()
        {
            foreach (var bank in scarps)
            {
                void End(Scarp cut, V n)
                {
                    Tri(cut.Back,cut.Top,cut.Lip,n,cut.Stone,Matte,Tint(cut.Stone,.8f));
                    Tri(cut.Back,cut.Lip,cut.Toe,n,Tint(cut.Stone,.81f),Matte,Tint(cut.Stone,.54f));
                    Tri(cut.Back,cut.Toe,cut.Foot,n,Tint(cut.Stone,.58f));
                }
                Scarp a = cuts[bank.Start];
                End(a,-bank.Across);
                for (int i = 1; i <= bank.Count; i++)
                {
                    var b = cuts[bank.Start+i];
                    int tone = Mix(a.Stone,b.Stone,.32f);
                    int chalk = Tint(tone,1.23f);
                    int wet = Tint(tone,.63f);
                    Seam(a.Back,b.Back,b.Top,a.Top,Y,tone,chalk);
                    Seam(a.Top,b.Top,b.Lip,a.Lip,Y+bank.Out,chalk,b.Stone);
                    Seam(a.Lip,b.Lip,b.Toe,a.Toe,bank.Out,tone,wet);
                    Seam(a.Toe,b.Toe,b.Foot,a.Foot,bank.Out,Tint(tone,.92f),wet);
                    a = b;
                }
                End(a,bank.Across);
            }
            cuts.Clear();
            scarps.Clear();
        }
    }
}

using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        static V AlongBed(V up, V forward)
        {
            V cross = V.Cross(up,forward);
            return cross.LengthSquared() > .0001f ? V.Normalize(cross) : Across(up);
        }

        // One grass observation covers a stand. Lower, denser colonies
        // invest in tillers and a broader footprint. The exposed edge of
        // a patch has fewer overlapping fans. Cut every foot to the bank.
        void Sward(in PlantObservation plant, V foot, V up, V forward, float depth)
        {
            var s = plant.Site;
            var type = FieldGuide.Plant(s.Subtype);
            bool aquatic = type.Form == GrowthForm.Aquatic;
            bool high = type.Form == GrowthForm.TallGrass;
            float mass = plant.Cover/255f;
            float rise = aquatic ? Min(s.Height,depth*.96f) : s.Height;
            int count = (aquatic ? 2 : 3)+(int)(mass*2.7f);
            float half = Max(s.Radius,high ? .58f : .39f)+mass*(aquatic ? .13f : .6f);
            int tip = LeafColour(plant);
            int low = Mix(0x896438,0x405325,plant.Moisture/255f);
            float span = .88f+mass*1.15f;
            for (int i = 0; i < count; i++)
            {
                float factor = i/(float)count;
                V ray = Turn(forward,i*Divergence+mass*PI);
                // A pair of differing, intersecting basal fans prevents
                // the stand disappearing edge-on while walking around it.
                V basePoint = foot, normal = up;
                float localDepth = depth;
                if (i > 0)
                {
                    float reach = i == 1 ? .15f*s.Radius : span*Sqrt(factor);
                    Point at = Horizontal(foot+ray*reach);
                    if (!roots.Bearing(at,out basePoint,out normal,out localDepth) ||
                        !type.Depth.Allows(localDepth) || aquatic && !type.Depth.Allows(island.Sample(at).Depth)) continue;
                }
                float h = rise*(1-factor*.29f);
                if (aquatic) h = Min(h,localDepth*.96f);
                float breadth = half*(1-.23f*factor);
                // Short grass grows in low hummocks. A many-metre wide
                // strip only a few centimetres high reads as a hard seam.
                V edge = AlongBed(normal,ray)*Min(breadth,.16f+1.67f*h);
                V bottom = basePoint-Y*.019f;
                V end = bottom+(Y+ray*(.16f+.24f*factor)+forward*.14f)*h;
                Point offset = Horizontal(end-bottom), rim = Horizontal(edge);
                float spread = Max(rim.Length,Max((offset+rim).Length,(offset-rim).Length));
                if (!FreeBed(Horizontal(basePoint),spread+WindReach(h*.9f))) continue;
                int colour = Tint(tip,1.15f-.21f*factor);
                smallLeaves.Add(new Spray(bottom,end,edge,low,colour,h*.9f,5));
            }
        }

        void Thicket(in PlantObservation plant, V foot, V forward)
        {
            var site = plant.Site;
            int leaf = LeafColour(plant);
            int buds = 2+(int)(3f*plant.Cover/255f);
            for (int j = 0; j < buds; j++)
            {
                float age = j/(float)buds;
                V ray = Turn(forward,j*Divergence);
                V basePoint = foot-Y*.047f;
                V end = foot+Y*(site.Height*(1-age*.48f))+ray*(site.Radius*(.19f+age*.49f));
                V side = (V.Cross(Y,ray)+Y*(.14f*age))*(site.Radius*(.74f-.19f*age));
                int colour = Tint(leaf,1.17f-age*.24f);
                smallLeaves.Add(new Spray(basePoint,end,side,Tint(leaf,.44f),colour,.59f));
                if (j > 0) continue;
                int fruit = FieldGuide.Plant(site.Subtype).Fruit;
                if (fruit < 65 || habitat.Regrowth[plant.Sample].Fruit < 90) continue;
                V cluster = V.Lerp(basePoint,end,.73f);
                int berry = site.Subtype == 21 ? 0x372036 : site.Subtype == 25 ? 0xe0a136 : 0xa03526;
                for (int k = 0; k < 2; k++)
                {
                    V neck = cluster+side*(.052f*k);
                    V point = neck-Y*(.034f+k*.009f);
                    Tri(neck-ray*.016f,neck+ray*.016f,point,side,berry,Leaf,Tint(berry,.72f));
                    Tri(neck-ray*.016f,neck+ray*.016f,point,-side,berry,Leaf,Tint(berry,.72f));
                }
            }
        }

        void Fronds(in PlantObservation plant, V foot, V up, V forward)
        {
            int leaf = LeafColour(plant);
            var site = plant.Site;
            int buds = 3+plant.Cover/96;
            for (int j = 0; j < buds; j++)
            {
                V ray = Turn(forward,j*Divergence);
                float age = j/(float)buds;
                V direction = V.Normalize(Y*.74f+up*.62f+ray*(.27f+age));
                V end = foot+direction*site.Height*(1-age*.21f)+ray*site.Radius*(age*.36f);
                V side = AlongBed(direction,ray)*site.Radius*(.27f+.12f*age);
                smallLeaves.Add(new Spray(foot,end,side,Tint(leaf,.64f),Tint(leaf,1.22f-.31f*age),.43f,13));
            }
        }

        void Emergent(in PlantObservation plant, V foot, V up, V forward)
        {
            var s = plant.Site;
            int leaf = LeafColour(plant);
            int count = 3+(int)(plant.Cover/100f);
            for (int i = 0; i < count; i++)
            {
                float v = i/(float)count;
                V axis = Turn(forward,i*Divergence);
                V head = foot+Y*(s.Height*(1-.45f*v))+axis*s.Radius*(.22f+.48f*v);
                V side = AlongBed(up,axis);
                V edge = side*(s.Radius*(.63f-.2f*v));
                smallLeaves.Add(new Spray(foot-Y*.025f,head,edge,Tint(leaf,.61f),leaf,.65f,5));
                if (i != 0 || FieldGuide.Plant(s.Subtype).Form == GrowthForm.Sedge) continue;
                // A reed panicle, or the longer copper spadix of a cattail.
                float width = Min(.029f,s.Radius*.09f);
                V tip = head+Y*width*.84f;
                V neck = head-Y*(s.Height*.135f);
                V basePoint = foot+axis*width*.33f;
                int colour = s.Subtype == 43 ? 0x984822 : 0xc5ad61;
                Tri(basePoint+side*width*.32f,basePoint-side*width*.32f,head,axis,Tint(leaf,.94f),Leaf);
                Tri(basePoint+side*width*.32f,basePoint-side*width*.32f,head,-axis,leaf,Leaf);
                Spar(neck,tip,width,width*.69f,colour,Leaf,3,false);
            }
        }

        static int Corolla(byte id) => id switch
        {
            26 => 0xf3b735, 27 => 0x9599da, 28 => 0xe5a6bf, 29 => 0xff9c32, 30 => 0xece9dc,
            31 => 0xf9e8cc, 32 => 0xed712f, 33 => 0xbe6ca5, 62 => 0xf9ebcd, 63 => 0xf597aa,
            64 => 0xecbe37, 68 => 0xb095c8, 69 => 0xfcda57, _ => 0xeadac4
        };

        void Wildflower(in PlantObservation plant, V foot, V up, V forward)
        {
            var s = plant.Site;
            PlantSupport.Bloom(s,out Point stem,out float level);
            V bloom = At(World(stem),level);
            if (bloom.Y < foot.Y+PlantSupport.BudClearance || !PlantSupport.Exposed(island,s)) return;
            int petals = Corolla(s.Subtype);
            int leaf = LeafColour(plant);
            float width = Min(.32f,Max(s.Radius,.14f));
            int heads = FieldGuide.Plant(s.Subtype).Form == GrowthForm.Flower ? 3 : 2;
            for (int i = 0; i < heads; i++)
            {
                V ray = Turn(forward,Divergence*i);
                V crown = V.Lerp(bloom,foot,.15f*i)+ray*(width*.23f*i);
                smallLeaves.Add(new Spray(foot,crown,AlongBed(up,ray)*width,leaf,petals,.38f,9));
            }
            // Pollen is fixed at the measured contact. Adjacent flexible
            // stems may part and sway without moving the feeding point.
            Pollen(foot,bloom,forward,Min(.049f,s.Radius*.189f),petals,leaf,heads == 3 ? 5 : 3);
        }

        void Pollen(V foot, V tip, V forward, float r, int petals, int leaf, int count)
        {
            V side = V.Cross(Y,forward);
            Tri(foot-side*.003f,foot+side*.003f,tip,forward,leaf,Leaf);
            Tri(foot-side*.003f,foot+side*.003f,tip,-forward,leaf,Leaf);
            int eye = Add(tip,Y,0xe4a132,Leaf);
            for (int j = 0; j < count; j++)
            {
                V ray = Turn(forward,j*Tau/count);
                V edge = V.Cross(Y,ray)*(r*(count > 6 ? .33f : .48f));
                float lift = count > 6 && j%2 == 0 ? .79f : .27f;
                V cup = tip+(ray+Y*lift)*r;
                int wing = Add(cup-edge,Y,petals,Leaf);
                Add(cup+edge,Y,Tint(petals,.79f),Leaf);
                Face(wing,wing+1,eye);
            }
        }

        // Rhizomes below the resting stage, pads on it and bloom above.
        // The notch leaves room for the petiole. Sample the rim too so
        // that no part of a broad disk rests up on a steep dry bank.
        void Lily(in PlantObservation plant, V foot, float depth, V forward)
        {
            var s = plant.Site;
            float stage = foot.Y+depth+.018f;
            int leaf = LeafColour(plant);
            int pads = 2+(int)(plant.Cover/124f);
            for (int j = 0; j < pads; j++)
            {
                V ray = Turn(forward,j*Divergence);
                V reach = ray*(s.Radius*(.39f+.065f*j));
                V centre = foot+Y*(stage-foot.Y)+reach;
                float r = s.Radius*(.38f-.042f*j);
                // A short petiole can carry a smaller young pad at a
                // steep rim where the mature disk would cross dry land.
                if (!Floats(centre,ray,r))
                {
                    centre -= reach*.43f;
                    r *= .6f;
                    if (!Floats(centre,ray,r)) continue;
                }
                const int cuts = 13;
                int color = Mix(leaf,0x335c36,.38f+.095f*j);
                int core = Add(centre-ray*r*.19f+Y*.006f,Y,Tint(color,.78f),Leaf);
                float gap = .13f+.035f*j;
                for (int i = 0; i <= cuts; i++)
                {
                    float angle = (Tau-2*gap)*i/cuts;
                    V radial = Turn(ray,PI+gap+angle);
                    float spread = .92f+.1f*Sin(angle*.5f)-.072f*Cos(angle*2);
                    V rim = centre+radial*(r*spread)+Y*(.004f*Cos(angle*4));
                    int tint = Tint(color,.95f+.13f*Sin(angle)+.072f*Cos(angle*6));
                    int edge = Add(rim,V.Normalize(Y+radial*.16f),tint,Leaf);
                    if (i > 0) Face(edge-1,edge,core);
                }
            }
            V top = foot+Y*(stage-foot.Y+s.Height);
            Pollen(foot,top,forward,s.Height*.53f,Corolla(s.Subtype),leaf,10);

            bool Floats(V centre, V ray, float radius)
            {
                for (int i = -1; i < 6; i++)
                {
                    V v = i < 0 ? centre : centre+Turn(ray,i*Tau/6)*(radius*1.1f);
                    if (!roots.Bearing(Horizontal(v),out V rim,out _,out float d) || d < .04f ||
                        Abs(rim.Y+d+.018f-stage) > .025f) return false;
                }
                return true;
            }
        }

        void Duff(in PlantObservation plant, V foot, V up, V forward)
        {
            int leaf = Mix(0xbe8f45,0x65482b,plant.Moisture/255f);
            int pieces = plant.Cover/60;
            for (int i = 0; i < pieces; i++)
            {
                V ray = Turn(forward,i*Divergence);
                V stem = foot, normal = up;
                if (i != 0 && (!roots.Bearing(Horizontal(foot+ray*(plant.Site.Radius*.71f)),out stem,out normal,
                    out float water) || water > 0)) continue;
                V side = AlongBed(normal,ray);
                V axis = V.Cross(side,normal);
                V basePoint = stem+normal*.009f;
                V ridge = basePoint+axis*.066f+normal*.011f;
                V tip = basePoint+axis*.124f;
                Tri(basePoint,ridge-side*.037f,tip,normal,leaf,Leaf,Tint(leaf,1.28f));
                Tri(basePoint,ridge+side*.037f,tip,normal,Tint(leaf,.79f),Leaf,Tint(leaf,1.19f));
            }
        }

        void Rosette(in PlantObservation plant, V foot, V up)
        {
            V forward = Across(up);
            int leaf = LeafColour(plant);
            for (int i = 0; i < 8; i++)
            {
                V ray = forward*Cos(Divergence*i)+V.Cross(up,forward)*Sin(Divergence*i);
                float age = i/8f;
                V tip = foot+ray*plant.Site.Radius*(.3f+.7f*age)+up*plant.Site.Height*(1-.76f*age);
                V mid = V.Lerp(foot,tip,.62f);
                V edge = V.Cross(up,ray)*plant.Site.Radius*.17f;
                Tri(mid-edge,tip,foot,up,leaf,Leaf,Tint(leaf,.62f));
                Tri(mid+edge,tip,foot,up,Tint(leaf,1.14f),Leaf,Tint(leaf,.56f));
            }
        }
    }
}

using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    public static partial class District
    {
        // Groups of four faces carry one turn of the limewash texture.
        public const int DaymarkFaces = 16;
    }

    internal sealed partial class Workshop
    {
        internal void Lighthouse(V p, in Surface bank)
        {
            // A slight arris remains between the floated faces of the cone.
            // Carry the pigment and the normal around the corners, across
            // both red bands and under the drip edge of the gallery.
            const int sides = District.DaymarkFaces;
            const float batter = QuayFitting.Batter;
            float Radius(float y) => QuayFitting.ShaftRadius(y);
            float FaceAt(float y) => Radius(y) * Cos(PI / sides);
            Point fetch = harbor.Ship - island.Port.Beacon;
            V sea = fetch.Length > .01f ? At(fetch.Unit,0) : -Z;
            float damp = Rules.Clamp(bank.Moisture*.47f+bank.Flood*.69f,0,1);
            float[] band = { .53f, 2.975f, 5.1f, 9.35f, 11.475f, 13.61f };
            V left = Rad(-PI / sides);
            for (int i = 0; i < sides; i++)
            {
                V axis = Rad(i*Tau/sides);
                V right = i == sides-1 ? Rad(-PI / sides) : Rad((i+.5f)*Tau/sides);
                for (int k = 0; k < band.Length-1; k++)
                {
                    int Edge(V radial, int j, bool high)
                    {
                        float salt = .5f+.5f*V.Dot(radial,sea);
                        float wear = Rules.Unit(island.Seed,(ulong)(k*sides+j));
                        float rinse = (.14f+.37f*island.Climate.Humidity)*salt*(.67f+.33f*wear);
                        int face = k%2 == 0 ? 0xded8c7 : 0xa83f2e;
                        int chalk = Mix(face,k%2 == 0 ? 0xb7aa94 : 0xd69d7a,rinse);
                        int top = Tint(chalk,.965f+.064f*wear);
                        int baseColor = k == 0 ? Mix(top,0x645d46,.18f+.54f*damp) : Tint(top,.979f);
                        float h = band[high ? k+1 : k];
                        V normal = V.Normalize(V.Lerp(radial,axis,.012f)+Y*batter);
                        return Add(p+radial*Radius(h)+Y*h,normal,high ? top : baseColor,Matte);
                    }
                    int next = (i+1)%sides;
                    int a = Edge(left,i,false), b = Edge(right,next,false);
                    int c = Edge(right,next,true), d = Edge(left,i,true);
                    Face(a,b,c); Face(a,c,d);
                }
                left = right;
            }
            Turn(p,Matte,24,(-QuayFitting.FoundationDepth,QuayFitting.FoundationRadius,Iron),(QuayFitting.Foot,QuayFitting.FootRadius,0x776956),
                 (QuayFitting.Knee,QuayFitting.KneeRadius,0xae9878),
                 (QuayFitting.Shoulder,QuayFitting.ShoulderRadius,0x99846e),(QuayFitting.Plinth,1.85f,0xc4b297));
            int gallery = vertices.Count;
            Turn(p,Metal,24,(13.55f,1.31f,Iron),(13.64f,1.458f,Iron),(13.77f,1.53f,Iron),(14.68f,2.12f,Jade),
                 (14.87f,QuayFitting.GalleryRadius,Iron),(15.014f,2.08f,Brass),(15.16f,1.39f,Pine),(15.57f,1.28f,Red));
            // Keep the ring profiles sharp where the metal turns over. Only
            // soften around the circular sweep. The horizontal cap can stay flat.
            for (int i = gallery; i < vertices.Count; i++)
            {
                ref Vertex corner = ref vertices[i];
                if (Abs(corner.NY) > .9999f) continue;
                V radial = V.Normalize(new V(corner.X-p.X,0,corner.Z-p.Z));
                V normal = radial*Sqrt(1-corner.NY*corner.NY)+Y*corner.NY;
                corner = new Vertex(corner,normal);
            }
            // A fixed drum with annular prisms and a brighter central belt.
            // One contiguous volume keeps the original night light and reach.
            for (int i = 0; i < 12; i++)
            {
                float h = 15.57f+.205f*i;
                float inner = i < 5 || i >= 7 ? 1.085f : 1.138f;
                int lens = i == 5 || i == 6 ? 0xffebb0 : i < 2 || i >= 10 ? 0xa26937 : 0xffba5d;
                Spar(p+Y*h,p+Y*(h+.061f),inner,1.194f,Tint(lens,.72f),Glass,12,false);
                Spar(p+Y*(h+.061f),p+Y*(h+.205f),1.194f,inner,lens,Glass,12,false);
            }
            foreach (float h in new[] { 15.57f,16.595f,17.005f,18.03f })
                Spar(p+Y*(h-.024f),p+Y*(h+.024f),1.218f,1.218f,Brass,Metal,12,false);
            Turn(p,Metal,24,(18.017f,1.031f,Tar),(18.025f,1.48f,Iron),(18.19f,1.79f,Pine),(18.29f,1.81f,Brass),
                 (18.54f,1.49f,Jade),(19.25f,.69f,0x378981),(19.61f,.24f,Pine),(19.84f,.134f,Brass));
            Spar(p+Y*19.8f,p+Y*QuayFitting.Pinnacle,.061f,.035f,Gold,Metal);
            for (int i = 0; i < 12; i++)
            {
                V u = Rad(Tau*i/12), v = V.Cross(Y,u);
                Beam(p+u*1.2f+Y*15.51f,p+u*1.2f+Y*18.07f,.091f,Tar,Metal);
                Beam(p+u*1.992f+Y*15.01f,p+u*1.992f+Y*16.06f,.066f,Pine,Metal);
                Beam(p+u*1.34f+Y*13.25f,p+u*2.03f+Y*14.69f,.114f,Iron,Metal);
                Beam(p+u*1.803f+Y*18.29f,p+u*.245f+Y*19.656f,.053f,Pine,Metal);
                V knee = p+u*1.97f+Y*14.62f;
                Spar(knee-u*.05f,knee+u*.135f,.093f,.072f,Brass,Metal,6);
                if (i%3 != 0) continue;
                for (int j = 0; j < 3; j++)
                {
                    float y = 4.01f+j*3.63f;
                    TowerLight(p+u*FaceAt(y)+Y*y,u,v);
                }
            }
            foreach (float h in new[] { 15.47f,16.056f }) Hoop(p+Y*h,X,Z,1.994f,.036f,Iron,Metal,24);
            TowerEntry(p-X*1.85f);
        }

        void TowerLight(V q, V n, V u)
        {
            // Recess the glazing behind the arched reveal. Wind-driven rain
            // runs down the jambs to the sloping stone, clear of the paint.
            const float pane = .19f, outer = .32f, spring = .35f, sill = -.545f;
            const int frame = 0xb5a38a, reveal = 0x655142;
            V At(float x, float y, float z) => q+u*x+Y*y+n*z;
            Panel(At(-pane,sill,.035f),At(pane,sill,.035f),At(pane,spring,.035f),At(-pane,spring,.035f),
                  n,0x182632,Matte,0x5a7b91);
            foreach (int s in Sides)
            {
                float a = s*pane, b = s*outer;
                Panel(At(a,sill,.12f),At(b,sill,.12f),At(b,spring,.12f),At(a,spring,.12f),n,0x82745e,Matte,frame);
                Panel(At(a,sill,.035f),At(a,sill,.12f),At(a,spring,.12f),At(a,spring,.035f),-u*s,reveal);
                Panel(At(b,sill,-.07f),At(b,sill,.12f),At(b,spring,.12f),At(b,spring,-.07f),u*s,0x84725e);
            }
            V crown = At(0,spring,0);
            for (int i = 0; i < 7; i++)
            {
                V Arc(int j) => u*Cos(PI*j/7)+Y*Sin(PI*j/7);
                V a = Arc(i), b = Arc(i+1);
                V c = crown+n*.12f;
                int key = i == 3 ? 0xe0c59b : Tint(frame,.942f+.095f*(i%2));
                Panel(c+a*pane,c+b*pane,c+b*outer,c+a*outer,n,key);
                Panel(c+a*pane,c+b*pane,c+b*pane-n*.086f,c+a*pane-n*.086f,-a-b,reveal);
                Panel(c+a*outer,c+b*outer,c+b*outer-n*.187f,c+a*outer-n*.187f,a+b,frame);
                V glass = crown+n*.035f;
                Tri(glass,glass+a*pane,glass+b*pane,n,0x5a7b91);
            }
            Slab(q+n*.058f,u*.029f,Y*1.082f,n*.036f,Pine);
            Slab(q+n*.078f+Y*spring,u*.417f,Y*.05f,n*.041f,Umber);
            Slab(q+n*.068f-Y*.103f,u*.394f,Y*.036f,n*.043f,Pine);
            Slab(q-Y*.621f+n*.051f,u*.759f,Y*.138f,n*.37f-Y*.049f,0x9a7960,Matte);
            Slab(q-Y*.694f+n*.198f,u*.762f,Y*.063f,n*.096f,0x77472f,Matte);
        }

        void TowerEntry(V door)
        {
            // Carry the jamb stones back into the splayed body of the tower.
            // The hood projects far enough to drip beyond the step.
            foreach (int s in Sides)
            {
                V axis = door+Z*(s*.748f);
                Box(axis+X*.058f+Y*1.733f,.655f,2.37f,.196f,0xbba58a,Matte);
                Box(axis-X*.262f+Y*1.732f,.064f,2.31f,.191f,0xb29b83,Matte);
                Box(axis+Y*.785f,.628f,.358f,.229f,0x917962,Matte);
                Box(axis+Y*2.803f,.641f,.123f,.235f,0x856854,Matte);
            }
            Box(door+Y*2.924f,.623f,.172f,1.746f,0xbaa68e,Matte);
            Box(door+Y*3.041f,.711f,.079f,1.839f,0x846449,Matte);
            Slab(door-X*.089f+Y*3.104f,X*.714f+Y*.099f,Y*.092f,Z*1.881f,0x9e633d,Matte);
            Box(door+X*.22f+Y*1.706f,.685f,2.251f,1.43f,Umber);
            Box(door-X*.14f+Y*1.739f,.125f,2.25f,1.26f,Pine);
            for (int i = -3; i <= 3; ++i)
                Box(door-X*.209f+Z*(i*.176f)+Y*1.739f,.031f,2.207f,.171f,
                    Tint(Pine,.83f+Rules.Unit(island.Seed,(ulong)(13+i))*.21f));
            foreach (int s in Sides)
            {
                V rail = door-X*.232f+Y*(1.739f+s*.76f);
                Box(rail,.036f,.097f,1.26f,Iron,Metal);
                V pivot = rail-Z*.612f-X*.019f;
                Spar(pivot-Y*.082f,pivot+Y*.081f,.034f,.034f,Iron,Metal);
                Spar(pivot+Y*.065f,pivot+Y*.091f,.042f,.031f,Brass,Metal);
                Box(pivot-Z*.041f+Y*.051f,.046f,.063f,.119f,Iron,Metal);
                for (int i = -1; i <= 1; i++)
                {
                    V q = rail-X*.015f+Z*(i*.517f);
                    Spar(q,q-X*.018f,.027f,.021f,Brass,Metal,6);
                }
            }
            V handle = door-X*.24f+Z*.425f+Y*1.69f;
            Box(handle+X*.008f-Y*.047f,.029f,.27f,.114f,0x594937,Metal);
            Spar(handle+X*.022f,handle-X*.015f,.096f,.083f,Iron,Metal,12);
            Box(handle-X*.009f-Y*.124f,.019f,.044f,.016f,0x281f1c,Metal);
            Spar(handle+X*.03f,handle-X*.046f,.069f,.046f,Brass,Metal);
            Hoop(handle-X*.067f-Y*.103f,Y,Z,.111f,.019f,Iron,Metal,12);
            for (int i = 0; i < 4; i++)
            {
                V a = door-X*(.33f+i*.33f);
                float height = .61f-i*.157f;
                Box(a+Y*(height*.5f-.677f),.37f,height+1.246f,1.73f,0xb39c7f,Matte);
                Box(a+Y*(height-.04f),.39f,.081f,1.75f,0xcfb594,Matte);
            }
            V lamp = door-X*.18f+Z*1.066f+Y*1.942f;
            Beam(lamp+X*.023f,lamp+X*.821f,.061f,Iron,Metal);
            Beam(lamp+X*.074f,lamp+X*.802f-Y*.326f,.047f,Iron,Metal);
            Lantern(lamp,.94f);
        }

    }
}

using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    public static partial class District
    {
        // Groups of four faces carry one turn of the limewash texture.
        public const int DaymarkFaces = LightStation.Faces;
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
            bool stair = LightStation.Seated(island, island.Port.Beacon, p.Y);
            Point fetch = harbor.Ship - island.Port.Beacon;
            V sea = fetch.Length > .01f ? At(fetch.Unit,0) : -Z;
            float damp = Rules.Clamp(bank.Moisture*.47f+bank.Flood*.69f,0,1);
            float[] band = { .53f, LightStation.Soffit, 5.1f, 9.35f, 11.475f, 13.61f };
            V left = Rad(-PI / sides);
            for (int i = 0; i < sides; i++)
            {
                V axis = Rad(i*Tau/sides);
                V right = i == sides-1 ? Rad(-PI / sides) : Rad((i+.5f)*Tau/sides);
                bool window = stair && V.Dot(sea,axis) > .35f;
                bool arch = stair && i % (sides / 4) == 0;
                if (stair) WatchWall(p, left, right, axis, window, arch, sea);
                if (!LightStation.Opening(i)) StoreWall(p,left,right,axis,i);
                for (int k = LightStation.Opening(i) ? 1 : 0; k < band.Length-1; k++)
                {
                    if (k == 4 && window) continue;
                    if (arch && k > 0 && k < 4)
                    {
                        StairLight(p, left, right, axis, band[k], band[k+1], LightLevel(k-1));
                        continue;
                    }
                    int Edge(V radial, int j, bool high)
                    {
                        float salt = .5f+.5f*V.Dot(radial,sea);
                        float wear = Rules.Unit(island.Seed,(ulong)(k*sides+j));
                        float rinse = (.14f+.37f*island.Climate.Humidity)*salt*(.67f+.33f*wear);
                        int face = k%2 == 0 ? 0xded8c7 : 0x984b37;
                        int chalk = Mix(face,k%2 == 0 ? 0xb7aa94 : 0xbd9078,rinse);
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
                 (18.54f,1.49f,Jade),(19.25f,.69f,0x567065),(19.61f,.24f,Pine),(19.84f,.134f,Brass));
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
                    float y = stair ? LightLevel(j) : 4.01f+j*3.63f;
                    TowerLight(p+u*FaceAt(y)+Y*y,u,v,stair);
                }
            }
            foreach (float h in new[] { 15.47f,16.056f }) Hoop(p+Y*h,X,Z,1.994f,.036f,Iron,Metal,24);
            TowerEntry(p, stair);
            if (stair) TowerStair(p);
        }

        void TowerLight(V q, V n, V u, bool clear)
        {
            // Recess the glazing behind the arched reveal. Wind-driven rain
            // runs down the jambs to the sloping stone, clear of the paint.
            const float pane = .19f, outer = .32f, spring = .35f, sill = -.545f;
            const int frame = 0xb5a38a, reveal = 0x655142;
            V At(float x, float y, float z) => q+u*x+Y*y+n*z;
            if (!clear)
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

        // Bed the ring on the headland, leaving the path and store on
        // the same continuous grade. Each springer ends in a deep reveal.
        void StoreWall(V p, V left, V right, V axis, int face)
        {
            const float bore = LightStation.Bore, head = LightStation.Soffit;
            float Heel(V n) => Min(-.28f, Min(StoneBed(Horizontal(p+n*QuayFitting.FoundationRadius)),
                                               StoneBed(Horizontal(p+n*bore)))-p.Y-.42f);
            float a = Heel(left), b = Heel(right);
            V L(float y, float r) => p+left*r+Y*y;
            V R(float y, float r) => p+right*r+Y*y;
            V low = L(a,QuayFitting.FoundationRadius), high = R(b,QuayFitting.FoundationRadius);
            void Course(float y, float radius, int dye)
            {
                V l = L(y,radius), r = R(y,radius);
                Panel(low,high,r,l,axis,dye);
                // Return the exposed ends of each foundation course into
                // the jamb. The buried end follows the same radial cut.
                if (LightStation.Opening(face+1))
                    Panel(high,r,R(y,bore),R(high.Y-p.Y,bore),V.Cross(Y,right),dye);
                if (LightStation.Opening(face-1))
                    Panel(low,l,L(y,bore),L(low.Y-p.Y,bore),V.Cross(left,Y),dye);
                low = l; high = r;
            }
            Course(QuayFitting.Foot,QuayFitting.FootRadius,0x776956);
            Course(QuayFitting.Knee,QuayFitting.KneeRadius,0xae9878);
            Course(QuayFitting.Shoulder,QuayFitting.ShoulderRadius,0x99846e);
            Course(QuayFitting.Plinth,1.85f,0xc4b297);
            if (LightStation.Opening(face+1))
                Panel(high,R(head,QuayFitting.ShaftRadius(head)),R(head,bore),R(QuayFitting.Plinth,bore),
                      V.Cross(Y,right),0xbba58a);
            if (LightStation.Opening(face-1))
                Panel(low,L(head,QuayFitting.ShaftRadius(head)),L(head,bore),L(QuayFitting.Plinth,bore),
                      V.Cross(left,Y),0xbba58a);
            Panel(L(a,bore),R(b,bore),R(.54f,bore),L(.54f,bore),-axis,0x685545,Matte,0xa08b73);
            Panel(L(.54f,bore),R(.54f,bore),R(head,bore),L(head,bore),-axis,0xb8a48a,Matte,0x84735d);
        }

        void TowerEntry(V p, bool stair)
        {
            const float head = LightStation.Soffit;
            V door = p-X*LightStation.DoorAxis;
            foreach (int s in Sides)
            {
                V jamb = door+Z*(s*(LightStation.Jamb+.21f));
                float baseY = Min(-.22f,StoneBed(Horizontal(jamb))-p.Y-.43f);
                Box(jamb+Y*((head+baseY)*.5f),1.07f,head-baseY,.42f,0xbba58a,Matte);
                Box(jamb+Y*((.51f+baseY)*.5f),1.12f,.51f-baseY,.45f,0x917962,Matte);
                Box(jamb+Y*(head-.11f),1.12f,.21f,.46f,0x856854,Matte);
                // A rebated oak lining and iron pintles remain in the
                // stone throat. The passage has no swinging collision.
                Box(jamb-Z*(s*.208f)+Y*((baseY+head)*.5f),.15f,head-baseY,.059f,Umber);
                foreach (float h in new[] { .74f, 2.41f })
                {
                    V pin = jamb-X*.55f-Z*(s*.154f)+Y*h;
                    Box(pin+X*.041f,.085f,.083f,.155f,Iron,Metal);
                    Spar(pin-Y*.05f,pin+Y*.11f,.025f,.025f,Brass,Metal);
                }
            }
            Box(door+Y*(head+.113f),1.15f,.226f,2.19f,0xbaa68e,Matte);
            Slab(door-X*.21f+Y*(head+.29f),X*.94f+Y*.087f,Y*.09f,Z*2.32f,0x9e633d,Matte);
            V lamp = door-X*.78f+Z*1.07f+Y*1.942f;
            Beam(lamp+X*.023f,lamp+X*.821f,.061f,Iron,Metal);
            Beam(lamp+X*.074f,lamp+X*.802f-Y*.326f,.047f,Iron,Metal);
            Lantern(lamp,.94f);

            if (!stair)
            {
                // The keeper draws oil below a shuttered lifting hatch. Two
                // strap hinges carry the leaf, with a recessed ring opposite.
                V ceiling = p+Y*head;
                Spar(ceiling,ceiling+Y*.072f,1.76f,1.76f,Umber,Wood,16);
                for (int j = -3; j <= 3; j++)
                    Box(ceiling+Z*(j*.168f)-Y*.019f,1.37f,.041f,.162f,j%2 == 0 ? Oak : Teak);
                foreach (int s in Sides)
                {
                    V hinge = ceiling+Z*(s*.421f)-Y*.06f;
                    Box(hinge+X*.12f,1.06f,.042f,.089f,Iron,Metal);
                    Spar(hinge+X*.63f-Z*.115f,hinge+X*.63f+Z*.115f,.042f,.042f,Brass,Metal);
                }
                Box(ceiling-X*.52f-Y*.052f,.21f,.032f,.09f,Iron,Metal);
                Hoop(ceiling-X*.52f-Y*.12f,X,Y,.091f,.015f,Iron,Metal,12);
            }
            V foot = p + (stair ? At(LightStation.Oil,0) : X*LightStation.BenchAxis);
            V shelf = foot+Y*(LightStation.BenchHeight-.43f);
            float bed = Min(p.Y-.31f,StoneBed(Horizontal(foot))-.43f);
            Spar(foot+Y*(bed-p.Y),shelf,.34f,.34f,Pine,Wood,12);
            foreach (float h in new[] { -.51f,-.095f })
                Spar(shelf+Y*h,shelf+Y*(h+.044f),.353f,.353f,Iron,Metal,12);
            Spar(shelf-Y*.058f,shelf,LightStation.BenchRadius,LightStation.BenchRadius,Oak,Wood,16);
            foreach (int s in Sides)
            {
                V can = stair ? shelf-Z*.077f+X*(s*.144f) : shelf-X*.085f+Z*(s*.144f);
                float neck = s < 0 ? .263f : .184f;
                Turn(can,Metal,10,(0,.116f,Iron),(.031f,.122f,Brass),(neck,.116f,s < 0 ? Copper : Jade),
                     (neck+.04f,.058f,Brass),(neck+.112f,.05f,Iron));
                Hoop(can+Y*(neck-.028f)-X*.105f,X,Y,.069f,.009f,Brass,Metal,10);
            }
        }
    }
}

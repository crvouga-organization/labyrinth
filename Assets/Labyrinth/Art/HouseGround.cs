using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // Keep the contact triangles through the last address, then release
        // their cell index. The unmounted workshop can use the raw survey.
        GroundGrid? townGrid;

        float HouseBed(V site)
        {
            Point p = new Point(site.X,site.Z);
            return townGrid.HasValue && townGrid.Value.Bearing(p,out V bed,out _) ? bed.Y : Level(p);
        }

        // A cut may reach below the old surface. A raised yard can
        // stand a metre above it. Seat the load on the lower of the two.
        float BearingBed(V site, float surface)
        {
            if (geology == null || !LandSurface.Sample(geology,
                island.Frame.ToGeographic(new Point(site.X,site.Z)),out var land)) return surface;
            return Min(surface,land.Height);
        }

        // Corner stones used to start above the sill. A substantial single
        // shoe now carries the post, even when the ground falls on two sides.
        internal void Shoe(V foot, int stone)
        {
            float bottom = foot.Y-.15f;
            foreach (int u in Sides)
            foreach (int v in Sides)
            {
                V site = foot+X*(u*.138f)+Z*(v*.138f);
                bottom = Min(bottom,BearingBed(site,HouseBed(site))-.12f);
            }
            float height = .273f+foot.Y-bottom;
            Box(foot+Y*(.273f-height*.5f),.269f,height,.269f,stone,Matte);
            Box(foot+Y*.288f,.294f,.058f,.294f,Tint(stone,1.073f),Matte);
            Box(foot+Y*.346f,.211f,.067f,.211f,Tint(stone,.79f),Matte);
        }

        // Set the bed courses from the same wall bearings as the opening.
        // A mortar core descends through the slope. Only the exposed stones
        // have dressed faces. The sill plate sheds water over their top edge.
        void Footing(V p, V n, float width, ulong key, float wet)
        {
            V u = V.Cross(Y,n);
            const float cap = .268f;
            V a0 = p-u*width+n*.075f, b0 = p+u*width+n*.075f;
            float left = HouseBed(a0), right = HouseBed(b0);
            float bottom = p.Y-.16f, visible = bottom, fill = 0;
            void Bed(V point, float surface, float depth)
            {
                float baseY = BearingBed(point,surface);
                visible = Min(visible,surface-depth);
                bottom = Min(bottom,baseY-depth);
                fill = Max(fill,surface-baseY);
            }
            Bed(a0,left,.18f);
            Bed(b0,right,.18f);
            int blocks = (int)Rules.Clamp(Ceiling(2*width/.711f),1,14);
            for (int j = 0; j < blocks; j++)
            {
                V foot = p+n*.075f+u*(((2*j+1f)/blocks-1)*width);
                Bed(foot,HouseBed(foot),.138f);
            }
            float span = p.Y+cap-bottom;
            Surface site = island.Sample(new Point(p.X+.17f*n.X,p.Z+.17f*n.Z));
            float stain = Rules.Ease(.63f*site.Moisture+.54f*site.Flood+.21f*wet);
            int rock = Mix(0xac967b,0x706c54,.19f+.62f*stain);
            Slab(p-Y*(span*.5f-cap)-n*.042f,u*(2*width),Y*span,n*.089f,0x52463a,Matte);
            if (width < .052f) return;
            Slab(p+Y*.319f,u*(2*width),Y*.128f,n*.168f,Tint(Umber,.91f));
            Slab(p+Y*.248f+n*.045f,u*(2*width),Y*.043f,n*.105f,Tint(rock,.78f),Matte);
            const float course = .251f;
            if (fill > BankLift && townGrid.HasValue)
                BankStones(p,n,u,width,key,rock);
            int rows = (int)Rules.Clamp(Ceiling((p.Y+cap-visible)/course),1,17);
            for (int row = 0; row < rows; row++)
            {
                int count = blocks+(row&1);
                float top = cap-.036f-course*row;
                float a = -width;
                float bedA = left;
                for (int j = 0; j < count; j++)
                {
                    ulong slot = (ulong)(row*96+3*j);
                    float offset = j+1 == count ? 0 : .29f*(Rules.Unit(key,slot)-.5f);
                    float b = ((j+1+offset)*2/count-1)*width;
                    float bedB = j+1 == count ? right : HouseBed(p+u*b+n*.075f);
                    V centre = p+u*((a+b)*.5f)+n*.09f;
                    float grade = HouseBed(centre);
                    if (Min(grade,Min(bedA,bedB)) < p.Y+top)
                    {
                        float reach = .045f+Rules.Unit(key,slot+1)*.026f;
                        float light = .86f+.29f*Rules.Unit(key,slot+2);
                        int colour = Tint(rock,light);
                        float damp = Rules.Ease((grade-p.Y-top+.419f)/.46f);
                        int baseColor = Mix(Tint(colour,.78f),0x484534,.58f*damp);
                        V seat = p+n*reach+Y*(top-course+.008f);
                        V rise = Y*(course-.011f)-n*.009f;
                        V x = seat+u*(a+.005f), z = seat+u*(b-.005f);
                        Panel(x,z,z+rise-u*.008f,x+rise+u*.007f,n,baseColor,Matte,colour);
                        Panel(z,z-n*reach,z+rise-n*reach,z+rise-u*.008f,u,baseColor,Matte,colour);
                        if (row == 0 && b-a > .32f)
                            DrainStone(centre,u,n,grade,key,slot,rock);
                    }
                    a = b;
                    bedA = bedB;
                }
            }
        }

        // Discharge onto the bearing triangles under the lower outlet.
        // Projected roof area in square metres sizes the cut stone. Swing
        // the groove down the bank. A wall that drains against a rise gets
        // only a splash pad. The visible crown is below a 3 cm tread.
        internal void RainShoe(V mouth, V n, float area)
        {
            if (!townGrid.HasValue) return;
            var grid = townGrid.Value;
            var point = new Point(mouth.X,mouth.Z);
            if (!grid.Bearing(point,out V start,out V up,out float depth) || up.Y < .77f || depth > 0) return;
            V u = V.Cross(Y,n);
            float load = Rules.Ease((area-8)/43);
            float run = .426f+.337f*load;
            float half = .152f+.064f*load;
            V end = start+n*run;
            float bend = Rules.Clamp((HouseBed(end-u*.27f)-HouseBed(end+u*.27f))*1.36f,-.27f,.27f);
            V toe = end+u*bend;
            float fall = start.Y-HouseBed(toe);
            if (fall < -.025f || fall > run*.57f)
            {
                run = .239f;
                bend = 0;
            }

            Surface site = island.Sample(point);
            float wet = Rules.Ease((island.Climate.RainMm-36)/183)*island.Climate.Humidity;
            int stone = Mix(0xb3a180,0x766c5e,.54f*site.Moisture+.25f*wet);
            int damp = Mix(Tint(stone,.77f),0x383c2c,.35f+.45f*wet);
            // Bed the ends and sides below grade. The channel dips
            // between a pair of raised, rounded shoulders.
            System.ReadOnlySpan<float> section = stackalloc float[] { -1,-.73f,-.34f,.34f,.73f,1 };
            System.ReadOnlySpan<float> crown = stackalloc float[] { -.016f,.029f,.008f,.008f,.029f,-.016f };
            System.Span<V> row = stackalloc V[6];
            for (int j = 0; j <= 5; j++)
            {
                float t = j*.2f;
                V path = start+n*((run+.057f)*t-.057f)+u*(bend*t*t);
                float width = half*(.88f+.12f*Sin(t*PI));
                V last = default, tail = default;
                for (int i = 0; i < section.Length; i++)
                {
                    V at = path+u*(width*section[i]);
                    at.Y = HouseBed(at)+(j == 0 || j == 5 ? -.016f : crown[i]);
                    if (i > 0 && j > 0)
                    {
                        int colour = i == 3 ? damp : i == 2 || i == 4 ? stone : Tint(stone,.79f);
                        int edge = Tint(colour,.81f+.038f*j);
                        Tri(last,row[i],at,Y,edge,Matte,colour);
                        Tri(last,at,tail,Y,edge,Matte,colour);
                    }
                    if (j > 0) last = row[i];
                    row[i] = at;
                    tail = at;
                }
            }
        }

        // Broken edging where splash leaves a bare patch along the base.
        // Sink the rim into the actual triangles. Keep the crown no higher
        // than a little exposed gravel, and leave the sill route clear.
        void DrainStone(V p, V u, V n, float bed, ulong key, ulong slot, int rock)
        {
            float fall = bed-HouseBed(p+n*.27f);
            if (fall > .185f || fall < -.14f || Rules.Unit(key,slot+61) < .34f) return;
            float run = .091f+.092f*Rules.Unit(key,slot+62);
            V crown = p+n*(run*.61f);
            crown.Y = HouseBed(crown)+.021f;
            V Rim(V at)
            {
                at.Y = HouseBed(at)-.009f;
                return at;
            }
            V a = Rim(p-u*.139f), b = Rim(p+u*.118f);
            V c = Rim(p+u*.156f+n*run), d = Rim(p-u*.078f+n*(run*1.26f));
            int stone = Tint(rock,.746f+.204f*Rules.Unit(key,slot+60));
            Tri(a,b,crown,Y,stone);
            Tri(b,c,crown,Y,Tint(stone,.79f));
            Tri(c,d,crown,Y,Tint(stone,.92f));
            Tri(d,a,crown,Y,Tint(stone,.74f));
        }
    }
}

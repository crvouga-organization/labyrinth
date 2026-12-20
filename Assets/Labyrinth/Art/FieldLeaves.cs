using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        readonly List<FieldBlade> leaders = new List<FieldBlade>(), fieldBlades = new List<FieldBlade>();

        // The basal line follows the support. The two ends above it
        // can rise, twist and bend independently. Pivoting a plane about
        // its centre would cut off a root on one side of a slope.
        readonly struct FieldBlade
        {
            readonly V a, b, c, d, outward;
            readonly int baseColour, tip;
            readonly float response;
            readonly byte mask;

            internal FieldBlade(V a, V b, V c, V d, V outward, int baseColour, int tip, float response, byte mask)
            {
                this.a = a; this.b = b; this.c = c; this.d = d;
                this.outward = outward; this.baseColour = baseColour; this.tip = tip;
                this.response = response; this.mask = mask;
            }

            internal void Open(Workshop bed)
            {
                V left = a, right = b, high = c, low = d;
                // Light the outside of the whole spray. A slight roll
                // across its width catches the light on the upper leaves.
                V sky = Y + outward;
                if (V.Dot(V.Cross(c-a,d-b),sky) < 0)
                {
                    left = b; right = a; high = d; low = c;
                }
                V axis = V.Normalize(high-low);
                V first = V.Normalize(V.Cross(right-left,high-left));
                V second = V.Normalize(V.Cross(high-left,low-left));
                V lift = (first+second)/Max(.0001f,1+V.Dot(first,second));
                V Normal(V aim)
                {
                    float angle = Min(V.Dot(aim,first),V.Dot(aim,second));
                    return V.Normalize(aim+lift*Max(0,.055f-angle));
                }
                V baseLight = sky+outward*.49f;
                V highLight = sky+Y*.61f;
                int index = bed.Add(left,Normal(baseLight-axis*.38f),baseColour,Leaf);
                bed.Add(right,Normal(baseLight+axis*.38f),Tint(baseColour,1.06f),Leaf);
                bed.Add(high,Normal(highLight+axis*.55f),tip,Leaf);
                bed.Add(low,Normal(highLight-axis*.55f),Tint(tip,.87f),Leaf);
                bed.Face(index,index+1,index+2);
                bed.Face(index,index+2,index+3);
                bed.WeightCards(index,mask,Max(.012f,response));
            }
        }

        V Lee(float exposure) =>
            island is IRockSurvey survey ? At(survey.PrevailingWind,0)*exposure : default;

        // A narrowing woody axis or pedicel. The three flanks meet
        // exactly at the node used by the flexible lateral shoots.
        void Stalk(V root, V joint, float radius, int colour, int material)
        {
            V up = V.Normalize(joint-root), a = Across(up), b = V.Cross(up,a);
            int end = Add(joint,up,colour,material);
            for (int i = 0; i < 3; ++i)
            {
                V radial = i == 0 ? a : a*(-.5f)+b*(i == 1 ? .8660254f : -.8660254f);
                Add(root+radial*radius,radial,Tint(colour,.79f),material);
            }
            Face(end+1,end+2,end);
            Face(end+2,end+3,end);
            Face(end+3,end+1,end);
        }

        // Two flanks of a leaf turn around its midrib. Share all four
        // vertices so the lamina follows the joint even at grazing angles.
        void LeafPair(V start, V ray, float length, float width, float rise, int colour)
        {
            V side = V.Cross(Y,ray);
            V chord = ray*length+Y*rise;
            V ridge = start+chord*.48f+Y*(width*.55f);
            V normal = V.Normalize(Y*length-ray*rise);
            int root = Add(start,normal,Tint(colour,.54f),Leaf);
            Add(ridge-side*width,V.Normalize(normal-side*.41f),colour,Leaf);
            Add(start+chord,normal,Tint(colour,1.16f),Leaf);
            Add(ridge+side*width,V.Normalize(normal+side*.41f),Tint(colour,.78f),Leaf);
            Face(root,root+1,root+2);
            Face(root,root+2,root+3);
        }

        void Pedicel(V foot, V tip, float width, int leaf, bool levelFoot = false)
        {
            V axis = V.Normalize(tip-foot), a = Across(axis), b = V.Cross(axis,a);
            int first = vertices.Count;
            for (int i = 0; i < 3; ++i)
            {
                V radial = i == 0 ? a : a*(-.5f)+b*(i == 1 ? .8660254f : -.8660254f);
                V basePoint = foot+radial*width;
                // A tilted section would dip through a hard lining even
                // when the centre of its collar sits just above the silt.
                if (levelFoot) basePoint.Y = foot.Y;
                Add(basePoint,radial,Tint(leaf,.63f),Leaf);
                Add(tip+radial*(width*.67f),radial,Tint(leaf,1.11f),Leaf);
            }
            for (int i = 0; i < 3; ++i)
            {
                int low = first+2*i, side = first+2*((i+1)%3);
                Face(low,side,side+1);
                Face(low,side+1,low+1);
            }
        }

        // A runner can reach the next quadrat. Its tip sweeps a much
        // wider patch than the parent stem. Test that disc against the
        // mounted bole and the individual arms, leaving the gaps open.
        bool AmongRoots(Point centre, float radius, float level)
        {
            int cell = SurveyGrid.Index(island.Frame.ToGeographic(centre));
            if (cell < 0) return false;
            int column = cell%SurveyGrid.Side;
            for (int j = -1; j <= 1; ++j)
            for (int i = -1; i <= 1; ++i)
            {
                int here = cell+i+j*SurveyGrid.Side;
                if ((uint)(column+i) >= SurveyGrid.Side || (uint)here >= SurveyGrid.Count ||
                    !stand.TryTree(here,out var tree)) continue;
                float distance = (World(tree.At)-centre).Squared;
                float trunk = PlantSupport.LowerTrunkReach(tree,level-tree.Y)+radius;
                if (distance < trunk*trunk) return false;
                float reach = PlantSupport.RootReach(tree)+radius;
                if (distance >= reach*reach) continue;
                var fan = new PlantSupport.RootFan(island,tree);
                for (int k = 0; k < fan.Count; ++k)
                {
                    var arm = fan[k];
                    if (Meets(fan.Origin,arm.Bend,arm.HeelRadius) ||
                        Meets(arm.Bend,arm.Toe,arm.Radius) ||
                        arm.HasSpur && Meets(arm.Bend,arm.Spur,arm.Radius)) return false;
                }
            }
            return true;

            bool Meets(Point a, Point b, float width)
            {
                Point edge = b-a;
                float t = Rules.Clamp((centre-a).Dot(edge)/Max(.000001f,edge.Squared),0,1);
                return (a+edge*t-centre).Squared < (width+radius)*(width+radius);
            }
        }

        void Thicket(in PlantObservation plant, V foot, V forward, float exposure)
        {
            var site = plant.Site;
            int leaf = LeafColour(plant);
            float cover = plant.Cover/255f, sun = plant.Light/255f;
            V lee = Lee(exposure);
            bool cane = site.Subtype == 24 || site.Subtype == 25;
            bool heath = site.Subtype == 20;
            bool briar = site.Subtype == 19 || site.Subtype == 22;
            float spread = briar ? 1.14f : cane ? .81f : 1;
            leaf = Mix(leaf,0x5b6141,(cane ? .41f : .17f)+.13f*(1-sun));
            float radius = site.Radius;
            V pocket = Pocket(foot,Y,forward,out float fertility);
            float light = Colony(Horizontal(foot),.57f);
            forward = V.Normalize(.39f*forward+.61f*pocket);
            float h = site.Height*(.73f+.16f*fertility+.32f*light-.16f*exposure);
            spread *= .86f+.26f*fertility;
            leaf = Tint(leaf,.88f+.29f*light);
            float verge = Shoulder(Horizontal(foot),foot.Y-.14f,foot.Y+h*1.14f+.31f*radius+.09f);
            radius = Min(radius,Max(.11f,verge-WindReach(.65f)-.003f));
            // A shaded stool at a buttress has room to branch high
            // before it has room to spread. Keep each primary axis
            // mounted on this stem when the opening narrows.
            for (int i = 0; i < 5; ++i)
            {
                if (AmongRoots(Horizontal(foot),radius+WindReach(.65f),foot.Y+h)) break;
                radius *= .76f;
                h *= i < 2 ? .97f : .77f;
            }
            V root = foot-Y*.031f;
            V joint = foot+(forward*(.097f+.15f*light)+lee*.137f)*radius+
                      Y*(h*((cane ? .25f : .17f)+.29f*fertility));
            int bark = cane ? Mix(leaf,0x825633,.41f) : BoleColour(plant);
            Stalk(root,joint,Min(.037f*radius,.031f*h),bark,Wood);
            V branch = joint, node = V.Lerp(root,joint,.37f);
            bool fork = h > .94f && cover*(.67f+.62f*fertility) > .39f;
            if (fork)
            {
                branch = foot+(lee*.11f-Turn(forward,.71f*light)*(.41f*spread))*radius+
                         Y*(h*(.19f+.26f*light));
                Stalk(node,branch,.021f*radius,Tint(bark,.87f),Wood);
            }

            // The two primary axes start low and can still be seen
            // across the valley. Younger branches break from alternate
            // nodes. Keep the woody rib straight across both triangles.
            int buds = 3+(int)(2.36f*cover+fertility*.84f+light*.79f);
            float turn = sun*1.46f+.81f*plant.Moisture/255f+fertility*.89f+light*.91f;
            for (int j = 0; j < buds; ++j)
            {
                float age = j/(float)buds;
                bool opposite = fork && (j == 1 || j == 4);
                V ray = Turn(forward,j*Divergence+turn-.82f);
                float shelter = V.Dot(lee,ray);
                bool newShoot = j+1 == buds && buds > 3;
                V start = newShoot ? V.Lerp(root,joint,.13f) :
                          opposite ? V.Lerp(node,branch,j == 1 ? 1 : .63f) :
                          V.Lerp(root,joint,j == 0 ? .04f : 1-.71f*age);
                float tipHeight = h*(1-age*(heath ? .14f : briar ? .46f : .28f)+.09f*shelter);
                if (newShoot) tipHeight *= .51f+.34f*light;
                float length = j == 0 ? .14f : .23f+.42f*age+.076f*shelter;
                if (newShoot) length *= .79f+.28f*fertility;
                V reach = ray*(length*spread)+lee*.105f;
                V end = foot+Y*tipHeight+reach*radius;
                V across = Turn(V.Cross(Y,ray),.34f*Sin(j*Divergence+turn));
                across = V.Normalize(across+ray*.12f);
                float projection = Abs(V.Dot(across,reach));
                float width = Sqrt(Max(.01f,1-reach.LengthSquared()+projection*projection))-projection;
                width = Min(width,(cane ? .79f : heath ? .62f : .72f)-.13f*age);
                float slope = .34f*Sin(1.7f*turn+j*Divergence);
                V side = (across+Y*slope)*radius*width;
                V heel = (across-Y*slope*.45f)*(radius*width*(j == 0 || newShoot ? .22f : .39f));
                int shade = Tint(Mix(leaf,0x574026,.24f),.73f+.11f*sun);
                int top = Tint(Mix(leaf,0xc09c4e,.32f*sun),1.11f+.11f*shelter-.19f*age);
                float sway = .29f+.24f*exposure+.11f*age;
                // A briar beside a high lining can turn upward at the
                // branch. Keep the same node, height and fruit.
                for (int k = 0; k < 6 && !ClearSpray(start,heel,end,side,sway); ++k)
                {
                    end.X = start.X+(end.X-start.X)*.67f;
                    end.Z = start.Z+(end.Z-start.Z)*.67f;
                    side *= .78f;
                    heel *= .78f;
                    sway *= .78f;
                }
                var blade = new FieldBlade(start-heel,start+heel,end+side,end-side,ray*.31f,shade,top,sway,1);
                if (j == 0 || j == 1 && h > 1.38f && cover > .56f) leaders.Add(blade);
                else fieldBlades.Add(blade);
            }

            if (site.Subtype == 24)
            {
                // Broad, oppositely ranked blades on the ginger stem.
                LeafPair(joint,forward,radius*.63f,radius*.14f,h*.27f,leaf);
                LeafPair(branch,-forward,radius*.53f,radius*.12f,h*.19f,Tint(leaf,.81f));
            }
            if (FieldGuide.Plant(site.Subtype).Fruit < 65 || habitat.Regrowth[plant.Sample].Fruit < 90) return;
            int berry = site.Subtype == 21 ? 0x372036 : site.Subtype == 25 ? 0xe0a136 : 0xa03526;
            foreach (int side in Sides)
            {
                V edge = forward*.019f;
                V point = joint+V.Cross(Y,forward)*(.043f*side)-Y*(.052f+side*.009f);
                Tri(joint,point-edge,point+edge,Y,berry,Leaf,Tint(berry,.73f));
                Tri(joint,point+edge,point-edge,-Y,berry,Leaf,Tint(berry,.73f));
            }
        }
    }
}

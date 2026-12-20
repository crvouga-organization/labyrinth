using System.IO;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // Mature pigment by herbarium identity. Exposure changes the
        // sunlit faces and water stress bleaches tips on the same species.
        static int LeafColour(in PlantObservation p)
        {
            int stem = p.Site.Subtype switch
            {
                1 => 0x6f9442, 2 => 0x759334, 3 => 0x5f9039, 4 => 0x80905b, 5 => 0x356331,
                6 => 0x4b803c, 7 => 0x638829, 8 => 0x528031, 9 => 0x416334, 10 => 0x315638,
                11 => 0x5c773c, 12 => 0x4e755f, 13 => 0x679625, 14 => 0x7b8e35, 15 => 0x367c33,
                16 => 0x497937, 17 => 0x6e8837, 18 => 0x779451, 19 => 0x628233, 20 => 0x78804a,
                21 => 0x3a651e, 22 => 0x528133, 23 => 0x72a749, 24 => 0x438748, 25 => 0x549227,
                34 => 0xacac59, 35 => 0x8ea73a, 36 => 0x809644, 37 => 0xaebb63, 38 => 0x559137,
                39 => 0xab994e, 40 => 0x97994f, 41 => 0xadad5a, 42 => 0x729539, 43 => 0x7a9836,
                44 => 0x8caa4e, 45 => 0xa89f48, 46 => 0x507535, 47 => 0x62933d, 48 => 0x87924d,
                49 => 0x60a837, 50 => 0x4e852b, 51 => 0x639341, 52 => 0x437737, 53 => 0x558c44,
                54 => 0x657b32, 55 => 0x809342, 56 => 0x909b72, 57 => 0x41733e, 58 => 0x385d32,
                59 => 0x608f39, 60 => 0x84992e, 61 => 0x3d7333, 62 => 0x5b863e, 63 => 0x498445,
                64 => 0x809738, 65 => 0x478448, 66 => 0x3c7952, 67 => 0x39714d, 71 => 0x79975e,
                72 => 0x68a35b, 73 => 0x97974e, _ => 0x64923b
            };
            float dry = 1-p.Moisture/255f;
            return Tint(Mix(stem,0xc5a065,.39f*dry*dry),.87f+.25f*(p.Light/255f));
        }

        static int BoleColour(in PlantObservation plant)
        {
            int bark = plant.Site.Subtype switch
            {
                1 => 0x9b8e74, 2 => 0x735641, 4 => 0x948369, 6 => 0x8f7a5a, 7 => 0xa66341,
                9 => 0x914d2c, 10 => 0x60493f, 13 or 14 or 15 => 0x97724a,
                16 or 17 => 0x765540, _ => 0x876347
            };
            return Tint(bark,1.08f-.33f*(plant.Moisture/255f));
        }

        // The same three rings support the stem, vines and epiphytes.
        // Polygonal radius matters on a small tree. The round circumscribed
        // cylinder can be several centimetres clear of the actual bark.
        readonly struct Trunk
        {
            public readonly V Foot, Start, Waist, Fork, Perch, Reach, Lee;
            public readonly float Width, Throat, Seat, Cavity;
            public readonly int Sides;

            public Trunk(Workshop forest, in SiteRecord site, int sample)
            {
                var world = forest.island;
                if (!forest.roots.Bearing(forest.World(site.At),out Foot,out V up,out _))
                    throw new InvalidDataException("No ground under installed stem.");
                PlantSupport.Perch(site,out var bearing,out float level,out Throat);
                Perch = At(forest.World(bearing),level-Throat);
                V basePoint = At(forest.World(site.At),Perch.Y);
                Reach = forest.Heading(site);
                float wind = forest.habitat.Land[sample].Wind/255f;
                Lee = world is IRockSurvey survey ? At(survey.PrevailingWind,0)*wind : default;
                bool palm = FieldGuide.Plant(site.Subtype).Form == GrowthForm.Palm;
                Sides = palm ? 4 : 5;
                Width = site.Height*(palm ? .019f : .034f);
                Start = Foot-Y*(.05f+Width*.71f);
                V thirst = up-Y*up.Y;
                V lean = (Perch-basePoint)*.27f + (Lee*.12f+thirst*.19f)*site.Radius;
                Fork = basePoint+lean;
                // Keep the perch horizontal, separated from the trunk.
                Seat = forest.PerchSpace(site,out Cavity);
                float space = Max(1.7f*Throat,Seat+1.54f*Throat);
                if (V.Dot(Perch-Fork,Reach) < space)
                    Fork -= Reach*(space-V.Dot(Perch-Fork,Reach));
                if (Fork.Y <= Start.Y+.05f)
                    throw new InvalidDataException("Tree crown below fitted ground.");
                V twist = V.Cross(Y,Reach);
                Waist = V.Lerp(Start,Fork,.36f)+
                    (twist*(.42f-wind)-Reach*(.19f+.48f*up.Y)-Lee*.49f)*Width;
            }

            // Extend the leading shoot away from an occupied fork.
            public V Leader(V tip) => Seat > 0 ?
                tip-Reach*Max(0,Seat+1.54f*Throat-V.Dot(Perch-tip,Reach)) : tip;

            // A side branch over the nest can survive. Test the whole
            // sloping segment within the height of a folded adult.
            public bool Crowded(V start, V end, float radius)
            {
                if (Seat <= 0) return false;
                V a = start-Perch, d = end-start;
                float bottom = -radius, top = Throat+Seat*1.6f+radius;
                float lo = 0, hi = 1;
                if (Abs(d.Y) < .0001f)
                {
                    if (a.Y < bottom || a.Y > top) return false;
                }
                else
                {
                    float r = (bottom-a.Y)/d.Y, s = (top-a.Y)/d.Y;
                    lo = Max(0,Min(r,s));
                    hi = Min(1,Max(r,s));
                    if (lo > hi) return false;
                }
                a.Y = d.Y = 0;
                float t = Rules.Clamp(-V.Dot(a,d)/Max(.000001f,d.LengthSquared()),lo,hi);
                return (a+d*t).LengthSquared() < (Seat+radius)*(Seat+radius);
            }

            public V Grip(float height, V outward)
            {
                float f = Rules.Clamp((height-Start.Y)/(Fork.Y-Start.Y),0,1);
                bool lower = f < .36f;
                float t = lower ? f/.36f : (f-.36f)/.64f;
                float waist = Width*.52f+Throat*1.32f*.48f;
                float r = lower ? Width*(1-t)+waist*t : waist*(1-t)+Throat*1.32f*t;
                V mid = lower ? V.Lerp(Start,Waist,t) : V.Lerp(Waist,Fork,t);
                V axis = V.Normalize(Fork-Start), u = Across(axis), v = V.Cross(axis,u);
                float a = Atan2(V.Dot(outward,v),V.Dot(outward,u));
                float side = Tau/Sides;
                float theta = a-side*(Floor(a/side)+.5f);
                return mid+(u*Cos(a)+v*Sin(a))*(r*Cos(side*.5f)/Cos(theta));
            }
        }

        void CanopyStem(PlantObservation plant)
        {
            var site = plant.Site;
            var tree = new Trunk(this,site,plant.Sample);
            int bark = BoleColour(plant), leaf = LeafColour(plant);
            var type = FieldGuide.Plant(site.Subtype);
            float height = site.Height;
            Point root = Horizontal(tree.Foot);
            float space = Min(WallDistance(root),WorkDistance(root));
            float radius = Min(site.Radius,.94f*space);
            radius = Max(radius,V.Distance(tree.Fork,tree.Perch)+tree.Throat);
            V aim = tree.Reach;
            float sun = plant.Light/255f;
            float wind = habitat.Land[plant.Sample].Wind/255f;
            float turn = (.64f*sun+.36f*plant.Moisture/255f)*Tau;
            float r = tree.Throat;
            Limb(tree.Start,tree.Fork,tree.Width,r*1.32f,bark,tree.Sides,tree.Waist);
            bool occupied = tree.Seat > 0;
            if (occupied) PerchLimb(tree,bark);
            else Limb(tree.Fork,tree.Perch,r*1.13f,r,bark,4);
            if (type.Form == GrowthForm.Palm)
            {
                PalmFronds(tree,site,radius,sun,turn,leaf,bark);
                return;
            }

            if (type.Form == GrowthForm.Conifer)
            {
                V tip = tree.Leader(tree.Fork+Y*(height*.309f)+(aim*.06f+tree.Lee*.17f)*radius);
                Limb(tree.Fork,tip,r*1.54f,r*.31f,bark,3);
                int whorls = site.Subtype == 11 ? 3 : 5;
                for (int j = 0; j < whorls; j++)
                {
                    float v = j/(float)whorls;
                    float level = 1-1.62f*v;
                    V apex = level > 0 ? V.Lerp(tree.Fork,tip,level) : V.Lerp(tree.Fork,tree.Waist,-level*.73f);
                    float breadth = radius*(.21f+.75f*v);
                    for (int i = 0; i < 4; i++)
                    {
                        V ray = Turn(aim,turn+j*Divergence+Tau*i/4);
                        V spray = apex+ray*breadth-Y*height*(.12f+.115f*v);
                        V edge = (V.Cross(Y,ray)+Y*(.24f*V.Dot(aim,ray)))*breadth*.74f;
                        crownLeaves.Add(new Spray(apex,spray,edge,Tint(leaf,1.06f),Tint(leaf,.76f+.2f*v),.49f));
                    }
                }
                return;
            }

            // A leading bud and descending tiers of forked boughs.
            // The higher an opposing crown, the shorter the facing branch.
            // Old open-grown fruit trees divide lower and carry a broader dome.
            bool spreading = site.Subtype == 2 || site.Subtype == 3 || site.Subtype == 4 ||
                             site.Subtype == 6 || type.Form == GrowthForm.Mangrove;
            int arms = 3+(int)(plant.Cover/114f);
            for (int i = 0; i <= arms; i++)
            {
                float age = i/(float)arms;
                V ray = i == 0 ? (occupied ? -aim : aim) : Turn(aim,turn+i*Divergence);
                Point toward = root + Horizontal(ray)*(radius+SurveyGrid.Step*.74f);
                int near = SurveyGrid.Index(island.Frame.ToGeographic(toward));
                float shade = near < 0 ? 0 : habitat.Regrowth[near].Canopy/255f;
                float room = 1-.36f*shade-.25f*(wind-V.Dot(tree.Lee,ray));
                // The snapped fork gives the nest an open seat. Its
                // leading shoot continues from the protected inside bud.
                V crotch = i == 0 ? (occupied ? tree.Fork : tree.Perch) :
                    V.Lerp(tree.Fork,tree.Waist,age*(spreading ? .56f : .49f));
                float lift = i == 0 ? .126f : .092f+.047f*shade+.042f*V.Dot(ray,aim);
                float reach = i == 0 ? .135f : (.4f+.18f*age)*room;
                V bud = crotch+ray*(radius*reach)+Y*(height*lift)+tree.Lee*(radius*.09f);
                V side = V.Cross(Y,ray);
                V knuckle = V.Lerp(crotch,bud,.51f)+
                    side*(reach*radius*.24f*V.Dot(side,aim))-Y*(height*.018f);
                float thickness = r*(1.1f-.42f*age);
                if (occupied && (tree.Crowded(crotch,knuckle,thickness) ||
                                 tree.Crowded(knuckle,bud,thickness*.68f))) continue;
                Bough(crotch,knuckle,bud,thickness,bark);
                for (int j = 0; j < (age > .26f ? 4 : 3); j++)
                {
                    // Let the lower side of a crown hang under the bough.
                    // Tilt each fan out of the plane of its neighbours.
                    float arc = j == 3 ? .29f : (j-1)*1.18f-.31f*age;
                    V direction = Turn(ray,arc);
                    float climb = j == 3 ? -.052f : j == 1 ? .216f : .163f;
                    float wide = j == 3 ? .31f : .47f+.05f*age;
                    float breadth = radius*wide*(.7f+.3f*room);
                    float rake = .18f*Sin(arc+turn+age*PI)-.09f*V.Dot(direction,tree.Lee);
                    V origin = j == 3 ? knuckle : V.Lerp(knuckle,bud,j == 1 ? .41f : .26f);
                    V tip = bud+direction*(breadth*(j == 1 ? .5f : .85f))+tree.Lee*radius*.06f+
                        Y*(height*climb*(1-.072f*age));
                    V edge = (V.Cross(Y,direction)+Y*rake)*breadth;
                    float light = (.95f+.16f*V.Dot(direction,aim))*(1.2f-.26f*age);
                    if (j == 3) light *= .73f;
                    crownLeaves.Add(new Spray(origin,tip,edge,Tint(leaf,.51f),Tint(leaf,light),.71f+.12f*sun));
                }
            }
        }

        // A three-sided elbow ends in a pointed twig inside its leaves.
        void Bough(V from, V mid, V tip, float radius, int colour)
        {
            Limb(from,mid,radius,radius*.68f,colour,3);
            int ring = vertices.Count-3;
            int end = Add(tip,V.Normalize(tip-mid),Tint(colour,1.13f),Wood);
            for (int i = 0; i < 3; i++) Face(ring+i,ring+(i+1)%3,end);
        }

        void PalmFronds(in Trunk tree, in SiteRecord site, float radius, float sun, float turn, int leaf, int bark)
        {
            V heart = tree.Leader(tree.Fork+Y*(site.Height*.12f)+tree.Lee*radius*.135f);
            Limb(tree.Fork,heart,tree.Throat*1.36f,tree.Throat,bark,4);
            int blades = 9+(int)(sun*4);
            for (int i = 0; i < blades; i++)
            {
                float age = i/(blades-1f);
                V ray = Turn(tree.Reach,Divergence*i+turn);
                V side = V.Cross(Y,ray);
                V bend = heart+ray*radius*(.1f+.41f*age)+Y*(site.Height*(.123f-.085f*age));
                V tip = heart+ray*radius*(.29f+.67f*Sin(2.36f*age))+
                    tree.Lee*(radius*.093f)+Y*(site.Height*(.23f-.41f*age));
                float breadth = site.Subtype == 14 ? .29f : .144f;
                V edge = (side+Y*(.27f*V.Dot(ray,tree.Reach)))*radius*breadth;
                int colour = Tint(leaf,1.09f-.37f*age);
                // The rigid midrib carries both fans through a gust. The
                // oldest fronds fold below the crown while new ones rise.
                V joint = V.Lerp(heart,bend,.78f);
                V tongue = V.Lerp(bend,tip,.26f);
                Tri(heart-side*.027f,heart+side*.027f,bend,Y,Tint(leaf,.61f),Wood);
                Tri(heart-side*.027f,heart+side*.027f,bend,-Y,Tint(leaf,.56f),Wood);
                crownLeaves.Add(new Spray(heart,tongue,edge*.8f,Tint(colour,.68f),colour,.28f,13));
                crownLeaves.Add(new Spray(joint,tip,edge,colour,Tint(colour,1.18f),.83f,13));
            }
            // Spent fronds persist on lower leaf bases. One live perch
            // remains at the last sheathed stem just below the crown.
            for (int i = 0; i < 5; i++)
            {
                // Where the stem has snapped, its lowest leaf base has
                // come away too. Keep the space below the grip open.
                if (i == 0 && tree.Seat > 0) continue;
                V ray = Turn(tree.Reach,i*Divergence);
                V start = i == 0 ? tree.Perch : V.Lerp(tree.Fork,heart,i/5f);
                V tip = start+ray*radius*.25f-Y*site.Height*(.117f+.014f*i);
                crownLeaves.Add(new Spray(start,tip,V.Cross(Y,ray)*radius*.16f,
                                            Tint(leaf,.59f),Tint(bark,1.14f),.5f,13));
            }
        }

        // Buttresses grow towards load-bearing ground. Mangroves instead
        // carry weight on separate stilt roots through the tidal mud.
        void RootFlare(in PlantObservation plant, V foot, V aim)
        {
            var site = plant.Site;
            var kind = FieldGuide.Plant(site.Subtype).Form;
            if (kind == GrowthForm.Palm) return;
            bool stilts = kind == GrowthForm.Mangrove;
            int rays = stilts ? 6 : site.Subtype == 7 ? 5 : 3;
            float height = site.Height;
            int bark = BoleColour(plant);
            for (int j = 0; j < rays; j++)
            {
                V ray = Turn(aim,j*Tau/rays);
                float reach = Min(site.Radius*.61f,height*(stilts ? .158f : .084f));
                Point center = Horizontal(foot+ray*reach);
                if (!roots.Bearing(center,out V toe,out _,out _) || Abs(toe.Y-foot.Y) > .9f*reach ||
                    WallDistance(center) < .27f || WorkDistance(center) < .48f) continue;
                if (stilts)
                {
                    V start = foot+Y*height*.205f;
                    V elbow = V.Lerp(start,toe,.51f)+ray*(reach*.23f);
                    Limb(start,toe-Y*.063f,height*.017f,height*.009f,bark,3,elbow);
                    continue;
                }
                V side = V.Cross(Y,ray)*height*.014f;
                V top = foot+Y*(height*(site.Subtype == 7 ? .16f : .093f));
                V baseLeft = foot-side-Y*.08f, baseRight = foot+side-Y*.08f;
                V edge = V.Lerp(top,toe,.6f)-Y*height*.017f;
                V ankle = toe-Y*.053f;
                Tri(baseLeft,edge,top,-side,Tint(bark,.56f),Wood,bark);
                Tri(baseRight,edge,top,side,Tint(bark,.68f),Wood,bark);
                Tri(baseLeft,ankle,edge,-side,Tint(bark,.53f),Wood,Tint(bark,.92f));
                Tri(baseRight,ankle,edge,side,Tint(bark,.61f),Wood,Tint(bark,.95f));
            }
        }
    }
}

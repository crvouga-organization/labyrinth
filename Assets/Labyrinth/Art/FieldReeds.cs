using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // The flowering culm emerges from the strongest rooted bud
        // in this patch. Favour moist hollows along its waterline.
        // Keep a parent's original foot if no better bud survives.
        PlantObservation Rhizome(PlantObservation plant, PlantSpecies type, float room, float crown)
        {
            var site = plant.Site;
            Point at = World(site.At);
            if (!roots.Bearing(at,out V foot,out V up,out float stage)) return plant;
            V ray = Pocket(foot,up,At(island.Frame.North,0),out float fertility);
            float best = Colony(at,.481f)*.81f;
            var same = new Neighbours(habitat,plant.Sample,site.Subtype,true);
            float reach = .21f;
            for (int i = 0; i < 4; ++i) reach += same.Side(i)*.29f;
            for (int i = 0; i < 7; ++i)
            {
                V side = Turn(ray,i*Divergence);
                float length = (.35f+.097f*i)*(.79f+.37f*fertility)*reach;
                // Test the exact mounted point that the bed will use
                // after storing the bud in geographic coordinates.
                Point geo = island.Frame.ToGeographic(at+Horizontal(side)*length);
                Point test = World(geo);
                float growth = Colony(test,.481f);
                if (growth <= best || !roots.Bearing(test,out var bed,out _,out float depth) ||
                    !type.Depth.Allows(depth)) continue;
                float quality = growth-.47f*Abs(depth-stage)-.31f*Abs(bed.Y-foot.Y);
                if (quality <= best || OnStone(test,test,room) ||
                    !AmongRoots(test,room,bed.Y+crown) || Soffit(test,room,bed.Y-.14f) <= bed.Y+crown ||
                    !FreeBed(test,site.Radius+PlantSupport.BedMargin)) continue;
                var grade = island.Sample(test);
                if (SurveyGrid.Index(geo) != plant.Sample || !type.Depth.Allows(grade.Depth) ||
                    grade.Wear > .19f) continue;
                site.At = geo;
                site.Y = bed.Y;
                best = quality;
            }
            return new PlantObservation(site,plant.Tier,plant.Support,plant.Sample,plant.Donor,plant.Stem,
                                        plant.Cover,plant.Light,plant.Moisture);
        }

        // A reed has a real culm through the leaf fans. The spike and
        // culm share the neck ring so no viewing angle can expose a gap.
        void ReedHead(V root, V top, byte species, float radius, int green)
        {
            V axis = V.Normalize(top-root), u = Across(axis), v = V.Cross(axis,u);
            bool spike = species == 43, rush = species == 46;
            int count = spike ? 4 : 3;
            float width = Min(.015f,.042f*radius);
            int straw = Mix(green,0xc09949,.46f);
            int seed = species switch
            {
                43 => 0x6f3d29, 44 => 0x866348, 45 => 0x977238, _ => 0x6f4626
            };
            V AtHeight(float t) => V.Lerp(root,top,t);
            int Ring(float level, float thickness, int dye, int prev)
            {
                int first = vertices.Count;
                for (int i = 0; i < count; ++i)
                {
                    V side = u*Cos(Tau*i/count)+v*Sin(Tau*i/count);
                    Add(AtHeight(level)+side*thickness,side,Tint(dye,i == 0 ? .85f : 1),Leaf);
                }
                if (prev < 0) return first;
                for (int i = 0; i < count; ++i)
                {
                    int next = (i+1)%count;
                    Face(prev+i,prev+next,first+next);
                    Face(prev+i,first+next,first+i);
                }
                return first;
            }

            int foot = Ring(0,width*1.25f,Tint(green,.62f),-1);
            float throat = spike ? .803f : rush ? .91f : .74f;
            int neck = Ring(throat,width,straw,foot);
            if (spike)
            {
                int collar = Ring(.817f,width*1.57f,Tint(seed,.62f),neck);
                neck = Ring(.942f,width*1.57f,Tint(seed,1.12f),collar);
                neck = Ring(.956f,width*.46f,Mix(straw,seed,.59f),neck);
            }
            else
            {
                // Separate florets leave narrow joints on the main
                // shaft. The rush has a compact head. The more exposed
                // tide reed bears a shorter, leaning spray.
                int tufts = rush ? 3 : species == 45 ? 4 : 5;
                for (int i = 0; i < tufts; ++i)
                {
                    float age = i/(float)tufts;
                    V ray = u*Cos(i*Divergence)+v*Sin(i*Divergence);
                    V start = AtHeight(throat+age*(1-throat)*.58f);
                    V end = V.Lerp(start,top,.69f)+ray*radius*((rush ? .12f : .25f)*(1-age*.54f));
                    Stalk(start,end,width*(1.46f-.32f*age),Tint(seed,1.09f-.32f*age),Leaf);
                }
            }
            int tip = Add(top,axis,spike ? Tint(straw,1.43f) : Tint(seed,1.12f),Leaf);
            for (int i = 0; i < count; ++i) Face(neck+i,neck+(i+1)%count,tip);
        }

        void Emergent(in PlantObservation plant, V foot, V up, V forward)
        {
            var site = plant.Site;
            var type = FieldGuide.Plant(site.Subtype);
            bool reed = type.Form == GrowthForm.Reed;
            int leaf = Mix(LeafColour(plant),0x425b31,reed ? .65f : .34f);
            V lee = Lee(habitat.Land[plant.Sample].Wind/255f);
            float radius = site.Radius;
            forward = Pocket(foot,up,forward,out float fertility);
            float vigour = Colony(Horizontal(foot),.57f);
            float h = site.Height*(.66f+.21f*fertility+.39f*vigour);
            if (reed)
            {
                radius = Min(radius,Max(.12f,Shoulder(Horizontal(foot),foot.Y-.064f,foot.Y+h+.09f)-.006f));
                V head = foot+Y*h+(forward*(.19f+.36f*vigour)+lee*.38f)*radius;
                // Soil roots sink below the visible surface. When a
                // flooded lining leaves only silt, the fitted collar sits
                // above its stone. Keep the seed head at the same height.
                Point at = Horizontal(foot);
                bool lined = OnStone(at,at,.19f);
                V toe = lined ? At(at,site.Y) : foot-Y*.033f;
                ReedHead(toe,head,site.Subtype,radius,leaf);
                V joint = lined ? V.Lerp(toe,head,.04f) : foot-Y*.01f;
                for (int i = 0; i < 4; ++i)
                {
                    V ray = Turn(forward,i*Divergence);
                    LeafPair(joint,ray,radius*(.39f+.18f*i)*(lined ? .59f : 1),.067f*radius,
                             h*(.75f-.14f*i),Tint(leaf,.91f+.073f*i));
                }
            }
            var group = new Neighbours(habitat,plant.Sample,site.Subtype,true);
            int count = 5+plant.Cover/82;
            int start = (int)(4*fertility);
            for (int i = 0; i < count; ++i)
            {
                float age = i/(float)count;
                V ray = Turn(forward,i*Divergence+fertility*.87f);
                V side = AlongBed(up,ray);
                float height = h*(reed ? .92f-.45f*age : 1-.49f*age);
                V bend = (ray*(.42f+.67f*age)+lee*.32f)*radius;
                int edgeIndex = (start+i)%4;
                float same = i < 2 ? group.Along(Horizontal(ray),island.Frame.North) : group.Side(edgeIndex);
                float spread = i < 2 ? radius*.31f*age :
                    (.27f*age+.33f*fertility)*radius+same*age*1.31f;
                float width = radius*(i < 2 ? .29f : .47f+.42f*same);
                V basePoint = foot+ray*spread;
                if (i >= 2 && same > .03f)
                {
                    V neighbour = SharedBed(plant.Sample,edgeIndex,foot,out V along);
                    basePoint = V.Lerp(basePoint,neighbour,same*(.49f+.46f*age));
                    V root = foot-basePoint;
                    if (root.LengthSquared() > .001f) side = Turn(V.Normalize(root),V.Dot(along,ray)*.57f);
                    width += Min(.38f,root.Length()*.18f)*same;
                    bend = V.Cross(Y,side)*(.24f+.38f*same)+lee*(radius*.47f);
                    height *= .79f+.51f*Colony(Horizontal(basePoint),.47f);
                }
                V rim = side*(width*.94f);
                for (int n = 0; n < 6; ++n, rim *= .48f)
                {
                    Point centre = Horizontal(V.Lerp(basePoint,foot,n*.2f));
                    if (!RootLine(type,centre-Horizontal(rim),centre+Horizontal(rim),height,.045f,
                                  out V a,out V b,out _)) continue;
                    // In elbow room at a root, unfold upright first.
                    // The shorter, sheltered leaf has a smaller sway.
                    float open = 1-.17f*n;
                    float lift = height*(.63f+.37f*open);
                    float response = Min(.69f,lift*.68f)*open;
                    int tip = Tint(leaf,.92f-.16f*age+.19f*fertility);
                    V growth = Y*(lift*(.97f-.24f*age))+bend*open;
                    V flare = rim*(i < 2 ? .21f : .14f)+ray*(lift*open*.073f);
                    V high = b+growth+flare;
                    V low = a+growth-flare;
                    float reach = Max(Horizontal(high).Distance(centre),Horizontal(low).Distance(centre));
                    float sweep = Max(reach,Horizontal(rim).Length)+WindReach(response);
                    if (!ClearSpan(centre,sweep,a,b,high,low,response) ||
                        !AmongRoots(centre,sweep,Max(high.Y,low.Y)) || !FreeBed(centre,sweep)) continue;
                    // The filled seed stand reads as a strip along the
                    // bank from the far side of a field. Keep its oldest
                    // rooted fan in the distant foliage pass.
                    bool plume = i == 0 && (site.Subtype == 44 || site.Subtype == 45) && same > .67f;
                    var bed = plume ? leaders : fieldBlades;
                    bed.Add(new FieldBlade(a,b,high,low,ray*.25f,Mix(leaf,0x604d28,.67f),
                                           tip,response,plume ? (byte)13 : (byte)5));
                    break;
                }
            }
        }
    }
}

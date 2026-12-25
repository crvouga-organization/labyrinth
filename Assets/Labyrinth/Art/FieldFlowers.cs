using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // Keep the centre of the nectary fixed. Its stem can lean from a
        // better-lit opening in the same bed. In paving look for a real
        // joint. Start at the resource gradient and work back to the root.
        V FlowerRoot(in PlantSpecies type, V foot, V bloom, V aim, float radius, out bool joint)
        {
            float reach = Min(radius*.91f,(bloom.Y-foot.Y)*.67f);
            Point anchor = Horizontal(foot);
            joint = false;
            bool paved = OnStone(anchor,anchor,reach+.062f);
            for (int j = 0; j < 3; ++j)
            {
                Point at = anchor+Horizontal(aim)*(reach*(1-j*.5f));
                if (!roots.Bearing(at,out V root,out _,out float stage) || !type.Depth.Allows(stage) ||
                    root.Y+PlantSupport.BudClearance >= bloom.Y) continue;
                if (paved && OnStone(at,Horizontal(bloom),.017f)) continue;
                // The measured head can be clear while the displaced
                // foot finds a lower bank beneath the last plank. Test
                // the whole pedicel including its buried collar.
                if (!ClearStalk(root,bloom)) continue;
                if (!AmongRoots(at,.027f,bloom.Y)) continue;
                return root;
            }
            V socket = default;
            joint = paved && Joint(type,bloom,anchor,radius,out socket);
            return joint ? socket : foot;
        }

        static V FlowerKnee(V root, V bloom) => root+Y*Max(.121f,(bloom.Y-root.Y)*.61f);

        bool ClearStalk(V root, V head)
        {
            foreach (var beam in spans)
                if (beam.Blocks(Horizontal(root),root.Y-.033f,Horizontal(head),head.Y-.019f,.019f,.038f))
                    return false;
            return true;
        }

        // Dense heads, open rays, drooping bells and deep funnels all
        // grow from one set of radial insertions. The pollen vertex
        // belongs to the rigid stem, outside the moving leaf batches.
        void WildHead(V root, V bloom, V forward, byte species, float radius, int petals, int leaf,
                      bool joint, float opening, bool raised)
        {
            float r = Min(.102f,radius*(species == 31 ? .286f : .235f))*(.59f+.51f*opening);
            float lean = species == 31 ? 1.46f-1.36f*opening : .56f-.37f*opening;
            // Above a flag the short flower has room to open
            // upwards, even where a drooping rim would touch stone.
            V axis = joint ? Y : V.Normalize(species == 27 ? forward-Y*.23f : Y+forward*lean);
            float height = bloom.Y-root.Y;
            r = Min(r,height*.61f);
            float stem = Min(.012f,r*.23f);
            // The pedicel enters the bell at its calyx. A leaning
            // flower must keep the calyx on the same axis as the rim.
            bool bell = species == 31 || species == 27 || species == 32;
            V neck = bell ? bloom-axis*(r*.31f) : bloom;
            if (raised)
            {
                // The seedling leaves the recess upright before it
                // turns towards the light. The basal ring sits flush
                // with the raised bed and carries two opposite leaves.
                V knee = root+Y*Min(.031f,height*.47f);
                stem = Min(stem,HerbCollar);
                Pedicel(root,knee,stem,leaf,true);
                Stalk(knee,neck,stem,leaf,Leaf);
                LeafPair(knee,forward,radius*.34f,radius*.094f,.021f,leaf);
                LeafPair(knee,-forward,radius*.28f,radius*.082f,.028f,Tint(leaf,.92f));
            }
            else if (joint)
            {
                V knee = FlowerKnee(root,bloom);
                Pedicel(root-Y*.014f,knee,stem,leaf);
                Stalk(knee,neck,stem,leaf,Leaf);
            }
            else if (height > .26f)
            {
                if (height > .69f || bell && opening > .53f) Pedicel(root-Y*.014f,neck,stem,leaf);
                else Stalk(root-Y*.014f,neck,stem*1.41f,leaf,Leaf);
                LeafPair(V.Lerp(root,neck,.21f+.24f*opening),forward,radius*(.44f+.23f*opening),
                         r*.49f,height*(.12f+.21f*opening),leaf);
                if (species == 29)
                    LeafPair(V.Lerp(root,neck,.64f),Turn(forward,Divergence),radius*.38f,
                             r*.44f,height*.085f,Tint(leaf,1.21f));
            }
            else Stalk(root-Y*.012f,neck,stem*1.29f,leaf,Leaf);
            int lobes = species switch
            {
                26 => 8, 27 => 5, 28 => 6, 29 => 6, 30 => 5, 31 => 5, 32 => 5,
                68 => 4, 69 => 3, _ => 5
            };
            float lift = species switch
            {
                27 => .86f, 28 => .72f, 30 => .12f, 31 => 1.02f, 32 => .68f,
                68 => .74f, 69 => .36f, _ => .19f
            };
            float width = species switch
            {
                26 => .28f, 27 => .68f, 28 => .51f, 29 => .32f, 30 => .24f, 31 => .59f,
                32 => .86f, 69 => .94f, _ => .41f
            };
            V side = V.Normalize(V.Cross(axis,forward));
            V along = V.Cross(axis,side);
            int centre = Add(bloom,axis,species == 26 ? 0x653916 : 0xe9a033,Leaf);
            if (bell)
            {
                // A fluted bell has a shaded calyx as well as a face.
                // Looking along a hill often exposes only its underside.
                V socket = bloom-axis*(r*.46f);
                int back = Add(socket,-axis,Mix(leaf,petals,.31f),Leaf);
                int ring = back+1;
                V Rim(int index)
                {
                    float theta = index*Tau/lobes;
                    float edge = .49f+.39f*opening+.091f*Cos(3*theta);
                    float elevation = lift*(.93f-.19f*opening+.17f*Sin(theta*2));
                    return (side*Cos(theta)+along*Sin(theta))*edge+axis*elevation;
                }
                for (int j = 0; j < lobes; ++j)
                {
                    float angle = j*Tau/lobes;
                    V ray = side*Cos(angle)+along*Sin(angle);
                    V tip = bloom+Rim(j)*r;
                    float light = .87f+.15f*Cos(3*angle);
                    Add(tip,V.Normalize(axis-ray*.61f),Tint(petals,light),Leaf);
                    Add(tip,V.Normalize(ray+axis*.19f),Tint(petals,light*1.12f),Leaf);
                }
                for (int j = 0; j < lobes; ++j)
                {
                    int a = ring+2*j, b = ring+2*((j+1)%lobes);
                    Face(centre,a,b);
                    Face(back,b+1,a+1);
                    if (species != 31 || opening < .73f || j%2 != 0) continue;
                    float angle = (j+.5f)*Tau/lobes;
                    V ray = side*Cos(angle)+along*Sin(angle);
                    V lip = bloom+(ray*(1.06f+.10f*Sin(angle*2))+axis*(.68f-.13f*Cos(angle)))*r;
                    Tri(bloom+Rim(j)*r,lip,bloom+Rim(j+1)*r,ray+axis,petals,Leaf,Tint(petals,1.25f));
                }
                return;
            }
            for (int j = 0; j < lobes; ++j)
            {
                V ray = side*Cos(j*Tau/lobes)+along*Sin(j*Tau/lobes);
                float size = j%2 == 0 ? r : r*.83f;
                float rim = species == 29 ? (j%2 == 0 ? 1.12f : -.36f) : lift*(j%2 == 0 ? 1 : .78f);
                if (joint) rim = Max(rim,.46f);
                V tip = bloom+(ray+axis*rim)*size;
                V edge = V.Cross(axis,ray)*(width*size);
                int wing = Add(tip-edge,V.Normalize(axis+ray*.43f),petals,Leaf);
                Add(tip+edge,V.Normalize(axis+ray*.51f),Tint(petals,.79f),Leaf);
                Face(wing,wing+1,centre);
            }
        }

        // Only a surveyed food destination owns an absolute landing
        // point. A low shoot buried by a surviving flag can flower at
        // its joint instead. Never detach an insect from its target.
        bool RoutedFlower(int sample)
        {
            if (habitat.Wildlife != null)
                foreach (var home in habitat.Wildlife.Homes)
                    if (home.Food == sample && FieldGuide.Animal(home.Species).Activity == Behaviour.Pollinate)
                        return true;
            return false;
        }

        bool BuriedHead(V bloom)
        {
            Point at = Horizontal(bloom);
            if (!flags.TryGetValue((Bin(at.X),Bin(at.Z)),out var slabs)) return false;
            foreach (var slab in slabs)
            {
                if (slab.Level(at) < bloom.Y || !slab.Crosses(at,at,0)) continue;
                return true;
            }
            return false;
        }

        void Wildflower(in PlantObservation plant, V foot, V up, V forward)
        {
            var site = plant.Site;
            PlantSupport.Bloom(site,out Point feeding,out float level);
            V bloom = At(World(feeding),level);
            if (!PlantSupport.Exposed(island,site)) return;
            var type = FieldGuide.Plant(site.Subtype);
            bool herb = type.Form == GrowthForm.Herb;
            // On a convex bank the fitted bed can cover a low herb
            // right up to the bud. Its basal rosette is still alive.
            // A buried bud cannot put out a flower above the ground.
            bool exposed = bloom.Y >= foot.Y+PlantSupport.BudClearance;
            if (!exposed)
            {
                if (!herb) return;
                var basal = SoilRoot(plant,type);
                if (!basal.HasValue || !roots.Bearing(World(basal.Value.Site.At),out foot,out up,out _)) return;
            }
            int petals = Corolla(site.Subtype), leaf = LeafColour(plant);
            float live = plant.Cover/255f;
            float wet = plant.Moisture/255f;
            float wind = habitat.Land[plant.Sample].Wind/255f;
            V lee = Lee(wind);
            forward = Pocket(foot,up,forward,out float fertility);
            float turn = live*2.46f+wet*1.17f-1.04f;
            // Nearby plants share a rooting pocket. Warm, exposed
            // flowers open their rims further than sheltered buds.
            float light = plant.Light/255f;
            float soilLight = Colony(Horizontal(foot),.47f);
            float opening = Rules.Ease(soilLight+.51f*light+.21f*live-.43f);
            petals = Tint(petals,.70f+.19f*fertility+.14f*opening+.07f*light);
            V root = foot;
            if (exposed)
            {
                root = FlowerRoot(type,foot,bloom,Turn(forward,turn),site.Radius,out bool joint);
                bool raised = false, displaced = false;
                Point at = Horizontal(foot);
                if (!joint && root == foot &&
                    PavingTop(at,at,HerbCollar,foot.Y-.014f,bloom.Y+.019f,out _))
                {
                    // If neither a shoulder nor a weathered joint can
                    // support this stem, seek a real opening in its own
                    // bed. A closed slab cannot carry a buried root.
                    raised = Crevice(plant,type,at,bloom,out root);
                    if (!raised)
                    {
                        var basal = SoilRoot(plant,type);
                        if (!basal.HasValue || !roots.Bearing(World(basal.Value.Site.At),out root,out up,out _)) return;
                        displaced = true;
                    }
                    joint = true;
                }
                if (joint && (displaced || BuriedHead(bloom)) && !RoutedFlower(plant.Sample))
                {
                    bloom = root+Y*Max(site.Height,.11f);
                    joint = false;
                }
                WildHead(root,bloom,Turn(forward,turn+.6f),site.Subtype,site.Radius,petals,leaf,joint,opening,raised);
                // A joint can carry a single stalk but not the width of a
                // rosette. Let the runners open on the nearest soil in this
                // quadrat, leaving the pollinator's measured head in place.
                if (joint && OnStone(Horizontal(root),Horizontal(root),.052f))
                {
                    var basal = SoilRoot(plant,type);
                    if (basal.HasValue && roots.Bearing(World(basal.Value.Site.At),out var soilFoot,out var normal))
                    {
                        root = soilFoot;
                        up = normal;
                    }
                }
            }

            var neighbours = new Neighbours(habitat,plant.Sample,site.Subtype);
            // Flowering stems are outnumbered by the basal leaves.
            // Fertile runners can mature a second head away from the
            // established one. Shade and exposure break up its fringe.
            int stems = herb ? 2+(int)(live*1.11f+fertility*1.03f) : 3+(int)(live*1.88f+fertility*1.41f);
            int sheath = Mix(0x897b41,0x46592a,wet);
            int young = Mix(leaf,sheath,.71f);
            float spread = Rules.Ease((up.Y-.69f)*3.6f)*Rules.Ease(live*4.57f);
            float phase = turn+fertility*Divergence;
            for (int j = 0; j < stems; ++j)
            {
                float age = j/(float)stems;
                bool crown = j == 0;
                bool daughter = j == 1;
                V ray = Turn(forward,phase+j*Divergence);
                int side = (j+(int)(turn*3+8))%4;
                float local = neighbours.Side(side);
                float range = crown ? 0 : daughter ? site.Radius*(.43f+1.21f*soilLight) :
                              .29f+(.47f+.83f*local)*spread*(.52f+.73f*age);
                V sideAxis = V.Cross(Y,Turn(ray,.73f*Sin(phase+age*5)));
                V offset = ray*range;
                if (j >= 2 && j < 6 && local > .005f)
                {
                    V shared = SharedBed(plant.Sample,side,root,out V tangent);
                    offset += forward*((fertility-.5f)*1.24f*spread);
                    offset = V.Lerp(offset,shared-root,local*spread*(.72f+.36f*age));
                    // Grow back along the line from the fertile edge to
                    // this mother. Heads face the open space either
                    // side, so near and far colonies have distinct rims.
                    V back = root-shared;
                    if (back.LengthSquared() > .012f)
                    {
                        sideAxis = Turn(V.Normalize(back),.72f*V.Dot(tangent,ray));
                        ray = V.Cross(Y,sideAxis);
                    }
                }
                float soil = Colony(Horizontal(root+offset),.243f);
                float vigour = .69f*soil+.31f*soilLight+.21f*live+.13f*light;
                bool mature = !crown && !herb && vigour > (daughter ? .57f : .68f+.19f*(1-local));
                float width = crown ? Min(site.Height*1.02f,site.Radius*1.21f) :
                              Min(site.Height*1.16f,site.Radius*(daughter ? .71f+.43f*soil : 1.13f+.53f*local));
                width *= crown ? 1.21f : mature ? .79f : .94f;
                if (j >= 2)
                {
                    // Long basal leaves line the soil between sprigs.
                    // The flowering shoots above them stay narrower.
                    width += Min(.29f,site.Height*.49f)*spread*local*(mature ? .38f : 1);
                }
                float h = site.Height*(mature ? .79f+.69f*soil : crown ? .63f+.39f*soil : .49f+.53f*soil);
                h *= 1-.26f*age+.21f*V.Dot(ray,lee);
                V bend = ray*(crown ? .84f : mature ? .21f : .64f+.57f*age)+lee*.27f;
                float response = Min(.57f,h*.88f);
                for (int n = 0; n < 5; ++n, offset *= .62f, width *= .78f)
                {
                    Point centre = Horizontal(root+offset);
                    Point rim = Horizontal(sideAxis)*(width*(crown ? .62f : daughter ? .73f : .94f));
                    if (!RootLine(type,centre-rim,centre+rim,h,.052f,out V a,out V b,out _)) continue;
                    V rise = (Y+bend)*h;
                    V flare = sideAxis*(width*(crown ? .29f : .13f))+ray*(h*.071f);
                    V c = b+rise+flare;
                    V d = a+rise-flare-Y*(.084f*h);
                    float reach = Max(Horizontal(c).Distance(centre),Horizontal(d).Distance(centre));
                    float sweep = Max(reach,width)+WindReach(response);
                    if (!ClearSpan(centre,sweep,a,b,c,d,response) ||
                        !AmongRoots(centre,sweep,Max(c.Y,d.Y)) || !FreeBed(centre,sweep)) continue;
                    int colour = mature ? Tint(petals,.98f-.26f*age) :
                        Tint(young,1.12f-.21f*age+.14f*fertility);
                    byte layer = mature ? (byte)9 : crown || herb && daughter ? (byte)1 : (byte)5;
                    fieldBlades.Add(new FieldBlade(a,b,c,d,ray*.25f,sheath,colour,response,layer));
                    if (!crown && live*soil > .31f && (mature || local > .58f))
                    {
                        // A flowering daughter keeps a basal rosette.
                        // Both tiers use the same pinned root line.
                        V arch = (Y*.73f-ray*.91f)*h;
                        V right = b+arch+flare;
                        V left = a+arch-flare;
                        float reach2 = Max(Horizontal(right).Distance(centre),Horizontal(left).Distance(centre));
                        float edge = Max(width,reach2)+WindReach(response*.57f);
                        if (ClearSpan(centre,edge,a,b,right,left,response*.57f) &&
                            AmongRoots(centre,edge,Max(right.Y,left.Y)) && FreeBed(centre,edge))
                            fieldBlades.Add(new FieldBlade(a,b,right,left,-ray*.31f,sheath,young,response*.57f,5));
                    }
                    break;
                }
            }
        }
    }
}

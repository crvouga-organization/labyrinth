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

        // The establishment survey is sampled every four metres. Extend
        // a patch only where live neighbours and soil can carry it. Read
        // both sides of the owner boundary in the geographic frame.
        readonly struct Neighbours
        {
            readonly float west, east, north, south;

            public Neighbours(IslandAtlas atlas, int cell, byte id, bool wet = false)
            {
                float Established(int at)
                {
                    if ((uint)at >= SurveyGrid.Count) return 0;
                    var local = atlas.Regrowth[at];
                    if (local.Herb == 0) return 0;
                    var form = FieldGuide.Plant(local.Herb).Form;
                    float related;
                    if (id == 0) related = form is GrowthForm.Grass or GrowthForm.TallGrass ? 1 : 0;
                    else related = local.Herb == id ? 1 : form is GrowthForm.Flower or GrowthForm.Herb ? .53f : 0;
                    var land = atlas.Land[at];
                    if (related == 0 || !wet && land.Depth > .02f) return 0;
                    float live = PlantSupport.Remaining(local.Cover,atlas.Town[at])/255f;
                    return related*Rules.Ease(live*5.2f)*Rules.Ease((.58f-land.Grade*.001f)*2.46f);
                }
                int col = cell%SurveyGrid.Side;
                west = col > 0 ? Established(cell-1) : 0;
                east = col+1 < SurveyGrid.Side ? Established(cell+1) : 0;
                north = Established(cell+SurveyGrid.Side);
                south = Established(cell-SurveyGrid.Side);
            }

            public float Side(int i) => i switch { 0 => north, 1 => south, 2 => east, _ => west };

            public float Along(Point heading, Point cardinal)
            {
                float x = heading.Dot(cardinal.Right);
                float z = heading.Dot(cardinal);
                return x*x*(x > 0 ? east : west)+z*z*(z > 0 ? north : south);
            }
        }

        // Follow the same metre-scale fertility pockets that tint the
        // ground. The downhill component matters most at a change of
        // grade. The inherited heading breaks ties on uniform slopes.
        V Pocket(V foot, V up, V inherited, out float fertility)
        {
            Point at = Horizontal(foot);
            float Bed(float x, float z) => Colony(at+new Point(x,z),.243f);
            float u = Bed(.82f,0)-Bed(-.82f,0);
            float v = Bed(0,.82f)-Bed(0,-.82f);
            V growth = new V(u,0,v)+new V(up.X,0,up.Z)*.61f+inherited*.104f;
            fertility = .43f*Bed(0,0)+.57f*Colony(at,.044f);
            return growth.LengthSquared() > .00001f ? V.Normalize(growth) : inherited;
        }

        // Two fertile neighbours can share a runner. Work out its
        // bearing from the earth on their common edge. Both owners see
        // the same pocket, even across a tile boundary. Opposite shoots
        // open away from the joint so their leaves occupy different planes.
        V SharedBed(int cell, int side, V foot, out V axis)
        {
            Point north = island.Frame.North;
            Point seam = side < 2 ? north : north.Right;
            float sign = side%2 == 0 ? 1 : -1;
            Point at = World(SurveyGrid.At(cell))+seam*(sign*(SurveyGrid.Step*.5f));
            float pull = Colony(at,.243f)-.5f;
            float cross = Colony(at,.481f)-.5f;
            float along = Colony(at,.85f)-.5f;
            axis = Turn(At(seam*sign,0),pull*2.31f+sign*(.94f+along*.56f));
            return At(at+seam*(cross*1.64f)+seam.Right*(pull*2.13f+along*1.74f),foot.Y);
        }

        void Sward(in PlantObservation plant, V foot, V up, V forward, float depth)
        {
            var s = plant.Site;
            var type = FieldGuide.Plant(s.Subtype);
            bool aquatic = type.Form == GrowthForm.Aquatic;
            bool tall = type.Form == GrowthForm.TallGrass;
            float cover = plant.Cover/255f;
            var land = habitat.Land[plant.Sample];
            float wind = land.Wind/255f;
            V lee = Lee(wind);
            int tip = LeafColour(plant);
            float wet = plant.Moisture/255f;
            forward = Pocket(foot,up,forward,out float fertility);
            int low = Mix(0x77683d,0x44572d,wet);
            int live = Mix(0x9f8f51,0x527038,wet);
            tip = Mix(tip,live,.11f+.22f*fertility);
            var verge = aquatic ? default : new Neighbours(habitat,plant.Sample,0);
            float soil = Rules.Ease(land.SoilCm*.05f);
            float join = Rules.Ease((up.Y-.74f)*4.52f)*Rules.Ease(cover*5.2f)*soil;
            float turn = -.51f+cover*1.36f+.74f*wet;
            float heading = V.Dot(lee,forward);
            float h = aquatic ? Min(s.Height,depth*.94f) : s.Height*(1-.12f*wind);
            int start = fieldBlades.Count;
            int count = (aquatic ? 2 : 3)+(int)(cover*2.04f);
            if (!aquatic)
            {
                count += (int)(join*(.74f+.52f*fertility+.42f*cover));
                h += (type.Height-h)*(.26f+.45f*fertility)*join;
                tip = Mix(tip,live,.23f+.37f*(1-fertility));
            }
            // Each side can establish only in proportion to live
            // cover there. A thin or exposed sward keeps its own tussocks.
            V north = At(island.Frame.North,0);
            int initial = (V.Dot(north,forward) > 0 ? 0 : 1)+(V.Dot(V.Cross(Y,north),forward) > 0 ? 2 : 0);
            int anchor = -1;
            float vigour = 0;
            V crown = foot, growth = forward;
            for (int i = 0; i < count; ++i)
            {
                float age = i/(float)count;
                int side = (initial+i)%4;
                float breadth = i < 4 ? join*verge.Side(side) : 0;
                float run = 0;
                V ray = Turn(forward,turn+Divergence*i+.41f*Sin(age*Tau+heading));
                V tangent = Turn(ray,.57f+1.13f*Sin(7.38f*age+cover+heading));
                float shift = aquatic ? s.Radius*.23f : .061f+.24f*cover;
                V node = foot+ray*shift+forward*((fertility-.5f)*join*.63f);
                if (breadth > .005f)
                {
                    V end = SharedBed(plant.Sample,side,foot,out V outwards);
                    // At a shared crown, young tillers on one side
                    // lean away from the older blades on the other.
                    // The secondary line takes root in the lee.
                    V inward = foot-end;
                    float size = inward.Length();
                    run = Min(1.84f,size*.68f)*breadth;
                    if (size > .002f) inward /= size;
                    V lateral = V.Cross(Y,inward);
                    float angle = V.Dot(outwards,lateral);
                    V axis = side < 2 ? north : V.Cross(Y,north);
                    V seam = Turn(axis,.14f+2.42f*(Colony(Horizontal(end),.39f)-.5f));
                    if (side%2 != 0) seam = -seam;
                    tangent = Turn(seam,angle*.53f+.27f*(1-breadth)*turn);
                    node = V.Lerp(node,end,breadth*(.99f+.076f*fertility))+lateral*(.11f*breadth);
                }
                float ageWind = V.Dot(tangent,lee);
                float soilLight = Colony(Horizontal(node),.48f);
                float freedom = .29f+.41f*cover+.3f*soilLight;
                bool fertile = tall && (i == 0 || freedom > .67f && i < 3);
                float height = h*(1.09f-.29f*age+.29f*soilLight+.14f*ageWind);
                // The youngest shoots are upright. Older leaves lean
                // and meet the ground well away from the flowering stem.
                float span = aquatic ? s.Radius : fertile ? .42f+.31f*freedom :
                             .27f+.39f*freedom+.18f*breadth;
                span *= aquatic ? 1 : .83f+.11f*ageWind+.29f*fertility;
                // A young tiller stands at each end of a rooted line.
                // Its extent follows the distance to the next occupied
                // pocket, with weaker stands breaking before the join.
                if (!aquatic)
                {
                    float tuft = .14f+.16f*cover+.081f*soilLight;
                    span += run*(tall ? .11f : tuft)+join*(.066f+.061f*cover);
                    if (!tall) height *= 1+.32f*breadth+.25f*cover;
                }
                if (!aquatic) span *= 1+.21f*freedom;
                V offset = node-foot-tangent*(span*(.38f+.063f*breadth));
                float incline = fertile ? .11f : .24f+.25f*age;
                if (tall && !fertile) height *= .52f+.26f*freedom;
                V curl = V.Cross(Y,tangent);
                V bend = tangent*(.12f+.21f*breadth)+curl*incline+lee*.31f;
                if (!tall && !aquatic)
                {
                    // As a blade lengthens it bends over its own
                    // shaded side. Lie across the bank in the lee of
                    // the next tussock, keeping the tips off the soil.
                    V bank = new V(up.X,0,up.Z);
                    float arch = .66f+.46f*freedom+.77f*breadth+.39f*age;
                    bend = curl*(arch+.57f*V.Dot(bank,curl))+tangent*.29f+lee*.47f;
                }
                int colour = Tint(tip,.87f-.18f*age+.041f*breadth+.34f*soilLight);
                RunnerBlades(type,foot,offset,tangent,bend,span,height,low,colour,
                             fertile && h > .97f && join*freedom > .64f && i == 0);
                // Where the runner has taken root in deep soil, a
                // second flush sprouts from its heel opposite the old
                // blades. Let the two generations meet below the tips.
                if (!aquatic && breadth > .66f && freedom > .58f && age < .22f)
                {
                    V along = Turn(tangent,.96f+.69f*soilLight);
                    V offset2 = offset+tangent*(span*(.27f+.26f*age))-along*(span*.33f);
                    V leaf = V.Cross(Y,along)*(.71f+.79f*fertility)+lee*.41f;
                    float size = Min(.79f,height*(.86f+.26f*freedom));
                    RunnerBlades(type,foot,offset2,along,leaf,span*.69f,size,low,
                                 Tint(Mix(tip,live,.71f),1.11f-.24f*age));
                }
                // Save the most favourable node for the grass arch.
                // Its partner faces across the line of new tillers.
                float strength = breadth*(.4f+.6f*soilLight);
                if (strength > vigour)
                {
                    vigour = strength;
                    anchor = i;
                    crown = node;
                    growth = tangent;
                }
            }

            if (!aquatic && cover > .16f && join*(.94f+.65f*fertility) > .68f)
            {
                // The sheltered side of a runner produces a second
                // flush. The youngest tips turn against the older ones
                // and close the gap between the crown and the joint.
                V tangent = anchor < 0 ? Turn(forward,heading+turn) : Turn(growth,1.03f+.44f*vigour);
                V side = V.Cross(Y,tangent);
                float span = .79f+.49f*cover+.37f*vigour;
                V bend = side*(1.26f+.91f*vigour)+lee*.38f;
                float height = Min(h*(1.22f+.56f*vigour),.53f);
                V offset = (crown-foot)*.47f-tangent*(span*.51f);
                RunnerBlades(type,foot,offset,tangent,bend,span,height,low,
                             Tint(Mix(tip,low,.26f),.9f+.22f*fertility));
                if (vigour*(.86f+.72f*cover) > .77f && !tall)
                {
                    V fork = Turn(tangent,.66f+fertility*.67f);
                    V runner = offset+tangent*(span*.51f)-fork*(span*.48f);
                    RunnerBlades(type,foot,runner,fork,-side*1.27f+lee*.39f,span*.74f,height*.89f,
                                 low,Tint(tip,.94f+.15f*wet));
                }
            }

            // A shoot from a worn joint may have room for its own narrow
            // crown but not for any detached runners.
            if (start != fieldBlades.Count) return;
            for (int j = 0; j < 28; ++j)
            {
                V ray = Turn(forward,j*Divergence);
                V offset = ray*(.081f*j);
                if (SurveyGrid.Index(island.Frame.ToGeographic(Horizontal(foot+offset))) != plant.Sample) continue;
                float span = Min(.28f,h);
                RunnerBlades(type,foot,offset-ray*(span*.5f),ray,lee*.21f,span,Min(h,.34f),low,tip);
                if (start != fieldBlades.Count) return;
            }
        }

        void RunnerBlades(in PlantSpecies type, V foot, V offset, V ray, V bend, float span, float height,
                          int low, int high, bool plume = false)
        {
            if (height < .005f) return;
            bool aquatic = type.Form == GrowthForm.Aquatic;
            bool tall = type.Form == GrowthForm.TallGrass || aquatic;
            for (int attempt = 0; attempt < 6; ++attempt, span *= .68f, offset *= .61f)
            {
                Point start = Horizontal(foot+offset);
                Point edge = Horizontal(foot+offset+ray*span);
                Point centre = (start+edge)*.5f;
                float h = Min(height,span*(tall ? 2.12f : 1.73f));
                if (!RootLine(type,start,edge,h,.073f,out V a,out V b,out float depth)) continue;
                if (aquatic) h = Min(h,depth*.93f);
                if (spans.Count > 0)
                {
                    float room = Soffit(centre,span*.5f,Min(a.Y,b.Y)-.112f)-Max(a.Y,b.Y);
                    h = Min(h,room*.87f);
                    if (h < .029f) continue;
                }
                // Let each fan lean as one. A long blade has to
                // cross the diagonal between both halves without a
                // sharp kink. Its tip can spread a little, but the two
                // edges must keep nearly the same slope and bearing.
                V curl = V.Cross(Y,ray);
                V rise = (Y+bend+curl*.12f)*(h*(tall ? .89f : .93f));
                V rake = ray*(span*.056f)+curl*(h*.063f);
                V inner = a+rise-rake;
                V outer = b+rise+rake;
                if (!tall)
                {
                    if (!roots.Bearing(Horizontal(outer),out V outBed,out _,out float outside) ||
                        !roots.Bearing(Horizontal(inner),out V inBed,out _,out float inside) ||
                        !type.Depth.Allows(outside) || !type.Depth.Allows(inside)) continue;
                    // Keep both tips above the rising bank. The shared
                    // lift follows the grade without hinging the blades.
                    float lift = Max(outBed.Y-outer.Y,inBed.Y-inner.Y)+.89f*h;
                    outer.Y += lift;
                    inner.Y += lift;
                }
                float response = Min(1,h*(aquatic ? .36f : .76f));
                float radius = Max(span*.5f,Max(Horizontal(outer).Distance(centre),Horizontal(inner).Distance(centre)));
                radius += WindReach(response);
                if (!ClearSpan(centre,radius,a,b,outer,inner,response) ||
                    !AmongRoots(centre,radius,Max(inner.Y,outer.Y)) || !FreeBed(centre,radius)) continue;
                int shade = Tint(low,.73f+.18f*Rules.Ease(.51f+.36f*V.Dot(bend,curl)));
                fieldBlades.Add(new FieldBlade(a,b,outer,inner,bend*.18f,shade,high,response,5));
                // A mature plume rises through its own leaves. Use the
                // existing feathered-head layer in the distant foliage.
                if (plume && h > .89f)
                {
                    V axis = (outer+inner)*.5f;
                    V tip = axis+Y*(h*.27f);
                    V side = curl*(span*.68f)+ray*(span*.27f);
                    V heel = V.Lerp(a,b,.42f);
                    V spur = curl*(span*.31f);
                    if (RootLine(type,Horizontal(heel-spur),Horizontal(heel+spur),h,.061f,
                                 out var left,out var right,out _))
                    {
                        float sweep = Max(Horizontal(tip+side).Distance(centre),Horizontal(tip-side).Distance(centre));
                        sweep = Max(span,sweep)+WindReach(response);
                        if (ClearSpan(centre,sweep,left,right,tip+side,tip-side,response) &&
                            AmongRoots(centre,sweep,tip.Y) && FreeBed(centre,sweep))
                            leaders.Add(new FieldBlade(left,right,tip+side,tip-side,ray*.24f,low,
                                        Tint(Mix(high,0xa48e51,.41f),.98f),response,13));
                    }
                }
                return;
            }
        }

        void Fronds(in PlantObservation plant, V foot, V up, V forward)
        {
            var site = plant.Site;
            int leaf = LeafColour(plant);
            int buds = 3+plant.Cover/96;
            bool ground = plant.Support != Rooting.Tree && plant.Support != Rooting.Masonry && !HasFace(plant);
            if (plant.Support == Rooting.Masonry)
            {
                // The root ring lies flush with its host. Fronds turn
                // upward after clearing the bevel of the stone.
                V crown = foot+up*.024f;
                Stalk(foot+up*.001f,crown,.009f,Tint(leaf,.77f),Leaf);
                foot = crown;
            }
            float fertility = .5f;
            if (ground)
            {
                forward = Pocket(foot,up,forward,out fertility);
                if (site.Height > .89f)
                    Stalk(foot-Y*.049f,foot+Y*.119f,.048f,Tint(Mix(leaf,0x493021,.57f),.65f),Leaf);
            }
            for (int j = 0; j < buds; j++)
            {
                V ray = Turn(forward,j*Divergence);
                float age = j/(float)buds;
                V direction = V.Normalize(Y*.74f+up*.62f+ray*(.27f+age));
                V end = foot+direction*site.Height*(1-age*.21f)+ray*site.Radius*(age*.36f);
                V side = AlongBed(direction,ray)*site.Radius*(.27f+.12f*age);
                if (!ground)
                {
                    smallLeaves.Add(new Spray(foot,end,side,Tint(leaf,.64f),Tint(leaf,1.22f-.31f*age),.43f,13));
                    continue;
                }
                // The youngest frond rises from the centre. Older leaves
                // lean over the bank. Fold the rachis upright before
                // shortening it where a neighbouring stem takes the light.
                V spine = end-foot;
                spine.Y *= 1-.17f*age;
                spine += ray*(site.Radius*(age*.067f+.19f*fertility));
                side *= 1.23f;
                side += Y*(site.Radius*.038f*Sin(age*Tau+fertility));
                float sway = Min(.45f,site.Height*.41f);
                V basePoint = foot-Y*Min(.037f,.14f*spine.Y);
                for (int k = 0; k < 6; ++k)
                {
                    Point axis = Horizontal(spine);
                    Point centre = Horizontal(foot)+axis*.5f;
                    float radius = axis.Length*.5f+Horizontal(side).Length+WindReach(sway);
                    float high = foot.Y+spine.Y+Abs(side.Y);
                    if (high+WindReach(sway) < Soffit(centre,radius,foot.Y-.12f) &&
                        AmongRoots(centre,radius,high) &&
                        ClearSpray(basePoint,side*Spray.Breadth(13),foot+spine,side,sway)) break;
                    spine.X *= .66f;
                    spine.Z *= .66f;
                    spine.Y *= k < 2 ? .86f : .74f;
                    side *= .79f;
                    sway *= .72f;
                    basePoint = foot-Y*Min(.037f,.14f*spine.Y);
                }
                // The rachises meet in the centre of the
                // cutout at the base. Keep the basal width through
                // this joint so the thin stems survive projection.
                int tip = Tint(Mix(leaf,0x8e9b45,.17f*fertility),1.23f-.31f*age);
                smallLeaves.Add(new Spray(basePoint,foot+spine,side,Tint(leaf,.68f),tip,sway,13));
            }
        }

        static int Corolla(byte id) => id switch
        {
            26 => 0xf3b735, 27 => 0x9599da, 28 => 0xe5a6bf, 29 => 0xff9c32, 30 => 0xece9dc,
            31 => 0xf9e8cc, 32 => 0xed712f, 33 => 0xbe6ca5, 62 => 0xf9ebcd, 63 => 0xf597aa,
            64 => 0xecbe37, 68 => 0xb095c8, 69 => 0xfcda57, _ => 0xeadac4
        };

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
                float lift = count > 6 && j%2 == 0 ? .94f : .24f;
                V cup = tip+(ray+Y*lift)*r;
                int wing = Add(cup-edge,Y,petals,Leaf);
                Add(cup+edge,Y,Tint(petals,.79f),Leaf);
                Face(wing,wing+1,eye);
            }
        }

        // Two overlapping whorls enclose a warm, raised centre. Each
        // pointed lobe folds in from a broad shoulder. The outer tier
        // is visible from the bank as well as from directly overhead.
        void WaterFlower(V foot, V bloom, V forward, float r, int colour, int leaf)
        {
            // Hold the water stage fixed. A flooded lining still
            // carries fine silt. The petiole starts on that bed.
            Point at = Horizontal(foot);
            V petiole = foot-Y*.014f;
            float width = r*.13f;
            bool lined = PavingTop(at,at,Max(.021f,width),petiole.Y,bloom.Y,out float bed);
            if (lined) petiole.Y = bed+.0005f;
            Pedicel(petiole,bloom,width,leaf,lined);
            int centre = Add(bloom+Y*(r*.53f),Y,0xffc750,Leaf);
            int petals = 10, previous = 0, first = 0;
            for (int j = 0; j < petals; ++j)
            {
                bool young = j%2 == 0;
                V ray = Turn(forward,j*Tau/petals);
                V cross = V.Cross(Y,ray);
                V reach = ray*(young ? .63f : 1.08f)+Y*(young ? 1.12f : .54f);
                V rim = bloom+(reach*.62f-Y*.09f)*r;
                V mid = bloom+reach*(.48f*r);
                V edge = cross*(r*(young ? .231f : .34f));
                V tip = bloom+reach*r;
                V normal = V.Normalize(Y-ray*(young ? 1.32f : .47f));
                int basePoint = Add(bloom,normal,Mix(0xe97e1b,colour,.47f),Leaf);
                Add(rim-edge,normal,Tint(colour,young ? 1.06f : .83f),Leaf);
                Add(mid,normal,colour,Leaf);
                Add(rim+edge,normal,Tint(colour,young ? .97f : .74f),Leaf);
                Add(tip,normal,Tint(colour,1.24f),Leaf);
                Face(basePoint,basePoint+1,basePoint+2);
                Face(basePoint,basePoint+2,basePoint+3);
                Face(basePoint+1,basePoint+4,basePoint+2);
                Face(basePoint+2,basePoint+4,basePoint+3);
                if (!young) Tri(bloom,rim+edge,tip,ray,colour,Leaf,Tint(colour,.85f));
                int ring = Add(bloom+ray*(r*.36f)+Y*(r*.31f),Y,0xbc6818,Leaf);
                if (j != 0) Face(centre,previous,ring);
                else first = ring;
                previous = ring;
            }
            Face(centre,previous,first);
        }

        // Rhizomes below the resting stage, pads on it and bloom above.
        // The notch leaves room for the petiole. Sample the rim too so
        // that no part of a broad disk rests up on a steep dry bank.
        void Lily(in PlantObservation plant, V foot, float depth, V forward)
        {
            var s = plant.Site;
            forward = Pocket(foot,Y,forward,out float fertility);
            float stage = foot.Y+depth+.018f;
            int leaf = LeafColour(plant);
            int pads = 2+(int)(plant.Cover/148f+fertility*1.18f);
            for (int j = 0; j < pads; j++)
            {
                V ray = Turn(forward,j*Divergence+depth*.97f);
                V reach = ray*(s.Radius*(.49f+.27f*j+.39f*fertility));
                V centre = foot+Y*(stage-foot.Y)+reach;
                float r = s.Radius*(.39f-.039f*j+.063f*fertility);
                // A short petiole can carry a smaller young pad at a
                // steep rim where the mature disk would cross dry land.
                if (!Floats(centre,ray,r))
                {
                    centre -= reach*.43f;
                    r *= .6f;
                    if (!Floats(centre,ray,r)) continue;
                }
                int cuts = j < 2 ? 15 : 11;
                int color = Mix(leaf,j == 0 ? 0x516629 : 0x364825,.45f+.095f*j);
                color = Tint(color,.85f+.18f*fertility+.11f*V.Dot(ray,forward));
                int core = Add(centre-ray*r*.19f+Y*.006f,Y,Tint(color,.78f),Leaf);
                float gap = .16f+.043f*j;
                for (int i = 0; i <= cuts; i++)
                {
                    float angle = (Tau-2*gap)*i/cuts;
                    V radial = Turn(ray,PI+gap+angle);
                    float spread = .92f+.1f*Sin(angle*.5f)-.072f*Cos(angle*2);
                    V rim = centre+radial*(r*spread)+Y*(.005f*Cos(angle*4)+.007f*Sin(angle));
                    int tint = Tint(color,.87f+.13f*Sin(angle)+.115f*Cos(angle*6));
                    int edge = Add(rim,V.Normalize(Y+radial*.16f),tint,Leaf);
                    if (i > 0) Face(edge-1,edge,core);
                }
            }
            V top = foot+Y*(stage-foot.Y+s.Height)+forward*(s.Radius*.34f);
            WaterFlower(foot,top,forward,s.Height*.56f,Corolla(s.Subtype),leaf);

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
                if (Soffit(Horizontal(stem),.14f,stem.Y-.13f) <= stem.Y+.14f) continue;
                // A fallen blade can settle on a slab. Support both
                // folds above the highest part of the dressed stone
                // relative to the slope of this leaf.
                Point tilt = Horizontal(normal)*(-1/Max(.001f,normal.Y));
                if (PavingSeat(Horizontal(basePoint),Horizontal(tip),.048f,tilt,
                               basePoint.Y-.12f,basePoint.Y+.12f,out float bed))
                {
                    V lift = Y*Max(0,bed+.002f-basePoint.Y);
                    basePoint += lift;
                    ridge += lift;
                    tip += lift;
                }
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

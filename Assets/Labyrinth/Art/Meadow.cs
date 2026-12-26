using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // A 3.5 metre site may hold several tussocks. Preserve the tiny set
        // of actual bearings, then release the survey grid before masonry.
        // The gate fittings and their rubble get first claim on the space.
        const int FieldWidth = 16;
        const float SiteWidth = 3.5f;
        readonly List<(V Foot,V Up,ulong Id,float Vigour,float Height,byte Mask)> herbs =
            new List<(V,V,ulong,float,float,byte)>();
        readonly List<int> fields = new List<int>();
        readonly List<(V Foot,V Up,ulong Id,float Size,float Damp)> scree =
            new List<(V,V,ulong,float,float)>();

        void SurveyVerge(GroundGrid grid)
        {
            Understorey(grid);
            // Densest on the inhabited terraces, the margins of the old
            // road and the bank at the ruins. Moisture and competing tree
            // cover govern what grows beside them. No observer is involved.
            const float width = SiteWidth*FieldWidth;
            Point port = island.Port.Center;
            Point entrance = island.Works.Entrance.Center;
            float west = port.X, east = west, south = port.Z, north = south;
            void Include(Point p)
            {
                west = Min(west,p.X); east = Max(east,p.X);
                south = Min(south,p.Z); north = Max(north,p.Z);
            }
            foreach (Point p in island.Road) Include(p);
            Include(entrance);
            foreach (Block wall in finishedWalls) Include(wall.Center);
            float rain = island.Climate.RainMm;
            float season = rain/(rain+93);
            for (int tz = (int)Floor((south-160)/width); tz <= (int)Floor((north+160)/width); tz++)
            for (int tx = (int)Floor((west-160)/width); tx <= (int)Floor((east+160)/width); tx++)
            {
                var center = new Point((tx+.5f)*width,(tz+.5f)*width);
                if (center.Distance(port) > 192 && center.Distance(entrance) > 192 &&
                    LaneDistance(center,136) >= 136) continue;
                int start = herbs.Count;
                for (int j = tz*FieldWidth; j < (tz+1)*FieldWidth; j++)
                for (int i = tx*FieldWidth; i < (tx+1)*FieldWidth; i++)
                {
                    ulong key = Rules.Stream(island.Seed ^ 0x4d4541444f57UL,unchecked((ulong)(uint)i << 32 | (uint)j));
                    var p = new Point(i+Rules.Unit(key,2),j+Rules.Unit(key,3))*SiteWidth;
                    Surface soil = island.Sample(p);
                    if (soil.Depth > .02f || soil.Y < Harbor.Sea+.19f) continue;
                    float edge = Colony(p,.243f);
                    float district = Colony(p,.044f);
                    float patch = .43f*edge+.57f*district;
                    float vigour = Vigour(soil,patch);
                    float track = LaneDistance(p,28);
                    float verge = Rules.Ease((12-track)*.14f);
                    float town = p.Distance(port);
                    float tended = Max(Rules.Ease((70-town)*.035f),
                                       Rules.Ease((25-track)*.056f));
                    float ruin = Max(Rules.Ease((55-p.Distance(entrance))*.037f),
                                     Rules.Ease((9-WallDistance(p))*.14f));
                    float focus = Max(ruin,tended);
                    float density = .013f+.038f*soil.Cover+.83f*focus+.66f*verge;
                    // More widely spaced stools on the open sward than
                    // in the thickets. Each stool supports crossing sprays.
                    float nursery = Max(soil.Cover*soil.Moisture,verge*.35f);
                    float pasture = Rules.Ease((48-town)*.041f);
                    float fringe = Max(verge,pasture);
                    float count = density*(1.44f+vigour*4.8f)*(.18f+2.08f*edge*edge)*(1+.45f*nursery);
                    count += fringe*(2.28f+1.6f*edge+vigour)+pasture*(4+3.33f*edge);
                    int shoots = (int)(count+Rules.Unit(key,4));

                    // Thin, strongly weathered soil on inclined rock breaks
                    // along the local contour. Catch the detached slabs on
                    // the supporting triangle before testing their reach.
                    if (soil.Wear < .2f && grid.Bearing(p,out V foot,out V up) && up.Y > .41f &&
                        Abs(soil.Y-foot.Y) < .47f)
                    {
                        float size = 0;
                        float bank = Rules.Ease((.946f-up.Y)*6.4f);
                        float hard = HardBed(p,foot.Y,district);
                        if (up.Y < .916f && CutBank(grid,p,up,key,soil,Stratum(p,soil,up),hard,district))
                            continue;
                        if (up.Y < .967f && up.Y > .67f && WallDistance(p) < 8)
                            Ravel(grid,p,up,key,soil,district,hard);
                        float ledge = bank*Rules.Ease((hard-.52f)*2.36f)*(.14f+district);
                        if (Rules.Unit(key,6) < ledge)
                            size = 1.37f+(1.24f+1.1f*bank)*Rules.Unit(key,9);
                        else if (Rules.Unit(key,7) < density*.43f+.064f*(1-soil.Fertility) &&
                                 Rules.Unit(key,8) < .054f+.81f*Exposure(soil,up,edge))
                            size = .19f+.71f*Rules.Unit(key,9);
                        if (size > 0 && track > size+1.65f && ClearVerge(p,size,soil.Wear))
                            scree.Add((foot,up,key,size,soil.Moisture));
                    }
                    float span = .89f+1.62f*Rules.Unit(key,21);
                    for (int k = 0; k < shoots; k++)
                    {
                        ulong id = Rules.Stream(key,(ulong)k+10);
                        Point at = p+Point.Forward(Tau*Rules.Unit(id,1))*(span*Sqrt(Rules.Unit(id,2)));
                        Surface root = island.Sample(at);
                        if (root.Depth > .01f || root.Wear > .32f || root.Y < Harbor.Sea+.53f ||
                            !grid.Bearing(at,out V bed,out V slope) ||
                            slope.Y < .69f || bed.Y < Max(root.Water,Harbor.Sea) ||
                            Abs(bed.Y-root.Y) > .32f) continue;
                        float shade = root.Cover*root.Moisture*season;
                        float green = Rules.Clamp(vigour+.33f*(season-.5f)+.14f*(Rules.Unit(id,5)-.5f),0,1);
                        float lush = Rules.Unit(id,6);
                        byte mask = 5;
                        if (lush < 1.09f*shade) mask = 13;
                        else if (lush < 1.09f*shade+.21f*green*edge && root.Fertility > .26f) mask = 9;
                        else if (Rules.Unit(id,7) < .48f*root.Cover && green > .37f) mask = 1;
                        float pressure = Rules.Ease((root.Wear-.026f)*3.14f);
                        bool grazed = pressure > .17f ||
                                      mask == 5 && Rules.Unit(id,57) < .24f*(fringe+pasture);
                        if (grazed) mask = 5;
                        float scale = (.54f+.46f*green)*(.53f+.73f*Rules.Unit(id,8));
                        float height = scale*(mask == 5 ? .8f : mask == 9 ? .75f : mask == 13 ? .83f : .97f);
                        // A downhill spray can stand well above the ground
                        // beneath its tips even when its root is seated.
                        height *= 1-.46f*Rules.Ease((.97f-slope.Y)*3.1f);
                        // Short grazed grass can claim the narrow strip at
                        // the track's edge without crossing onto the road.
                        float clearance = LaneDistance(at,4)-1.53f;
                        if (clearance <= .18f) continue;
                        if (grazed) height *= .45f+.31f*Rules.Unit(id,58);
                        if (mask == 5) height = Min(height*(1-.41f*pressure),clearance/1.81f);
                        float sweep = HerbRadius(mask,height);
                        if (clearance <= sweep) continue;
                        if (!ClearVerge(at,sweep,root.Wear))
                        {
                            if (mask != 5 || root.Wear <= 0 || height < .21f) continue;
                            height *= .47f;
                            if (!ClearVerge(at,HerbRadius(mask,height),root.Wear)) continue;
                        }
                        herbs.Add((bed,slope,id,green,height,mask));
                    }
                }
                foreach (var plot in island.Plots)
                    if ((int)Floor(plot.Walls.Center.X/width) == tx && (int)Floor(plot.Walls.Center.Z/width) == tz)
                        Eaves(grid,plot,season);
                if (herbs.Count > start) fields.Add(herbs.Count);
            }

            // Weathered aggregate remains at the packed edges of the route.
            // Grade every chip on the exact surface used for its parent track.
            var road = island.Road;
            for (int i = 1; i < road.Count; i++)
            {
                Point a = road[i-1], route = road[i]-a;
                int count = (int)Ceiling(route.Length);
                ulong segment = BlockKey(a);
                for (int j = 0; j < count; j++)
                {
                    ulong key = Rules.Stream(segment,(ulong)j);
                    var center = a+route*((j+Rules.Unit(key,0))/count);
                    if (center.Distance(port) < 65 || Rules.Unit(key,1) > .65f) continue;
                    var edge = center+route.Unit.Right*((Rules.Unit(key,2) < .5f ? -1 : 1)*(.62f+1.29f*Rules.Unit(key,3)));
                    int gravel = 1+(int)(Rules.Stream(key,4)%4);
                    for (int k = 0; k < gravel; k++)
                    {
                        ulong id = Rules.Stream(key,(ulong)k+5);
                        var p = edge+Point.Forward(Tau*Rules.Unit(id,1))*(.16f*k);
                        float size = (.038f+.099f*Rules.Unit(id,2))*(1-.18f*k);
                        if (!grid.Bearing(p,out V foot,out V up) ||
                            up.Y < .88f || !ClearVerge(p,size,0)) continue;
                        Surface soil = island.Sample(p);
                        if (soil.Depth > 0 || Abs(foot.Y-soil.Y) > .042f) continue;
                        scree.Add((foot,up,id,size,soil.Moisture));
                    }
                }
            }
        }

        // Water runs off the eaves onto the bank beyond the bare stone
        // apron. The short verge survives only away from the doorstep
        // and traffic. Give the actual sweep of the plant priority.
        void Eaves(GroundGrid grid, Plot plot, float season)
        {
            Block wall = plot.Walls;
            ulong key = BlockKey(wall.Center);
            for (int side = 0; side < 4; side++)
            {
                Point face = side < 2 ? new Point(1-2*side,0) : new Point(0,5-2*side);
                float depth = Abs(wall.Half.Dot(face));
                float half = Abs(wall.Half.Dot(face.Right));
                int sites = (int)Ceiling(half*3.55f);
                for (int j = 0; j < sites; j++)
                {
                    ulong id = Rules.Stream(key,0x5241494eUL+(ulong)(4*j+side));
                    float x = ((j+Rules.Unit(id,0))*2/sites-1)*half;
                    var at = wall.Center+face.Right*x+face*(depth+.74f+.56f*Rules.Unit(id,1));
                    Surface bed = island.Sample(at);
                    if (bed.Wear > .17f || bed.Depth > 0 || bed.Y < Harbor.Sea+.5f) continue;
                    float green = Vigour(bed,Colony(at,.49f));
                    float growth = .18f*green+.43f*bed.Moisture+.53f*season;
                    if (Rules.Unit(id,2) >= growth || !grid.Bearing(at,out V foot,out V up) ||
                        up.Y < .78f || Abs(foot.Y-bed.Y) > .24f) continue;
                    float height = (.12f+.34f*Rules.Unit(id,3))*(.7f+.52f*growth);
                    byte mask = growth > .51f && Rules.Unit(id,4) < .17f ? (byte)9 :
                                Rules.Unit(id,5) < season*growth ? (byte)13 : (byte)5;
                    float sweep = HerbRadius(mask,height);
                    if (wall.Contains(at,.36f+sweep) || LaneDistance(at,3) <= sweep+1.53f ||
                        !ClearVerge(at,sweep,bed.Wear)) continue;
                    herbs.Add((foot,up,id,green,height,mask));
                }
            }
        }

        // Thin splinters first come free on the weathered slopes beside
        // the ruins. Settle the coarser chips just below the seam and spread
        // the fines downslope. Each fragment finds its own bearing.
        void Ravel(GroundGrid grid, Point p, V up, ulong key, Surface soil, float patch, float hard)
        {
            Bedrock rock = Stratum(p,soil,up);
            float pressure = Detachment(up,rock,hard);
            float deposition = Rules.Ease((3.1f-WallDistance(p))*.43f);
            float cutting = Rules.Ease((13-WorkDistance(p))*.117f);
            float count = pressure*(.11f+deposition*.61f+1.94f*cutting)*(2+11*patch);
            Point down = new Point(up.X,up.Z).Unit;
            int flakes = (int)(count+Rules.Unit(key,67));
            for (int i = 0; i < flakes; i++)
            {
                ulong id = Rules.Stream(key,(ulong)i+198);
                float spread = .76f+1.21f*Rules.Unit(id,1);
                float offset = (2*Rules.Unit(id,2)-1)*spread;
                var at = p+down*(.15f+spread*Rules.Unit(id,3))+down.Right*offset;
                float size = i == 0 && pressure > .33f ? .16f+.27f*Rules.Unit(id,4) : .044f+.105f*Rules.Unit(id,5);
                if (LaneDistance(at,3) < size+1.53f ||
                    !grid.Bearing(at,out var foot,out var normal) || normal.Y < .62f) continue;
                Surface bed = island.Sample(at);
                if (bed.Depth > .015f || Abs(foot.Y-bed.Y) > .15f ||
                    !ClearVerge(at,size,bed.Wear)) continue;
                scree.Add((foot,normal,id,size,bed.Moisture));
            }
        }

        static float HerbWidth(byte mask, float height) =>
            height*(mask == 5 ? 1.19f : mask == 13 ? .8f : mask == 9 ? .52f : .81f);

        static float HerbLean(byte mask) => mask == 5 ? .46f : mask == 9 ? .16f : .41f;

        static float HerbRadius(byte mask, float height) =>
            HerbWidth(mask,height)+height*HerbLean(mask)+WindReach(height*.84f);

        internal IEnumerable<Chunk> StoneFaces()
        {
            if (atlasRock != null) yield return atlasRock;
            if (bedRock != null) yield return bedRock;
        }

        // Separate opaque stones and alpha-tested ground cover. Neither has
        // collision or enters the shadow map. Each field culls independently.
        internal IEnumerable<Chunk> WildGround()
        {
            foreach (var part in StoneFaces()) yield return part;
            var bank = TakeBank();
            if (bank != null) yield return bank;
            if (stand != null)
            {
                // The common shelf supplies bark and crown. Each permanent
                // stem grows its own buttresses on the actual soil triangles.
                // A later clearing at a door takes the foot away too.
                var whole = Woods.For(island);
                var timber = new Dictionary<int,Timber>(island.Trees.Count);
                int Cell(int i) => SurveyGrid.Index(island.Frame.ToGeographic(whole[i].At));
                for (int i = 0; i < whole.Count; i++)
                    if (whole[i].Surveyed) timber.Add(Cell(i),whole[i].Kind);
                foreach (int i in whole.AtDoors(island))
                    if (whole[i].Surveyed) timber.Remove(Cell(i));
                for (int tile = 0; tile < SurveyGrid.Chunks*SurveyGrid.Chunks; tile++)
                {
                    patch.Clear();
                    stand.Read(tile,patch,stemsOnly:true);
                    foreach (var plant in patch)
                        if (timber.TryGetValue(plant.Sample,out var kind))
                            RootFlare(new Habit(this,plant),FieldGuide.Plant(plant.Site.Subtype).Form,RootDye(kind,plant));
                    RefugeBed(tile);
                    if (HasMesh) yield return new Chunk(0,vertices.Take(),indices.Take(),castsShadow:false,plantDetail:true);
                }
                yield break;
            }
            shadeMeshes = false;
            ExposedRock();
            foreach (var stone in scree)
            {
                var at = new Point(stone.Foot.X,stone.Foot.Z);
                if (!Claim(at,stone.Size)) continue;
                if (stone.Size > 1) Outcrop(stone.Foot,stone.Up,stone.Id,stone.Size,stone.Damp);
                else if (stone.Size < .15f) Grit(stone.Foot,stone.Up,stone.Id,stone.Size,stone.Damp);
                else FloatStone(stone.Foot,stone.Up,stone.Id,stone.Size,stone.Damp);
            }
            if (HasMesh) yield return Take();
            shadeMeshes = true;
            int start = 0;
            foreach (int end in fields)
            {
                for (int i = start; i < end; i++)
                {
                    var item = herbs[i];
                    var at = new Point(item.Foot.X,item.Foot.Z);
                    float sweep = HerbRadius(item.Mask,item.Height);
                    if (!Claim(at,sweep,item.Height*.19f)) continue;
                    Tussock(item.Foot,item.Up,item.Id,item.Vigour,item.Height,item.Mask);
                }
                if (HasMesh) yield return TakeCards(false);
                start = end;
            }
            herbs.Clear();
            fields.Clear();
            scree.Clear();
        }

        // Multiple oblique sprays keep their silhouette from every bearing.
        // Root edges follow the measured plane. Just the tops catch wind.
        void Tussock(V foot, V up, ulong key, float green, float height, byte mask)
        {
            V bed = foot-Y*.022f;
            float half = HerbWidth(mask,height);
            int low = Mix(0x775636,0x40532e,green);
            int blade = Mix(0xc3af68,0x508035,Rules.Ease((green+.047f)*1.49f));
            int tip = Tint(Mix(blade,0xe0d591,(.16f+.21f*Rules.Unit(key,9))*(1-green)),.85f+.27f*Rules.Unit(key,31));
            if (mask == 13) tip = Mix(0x8eaa4c,0x28623d,green);
            if (mask == 1)
            {
                float age = Rules.Unit(key,26);
                tip = Mix(0xa7ad46,0x1d5132,green);
                tip = Tint(tip,.78f+.42f*age);
                half *= .73f+.27f*Rules.Unit(key,27);
            }
            if (mask == 9)
            {
                low = Mix(0x7c8640,0x416333,green);
                // A colony shares a flower, with occasional pioneers from
                // neighbouring plants along the same watercourse.
                float bank = .83f*Colony(new Point(foot.X,foot.Z),.12f)+.17f*Rules.Unit(key,71);
                tip = bank < .32f ? 0xc9b1e7 : bank < .66f ? 0xffe7c4 : 0xf6aa27;
            }
            float turn = Tau*Rules.Unit(key,10);
            int first = vertices.Count;
            float spread = Rules.Unit(key,15);
            bool heavy = mask == 5 && height > .49f && spread < .33f;
            int sprays = heavy || mask == 1 && spread > .34f ? 3 : 2;
            float spacing = heavy ? 1.93f+.33f*Rules.Unit(key,11) : 1.31f+.89f*Rules.Unit(key,11);
            for (int i = 0; i < sprays; i++)
            {
                V ray = Rad(turn+i*spacing);
                V x = V.Normalize(V.Cross(ray,up));
                V baseEdge, high, lowTip, normal;
                if (mask == 5)
                {
                    // The lower fan spreads along the local plane while
                    // the seed stalks stand taller. Vary the two angles
                    // independently and keep every tip in the booked disc.
                    float length = i == 0 ? 1.09f : .67f+.30f*Rules.Unit(key,(ulong)i+13);
                    float slope = i == 0 ? .13f+.19f*Rules.Unit(key,91) : .56f+.37f*Rules.Unit(key,(ulong)i+37);
                    V away = V.Cross(up,x);
                    V rise = ((.63f*up+.37f*Y)*length+away*slope)*height;
                    float turnOut = .33f*(Rules.Unit(key,(ulong)i+94)-.5f);
                    baseEdge = x*(half*(.43f+.42f*Rules.Unit(key,12)));
                    V side = (x*Cos(turnOut)+away*Sin(turnOut))*(half*(.89f+.32f*Rules.Unit(key,(ulong)i+95)));
                    float reach = half+height*HerbLean(mask);
                    V Scale(V offset) => offset*(reach/Max(reach,offset.Length()));
                    high = Scale(rise+side);
                    lowTip = Scale(rise*(.7f+.27f*Rules.Unit(key,13))-side);
                    // Keep the shared normal inside both sloped faces
                    // as the light opens toward the sky.
                    V diagonal = high+baseEdge;
                    V firstFace = V.Normalize(V.Cross(x,diagonal));
                    V secondFace = V.Normalize(V.Cross(diagonal,lowTip+baseEdge));
                    V middle = V.Normalize(firstFace+secondFace);
                    normal = V.Normalize(middle+up*(.82f*V.Dot(firstFace,middle)));
                }
                else
                {
                    float lean = HerbLean(mask)*(.6f+.4f*Rules.Unit(key,(ulong)i+82));
                    V rise = (Y+ray*lean)*height*(1-i*(.08f+.18f*Rules.Unit(key,14)));
                    normal = V.Normalize(V.Normalize(V.Cross(x,rise))+up*.82f);
                    baseEdge = x*(half*(1-.1f*i));
                    high = rise+baseEdge;
                    lowTip = rise*(mask == 1 ? 1-.26f*Rules.Unit(key,13) : 1)-baseEdge;
                }
                int a = Add(bed-baseEdge,normal,low,Leaf);
                Add(bed+baseEdge,normal,low,Leaf);
                Add(bed+high,normal,Tint(tip,1.09f-.076f*i),Leaf);
                Add(bed+lowTip,normal,Tint(tip,.89f-.035f*i),Leaf);
                Face(a,a+1,a+2); Face(a,a+2,a+3);
            }
            WeightCards(first,mask,height*.84f);
        }

        void Grit(V foot, V up, ulong key, float size, float moisture)
        {
            V u = V.Normalize(V.Cross(up,Rad(Tau*Rules.Unit(key,9)))), v = V.Cross(up,u);
            int stone = Mix(0xc2b08e,0x50483d,.65f*Rules.Unit(key,10)+.35f*moisture);
            float rise = Min(.037f,size*(.19f+.25f*Rules.Unit(key,18)));
            int apex = Add(foot+up*rise+u*(size*.113f),up,stone,Matte);
            for (int i = 0; i < 5; i++)
            {
                float angle = i*Tau/5, r = size*(.62f+.38f*Rules.Unit(key,(ulong)i+11));
                V rim = u*Cos(angle)+v*(Sin(angle)*.65f);
                Add(foot+rim*r-up*.007f,V.Normalize(up+rim*.49f),Tint(stone,.61f),Matte);
            }
            for (int i = 0; i < 5; i++) Face(apex,apex+i+1,apex+(i+1)%5+1);
        }

        // The harder seams expose the same rock as the foreshore. Stretch
        // the fractured part along the contour, limiting the outermost tip
        // by both the reserve radius and the local change of elevation.
        void Outcrop(V foot, V up, ulong key, float size, float moisture)
        {
            var part = parts.Outcrops[Rules.Stream(key,45) % (ulong)parts.Outcrops.Length];
            var fall = new Point(up.X,up.Z);
            V along = V.Normalize(V.Cross(up,Rad(fall.Yaw+.41f*(Rules.Unit(key,20)-.5f))));
            V down = V.Cross(along,up);
            float relief = .052f+Rules.Ease((.89f-up.Y)*4.6f)*.61f;
            float span = size-Min(.42f*size,relief*fall.Length);
            float x = span*.86f/Max(-part.Min.X,part.Max.X);
            float z = span*(.29f+.21f*Rules.Unit(key,7))/Max(-part.Min.Z,part.Max.Z);
            float y = Min(relief,size*.31f)/part.Max.Y;
            int stone = Mix(0x9f8a72,0x3e554e,moisture);
            Place(part,foot,along*x,up*y,down*z,stone,.17f);
        }

        // Geological float is a detached fragment of the parent bed. Fit
        // its two fractured rims to the grade. The buried ring closes the
        // underside and only a shallow cap rises above walkable ground.
        void FloatStone(V foot, V up, ulong key, float size, float moisture)
        {
            var fall = new Point(up.X,up.Z);
            float strike = fall.Squared > .001f ? fall.Yaw+.46f*(Rules.Unit(key,20)-.5f) : Tau*Rules.Unit(key,20);
            V along = V.Normalize(V.Cross(up,Rad(strike))), down = V.Cross(along,up);
            float height = Min(.081f+Max(0,.88f-up.Y)*.68f,size*.37f)*(.72f+.28f*Rules.Unit(key,22));
            int shade = Mix(0x8c755c,0x515040,.57f*moisture+.43f*Rules.Unit(key,63));
            V crest = foot+up*height+along*(size*.19f)-down*(size*.068f);
            int sides = 5+(int)(Rules.Stream(key,18)%2);
            float depth = .34f+.41f*Rules.Unit(key,19);
            float phase = Rules.Unit(key,21);
            V Edge(int i)
            {
                int j = i%sides;
                float a = j*Tau/sides+phase;
                float r = (.58f+.35f*Rules.Unit(key,(ulong)j+23))*size;
                float tilt = .13f+.48f*Rules.Unit(key,(ulong)j+31)-.51f*Sin(a);
                return foot+along*(r*Cos(a))+down*(r*depth*Sin(a))+up*(height*tilt);
            }
            V left = Edge(0);
            for (int i = 1; i <= sides; i++)
            {
                V right = Edge(i);
                int split = Tint(shade,.89f+.19f*Rules.Unit(key,(ulong)i+40));
                V cut = -Y*(1.36f*height+.012f);
                if (V.Dot(left-foot,up) > 0 || V.Dot(right-foot,up) > 0)
                    Panel(left+cut,right+cut,right,left,(left+right)*.5f-foot,Tint(shade,.65f),Matte,split);
                Tri(left,right,crest,up,split,Matte,Tint(shade,1.12f));
                left = right;
            }
        }
    }
}

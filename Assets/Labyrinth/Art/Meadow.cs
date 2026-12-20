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
                    float tended = Max(Rules.Ease((70-p.Distance(port))*.035f),
                                       Rules.Ease((25-track)*.056f));
                    float ruin = Max(Rules.Ease((55-p.Distance(entrance))*.037f),
                                     Rules.Ease((9-WallDistance(p))*.14f));
                    float focus = Max(ruin,tended);
                    float density = .017f+.063f*soil.Cover+focus+.76f*verge;
                    float count = density*(2.17f+vigour*6.59f)*(.12f+2.62f*edge*edge);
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
                        float ledge = bank*Rules.Ease((hard-.52f)*2.36f)*(.14f+district);
                        if (Rules.Unit(key,6) < ledge)
                            size = 1.37f+(1.24f+1.1f*bank)*Rules.Unit(key,9);
                        else if (Rules.Unit(key,7) < density*.43f+.064f*(1-soil.Fertility) &&
                                 Rules.Unit(key,8) < .054f+.81f*Exposure(soil,up,edge))
                            size = .19f+.71f*Rules.Unit(key,9);
                        if (size > 0 && track > size+1.65f && ClearVerge(p,size,soil.Wear))
                            scree.Add((foot,up,key,size,soil.Moisture));
                    }
                    float span = 1.07f+.93f*Rules.Unit(key,21);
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
                        float scale = (.56f+.44f*green)*(.48f+.82f*Rules.Unit(id,8));
                        float height = scale*(mask == 5 ? .8f : mask == 9 ? .75f : mask == 13 ? .83f : .97f);
                        // A downhill spray can stand well above the ground
                        // beneath its tips even when its root is seated.
                        height *= 1-.46f*Rules.Ease((.97f-slope.Y)*3.1f);
                        // Short grazed grass can claim the narrow strip at
                        // the track's edge without crossing onto the road.
                        float clearance = LaneDistance(at,4)-1.53f;
                        if (clearance <= .18f) continue;
                        if (mask == 5) height = Min(height,clearance/1.81f);
                        float sweep = HerbRadius(mask,height);
                        if (clearance <= sweep || !ClearVerge(at,sweep,root.Wear)) continue;
                        herbs.Add((bed,slope,id,green,height,mask));
                    }
                }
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

        static float HerbWidth(byte mask, float height) =>
            height*(mask == 5 ? 1.19f : mask == 13 ? .8f : mask == 9 ? .52f : .81f);

        static float HerbLean(byte mask) => mask == 5 ? .46f : mask == 9 ? .16f : .41f;

        static float HerbRadius(byte mask, float height) =>
            HerbWidth(mask,height)+height*HerbLean(mask)+WindReach(height*.84f);

        // Separate opaque stones and alpha-tested ground cover. Neither has
        // collision or enters the shadow map. Each field culls independently.
        internal IEnumerable<Chunk> WildGround()
        {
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
            int low = Mix(0x856940,0x244328,green);
            int blade = Mix(0xcca966,0x497e42,Rules.Ease((green-.12f)*1.36f));
            int tip = Mix(blade,0xebd687,.14f+.36f*Rules.Unit(key,9));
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
            int sprays = mask == 1 && spread > .34f ? 3 : mask == 5 && spread < .65f ? 1 : 2;
            for (int i = 0; i < sprays; i++)
            {
                V ray = Rad(turn+i*(1.39f+.74f*Rules.Unit(key,11)));
                V x = V.Normalize(V.Cross(ray,up));
                float lean = HerbLean(mask)*(.6f+.4f*Rules.Unit(key,(ulong)i+82));
                V rise = (Y+ray*lean)*height*(1-i*(.08f+.13f*Rules.Unit(key,14)));
                V n = V.Normalize(V.Cross(x,rise));
                V normal = V.Normalize(n+up*.82f);
                V side = x*(half*(1-.1f*i));
                // Seed heads spread above a narrow crown. A wide root edge
                // cuts a conspicuous straight line through the bank.
                V baseEdge = side*(mask == 5 ? .22f+.62f*Rules.Unit(key,12) : 1);
                V skew = rise*(mask == 5 || mask == 1 ? .26f*Rules.Unit(key,13) : 0);
                int a = Add(bed-baseEdge,normal,low,Leaf);
                Add(bed+baseEdge,normal,low,Leaf);
                Add(bed+rise+side,normal,Tint(tip,1.1f-.12f*i),Leaf);
                Add(bed+rise-skew-side,normal,Tint(tip,.87f-.041f*i),Leaf);
                Face(a,a+1,a+2); Face(a,a+2,a+3);
            }
            WeightCards(first,mask,height*.84f);
        }

        void Grit(V foot, V up, ulong key, float size, float moisture)
        {
            V u = V.Normalize(V.Cross(up,Rad(Tau*Rules.Unit(key,9)))), v = V.Cross(up,u);
            int stone = Mix(0xbda987,0x5d5347,.58f*Rules.Unit(key,10)+.42f*moisture);
            int apex = Add(foot+up*Min(.023f,size*.28f),up,stone,Matte);
            for (int i = 0; i < 5; i++)
            {
                float angle = i*Tau/5, r = size*(.74f+.26f*Rules.Unit(key,(ulong)i+11));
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
            float height = Min(.074f+Max(0,.88f-up.Y)*.72f,size*.37f);
            int shade = Mix(0x948572,0x545547,moisture);
            V crest = foot+up*height+along*(size*.14f);
            int sides = 5+(int)(Rules.Stream(key,18)%3);
            V Edge(int i)
            {
                int j = i%sides;
                float a = j*Tau/sides;
                float r = (.71f+.21f*Rules.Unit(key,(ulong)j+23))*size;
                float tilt = .43f+.27f*Rules.Unit(key,(ulong)j+31);
                return foot+along*(r*Cos(a))+down*(r*.54f*Sin(a))+up*(height*tilt);
            }
            V left = Edge(0);
            for (int i = 1; i <= sides; i++)
            {
                V right = Edge(i);
                int split = Tint(shade,.89f+.19f*Rules.Unit(key,(ulong)i+40));
                V cut = -up*height;
                Panel(left+cut,right+cut,right,left,(left+right)*.5f-foot,Tint(shade,.63f),Matte,split);
                Tri(left,right,crest,up,split,Matte,Tint(shade,1.12f));
                left = right;
            }
        }
    }
}

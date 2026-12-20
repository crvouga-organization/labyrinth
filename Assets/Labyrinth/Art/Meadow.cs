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

        void SurveyVerge(Chunk ground, float[] x, float[] z, int[] cells)
        {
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
                    float patch = .43f*edge+.57f*Colony(p,.044f);
                    float vigour = Vigour(soil,patch);
                    float tended = Max(Rules.Ease((74-p.Distance(port))*.035f),
                                       Rules.Ease((27-LaneDistance(p,28))*.053f));
                    float ruin = Max(Rules.Ease((55-p.Distance(entrance))*.037f),
                                     Rules.Ease((9-WallDistance(p))*.14f));
                    float focus = Max(ruin,tended);
                    float density = .049f+.18f*soil.Cover+focus;
                    float count = density*(1.12f+vigour*8.5f)*(.55f+edge);
                    int shoots = (int)(count+Rules.Unit(key,4));

                    // Thin, strongly weathered soil on inclined rock breaks
                    // along the local contour. Catch the detached slabs on
                    // the supporting triangle before testing their reach.
                    bool stone = Rules.Unit(key,7) < density*.43f+.064f*(1-soil.Fertility) && soil.Wear < .2f;
                    if (stone && Bearing(p,out V foot,out V up) && up.Y > .43f &&
                        Rules.Unit(key,8) < .054f+.81f*Exposure(soil,up,edge))
                    {
                        float size = (.19f+.62f*Rules.Unit(key,9))*(1+2.8f*(1-up.Y));
                        if (LaneDistance(p,4) > size+1.65f && ClearVerge(p,size,soil.Wear))
                            scree.Add((foot,up,key,size,soil.Moisture));
                    }
                    for (int k = 0; k < shoots; k++)
                    {
                        ulong id = Rules.Stream(key,(ulong)k+10);
                        Point at = p+Point.Forward(Tau*Rules.Unit(id,1))*(1.93f*Sqrt(Rules.Unit(id,2)));
                        Surface root = island.Sample(at);
                        if (root.Depth > .01f || root.Wear > .32f || root.Y < Harbor.Sea+.19f ||
                            !Bearing(at,out V bed,out V slope) || slope.Y < .69f || bed.Y < Max(root.Water,Harbor.Sea)) continue;
                        float shade = root.Cover*root.Moisture*season;
                        float green = Rules.Clamp(vigour+.33f*(season-.5f)+.14f*(Rules.Unit(id,5)-.5f),0,1);
                        float lush = Rules.Unit(id,6);
                        byte mask = 5;
                        if (lush < 1.09f*shade) mask = 13;
                        else if (lush < 1.09f*shade+.19f*green && root.Fertility > .26f) mask = 9;
                        else if (Rules.Unit(id,7) < .36f*root.Cover && green > .34f) mask = 1;
                        float scale = (.44f+.56f*green)*(.65f+.59f*Rules.Unit(id,8));
                        float height = scale*(mask == 5 ? .61f : mask == 9 ? .78f : mask == 13 ? .83f : .98f);
                        float sweep = HerbRadius(mask,height);
                        if (LaneDistance(at,4) <= 1.53f+sweep || !ClearVerge(at,sweep,root.Wear)) continue;
                        herbs.Add((bed,slope,id,green,height,mask));
                    }
                }
                if (herbs.Count > start) fields.Add(herbs.Count);
            }

            bool Bearing(Point p, out V foot, out V up)
            {
                int i = Cell(x,p.X), j = Cell(z,p.Z);
                if (i >= 1 && i+2 < x.Length && j >= 1 && j+2 < z.Length)
                    return GroundPlane(ground,cells,j*x.Length+i,p,out foot,out up);
                foot = up = default;
                return false;
            }
        }

        static float HerbWidth(byte mask, float height) =>
            height*(mask == 5 ? 1.04f : mask == 13 ? .79f : mask == 9 ? .56f : .72f);

        static float HerbRadius(byte mask, float height) =>
            HerbWidth(mask,height)+height*.21f+WindReach(height*.84f);

        // Separate opaque stones and alpha-tested ground cover. Neither has
        // collision or enters the shadow map. Each field culls independently.
        internal IEnumerable<Chunk> WildGround()
        {
            shadeMeshes = false;
            foreach (var stone in scree)
            {
                var at = new Point(stone.Foot.X,stone.Foot.Z);
                if (!Claim(at,stone.Size)) continue;
                FloatStone(stone.Foot,stone.Up,stone.Id,stone.Size,stone.Damp);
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
            int low = Mix(0x746040,0x233f2a,green);
            int blade = Mix(0xb9985b,0x43723c,Rules.Ease((green-.1f)*1.43f));
            int tip = Mix(blade,0xe1c978,.19f+.27f*Rules.Unit(key,9));
            if (mask == 13) tip = Mix(0x709943,0x386940,green);
            if (mask == 1) tip = Mix(0x94a649,0x336a40,green);
            if (mask == 9)
            {
                low = Mix(0x7c8640,0x416333,green);
                tip = (Rules.Stream(key,71)%3) switch
                {
                    1 => 0xffe7c4, 2 => 0xe4bdff, _ => 0xffbd38
                };
            }
            float turn = Tau*Rules.Unit(key,10);
            int first = vertices.Count;
            int sprays = mask == 1 ? 3 : mask == 5 && height < .36f ? 1 : 2;
            for (int i = 0; i < sprays; i++)
            {
                V ray = Rad(turn+i*1.84f);
                V x = V.Normalize(V.Cross(ray,up));
                V rise = (Y+ray*.21f)*height*(1-.087f*i);
                V n = V.Normalize(V.Cross(x,rise));
                V normal = V.Normalize(n+up*.82f);
                V side = x*(half*(1-.1f*i));
                int a = Add(bed-side,normal,low,Leaf);
                Add(bed+side,normal,low,Leaf);
                Add(bed+rise+side,normal,tip,Leaf);
                Add(bed+rise-side,normal,Tint(tip,.89f),Leaf);
                Face(a,a+1,a+2); Face(a,a+2,a+3);
            }
            WeightCards(first,mask,height*.84f);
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

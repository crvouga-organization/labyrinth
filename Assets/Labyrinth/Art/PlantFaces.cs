using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // A pollinator approaches an actual feeding head. Keep the
        // terrain under its stem and feeding point at the same half-metre
        // spacing as the other contacts, even on a remote mountain.
        void FitFeedingBeds(System.Action<Point,Point> bed)
        {
            var atlas = ((ILayeredIsland)island).Atlas;
            if (atlas.Wildlife == null) return;
            var homes = atlas.Wildlife.Homes;
            for (int i = 0; i < homes.Count; i++)
            {
                var home = homes[i];
                if (FieldGuide.Animal(home.Species).Activity != Behaviour.Pollinate ||
                    !PlantSupport.VisibleFlower(island,atlas,home.Food,out var head)) continue;
                PlantSupport.Bloom(head,out var tip,out _);
                Point root = island.Frame.ToWorld(head.At), top = island.Frame.ToWorld(tip);
                Point size = top-root;
                const float pad = PlantSupport.BudClearance;
                bed((root+top)*.5f,new Point(Abs(size.X)*.5f+pad,Abs(size.Z)*.5f+pad));
            }
        }

        // A moss cushion fits inside an actual exposed triangle. A vine
        // needs the same triangle and a continuous run of reachable stone.
        readonly struct Foothold
        {
            public readonly V Point, Up;
            public readonly float Radius;

            public Foothold(V point, V up, float radius)
            {
                Point = point;
                Up = up;
                Radius = radius;
            }

            public Foothold(V a, V b, V c, V normal)
            {
                float x = V.Distance(b,c), y = V.Distance(c,a), z = V.Distance(a,b);
                Point = (a*x+b*y+c*z)/(x+y+z);
                Up = V.Normalize(normal);
                Radius = normal.Length()/(x+y+z);
            }
        }

        readonly Dictionary<(Rooting,int),List<Foothold>> holds = new Dictionary<(Rooting,int),List<Foothold>>();

        void PlantFaces(Chunk stone, Rooting kind)
        {
            if (stone == null) return;
            if (kind == Rooting.Masonry)
            {
                climbingStone = stone;
                wallSurface = null;
            }
            V Corner(int i)
            {
                ref readonly var v = ref stone.Vertices[stone.Indices[i]];
                return new V(v.X,v.Y,v.Z);
            }
            for (int i = 0; i < stone.Indices.Length; i += 3)
            {
                // Ferns also stand on the earth of a cave's floor.
                if (stone.Vertices[stone.Indices[i]].Material is not (Matte or Soil)) continue;
                V a = Corner(i), b = Corner(i+1), c = Corner(i+2);
                V normal = V.Cross(b-a,c-a);
                if (normal.LengthSquared() < .00004f) continue;
                var face = new Foothold(a,b,c,normal);
                if (face.Radius < .019f || face.Up.Y < -.17f) continue;
                Point at = Horizontal(face.Point);
                int cell = SurveyGrid.Index(island.Frame.ToGeographic(at));
                if (cell < 0) continue;
                var p = habitat.Regrowth[cell];
                if (p.Climber == 0 && (p.Herb == 0 || (FieldGuide.Plant(p.Herb).Support & kind) == 0)) continue;
                if (WorkDistance(at) < .88f) continue;
                if (!holds.TryGetValue((kind,cell),out var list))
                    holds[(kind,cell)] = list = new List<Foothold>();
                list.Add(face);
            }
        }

        static bool NeedsFace(in PlantObservation plant)
        {
            if (plant.Tier == PlantTier.Tree || plant.Tier == PlantTier.Litter) return false;
            var form = FieldGuide.Plant(plant.Site.Subtype).Form;
            return form == GrowthForm.Vine || form == GrowthForm.Fern || form == GrowthForm.Moss ||
                   form == GrowthForm.Succulent;
        }

        bool HasFace(in PlantObservation plant) =>
            NeedsFace(plant) && holds.ContainsKey((plant.Support,plant.Sample));

        // A wet margin can cross a four-metre survey cell. If the root at
        // its resource gradient misses the water, search only within this
        // same footprint. Both the live water and fitted triangles must
        // support the shoot. Choose the smallest combined displacement
        // in horizontal position and depth, measured in metres.
        PlantObservation? WaterRoot(PlantObservation plant, PlantSpecies type)
        {
            var s = plant.Site;
            int cell = plant.Sample;
            Point centre = SurveyGrid.At(cell);
            float desired = Max(habitat.Land[cell].Depth,habitat.Ruins[cell].FloodCm*.01f);
            bool Supported(Point point, out float depth)
            {
                Point at = World(point);
                if (!roots.Bearing(at,out _,out _,out depth) || !type.Depth.Allows(depth)) return false;
                var grade = island.Sample(at);
                if (!type.Depth.Allows(grade.Depth)) return false;
                // A current reaching half the survey's 0.025 m/s step
                // would round to a moving-water sample.
                if (type.Form == GrowthForm.Lily && grade.Flow.Squared >= .0125f*.0125f) return false;
                return true;
            }
            if (Supported(s.At,out float baseDepth))
            {
                if (type.Form == GrowthForm.Aquatic) return plant;
                // Follow the rhizome to the moist end of the same local
                // soil pocket. The active water surface and current,
                // exposed bearings and road clearance all still apply.
                Point anchor = World(s.At);
                if (!roots.Bearing(anchor,out V foot,out V up,out _)) return plant;
                V towards = Pocket(foot,up,Heading(s),out float fertility);
                Point grow = Horizontal(towards);
                float wet = plant.Moisture/255f;
                float reach = Min(1.6f,.38f+.93f*fertility+.41f*wet);
                if (type.Form == GrowthForm.Reed) reach = Min(reach,s.Radius*1.34f);
                Point branch = grow.Right;
                for (int j = 0; j < 5; ++j)
                {
                    Point step = (j == 0 ? grow : j == 1 ? grow*.59f+branch*.74f :
                                  j == 2 ? grow*.41f-branch*.85f : j == 3 ? grow*.56f : grow*.25f)*reach;
                    Point at = anchor+step;
                    Point geo = island.Frame.ToGeographic(at);
                    if (SurveyGrid.Index(geo) != cell || !Supported(geo,out float moved) ||
                        Abs(moved-desired) > Abs(baseDepth-desired)+.12f ||
                        OnStone(at,at,.19f) || !FreeBed(at,s.Radius+PlantSupport.BedMargin)) continue;
                    s.At = geo;
                    return new PlantObservation(s,plant.Tier,plant.Support,cell,plant.Donor,plant.Stem,
                                                plant.Cover,plant.Light,plant.Moisture);
                }
                return plant;
            }
            float best = float.PositiveInfinity;
            Point winner = default;
            void Test(Point p)
            {
                if (!Supported(p,out float depth)) return;
                float mismatch = depth-desired;
                float cost = (p-s.At).Squared+mismatch*mismatch;
                if (cost >= best) return;
                best = cost;
                winner = p;
            }
            if (type.Form == GrowthForm.Lily)
            {
                // Depth extrema of a linear water facet lie at its
                // vertices. Probe the mounted contact lattice as well
                // as the geographic root, even on a rotated island.
                Test(centre);
                const float step = Foundations.Cell;
                Point c = World(centre);
                Point origin = new Point(Round(c.X/step),Round(c.Z/step));
                for (int j = -4; j <= 4; j++)
                for (int i = -4; i <= 4; i++)
                {
                    Point p = island.Frame.ToGeographic((origin+new Point(i,j))*step);
                    if (SurveyGrid.Index(p) == cell) Test(p);
                }
            }
            else
            {
                for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++) Test(centre+new Point(i,j)*(SurveyGrid.Step/3f));
            }
            if (best == float.PositiveInfinity) return null;
            s.At = winner;
            return new PlantObservation(s,plant.Tier,plant.Support,cell,plant.Donor,plant.Stem,
                                        plant.Cover,plant.Light,plant.Moisture);
        }

        // Move the shoot to the bearing point before calculating ownership.
        // The original observation remains the key even across a tile edge.
        PlantObservation? Attach(PlantObservation plant)
        {
            var type = FieldGuide.Plant(plant.Site.Subtype);
            if (plant.Tier == PlantTier.Herb && PlantCut.AtWater(type.Form)) return WaterRoot(plant,type);
            if (!HasFace(plant)) return plant.Support == Rooting.Masonry ? null : plant;
            var s = plant.Site;
            var faces = holds[(plant.Support,plant.Sample)];
            V aim = At(World(s.At),s.Y);
            bool climbing = s.Kind == Feature.Vine;
            bool tread = false;
            float best = float.NegativeInfinity;
            V chosen = default, normal = default;
            foreach (var face in faces)
            {
                if (climbing && Abs(face.Up.Y) > .48f || face.Point.Y+.09f < aim.Y) continue;
                float rim = type.Form == GrowthForm.Moss ? Min(face.Radius,s.Radius) : .065f;
                if (!climbing && OnTread(face.Point,.094f+rim,rim))
                {
                    tread = true;
                    continue;
                }
                V d = face.Point-aim;
                float score = Min(s.Radius,face.Radius)-.04f*d.LengthSquared();
                if (climbing) score -= .42f*Abs(d.Y-.37f);
                if (score <= best) continue;
                best = score;
                chosen = face.Point;
                normal = face.Up;
            }
            if (best == float.NegativeInfinity)
            {
                if (!tread || plant.Support != Rooting.Masonry || !RimSeat(plant,aim,out var rim)) return null;
                chosen = rim.Point;
                normal = rim.Up;
                rimSeats[plant.Sample] = rim;
            }
            s.At = island.Frame.ToGeographic(Horizontal(chosen));
            s.Y = chosen.Y;
            Point n = Horizontal(normal);
            s.Direction = new Point(n.Dot(island.Frame.North.Right),n.Dot(island.Frame.North)).Unit;
            return new PlantObservation(s,plant.Tier,plant.Support,plant.Sample,plant.Donor,plant.Stem,
                                        plant.Cover,plant.Light,plant.Moisture);
        }

        void Clinging(in PlantObservation plant)
        {
            var s = plant.Site;
            var faces = holds[(plant.Support,plant.Sample)];
            var selected = faces[0];
            V root = At(World(s.At),s.Y);
            foreach (var face in faces)
                if (V.DistanceSquared(face.Point,root) < V.DistanceSquared(selected.Point,root)) selected = face;
            if (s.Kind != Feature.Vine && rimSeats.TryGetValue(plant.Sample,out var seat)) selected = seat;
            V normal = selected.Up;
            root = selected.Point;
            if (s.Kind == Feature.Moss)
            {
                Cushion(plant,root,normal,Min(s.Radius,selected.Radius));
                return;
            }
            if (s.Kind != Feature.Vine)
            {
                if (FieldGuide.Plant(s.Subtype).Form == GrowthForm.Fern) Fronds(plant,root,normal,Heading(s));
                else Rosette(plant,root,normal);
                return;
            }
            wallSurface ??= new WallSurface(climbingStone);
            V faceNormal = V.Normalize(new V(normal.X,0,normal.Z));
            V into = At(World(SurveyGrid.At(plant.Sample)),0)-root;
            float lateral = V.Dot(into,V.Cross(Y,faceNormal))/SurveyGrid.Step;
            float rise = Max(0,root.Y-habitat.Land[plant.Sample].Height);
            WallVine(root,faceNormal,s.Height,FieldGuide.Plant(s.Subtype).Spread,
                     plant.Light/255f,LeafColour(plant),plant.Moisture/255f,lateral,rise);
        }

        void Epiphyte(in PlantObservation plant)
        {
            var s = plant.Site;
            var tree = stand.Stem(plant.Stem);
            var bole = new Trunk(this,tree,plant.Sample);
            V aim = bole.Reach;
            if (s.Kind != Feature.Vine)
            {
                V basePoint = bole.Grip(tree.Y+tree.Height*.27f,aim);
                if (s.Kind == Feature.Flower)
                {
                    V tip = basePoint+aim*s.Radius*.44f+Y*s.Height;
                    Pollen(basePoint,tip,aim,.056f,Corolla(s.Subtype),LeafColour(plant),6);
                }
                else Fronds(plant,basePoint,aim,aim);
                return;
            }
            HostVine(bole,s.Height,LeafColour(plant));
        }

        void Cushion(in PlantObservation plant, V foot, V up, float radius)
        {
            int green = LeafColour(plant);
            V a = Across(up), b = V.Cross(up,a);
            V top = foot+up*Min(radius*.25f,plant.Site.Height);
            V Rim(int i)
            {
                float angle = Tau*(i%8)/8;
                V axis = a*Cos(angle)+b*Sin(angle);
                return foot+up*.006f+axis*(radius*(i%2 == 0 ? .93f : .76f));
            }
            for (int i = 0; i < 8; i++)
                Tri(Rim(i),Rim(i+1),top,up,Tint(green,.73f),Leaf,Tint(green,1.09f));
        }
    }
}

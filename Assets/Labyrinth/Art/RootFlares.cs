using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // The fitted root and the standing trunk must have the same
        // texture. Keep the local moisture and species tint within each
        // natural bark hue read by Finishes before lighting and weather.
        internal static int RootDye(Timber timber, in PlantObservation plant)
        {
            int local = BoleColour(plant);
            return timber switch
            {
                Timber.Beech => Mix(local,0xb6b078,.88f),
                Timber.Pine or Timber.Fir or Timber.Palm => Mix(local,0xb87350,.8f),
                Timber.Snag => Mix(local,0xc79f8b,.86f),
                _ => Mix(local,0xaf8e61,.81f)
            };
        }

        // Start inside the trunk even on a leaning tree. Both skirts
        // enter the soil along the knuckle and meet at the toe.
        void RootFlare(in Habit g, GrowthForm kind, int bark = -1)
        {
            if (kind == GrowthForm.Palm) return;
            var soil = new GroundGrid.RootBed(roots,stackalloc (V,V,V)[8]);
            var stem = g.Stem;
            V foot = stem.Foot;
            bool stilts = kind == GrowthForm.Mangrove;
            if (bark < 0) bark = g.Bark;
            // Leave the full planned fan for route clearance. On a
            // bedded bank an exposed face can stop individual roots.
            // Most trees have no standing stone within reach.
            var rocks = IslandRelief.For(island).Rocks;
            int first = habitat.BeddedRock ? 0 : rocks.Count;
            float reach = g.Roots.Span*1.5f+g.Height*.038f;
            while (first < rocks.Count)
            {
                var rock = rocks[first];
                float limit = reach+rock.Radius;
                if ((g.Roots.Origin-rock.Center).Squared <= limit*limit) break;
                first++;
            }
            bool Blocked(V a, V b, float width, float end)
            {
                for (int i = first; i < rocks.Count; i++)
                {
                    var stone = rocks[i].Joints;
                    if (stone != null && stone.Blocks(Horizontal(a),Horizontal(b),width,a.Y,b.Y-a.Y,end-width))
                        return true;
                }
                return false;
            }
            // A cleared lane can run beside an otherwise intact tree.
            // Include the width and the lateral bend of its thickest root.
            float verge = LaneDistance(Horizontal(foot),g.Roots.Span*1.5f+3)-PlantSupport.LaneMargin;
            for (int j = 0; j < g.Roots.Count; j++)
            {
                var arm = g.Roots[j];
                if (arm.Reach+g.Height*.038f > verge) continue;
                Point center = arm.Toe;
                if (!soil.Seat(center,out V toe) || Abs(toe.Y-foot.Y) > .9f*arm.Reach ||
                    WallDistance(center) < .27f || WorkDistance(center) < .48f) continue;
                float rise = arm.Rise;
                V start = V.Lerp(stem.Start,stem.Waist,
                    Min(1,(foot.Y+rise-stem.Start.Y)/Max(.01f,stem.Waist.Y-stem.Start.Y)));
                if (stilts)
                {
                    V elbow = At(arm.Bend,start.Y+(toe.Y-start.Y)*.53f);
                    float girth = arm.HeelRadius;
                    V under = elbow-Y*arm.Radius;
                    V tip = toe-Y*(girth+.05f);
                    if (Blocked(start-Y*girth,under,girth,arm.Radius) ||
                        Blocked(under,tip-Y*arm.TipRadius,arm.Radius,arm.TipRadius)) continue;
                    Limb(start,tip,girth,arm.TipRadius,bark,3,elbow);
                    if (arm.HasSpur)
                    {
                        Point next = arm.Spur;
                        if (WallDistance(next) > .27f && WorkDistance(next) > .48f &&
                            soil.Seat(next,out V footfall) && footfall.Y < elbow.Y-.18f &&
                            !Blocked(under,footfall-Y*(1.39f*girth),.72f*girth,.39f*girth))
                            Limb(elbow,footfall-Y*girth,.72f*girth,.39f*girth,Tint(bark,.84f),3);
                    }
                    continue;
                }
                if (!soil.Seat(arm.Bend,out V ankle) ||
                    Blocked(foot,ankle,arm.HeelRadius,arm.Radius) || Blocked(ankle,toe,arm.Radius,0)) continue;
                V side = V.Normalize(V.Cross(Y,toe-foot));
                V ray = V.Cross(side,Y);
                // A downhill buttress catches the trunk higher up.
                // Follow the measured bend and roll across its back.
                float bend = V.Dot(ankle-foot,side)/arm.Reach;
                float roll = Max(-1,Min(1,11*bend));
                float grade = (toe.Y-foot.Y)/arm.Reach;
                float brace = Min(.94f,Max(.62f,.79f-.31f*grade+.12f*roll));
                float level = foot.Y+(start.Y-foot.Y)*brace;
                V lean = (start-stem.Start)*((level-stem.Start.Y)/Max(.01f,start.Y-stem.Start.Y));
                // A rib must meet the solid wood and stay over its own
                // skirt. On a strongly leaning tree move that joint down
                // the bole before moving the shoulder in towards the heel.
                float drift = Sqrt(lean.X*lean.X+lean.Z*lean.Z);
                float lip = Min(arm.HeelRadius*.53f,arm.Reach*.105f);
                float inset = stem.Width*.51f;
                V shoulder = stem.Start+lean;
                if (drift > lip)
                {
                    shoulder.Y = stem.Start.Y+lean.Y*Min(1,(lip+inset)/drift);
                    shoulder.X = foot.X+lean.X*(lip/drift);
                    shoulder.Z = foot.Z+lean.Z*(lip/drift);
                }

                // Both skirts follow the original plan. Use the width
                // at the bend, then come to one buried point at the toe.
                float mid = .58f-.09f*roll;
                float width = arm.HeelRadius+(arm.Radius-arm.HeelRadius)*mid;
                V knee = V.Lerp(foot,ankle,mid);
                V crest = knee+Y*(rise*(.34f-.11f*grade))+side*(width*.32f*roll);
                V endCrest = ankle+Y*(rise*(.14f+.064f*roll*roll))-side*(arm.Radius*.32f*roll);
                int begin = vertices.Count;
                // On a steep ledge the join can fall below grade.
                // Round the exposed sides only as the back rises.
                float relief = Max(0,Min(1,(shoulder.Y-foot.Y)/arm.HeelRadius));
                RootRib(ref soil,foot,shoulder,side,ray,arm.HeelRadius,.25f,relief,bark);
                RootRib(ref soil,knee,crest,side,ray,width,.21f,relief,bark);
                RootRib(ref soil,ankle,endCrest,side,ray,arm.Radius,.16f,1,bark);
                Add(toe-Y*(.025f+arm.TipRadius*.56f),Y,Tint(bark,.27f),Wood);
                for (int i = begin; i <= begin+3; i += 3)
                {
                    Face(i,i+3,i+4); Face(i,i+4,i+1);
                    Face(i+1,i+4,i+5); Face(i+1,i+5,i+2);
                }
                int end = begin+6;
                Face(end,end+3,end+1); Face(end+1,end+3,end+2);
            }
        }

        void RootRib(ref GroundGrid.RootBed soil, V pivot, V ridge, V side, V ray,
                     float width, float slope, float relief, int bark)
        {
            V normal = Y+ray*(slope*relief);
            V wing = side*relief;
            Add(soil.Skirt(pivot-side*width,width),V.Normalize(Y*.31f-wing),Tint(bark,.38f),Wood);
            Add(ridge,V.Normalize(normal),Tint(bark,.91f),Wood);
            Add(soil.Skirt(pivot+side*width,width),V.Normalize(Y*.31f+wing),Tint(bark,.37f),Wood);
        }

        internal readonly partial struct GroundGrid
        {
            // Adjacent toes usually fall on the same few triangles.
            // Hold those faces only for this tree. The survey splits
            // shared edges consistently. On a miss, preserve the cell
            // and triangle order of Bearing and GroundPlane.
            internal ref struct RootBed
            {
                readonly GroundGrid grid;
                readonly System.Span<(V A,V B,V C)> faces;
                int count;

                internal RootBed(GroundGrid grid, System.Span<(V,V,V)> faces)
                {
                    this.grid = grid;
                    this.faces = faces;
                    count = 0;
                }

                internal V Skirt(V edge, float width)
                {
                    if (!Seat(Horizontal(edge),out V grade)) return edge-Y*(width+.05f);
                    edge.Y = Min(edge.Y,grade.Y)-Min(.047f,.016f+width*.065f);
                    return edge;
                }

                internal bool Seat(Point p, out V foot)
                {
                    for (int i = count-1; i >= 0; i--)
                    {
                        ref readonly var f = ref faces[i];
                        if (HeightOn(f.A,f.B,f.C,p,out float height))
                        {
                            foot = At(p,height);
                            return true;
                        }
                    }
                    if (count == faces.Length) return grid.Bearing(p,out foot,out _);
                    int x = Cell(grid.x,p.X), z = Cell(grid.z,p.Z);
                    foot = default;
                    if (x < 1 || x+2 >= grid.x.Length || z < 1 || z+2 >= grid.z.Length) return false;
                    int cell = z*grid.x.Length+x;
                    Chunk land = grid.ground;
                    V AtCorner(int i)
                    {
                        ref readonly var v = ref land.Vertices[land.Indices[i]];
                        return new V(v.X,v.Y,v.Z);
                    }
                    for (int i = grid.cells[cell]; i < grid.cells[cell+1]; i += 3)
                    {
                        V a = AtCorner(i), b = AtCorner(i+1), c = AtCorner(i+2);
                        if (!HeightOn(a,b,c,p,out float height)) continue;
                        faces[count++] = (a,b,c);
                        foot = At(p,height);
                        return true;
                    }
                    return false;
                }
            }
        }
    }
}

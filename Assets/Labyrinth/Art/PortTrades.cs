using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // Train the garden's climbing herbs up laths in the narrow gap
        // between each jamb and its open shutters. Use the same daylight
        // and planting stock as in the window boxes.
        internal void PhysicGarden(V door, V n, float half, float shift, int hand, float eave, Frontage face)
        {
            if (!face.Open || eave < 2.85f) return;
            float aspect = -Horizontal(n).Dot(island.Frame.North)*Sin(island.Climate.Latitude);
            float sun = Rules.Ease(.47f+.49f*aspect);
            foreach (int s in Sides)
            {
                if (half-s*shift < 3.63f) continue;
                V along = V.Cross(Y,n)*s;
                V sill = door+along*.965f;
                V pot = sill+n*.087f;
                float soil = HouseBed(pot);
                float top = Min(eave-.41f,s == hand ? 2.261f : 2.65f);
                float height = door.Y+top-soil;
                if (height < 1.51f || height > 3.03f) continue;
                pot.Y = soil+.202f;
                int clay = Mix(0xb76034,face.Quarry,.21f+.23f*face.Wear);
                Slab(pot-Y*.124f,along*.432f,Y*.257f,n*.138f,clay);
                Slab(pot,along*.456f,Y*.056f,n*.156f,Tint(clay,1.24f));
                Slab(pot+Y*.026f,along*.399f,Y*.015f,n*.112f,Umber);
                V centre = pot-n*.058f;
                float climb = height-.202f;
                foreach (int side in Sides)
                {
                    V foot = centre+along*(side*.153f);
                    Slab(foot+Y*(climb*.5f),along*.037f,Y*climb,n*.051f,face.Frame);
                }
                int steps = (int)Max(5,Round(climb/.267f));
                for (int i = 0; i < steps; i++)
                {
                    V rung = centre+Y*(climb*(i+.72f)/steps)+n*.028f;
                    Slab(rung,along*.409f,Y*.039f,n*.031f,Oak);
                }

                Surface seedbed = island.Sample(Horizontal(pot));
                float damp = Rules.Ease(.55f*seedbed.Moisture+.45f*island.Climate.Humidity);
                float vigour = .31f*sun+.34f*damp+.21f*seedbed.Fertility+(face.Stores ? .14f : 0);
                float length = climb*(.67f+.326f*vigour);
                float spacing = climb/steps;
                // The stock reaches each successive lath before it
                // sends a fresh leader out into the light. Keep its
                // contact nodes still in the wind. Free shoots bend.
                int rungs = (int)Floor(length/spacing+.18f);
                int shoots = 2*rungs+1;
                int green = Mix(0x586326,0x497837,damp);
                V stem = pot+Y*.016f;
                for (int i = 1; i <= shoots; i++)
                {
                    float h = i == shoots ? length : spacing*(.5f*i-.28f);
                    float t = h/length;
                    float turn = t*8.51f+s*.91f;
                    float wave = .077f*Sin(turn)+.019f*Cos(1.97f*turn);
                    float gap = i%2 == 0 ? .051f : .081f+.011f*Cos(turn);
                    V end = centre+Y*h+along*wave+n*gap;
                    Pedicel(stem,end,.013f,green);

                    int first = vertices.Count;
                    float angle = turn+2.272f*i;
                    int tint = Mix(green,0xb7b63e,.76f*t*sun+.14f*Sin(angle)*Sin(angle));
                    foreach (int side in Sides)
                    {
                        V leaf = along*(side*(.133f+.036f*Sin(angle+side)))+
                                 Y*(.159f*t-.094f*Cos(angle)-.061f)+n*(.041f+.053f*t);
                        GardenLeaf(end,leaf,n,1-t,tint,1.73f+.24f*Sin(turn+side));
                    }
                    if (i%2 == 0)
                    {
                        V tip = n*(.113f+.046f*sun)+along*(.082f*Sin(angle))+Y*(.167f*t-.139f);
                        GardenLeaf(end,tip,n,1-t,Tint(tint,1.16f),1.43f);
                    }
                    if (i > shoots/3 && (i+s)%3 == 0)
                    {
                        V bud = end+n*.107f+Y*.079f+along*(.085f*Cos(angle));
                        Pedicel(end,bud,.007f,tint);
                        GardenFlower(bud,V.Normalize(n+Y*.36f+along*(.51f*Cos(angle))),
                                     angle,s != hand,.056f+.018f*vigour);
                    }
                    Bend(first,end,n,.137f,.16f);
                    stem = end;
                }
            }
        }

        // Keep the fish slab on the near side of the path to the water.
        // The other window has room to dry one short section of net. Its
        // cord and cork share the same sag even when the eaves are low.
        internal void MendingRack(V door, V n, float half, int hand, float eave, Frontage face)
        {
            if (!face.Open || half < 2.64f) return;
            V u = V.Cross(Y,n)*-hand;
            float span = (half-1.11f)*.5f;
            V bay = door+u*(half-.361f-span);
            float reach = face.Weather(n) ? .191f : .334f;
            V head = bay+Y*Min(eave-.202f,3.446f)+n*reach;
            float floor = Max(door.Y,StreetLevel(bay,n,span+.079f,reach+.12f));
            float fall = Min(face.Stores ? .783f : .602f,head.Y-floor-2.33f);
            if (fall < .41f) return;
            foreach (int s in Sides)
            {
                V pin = head+u*(s*span);
                V heel = pin-n*(reach+.013f);
                Beam(heel,pin+n*.067f,.088f,face.Frame);
                Housed(heel-Y*.231f,pin,.063f,face.Frame);
                Slab(pin+Y*.014f,u*.065f,Y*.167f,n*.069f,Teak);
            }

            V Knot(int col, int row)
            {
                float x = (col-4)*.25f, y = row/3f;
                float weight = 1-x*x;
                float drop = fall*(y*(.71f+.29f*weight)+.131f*weight);
                float belly = y*(.045f*Sin(4*x)+.017f*weight);
                return head+u*(span*x)-Y*drop+n*belly;
            }
            int line = Mix(0xeddebd,0xad8663,.28f+face.Wear*.61f);
            for (int i = 0; i < 8; ++i)
            {
                V start = Knot(i,0), end = Knot(i+1,0);
                Spar(start,end,.018f,.018f,Umber,Cloth,4,false);
                Spar(Knot(i,3),Knot(i+1,3),.014f,.014f,Hemp,Cloth,3,false);
                for (int row = 0; row < 3; ++row)
                {
                    if (i == 0 || i == 7)
                    {
                        int rim = i == 0 ? 0 : 8;
                        Spar(Knot(rim,row),Knot(rim,row+1),.014f,.014f,Hemp,Cloth,3,false);
                    }
                    Spar(Knot(i,row),Knot(i+1,row+1),.011f,.011f,line,Cloth,3,false);
                    Spar(Knot(i+1,row),Knot(i,row+1),.011f,.011f,line,Cloth,3,false);
                }
                if (i%2 == 0) continue;
                V cork = V.Lerp(start,end,.41f), axis = V.Normalize(end-start);
                int paint = i%4 == 1 ? 0xba4d28 : 0xd99f4b;
                Spar(cork-axis*.083f,cork-axis*.05f,.021f,.058f,Umber,Wood,6,false);
                Spar(cork-axis*.05f,cork+axis*.052f,.058f,.052f,paint,Wood,6,false);
                Spar(cork+axis*.052f,cork+axis*.08f,.052f,.021f,Linen,Wood,6,false);
            }
        }
    }
}

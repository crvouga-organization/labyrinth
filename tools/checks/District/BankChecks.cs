using System.Linq;
using Labyrinth.Art;
using Labyrinth.Contracts;
using static Labyrinth.Checks.Program;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Checks
{
    internal static partial class DistrictChecks
    {
        // The ground in this cell has an east-west crease. The water above
        // it uses the opposite diagonal. A projected root needs both planes.
        static void FittedBank()
        {
            CaveSection();
            BankRotations();
            FittedStrips();
            HollowBank();
            var axis = new float[] { 0,1,2,3,4 };
            var faces = new[] { 0,1,3, 3,1,2 };
            var heights = new[] { new V(1,0,1), new V(1,.25f,2), new V(2,.4f,2), new V(2,0,1) };
            var vertices = System.Array.ConvertAll(heights,p => new Vertex(p,V.UnitY,0,7));
            var cells = new int[25];
            cells[7] = faces.Length;
            var samples = new Surface[25];
            var wet = new bool[25];
            var bank = new Workshop.GroundGrid(new Chunk(0,vertices,faces),axis,axis,cells,samples,wet);
            void Set(int index, float bed, float stage)
            {
                wet[index] = bed < stage;
                samples[index] = new Surface(bed,stage,0,0,0,0,0,default);
            }
            Set(6,0,1); Set(11,.25f,2); Set(12,.4f,1.5f); Set(7,0,1.25f);
            var p = new Point(1.25f,1.5f);
            var q = new Point(1.75f,1.5f);
            Require(bank.Bearing(p,out V west,out V up,out float depth) &&
                    Abs(west.Y-.125f) < .00001f && Abs(depth-1.25f) < .00001f &&
                    Abs(up.LengthSquared()-1) < .00001f && up.Y > 0,"western bank or water diagonal");
            Require(bank.Bearing(q,out V east,out V slope,out depth) &&
                    Abs(east.Y-.1625f) < .00001f && Abs(depth-1.15f) < .00001f && slope != up,
                    "eastern bank or water diagonal");
            Set(11,.918f,0);
            Require(Abs(bank.WaterStage(11)-.9f) < .00001f &&
                    bank.Bearing(p,out V again,out V normal,out depth) && again == west && normal == up &&
                    Abs(depth-.975f) < .00001f && bank.Bearing(q,out _,out _,out depth) &&
                    Abs(depth-1.15f) < .00001f,"buried bank changed the other face or detached the root");
            System.Array.Clear(wet,0,wet.Length);
            Require(bank.Bearing(p,out _,out _,out depth) && depth == 0 &&
                    !bank.Bearing(default,out _,out _,out _),"invented water or support beyond the fitted bank");
        }

        // Several groups in one survey cell, a partial final group and a
        // shared edge. The first triangle along a crease owns its normal.
        static void FittedStrips()
        {
            const int strips = 17;
            var vertices = new Vertex[2 * (strips + 1)];
            var triangles = new int[6 * strips];
            for (int j = 0; j <= strips; j++)
            {
                float z = 1 + j / 32f, y = j == strips ? .25f : 0;
                vertices[2*j] = new Vertex(new V(1,y,z),V.UnitY,0,7);
                vertices[2*j+1] = new Vertex(new V(2,y,z),V.UnitY,0,7);
                if (j == strips) break;
                int k = 6*j, a = 2*j;
                triangles[k] = a; triangles[k+1] = a+2; triangles[k+2] = a+1;
                triangles[k+3] = a+1; triangles[k+4] = a+2; triangles[k+5] = a+3;
            }
            var axis = new float[] { 0,1,2,3 };
            var cells = new int[16];
            cells[6] = triangles.Length;
            var bank = new Workshop.GroundGrid(new Chunk(0,vertices,triangles),axis,axis,cells,null,null);
            Require(bank.Bearing(new Point(1.5f,1.5f),out V seam,out V up) && seam.Y == 0 && up == V.UnitY &&
                    bank.Bearing(new Point(1.5f,1.515625f),out V slope,out V side) && slope.Y == .125f && side.Y < .2f &&
                    !bank.Bearing(new Point(1.5f,1.75f),out _,out _),"lost a crease, final strip or hole in a dense cell");
            Require(bank.Lowest(new Point(1.5f,1.53125f),0) == 0 &&
                    float.IsPositiveInfinity(bank.Lowest(new Point(1.5f,1.75f),.01f)),
                    "the final strip did not bound the paving");
        }

        static void CaveSection()
        {
            var section = new SiteRecord
            {
                Kind = Feature.Cavern, Why = Cause.Dissolution, At = new Point(8,12), Y = 7,
                Direction = new Point(0,-1), Source = SurveyGrid.Index(new Point(8,16)),
                Radius = 2, Height = 3
            };
            var frame = new Geography(new Point(-42,18),new Point(1,0));
            var cave = new Cavern(section,frame);
            Point At(float x,float z) => cave.Mouth+cave.Inward*z+cave.Inward.Right*x;
            Require(cave.Rear.Distance(frame.ToWorld(SurveyGrid.At(section.Source))) < .0001f &&
                    cave.Open(At(0,1),7,.23f,2.6f) && !cave.Open(At(1.68f,1),7,.23f,2.6f) &&
                    !cave.Open(At(1.81f,1),7,.23f) && !cave.Open(At(0,3.9f),7,.23f),
                    "cavern rotation, shoulder or carrier clearance");
            Require(cave.FloorAt(At(1,-cave.Apron),8) == 8 &&
                    cave.FloorAt(At(-1,-cave.Apron),6) == 6 && cave.FloorAt(At(1,0),8) == 7 &&
                    cave.FloorAt(At(-1,0),6) == 7 && float.IsPositiveInfinity(cave.Roof(At(1,-1))),
                    "asymmetric lip lost its continuous approach to daylight");
            Require(cave.Clip(At(0,-2),8,At(0,6),8,out float enter,out float exit) &&
                    Abs(enter-.25f) < .0001f && Abs(exit-.75f) < .0001f &&
                    cave.Clip(At(0,1),7,At(0,1),11,out enter,out exit) && Abs(exit-.75f) < .0001f &&
                    !cave.Clip(At(-1.9f,1),9.9f,At(-1.9f,2),9.9f,out _,out _),
                    "cavern sight crossed solid limestone or stopped before the lip");
        }

        sealed class Limestone : Yard, ILayeredIsland
        {
            public IslandAtlas Atlas { get; }
            internal readonly Cavern Cut;
            public Limestone(Point outward)
            {
                Point source = new Point(36,68);
                var lip = source+outward.Unit*4.15f;
                var site = new SiteRecord
                {
                    Kind = Feature.Cavern, Why = Cause.Dissolution, At = lip, Y = Sample(Frame.ToWorld(lip)).Y,
                    Direction = outward.Unit, Source = SurveyGrid.Index(source), Radius = 1.44f, Height = 2.46f
                };
                var cells = new LandCell[SurveyGrid.Count];
                cells[site.Source].Rock = Lithology.Limestone;
                cells[site.Source].Form = Landform.Cave;
                Atlas = new IslandAtlas(new LayerMap<LandCell>(cells,new[] {site}),null,null,
                    new LayerMap<AncientCell>(new AncientCell[SurveyGrid.Count]),null,null,null,
                    new LayerMap<TownCell>(new TownCell[SurveyGrid.Count]));
                Cut = new Cavern(site,Frame,Atlas.Land);
            }
        }

        static void HollowBank()
        {
            var island = new Limestone(new Point(-1,-1));
            Cavern cave = island.Cut;
            var art = new Workshop(island);
            var ground = art.Landscape().ToArray()[0];
            Chunk lining = art.WildGround().FirstOrDefault();
            Require(lining != null,"no fitted limestone lining");
            CheckMesh(ground);
            CheckMesh(lining);
            V PointAt(float x, float y, float z)
            {
                Point p = cave.Mouth+cave.Inward*z+cave.Inward.Right*x;
                return new V(p.X,cave.Floor+y,p.Z);
            }
            Require(Abs(BedHeight(ground,PointAt(0,0,.6f))-cave.Floor) < .001f &&
                    BedHeight(ground,PointAt(0,0,cave.Depth-.15f)) > cave.Floor+cave.Height,
                    "opening sealed or eroded the roof above the rear chamber");
            // An entering eye ray should see the far wall first. From inside
            // it must see daylight, a flat floor, both shoulders and a vault.
            float Cast(V origin, V ray)
            {
                float best = float.PositiveInfinity;
                foreach (var mesh in new[] {ground,lining})
                {
                    V P(int i) => At(mesh.Vertices[mesh.Indices[i]]);
                    for (int i = 0; i < mesh.Indices.Length; i += 3)
                    {
                        V a = P(i), b = P(i+1)-a, c = P(i+2)-a;
                        V u = V.Cross(ray,c), v = V.Cross(origin-a,b);
                        float area = V.Dot(b,u);
                        if (area <= 1e-8f) continue;
                        float s = V.Dot(origin-a,u), t = V.Dot(ray,v);
                        if (s < -1e-6f || t < -1e-6f || s+t > area+1e-6f) continue;
                        float length = V.Dot(c,v)/area;
                        if (length > .0001f) best = Min(best,length);
                    }
                }
                return best;
            }
            V along = new V(cave.Inward.X,0,cave.Inward.Z), across = new V(cave.Inward.Z,0,-cave.Inward.X);
            V eye = PointAt(0,1.55f,cave.Depth-.35f);
            Require(Abs(Cast(PointAt(0,1.55f,-.33f),along)-cave.Depth-.33f) < .001f &&
                    Cast(eye,-along) > cave.Depth && Abs(Cast(eye,-V.UnitY)-1.55f) < .001f &&
                    Abs(Cast(eye,V.UnitY)-(cave.Height-1.55f)) < .001f &&
                    Abs(Cast(eye,across)-cave.Reach(cave.Depth-.35f,true)) < .001f &&
                    Abs(Cast(eye,-across)-cave.Reach(cave.Depth-.35f,false)) < .001f,
                    "hidden face, unsupported section or missing stop in the cave");
        }
    }
}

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
    }
}

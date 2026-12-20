using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        readonly List<(V Root,V Normal,ulong Key,float Wet,float Length)> runners =
            new List<(V,V,ulong,float,float)>();

        // A cooler face retains water between showers. Water follows the
        // same crack through successive courses and colours its lower lip.
        float Seepage(Point at, V n, in Surface bed)
        {
            float north = new Point(n.X,n.Z).Dot(island.Frame.North);
            float shade = .5f+.5f*north*Sin(island.Climate.Latitude);
            return Rules.Clamp(.41f*bed.Moisture+.24f*island.Climate.Humidity+
                .11f*bed.Cover+.15f*bed.Flood+.16f*shade+.23f*Colony(at,.073f)-.68f*bed.Wear,0,1);
        }

        void IvyRoot(V root, V u, V n, ulong key, bool high)
        {
            if (stand != null) return;
            Point at = new Point(root.X,root.Z);
            if (WorkDistance(at) < 2.24f) return;
            Surface bed = island.Sample(at);
            float room = root.Y-Max(bed.Water,bed.Y)-.21f;
            if (room < .48f || bed.Wear > .52f) return;
            float wet = Seepage(at,n,bed);
            float pocket = Colony(at,.198f);
            float chance = (high ? .42f : .76f)*wet*Rules.Ease((pocket-.18f)*2.2f);
            if (Rules.Unit(key,1)*bond > chance) return;

            // Old stems split and run sideways before hanging free. Keep
            // the basal node continuous with its ledge and place every
            // succeeding shoot at an actual turn of the woody runner.
            float length = (high ? .84f+wet*2.27f : .49f+wet*.87f)*(.55f+Rules.Unit(key,2));
            int branches = high && pocket > .46f ? 2 : 1;
            for (int arm = 0; arm < branches; arm++)
            {
                ulong branch = Rules.Stream(key,(ulong)arm+3);
                float fall = Min(length*(arm == 0 ? 1 : .36f+.52f*Rules.Unit(branch,1)),room);
                float drift = (arm == 0 ? 1 : -1)*(.19f+.53f*Rules.Unit(branch,2));
                if (Rules.Unit(key,5) > .5f) drift = -drift;
                int count = 1+(int)(fall/.57f);
                V stem = root;
                for (int i = 0; i < count; i++)
                {
                    ulong id = Rules.Stream(branch,(ulong)i+4);
                    float t = i/(float)count;
                    float offset = drift*Rules.Ease((t+.12f)*1.65f)+.106f*Sin(12*t);
                    V knot = root+n*(.093f+.081f*Rules.Unit(id,1))+u*offset-Y*(fall*t);
                    V side = u*(.014f-.009f*t);
                    Panel(stem-side,stem+side,knot+side,knot-side,n+Y,0x3b3924,Matte,0x52633a);
                    float reach = Min(.81f*fall*(1-t),(.62f+.4f*Rules.Unit(id,2))*(1-.19f*t));
                    runners.Add((knot,n,id,wet,reach));
                    stem = knot;
                }
            }
        }

        // A narrow fan and occasional lateral spray share each anchored
        // node. Only the free end moves in the prevailing wind.
        internal Chunk Ivy()
        {
            foreach (var shoot in runners)
            {
                V n = shoot.Normal, u = V.Cross(n,Y);
                int first = vertices.Count;
                int leaf = Mix(0x87813a,0x174527,shoot.Wet);
                float turn = Rules.Unit(shoot.Key,5)-.5f;
                int count = Rules.Unit(shoot.Key,6) < .66f ? 2 : 1;
                for (int i = 0; i < count; i++)
                {
                    ulong key = Rules.Stream(shoot.Key,(ulong)i+14);
                    float length = shoot.Length*(.76f+.24f*Rules.Unit(key,1));
                    float spread = i == 0 ? .49f*turn : (turn > 0 ? -.62f : .62f);
                    V axis = -Y+u*spread+n*(.09f+.24f*Rules.Unit(key,3));
                    V side = (u-Y*spread*.86f+n*.084f)*(length*(.34f+.18f*Rules.Unit(key,4)));
                    V up = V.Normalize(V.Cross(side,axis));
                    V end = shoot.Root+axis*length;
                    int tips = Mix(leaf,0xacc155,.12f+.51f*Rules.Unit(key,5));
                    int a = Add(shoot.Root-side*.72f,up,Tint(leaf,.76f),Leaf);
                    Add(shoot.Root+side*.72f,up,leaf,Leaf);
                    Add(end+side,up,tips,Leaf);
                    Add(end-side,up,Tint(tips,.82f),Leaf);
                    Face(a,a+1,a+2); Face(a,a+2,a+3);
                }
                WeightCards(first,1,shoot.Length*.38f);
            }
            runners.Clear();
            foreach (var tuft in brush)
                Tussock(tuft.Foot,tuft.Up,tuft.Key,tuft.Vigour,tuft.Height,1);
            brush.Clear();
            return HasMesh ? TakeCards(true) : null;
        }
    }
}

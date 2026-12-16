using System.IO;
using Labyrinth.Contracts;
using static Labyrinth.Persistence.ArchiveFormat;

namespace Labyrinth.Persistence
{
    public sealed partial class SurveyField
    {
        internal void Write(BinaryWriter output, Point expectedCenter)
        {
            if (!center.Equals(expectedCenter)) throw new InvalidDataException("Misaligned port.");
            Place(output, pond);
            output.Write(pondY);
            output.Write(pondReach);
            foreach (var v in terrain)
            {
                output.Write(v.Natural);
                output.Write(v.Ground);
                output.Write(v.Soil);
                output.Write(v.Stage.HasValue);
                if (!v.Stage.HasValue) continue;
                output.Write(v.Stage.Value);
                output.Write(v.FlowX);
                output.Write(v.FlowZ);
            }
            foreach (float h in town) output.Write(h);
            output.Write(townWear);
            foreach (float h in court) output.Write(h);
            foreach (float h in yard) output.Write(h);
            output.Write(paths.Length);
            foreach (var path in paths)
            {
                Place(output, path.A);
                Place(output, path.B);
                output.Write(path.PressureA);
                output.Write(path.PressureB);
                output.Write(path.RadiusA);
                output.Write(path.RadiusB);
            }
        }

        internal static SurveyField Read(BinaryReader input, Point center)
        {
            Point pond = Place(input);
            float level = input.ReadSingle(), reach = input.ReadSingle();
            var terrain = new SurveyVertex[Vertices];
            for (int i = 0; i < terrain.Length; ++i)
            {
                float natural = input.ReadSingle(), ground = input.ReadSingle();
                uint soil = input.ReadUInt32();
                terrain[i] = Flag(input)
                    ? new SurveyVertex(natural, ground, soil, input.ReadSingle(), input.ReadInt16(), input.ReadInt16())
                    : new SurveyVertex(natural, ground, soil, null, 0, 0);
            }
            float[] Grid(int n)
            {
                var result = new float[n];
                for (int i = 0; i < n; ++i) result[i] = input.ReadSingle();
                return result;
            }
            var town = Grid(TownWidth * TownRows);
            var wear = Exact(input, town.Length);
            var court = Grid(CourtWidth * CourtRows);
            var yard = Grid(YardWidth * YardRows);
            int count = Count(input.ReadInt32(), 1, MaxPaths);
            var paths = new Footway[count];
            for (int i = 0; i < count; i++)
                paths[i] = new Footway(Place(input), Place(input), input.ReadSingle(), input.ReadSingle(),
                                       input.ReadSingle(), input.ReadSingle());
            return new SurveyField(center, pond, level, reach, terrain, town, wear, court, yard, paths);
        }
    }
}

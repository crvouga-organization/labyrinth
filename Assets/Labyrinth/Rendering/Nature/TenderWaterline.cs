using System;
using System.Numerics;
using Labyrinth.Art;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // Mount once from the same cutter that goes to the graphics card.
    // A row is a horizontal section through the clinker planks. The two
    // channels give the distances to port and starboard from the keel.
    // No map is changed as the boat moves: the sheet moves through it.
    internal static class TenderWaterline
    {
        // 15.625 mm between stations, 10 mm vertically, 1/240 m across.
        // LabyrinthFrame.hlsl reads the same axes in metres from the sole.
        public const int Stations = 384, Rows = 64;
        public const float Length = 6, Bottom = -.22f, Height = .64f, Scale = 240;
        // 25 mm lining plus up to 14 mm of overhanging lap. Cut through
        // the plank so neither a ribbon of sea nor a dry moat is exposed.
        const float Inset = .014f;

        public static byte[] Fit(IngredientLibrary art) => Fit(art.Load("flagship").Model("cutter").Geometry);

        public static byte[] Fit(Chunk hull)
        {
            var map = new byte[2 * Stations * Rows];
            District.CutterPlanks(hull,Project);
            float Along(float z) => (z / Length + .5f) * Stations - .5f;
            float Up(float y) => (y - Bottom) * (Rows / Height) - .5f;
            void Project(Vector3 a, Vector3 b, Vector3 c)
            {
                float low = Min(a.Y, Min(b.Y, c.Y)), high = Max(a.Y, Max(b.Y, c.Y));
                if (high < Bottom || low > Bottom + Height) return;
                int end = Math.Min(Stations - 1, (int)Floor(Along(Max(a.Z, Max(b.Z, c.Z)))));
                int start = Math.Max(0, (int)Ceiling(Along(Min(a.Z, Min(b.Z, c.Z)))));
                int top = Math.Min(Rows - 1, (int)Floor(Up(high)));
                float by = b.Y - a.Y, bz = b.Z - a.Z, cy = c.Y - a.Y, cz = c.Z - a.Z;
                float area = by * cz - bz * cy;
                if (Abs(area) < 1e-9f) return;
                for (int j = Math.Max(0, (int)Ceiling(Up(low))); j <= top; j++)
                for (int k = start; k <= end; k++)
                {
                    float y = Bottom + (j + .5f) * (Height / Rows) - a.Y;
                    float z = ((k + .5f) / Stations - .5f) * Length - a.Z;
                    float u = (y * cz - z * cy) / area, w = (z * by - y * bz) / area;
                    if (u < 0 || w < 0 || u + w > 1) continue;
                    float x = a.X + u * (b.X - a.X) + w * (c.X - a.X);
                    int index = 2 * (j * Stations + k);
                    map[index] = Math.Max(map[index], (byte)Min(255, Round(Max(0, -x - Inset) * Scale)));
                }
            }
            // The shut washboard is flat, outboard of the flared laps.
            for (int j = 0; j < Rows; j++)
            for (int k = 0; k < Stations; k++)
            {
                float y = Bottom + (j + .5f) * (Height / Rows);
                float z = ((k + .5f) / Stations - .5f) * Length;
                int index = 2 * (j * Stations + k);
                map[index + 1] = y >= Tender.HingeY && Abs(z) < Tender.Gap ?
                    (byte)Round(Tender.Hinge * Scale) : map[index];
            }
            return map;
        }
    }
}

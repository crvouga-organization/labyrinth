using System;
using System.Numerics;

namespace Labyrinth.Motion
{
    internal sealed partial class Tailor
    {
        // Trace the front of this particular person's shirt in pattern
        // coordinates. Rows run from waist to collar. Columns run away from
        // the centre front in either direction. Offsets are fractions of
        // stature, measured out from the folds already cut into the cloth.
        Vector3 Front(int bodice, int row, float column, float loft)
        {
            int side = column < 0 ? -1 : 1;
            float across = MathF.Abs(column);
            int left = (int)across;
            int At(int i) => bodice + row * ChestSides + (ChestSides + side * i) % ChestSides;
            var a = Vertices[At(left)].At;
            var b = Vertices[At(left + 1)].At;
            return Vector3.Lerp(a, b, across - left) + Vector3.UnitZ * (loft * h);
        }

        // Sew the base of the dome directly to the raised strip. Its
        // orientation and position follow the actual pleat in this jacket.
        void Button(int start, int row, int columns)
        {
            Stud(start + (row - 1) * columns + columns / 2, 0.0053f);
        }

        void Placket(int bodice, uint trim)
        {
            // The jacket opens under the right collar. Turn the two edges
            // back into the coat so the strip has depth at a grazing angle.
            int start = Vertices.Count;
            for (int row = 1; row <= 10; ++row)
            {
                float centre = row <= 6 ? -0.67f : row == 7 ? -0.58f : row == 8 ? -0.39f :
                               row == 9 ? 0.41f : 1.37f;
                float width = row <= 6 ? 0.4f : 0.46f;
                for (int i = 0; i < 5; ++i)
                {
                    float edge = i switch { 0 => -0.95f, 1 => -1, 2 => 0, 3 => 1, _ => 0.95f };
                    float loft = i == 2 ? 0.006f : i == 0 || i == 4 ? -0.002f : 0.004f;
                    var at = Front(bodice, row, centre + edge * width, loft);
                    uint tint = Tone(trim, i == 2 ? 1.055f : i == 1 ? 0.94f : i == 3 ? 0.78f : 0.63f);
                    Vertices.Add(new Sample(at, default, tint, Cloth, Bone.Chest));
                }
            }
            Surface(start, 5, 10);
            Button(start, 3, 5);
            Button(start, 6, 5);
            Button(start, 8, 5);
        }

        static float Opening(int row) => row switch
        {
            6 => 0.42f, 7 => 0.86f, 8 => 1.22f, 9 => 1.58f, 10 => 1.76f, _ => 0.32f
        };

        void Waistcoat(int bodice, uint linen, uint shade)
        {
            int start = Vertices.Count;
            for (int row = 1; row <= 10; ++row)
            for (int i = -3; i <= 3; ++i)
            {
                float across = i / 3f;
                float roll = MathF.Abs(across);
                var p = Front(bodice, row, across * Opening(row), 0.006f - 0.003f * roll);
                uint tint = Tone(linen, (i == 0 ? 0.96f : 1.05f) - 0.28f * roll * roll);
                Vertices.Add(new Sample(p, default, tint, Cloth, Bone.Chest));
            }
            Surface(start, 7, 10);
            Button(start, 3, 7);
            Button(start, 5, 7);
            Button(start, 7, 7);
            for (int side = -1; side <= 1; side += 2)
            {
                // Raised lapel with a return at the opening and a shadow
                // along the outer seam where the layers meet.
                start = Vertices.Count;
                for (int row = 1; row <= 10; ++row)
                for (int i = 0; i < 4; ++i)
                {
                    float ease = row < 6 ? 0.36f : row == 9 ? 0.53f : 0.72f;
                    float edge = i switch { 0 => 0, 1 => -0.09f, 2 => 0.61f, _ => 1 };
                    float loft = i switch { 0 => 0, 1 => 0.010f, 2 => 0.006f, _ => -0.001f };
                    var p = Front(bodice, row, side * (Opening(row) + edge * ease), loft);
                    uint tint = Tone(shade, i == 1 ? 1.07f : i == 2 ? 0.93f : 0.72f);
                    Vertices.Add(new Sample(p, default, tint, Cloth, Bone.Chest));
                }
                Surface(start, 4, 10, facing: side);

                // A turned linen collar folds over each lapel. Taper to an
                // edge rather than a point, so the stitching stays behind it.
                start = Vertices.Count;
                for (int row = 8; row <= 11; ++row)
                for (int i = 0; i < 4; ++i)
                {
                    float inner = row == 8 ? 0.88f : row == 9 ? 0.49f : 0.19f;
                    float outer = row == 8 ? 1.09f : row == 9 ? 1.42f : row == 10 ? 1.91f : 2.55f;
                    float t = i / 3f;
                    float loft = row == 11 ? 0.003f : i == 0 || i == 3 ? 0.011f : 0.016f;
                    var p = Front(bodice, row, side * (inner + t * (outer - inner)), loft);
                    uint tint = Tone(linen, i == 3 || row == 8 ? 0.86f : 1.02f);
                    Vertices.Add(new Sample(p, default, tint, Cloth, Bone.Chest));
                }
                Surface(start, 4, 4, facing: side);
            }
        }
    }
}

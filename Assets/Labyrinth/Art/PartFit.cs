using System;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // The scaled local axes form a positive frame. Their cofactors give
        // the inverse transpose up to a common factor removed by Normalize.
        // Keep all indexed seams and per-corner materials in the current batch.
        void Place(IngredientModel part, V pivot, V x, V y, V z,
                   int wash = 0, float amount = 0, int paint = -1)
        {
            V nx = V.Cross(y,z), ny = V.Cross(z,x), nz = V.Cross(x,y);
            if (!(V.Dot(x,nx) > 0)) throw new ArgumentException("Invalid part frame.");
            int start = vertices.Count;
            int previous = -1, color = 0;
            foreach (ref readonly var v in part.Geometry.Vertices.AsSpan())
            {
                V p = x*v.X + y*v.Y + z*v.Z;
                V n = V.Normalize(nx*v.NX + ny*v.NY + nz*v.NZ);
                int rgb = (int)(v.R*255+.5f) << 16 | (int)(v.G*255+.5f) << 8 | (int)(v.B*255+.5f);
                // Adjacent corners often share the same dye, even at a
                // normal seam. Keep the last mix local to this placement.
                if (rgb != previous)
                {
                    previous = rgb;
                    color = paint >= 0 ? Painted(rgb,paint) : rgb;
                    if (amount > 0) color = Mix(color,wash,amount);
                }
                Add(pivot+p,n,color,(int)v.Material);
            }
            foreach (int i in part.Geometry.Indices) indices.Add(start+i);
        }

        // The workshop bakes pine shutters and red stripes. Change only those
        // dyes and their shaded edges, preserving linen, glazing and joinery.
        static int Painted(int rgb, int paint)
        {
            if (rgb == Pine || rgb == Red) return paint;
            if (rgb == Tint(Red,.86f)) return Tint(paint,.86f);
            // Faded and stained cloth carries the dye at any strength.
            float strength = (rgb >> 16)/(float)(Red >> 16);
            if (strength < 1 && Math.Abs((rgb >> 8 & 255)-(Red >> 8 & 255)*strength) <= 1 &&
                Math.Abs((rgb & 255)-(Red & 255)*strength) <= 1) return Tint(paint,strength);
            if (rgb > Pine) return rgb;
            if (rgb == Tint(Pine,.83f)) return Tint(paint,.83f);
            if (rgb == Tint(Pine,.87f)) return Tint(paint,.87f);
            if (rgb == Tint(Pine,.78f)) return Tint(paint,.78f);
            if (rgb == Tint(Pine,.697f)) return Tint(paint,.697f);
            if (rgb == Tint(Tint(Pine,.78f),.87f)) return Tint(Tint(paint,.78f),.87f);
            if (rgb == Tint(Tint(Pine,.697f),.87f)) return Tint(Tint(paint,.697f),.87f);
            return rgb;
        }
    }
}

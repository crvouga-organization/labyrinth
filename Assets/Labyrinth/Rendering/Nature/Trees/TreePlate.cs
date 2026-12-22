using System;
using Labyrinth.Contracts;
using V = System.Numerics.Vector3;

namespace Labyrinth.Rendering
{
    // A picture of a tree or a bough, drawn without a graphics card, so that
    // the game and the offline studio make the same plate.
    internal sealed class TreePlate
    {
        readonly int wide, tall;
        readonly float[] deep, sky, thin;
        readonly V[] color, normal;
        readonly LeafSheet sheet;
        static readonly V[] Barks = { new V(.36f, .33f, .27f), new V(.42f, .34f, .28f), new V(.45f, .45f, .41f) };

        public TreePlate(LeafSheet sheet, int wide, int tall)
        {
            this.sheet = sheet; this.wide = wide; this.tall = tall;
            deep = new float[wide * tall]; sky = new float[wide * tall]; thin = new float[wide * tall];
            color = new V[wide * tall]; normal = new V[wide * tall];
        }

        // Look along ahead at a box of the given half width and height range.
        public void Draw(TreeShape shape, V right, V up, V ahead, V centre, float halfWide, float halfTall)
        {
            Array.Fill(deep, float.MaxValue);
            var at = new V[shape.Corners.Count];
            for (int i = 0; i < at.Length; i++)
            {
                V d = shape.Corners[i].Position - centre;
                at[i] = new V((V.Dot(d, right) / halfWide * .5f + .5f) * wide, (V.Dot(d, up) / halfTall * .5f + .5f) * tall, V.Dot(d, ahead));
            }
            for (int f = 0; f < shape.Faces.Count; f += 3)
            {
                int ia = shape.Faces[f], ib = shape.Faces[f + 1], ic = shape.Faces[f + 2];
                V a = at[ia], b = at[ib], c = at[ic];
                float area = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
                if (MathF.Abs(area) < 1e-6f) continue;
                TreeCorner ca = shape.Corners[ia], cb = shape.Corners[ib], cc = shape.Corners[ic];
                int slice = ca.Slice - 1;
                byte[] light = slice < 0 ? null : sheet.Light[slice], lie = slice < 0 ? null : sheet.Lie[slice];
                if (slice >= 0 && light == null) continue;
                V bark = slice < 0 ? Barks[ca.Skin == 24 ? 1 : ca.Skin == 25 ? 2 : 0] : default;
                int x0 = Math.Max(0, (int)MathF.Min(a.X, MathF.Min(b.X, c.X))), x1 = Math.Min(wide - 1, (int)MathF.Max(a.X, MathF.Max(b.X, c.X)) + 1);
                int y0 = Math.Max(0, (int)MathF.Min(a.Y, MathF.Min(b.Y, c.Y))), y1 = Math.Min(tall - 1, (int)MathF.Max(a.Y, MathF.Max(b.Y, c.Y)) + 1);
                float over = 1 / area;
                float r1 = (c.Y - a.Y) * over, r2 = -(b.Y - a.Y) * over;
                for (int y = y0; y <= y1; y++)
                {
                    float px = x0 - .5f - a.X, py = y + .5f - a.Y;
                    float w1 = px * r1 - py * (c.X - a.X) * over, w2 = py * (b.X - a.X) * over + px * r2;
                    for (int x = x0; x <= x1; x++)
                    {
                        w1 += r1; w2 += r2;
                        float w0 = 1 - w1 - w2;
                        if (w0 < 0 || w1 < 0 || w2 < 0) continue;
                        float z = a.Z * w0 + b.Z * w1 + c.Z * w2;
                        int i = y * wide + x;
                        if (z >= deep[i]) continue;
                        V n = ca.Normal * w0 + cb.Normal * w1 + cc.Normal * w2;
                        float open = (ca.Sky * w0 + cb.Sky * w1 + cc.Sky * w2) / 255;
                        if (slice < 0) { deep[i] = z; color[i] = bark; normal[i] = n; sky[i] = open; thin[i] = 0; continue; }
                        float u = (ca.U * w0 + cb.U * w1 + cc.U * w2) / 65535, v = (ca.W * w0 + cb.W * w1 + cc.W * w2) / 65535;
                        int q = 4 * (Math.Clamp((int)(v * LeafSheet.Size), 0, LeafSheet.Size - 1) * LeafSheet.Size + Math.Clamp((int)(u * LeafSheet.Size), 0, LeafSheet.Size - 1));
                        if (light[q + 3] < 110) continue;
                        deep[i] = z;
                        color[i] = new V(light[q], light[q + 1], light[q + 2]) / 255;
                        normal[i] = n + right * ((lie[q] / 255f - .5f) * 1.1f) + up * ((lie[q + 1] / 255f - .5f) * 1.1f);
                        sky[i] = open * lie[q + 3] / 255;
                        thin[i] = lie[q + 2] / 255f;
                    }
                }
            }
        }

        // Average down into one cell of a larger sheet.
        public void Into(byte[] light, byte[] lie, int stride, int left, int low, int cellWide, int cellTall, V right, V up, float shade)
        {
            int kx = wide / cellWide, ky = tall / cellTall;
            for (int y = 0; y < cellTall; y++)
                for (int x = 0; x < cellWide; x++)
                {
                    V c = default, n = default; float s = 0, t = 0; int hit = 0;
                    for (int j = 0; j < ky; j++)
                        for (int i = 0; i < kx; i++)
                        {
                            int q = (y * ky + j) * wide + x * kx + i;
                            if (deep[q] == float.MaxValue) continue;
                            hit++; c += color[q] * (1 - shade + shade * sky[q]); n += normal[q]; s += sky[q]; t += thin[q];
                        }
                    if (hit == 0) { LeafSheet.Store(light, lie, (low + y) * stride + left + x, default, 0, default, 0, 1); continue; }
                    n = n.LengthSquared() > 1e-6f ? V.Normalize(n) : up;
                    LeafSheet.Store(light, lie, (low + y) * stride + left + x, c / hit, hit / (float)(kx * ky), new System.Numerics.Vector2(V.Dot(n, right), V.Dot(n, up)), t / hit, s / hit);
                }
        }
    }
}

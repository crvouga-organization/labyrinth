using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Labyrinth.Motion
{
    // Each sheet shares one material and one small texture of bones, a row
    // each. The vertex shader does the skinning. On a single browser thread
    // forty people would cost milliseconds to skin, and this one upload a
    // frame does not. Texel fetches in a vertex shader are core WebGL 2.
    public sealed class Crowd : IDisposable
    {
        // Three texels a bone, one for the clothes and one for the
        // origin in metres. Individual renderers already place their root.
        // Apply uploads every row, including empty ones. Start with 97 KiB
        // and grow only when another body or pair of sleeves needs a row.
        const int Wide = Figure.Bones * 3 + 2, First = 32, Most = 256;
        static readonly int Bones = Shader.PropertyToID("_Bones");

        internal static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord3, VertexAttributeFormat.UNorm8, 4)
        };

        internal readonly Material Material;
        readonly Stack<int> free = new Stack<int>();
        readonly List<CrowdGroup> groups = new List<CrowdGroup>();
        FigureCorner[] corners = Array.Empty<FigureCorner>();
        ushort[] indices = Array.Empty<ushort>();
        Texture2D sheet;
        Crowd overflow;
        int rows, next;
        bool written;

        // Light, air and rain are the frame's own. See LabyrinthFrame.hlsl.
        public Crowd()
        {
            var shader = Resources.Load<Shader>("LabyrinthPeople");
            if (!shader || !shader.isSupported) throw new InvalidOperationException("The shader for people is missing.");
            Material = new Material(shader) { name = "People", hideFlags = HideFlags.DontSave };
            Sheet(First);
        }

        void Sheet(int count)
        {
            var fresh = new Texture2D(Wide, count, TextureFormat.RGBAFloat, false, true)
            {
                name = "Bones", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave
            };
            var to = fresh.GetRawTextureData<float>();
            for (int i = 0; i < to.Length; i++) to[i] = 0;
            if (sheet)
            {
                NativeArray<float>.Copy(sheet.GetRawTextureData<float>(), 0, to, 0, rows * Wide * 4);
                Object.Destroy(sheet);
            }
            sheet = fresh;
            rows = count;
            written = true;
            Material.SetTexture(Bones, sheet);
        }

        // The row number is a byte in every dressed corner. The private
        // tenfold town can fill a whole texture. Keep both the body and
        // sleeves on one sheet, with its own material and distant groups.
        internal Crowd Take(bool sleeves, out int body, out int arms)
        {
            Crowd page = this;
            int need = sleeves ? 2 : 1;
            while (Most - page.next + page.free.Count < need)
                page = page.overflow ??= new Crowd();
            body = page.Take();
            arms = sleeves ? page.Take() : -1;
            return page;
        }

        int Take()
        {
            if (free.Count > 0) return free.Pop();
            if (next == Most) throw new InvalidOperationException("Too many people to draw.");
            if (next == rows) Sheet(rows * 2);
            return next++;
        }

        internal void Return(int row) => free.Push(row);

        internal CrowdGroup Join(Outfit outfit, int row, System.Numerics.Vector3 at)
        {
            var cut = outfit.Levels[Figure.Levels - 1];
            CrowdGroup found = null;
            foreach (var group in groups)
                if (group.Figures.Fits(cut, at))
                {
                    found = group;
                    if (group.Figures.Count != 0) break;
                }
            if (found == null) groups.Add(found = new CrowdGroup(Material));
            found.Figures.Add(cut, row, at, outfit.Shape.DrawSize);
            return found;
        }

        internal void Origin(int row, System.Numerics.Vector3 at)
        {
            var to = sheet.GetRawTextureData<float>();
            int i = ((row + 1) * Wide - 1) * 4;
            to[i] = at.X;
            to[i + 1] = at.Y;
            to[i + 2] = at.Z;
            written = true;
        }

        internal void Write(int row, float[] bones, float waterline, float soaked, float hide, float tall)
        {
            var to = sheet.GetRawTextureData<float>();
            int at = row * Wide * 4;
            NativeArray<float>.Copy(bones, 0, to, at, bones.Length);
            at += bones.Length;
            to[at] = waterline;
            to[at + 1] = soaked;
            to[at + 2] = hide;
            to[at + 3] = tall;
            written = true;
        }

        // Once a frame, after everybody has moved.
        public void Upload()
        {
            overflow?.Upload();
            foreach (var group in groups) group.Upload(ref corners, ref indices);
            if (!written) return;
            written = false;
            sheet.Apply(false, false);
        }

        public void Dispose()
        {
            overflow?.Dispose();
            overflow = null;
            foreach (var group in groups) group.Dispose();
            groups.Clear();
            if (sheet) Object.Destroy(sheet);
            if (Material) Object.Destroy(Material);
        }
    }
}

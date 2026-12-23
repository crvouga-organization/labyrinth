using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Labyrinth.Motion
{
    // Everybody shares one material and one small texture of bones, a row
    // each. The vertex shader does the skinning. On a single browser thread
    // forty people would cost milliseconds to skin, and this one upload a
    // frame does not. Texel fetches in a vertex shader are core WebGL 2.
    public sealed class Crowd : IDisposable
    {
        // Three texels a bone and one for the state of the clothes.
        const int Wide = Figure.Bones * 3 + 1, First = 64, Most = 256;
        static readonly int Bones = Shader.PropertyToID("_Bones");

        public static readonly VertexAttributeDescriptor[] Layout =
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
        Texture2D sheet;
        int rows, next;
        bool written;

        // Light, air and rain are the frame's own. See LabyrinthFrame.hlsl.
        public Crowd()
        {
            Material = Skin();
            Sheet(First);
        }

        public static Material Skin()
        {
            var shader = Resources.Load<Shader>("LabyrinthPeople");
            if (!shader || !shader.isSupported) throw new InvalidOperationException("The shader for people is missing.");
            return new Material(shader) { name = "People", hideFlags = HideFlags.DontSave };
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

        internal int Take()
        {
            if (free.Count > 0) return free.Pop();
            if (next == Most) throw new InvalidOperationException("Too many people to draw.");
            if (next == rows) Sheet(rows * 2);
            return next++;
        }

        internal void Return(int row) => free.Push(row);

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
            if (!written) return;
            written = false;
            sheet.Apply(false, false);
        }

        public void Dispose()
        {
            if (sheet) Object.Destroy(sheet);
            if (Material) Object.Destroy(Material);
        }
    }
}

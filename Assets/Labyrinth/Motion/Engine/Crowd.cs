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
        static readonly int Bones = Shader.PropertyToID("_Bones"), Clouds = Shader.PropertyToID("_Clouds");
        static readonly int Horizon = Shader.PropertyToID("_HorizonFade");
        static readonly int[] Sky =
        {
            Shader.PropertyToID("_SkySun"), Shader.PropertyToID("_Weather"), Shader.PropertyToID("_Air"), Shader.PropertyToID("_CloudDeck")
        };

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
        readonly Material light;
        readonly Stack<int> free = new Stack<int>();
        Texture2D sheet;
        int rows, next;
        bool written;

        // `light` is any surface of the island. People stand in the same day.
        public Crowd(Material light)
        {
            var shader = Resources.Load<Shader>("LabyrinthPeople");
            if (!shader || !shader.isSupported) throw new InvalidOperationException("The shader for people is missing.");
            this.light = light ? light : throw new ArgumentNullException(nameof(light));
            Material = new Material(shader) { name = "People", hideFlags = HideFlags.DontSave };
            Material.SetTexture(Clouds, light.GetTexture(Clouds));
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

        internal int Take()
        {
            if (free.Count > 0) return free.Pop();
            if (next == Most) throw new InvalidOperationException("Too many people to draw.");
            if (next == rows) Sheet(rows * 2);
            return next++;
        }

        internal void Return(int row) => free.Push(row);

        internal void Write(int row, float[] bones, float waterline, float soaked)
        {
            var to = sheet.GetRawTextureData<float>();
            int at = row * Wide * 4;
            NativeArray<float>.Copy(bones, 0, to, at, bones.Length);
            at += bones.Length;
            to[at] = waterline;
            to[at + 1] = soaked;
            to[at + 2] = light.GetFloat(Horizon);
            written = true;
        }

        // Once a frame, after everybody has moved.
        public void Upload()
        {
            foreach (int id in Sky) Material.SetVector(id, light.GetVector(id));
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

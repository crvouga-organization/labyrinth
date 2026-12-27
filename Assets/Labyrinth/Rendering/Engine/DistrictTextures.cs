using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Labyrinth.Rendering
{
    // The small field of contact shade under whatever stands or lies nearby,
    // repainted in play. Every scan is shared and lives in ScanTextures.
    internal sealed class DistrictTextures : IDisposable
    {
        static readonly int Feet = Shader.PropertyToID("_Contacts");
        static readonly int FeetMap = Shader.PropertyToID("_ContactMap");
        readonly Texture2D contacts;

        public DistrictTextures(Material surface)
        {
            contacts = new Texture2D(ContactShade.Size, ContactShade.Size, TextureFormat.RGBA32, false, true)
            {
                name = "Contact shade", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
            surface.SetTexture(Feet, contacts);
        }

        Vector4 previous;
        public void ShowContacts(Material[] surfaces, ContactShade field)
        {
            var map = Vector4.zero;
            if (field.Occupied)
            {
                var low = field.Origin;
                contacts.SetPixelData(field.Rgba, 0);
                contacts.Apply(updateMipmaps: false);
                map = new Vector4(low.X, low.Y, low.Z, 1 / ContactShade.Span);
            }
            if (previous.Equals(map)) return;
            foreach (var surface in surfaces) surface.SetVector(FeetMap, map);
            previous = map;
        }

        public void Dispose()
        {
            if (contacts) Object.Destroy(contacts);
        }
    }
}

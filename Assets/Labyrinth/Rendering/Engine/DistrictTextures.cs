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

        public void ShowContacts(Material surface, Material plain, ContactShade field)
        {
            if (!field.Occupied)
            {
                surface.SetVector(FeetMap, Vector4.zero);
                plain.SetVector(FeetMap, Vector4.zero);
                return;
            }
            var low = field.Origin;
            contacts.SetPixelData(field.Rgba, 0);
            contacts.Apply(updateMipmaps: false);
            var map = new Vector4(low.X, low.Y, low.Z, 1 / ContactShade.Span);
            surface.SetVector(FeetMap, map);
            plain.SetVector(FeetMap, map);
        }

        public void Dispose()
        {
            if (contacts) Object.Destroy(contacts);
        }
    }
}

using System;
using Labyrinth.Art;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Labyrinth.Rendering
{
    // Swatches of everything built, owned by one mounted district. Only the
    // small contact field is repainted in play.
    internal sealed class DistrictTextures : IDisposable
    {
        static readonly int Glazes = Shader.PropertyToID("_Glazes");
        static readonly int Roughness = Shader.PropertyToID("_GlazeRoughness");
        static readonly int Pigments = Shader.PropertyToID("_Pigments");
        static readonly int Cutouts = Shader.PropertyToID("_Cutouts");
        static readonly int Feet = Shader.PropertyToID("_Contacts");
        static readonly int FeetMap = Shader.PropertyToID("_ContactMap");
        readonly Texture2DArray glazes;
        readonly Texture2D pigments, cutouts, contacts;

        public DistrictTextures(in DistrictTiles tiles, Material surface)
        {
            if (!surface.HasProperty(Glazes) || !surface.HasProperty(Roughness) || !surface.HasProperty(Pigments) ||
                !surface.HasProperty(Cutouts))
                throw new InvalidOperationException("Missing district texture bindings.");
            try
            {
                glazes = new Texture2DArray(DistrictTiles.GlazeSize, DistrictTiles.GlazeSize, tiles.Glazes.Length,
                    TextureFormat.RGBA32, mipChain: true, linear: true);
                glazes.name = "District surfaces and waves";
                glazes.wrapMode = TextureWrapMode.Repeat;
                glazes.filterMode = FilterMode.Trilinear;
                glazes.anisoLevel = 2;
                for (int slice = 0; slice < tiles.Glazes.Length; ++slice)
                    glazes.SetPixelData(tiles.Glazes[slice].Rgba, 0, slice);
                glazes.Apply(updateMipmaps: true, makeNoLongerReadable: true);

                pigments = Upload(tiles.Wetness, false, false);
                cutouts = Upload(tiles.Cutouts, false, true);
                contacts = new Texture2D(ContactShade.Size, ContactShade.Size, TextureFormat.RGBA32, false, true)
                {
                    name = "Contact shade", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
                };
                surface.SetTexture(Feet, contacts);
                var mean = tiles.MeanRoughness;
                surface.SetVector(Roughness, new Vector4(mean.X, mean.Y, mean.Z, 0));
                surface.SetTexture(Glazes, glazes);
                surface.SetTexture(Pigments, pigments);
                surface.SetTexture(Cutouts, cutouts);
            }
            catch
            {
                Dispose();
                throw;
            }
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

        static Texture2D Upload(IngredientTile tile, bool repeat, bool mips)
        {
            // The wetness ramp has a distinct dye in each row. It must never
            // pick up the next row through a coarse mip or wrap at saturation.
            var texture = new Texture2D(tile.Width, tile.Height, TextureFormat.RGBA32, mips, tile.Linear);
            try
            {
                texture.name = tile.Name;
                texture.wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                texture.filterMode = mips ? FilterMode.Trilinear : FilterMode.Bilinear;
                texture.SetPixelData(tile.Rgba, 0);
                texture.Apply(updateMipmaps: mips, makeNoLongerReadable: true);
                return texture;
            }
            catch
            {
                Object.Destroy(texture);
                throw;
            }
        }

        public void Dispose()
        {
            if (glazes) Object.Destroy(glazes);
            if (pigments) Object.Destroy(pigments);
            if (cutouts) Object.Destroy(cutouts);
            if (contacts) Object.Destroy(contacts);
        }
    }
}

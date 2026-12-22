using System;
using System.Collections.Generic;
using Labyrinth.Art;
using Labyrinth.Contracts;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Labyrinth.Rendering
{
    // Owned by one mounted district. The sky, water and land all see the same
    // cloud mass. Only the small contact field is repainted in play.
    internal sealed class DistrictTextures : IDisposable
    {
        static readonly int Glazes = Shader.PropertyToID("_Glazes");
        static readonly int Roughness = Shader.PropertyToID("_GlazeRoughness");
        static readonly int Pigments = Shader.PropertyToID("_Pigments");
        static readonly int Clouds = Shader.PropertyToID("_Clouds");
        static readonly int Cutouts = Shader.PropertyToID("_Cutouts");
        static readonly int Cover = Shader.PropertyToID("_GroundCover");
        static readonly int Map = Shader.PropertyToID("_GroundMap");
        static readonly int Feet = Shader.PropertyToID("_Contacts");
        static readonly int FeetMap = Shader.PropertyToID("_ContactMap");
        static readonly int Coast = Shader.PropertyToID("_Coast");
        static readonly int Projection = Shader.PropertyToID("_CoastMap");
        readonly Texture2DArray glazes;
        readonly Texture2D pigments, clouds, cutouts, cover, coast, contacts;

        public DistrictTextures(in DistrictTiles tiles, Material surface, Material sky, IIsland island,
                                IReadOnlyList<Chunk> prepared)
        {
            if (!surface.HasProperty(Glazes) || !surface.HasProperty(Roughness) || !surface.HasProperty(Pigments) ||
                !surface.HasProperty(Clouds) || !sky.HasProperty(Clouds) || !surface.HasProperty(Cutouts) ||
                !surface.HasProperty(Cover) || !surface.HasProperty(Map) ||
                !surface.HasProperty(Coast) || !surface.HasProperty(Projection))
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
                clouds = Upload(tiles.Clouds, true, true);
                cutouts = Upload(tiles.Cutouts, false, true);
                var field = DistrictShade.Fit(island, prepared);
                cover = new Texture2D(DistrictShade.Size, DistrictShade.Size, TextureFormat.R8, false, true);
                cover.name = "Ground shelter";
                cover.wrapMode = TextureWrapMode.Clamp;
                cover.filterMode = FilterMode.Bilinear;
                cover.SetPixelData(field.Cover, 0);
                cover.Apply(updateMipmaps: false, makeNoLongerReadable: true);
                surface.SetTexture(Cover, cover);
                surface.SetVector(Map, new Vector4(field.Scale.X, field.Scale.Z, field.Offset.X, field.Offset.Z));
                var bank = DistrictCoast.Fit(prepared);
                coast = new Texture2D(DistrictCoast.Size, DistrictCoast.Size, TextureFormat.RGBA32, false, true);
                coast.name = "Coast relief";
                coast.wrapMode = TextureWrapMode.Clamp;
                coast.filterMode = FilterMode.Bilinear;
                coast.SetPixelData(bank.Rgba, 0);
                coast.Apply(updateMipmaps: false, makeNoLongerReadable: true);
                surface.SetTexture(Coast, coast);
                surface.SetVector(Projection, new Vector4(bank.Scale.X, bank.Scale.Z, bank.Offset.X, bank.Offset.Z));
                contacts = new Texture2D(ContactShade.Size, ContactShade.Size, TextureFormat.RGBA32, false, true)
                {
                    name = "Contact shade", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
                };
                surface.SetTexture(Feet, contacts);
                var mean = tiles.MeanRoughness;
                surface.SetVector(Roughness, new Vector4(mean.X, mean.Y, mean.Z, 0));
                surface.SetTexture(Glazes, glazes);
                surface.SetTexture(Pigments, pigments);
                surface.SetTexture(Clouds, clouds);
                surface.SetTexture(Cutouts, cutouts);
                sky.SetTexture(Clouds, clouds);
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
            if (clouds) Object.Destroy(clouds);
            if (cutouts) Object.Destroy(cutouts);
            if (cover) Object.Destroy(cover);
            if (coast) Object.Destroy(coast);
            if (contacts) Object.Destroy(contacts);
        }
    }
}

using System;
using Labyrinth.Art;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Labyrinth.Rendering
{
    // Owned by one mounted district. The sky, water and land all see the same
    // cloud mass. Only the weather uniforms change during play.
    internal sealed class DistrictTextures : IDisposable
    {
        static readonly int Glazes = Shader.PropertyToID("_Glazes");
        static readonly int Roughness = Shader.PropertyToID("_GlazeRoughness");
        static readonly int Pigments = Shader.PropertyToID("_Pigments");
        static readonly int Clouds = Shader.PropertyToID("_Clouds");
        readonly Texture2DArray glazes;
        readonly Texture2D pigments, clouds;

        public DistrictTextures(in DistrictTiles tiles, Material surface, Material sky)
        {
            if (!surface.HasProperty(Glazes) || !surface.HasProperty(Roughness) || !surface.HasProperty(Pigments) ||
                !surface.HasProperty(Clouds) || !sky.HasProperty(Clouds))
                throw new InvalidOperationException("Missing district texture bindings.");
            try
            {
                glazes = new Texture2DArray(DistrictTiles.GlazeSize, DistrictTiles.GlazeSize, 3,
                    TextureFormat.RGBA32, mipChain: true, linear: true);
                glazes.name = "Stone, timber and linen";
                glazes.wrapMode = TextureWrapMode.Repeat;
                glazes.filterMode = FilterMode.Trilinear;
                glazes.anisoLevel = 2;
                glazes.SetPixelData(tiles.Stone.Rgba, 0, 0);
                glazes.SetPixelData(tiles.Timber.Rgba, 0, 1);
                glazes.SetPixelData(tiles.Linen.Rgba, 0, 2);
                glazes.Apply(updateMipmaps: true, makeNoLongerReadable: true);

                pigments = Upload(tiles.Wetness, false);
                clouds = Upload(tiles.Clouds, true);
                var mean = tiles.MeanRoughness;
                surface.SetVector(Roughness, new Vector4(mean.X, mean.Y, mean.Z, 0));
                surface.SetTexture(Glazes, glazes);
                surface.SetTexture(Pigments, pigments);
                surface.SetTexture(Clouds, clouds);
                sky.SetTexture(Clouds, clouds);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        static Texture2D Upload(IngredientTile tile, bool repeat)
        {
            // The wetness ramp has a distinct dye in each row. It must never
            // pick up the next row through a coarse mip or wrap at saturation.
            var texture = new Texture2D(tile.Width, tile.Height, TextureFormat.RGBA32, repeat, tile.Linear);
            try
            {
                texture.name = tile.Name;
                texture.wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                texture.filterMode = repeat ? FilterMode.Trilinear : FilterMode.Bilinear;
                texture.SetPixelData(tile.Rgba, 0);
                texture.Apply(updateMipmaps: repeat, makeNoLongerReadable: true);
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
        }
    }
}

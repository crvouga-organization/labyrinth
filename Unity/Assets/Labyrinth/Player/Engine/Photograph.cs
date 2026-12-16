using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Labyrinth.Player
{
    internal static class Photograph
    {
        public static IEnumerator Capture(PhotoRoll roll, RenderTexture offscreen)
        {
            yield return new WaitForEndOfFrame();
            int width = offscreen ? offscreen.width : Screen.width;
            int height = offscreen ? offscreen.height : Screen.height;
            RenderTexture copy = null;
            try
            {
                copy = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32);
                if (offscreen) Graphics.Blit(offscreen, copy);
                else ScreenCapture.CaptureScreenshotIntoRenderTexture(copy);
                if (SystemInfo.supportsAsyncGPUReadback)
                {
                    AsyncGPUReadback.Request(copy, 0, TextureFormat.RGBA32, result =>
                    {
                        try
                        {
                            if (result.hasError) roll.Failed();
                            else Encode(roll, result.GetData<byte>().ToArray(), width, height);
                        }
                        catch (Exception) { roll.Failed(); }
                        finally { Object.Destroy(copy); }
                    });
                    yield break;
                }
                // Only the read itself is synchronous on devices without async readback.
                var active = RenderTexture.active;
                var pixels = new Texture2D(width, height, TextureFormat.RGBA32, false);
                try
                {
                    RenderTexture.active = copy;
                    pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
                    Encode(roll, pixels.GetRawTextureData(), width, height);
                }
                finally
                {
                    RenderTexture.active = active;
                    Object.Destroy(pixels);
                }
            }
            catch (Exception) { roll.Failed(); }
            Object.Destroy(copy);
        }

        static void Encode(PhotoRoll roll, byte[] rgba, int width, int height) =>
            _ = roll.Save(() => ImageConversion.EncodeArrayToPNG(rgba, GraphicsFormat.R8G8B8A8_UNorm,
                (uint)width, (uint)height));
    }
}

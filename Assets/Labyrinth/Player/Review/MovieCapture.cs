#if LABYRINTH_VALIDATION && !UNITY_EDITOR
using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Threading;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Labyrinth.Player.Review
{
    // Compress actual game frames on workers. Do not advance the game clock
    // for capture. Keep requests bounded even if storage falls behind.
    internal sealed class MovieCapture : IDisposable
    {
        readonly string directory;
        readonly int width, height;
        readonly ConcurrentQueue<byte[]> available = new ConcurrentQueue<byte[]>();
        readonly RenderTexture screen;
        int pending, failed;

        internal MovieCapture(string output, Camera camera)
        {
            if (!SystemInfo.supportsAsyncGPUReadback)
                throw new InvalidOperationException("This graphics device cannot record frames asynchronously.");
            width = camera.pixelWidth;
            height = camera.pixelHeight;
            int bytes = checked(width * height * 4);
            if (bytes > 64 * 1024 * 1024) throw new InvalidDataException("Capture resolution exceeds its budget.");
            int buffers = Math.Min(8, 128 * 1024 * 1024 / bytes);
            for (int i = 0; i < buffers; ++i) available.Enqueue(new byte[bytes]);
            directory = Directory.CreateDirectory(Path.Combine(output, "frames")).FullName;
            if (!camera.targetTexture)
            {
                screen = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32);
                if (!screen.Create()) throw new InvalidOperationException("Could not allocate the capture surface.");
            }
        }

        internal bool Finished
        {
            get
            {
                if (Volatile.Read(ref failed) != 0) throw new IOException("A movie frame failed to record.");
                return Volatile.Read(ref pending) == 0;
            }
        }

        // Called after WaitForEndOfFrame. The offscreen player already renders
        // into a texture and must never read another application's display.
        internal void Capture(Camera camera, int frame)
        {
            if (camera.pixelWidth != width || camera.pixelHeight != height ||
                screen && camera.targetTexture || !screen && !camera.targetTexture)
                throw new InvalidOperationException("Camera target changed during recording.");
            if (!available.TryDequeue(out var buffer)) throw new IOException("Movie queue overflow.");
            if (screen) ScreenCapture.CaptureScreenshotIntoRenderTexture(screen);
            var target = screen ? screen : camera.targetTexture;
            string path = Path.Combine(directory, frame.ToString(CultureInfo.InvariantCulture) + ".jpg");
            Interlocked.Increment(ref pending);
            AsyncGPUReadback.Request(target, 0, TextureFormat.RGBA32, request =>
            {
                try
                {
                    if (request.hasError) throw new IOException("GPU readback failed.");
                    request.GetData<byte>().CopyTo(buffer);
                    if (!ThreadPool.QueueUserWorkItem(_ => Encode(buffer, path)))
                        throw new IOException("Could not queue movie frame.");
                }
                catch
                {
                    Volatile.Write(ref failed, 1);
                    Interlocked.Decrement(ref pending);
                }
            });
        }

        void Encode(byte[] pixels, string path)
        {
            try
            {
                byte[] jpg = ImageConversion.EncodeArrayToJPG(pixels, GraphicsFormat.R8G8B8A8_UNorm,
                                                              (uint)width, (uint)height, 0, 92);
                using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
                file.Write(jpg, 0, jpg.Length);
            }
            catch { Volatile.Write(ref failed, 1); }
            finally
            {
                available.Enqueue(pixels);
                Interlocked.Decrement(ref pending);
            }
        }

        public void Dispose()
        {
            if (screen) UnityEngine.Object.Destroy(screen);
        }
    }
}
#endif

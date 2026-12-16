#if LABYRINTH_VALIDATION && !UNITY_EDITOR
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using UnityEngine;

namespace Labyrinth.Player.Review
{
    // Tap the existing listener without altering a sample. One producer on
    // Unity's DSP thread, one file writer on the main thread.
    internal sealed class StereoCapture : MonoBehaviour
    {
        byte[] ring;
        FileStream stream;
        long written, consumed;
        int active, writing, failed;
        public int SampleRate { get; private set; }
        public long FirstBlock { get; private set; }
        public long Samples => consumed / (2 * sizeof(float));

        internal static StereoCapture StartAt(Camera camera, string directory)
        {
            var listener = camera.GetComponentInChildren<AudioListener>();
            int rate = AudioSettings.outputSampleRate;
            if (!listener || !listener.enabled || rate < 8000 || rate > 192000 || !BitConverter.IsLittleEndian)
                throw new InvalidOperationException("A live stereo listener is required for recording.");
            var capture = listener.gameObject.AddComponent<StereoCapture>();
            capture.SampleRate = rate;
            capture.ring = new byte[4 * rate * 2 * sizeof(float)];
            capture.stream = new FileStream(Path.Combine(directory, "stereo.f32le"), FileMode.CreateNew,
                                            FileAccess.Write, FileShare.Read, 65536);
            Volatile.Write(ref capture.active, 1);
            return capture;
        }

        void OnAudioFilterRead(float[] data, int channels)
        {
            Volatile.Write(ref writing, 1);
            try
            {
                if (Volatile.Read(ref active) == 0) return;
                int count = data.Length * sizeof(float);
                if (channels != 2 || data.Length % 2 != 0 || count == 0 ||
                    written + count - Volatile.Read(ref consumed) > ring.Length)
                {
                    Volatile.Write(ref failed, 1);
                    return;
                }
                if (written == 0) FirstBlock = Stopwatch.GetTimestamp();
                int offset = (int)(written % ring.Length);
                int first = Math.Min(ring.Length - offset, count);
                Buffer.BlockCopy(data, 0, ring, offset, first);
                if (first < count) Buffer.BlockCopy(data, first, ring, 0, count - first);
                Volatile.Write(ref written, written + count);
            }
            finally { Volatile.Write(ref writing, 0); }
        }

        internal void Drain()
        {
            if (Volatile.Read(ref failed) != 0 || AudioSettings.outputSampleRate != SampleRate)
                throw new InvalidOperationException("Audio format changed or recording overflowed.");
            long available = Volatile.Read(ref written);
            while (consumed < available)
            {
                int offset = (int)(consumed % ring.Length);
                int count = (int)Math.Min(available - consumed, ring.Length - offset);
                stream.Write(ring, offset, count);
                Volatile.Write(ref consumed, consumed + count);
            }
        }

        internal bool Finish()
        {
            Volatile.Write(ref active, 0);
            if (Volatile.Read(ref writing) != 0) return false;
            Drain();
            stream.Dispose();
            stream = null;
            if (Samples == 0) throw new InvalidDataException("No live stereo blocks arrived.");
            return true;
        }

        void OnDestroy()
        {
            Volatile.Write(ref active, 0);
            stream?.Dispose();
        }
    }
}
#endif

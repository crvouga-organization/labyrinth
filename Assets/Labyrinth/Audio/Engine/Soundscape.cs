using System;
using System.Threading;
using UnityEngine;
using UnityEngine.Audio;
using Object = UnityEngine.Object;

namespace Labyrinth.Audio
{
    [DisallowMultipleComponent]
    public sealed class Soundscape : MonoBehaviour, IDisposable
    {
        AudioSource source;
        AudioListener ownedListener;
        AudioClip carrier;
        AudioPatch patch;
        ContactTimbres timbres;
        AcousticScene scene;
        ulong seed;
        bool closed;
        public int Dropped => Volatile.Read(ref patch)?.Dropped ?? 0;

        public static Soundscape Attach(Camera camera, ulong seed, ContactTimbres timbres,
                                        AudioMixerGroup output = null)
        {
            if (!camera) throw new ArgumentNullException(nameof(camera));
            if (timbres == null) throw new ArgumentNullException(nameof(timbres));
            var node = new GameObject("Waterline stereo bus");
            node.SetActive(false);
            node.transform.SetParent(camera.transform, false);
            var source = node.AddComponent<AudioSource>();
            var sound = node.AddComponent<Soundscape>();
            sound.source = source;
            sound.seed = seed;
            sound.timbres = timbres;
            try
            {
                if (!camera.TryGetComponent<AudioListener>(out _))
                {
                    // Keep the procedural filter on its source alone. Other
                    // mixer channels can then reach the listener independently.
                    var ears = new GameObject("Listener");
                    ears.transform.SetParent(node.transform, false);
                    sound.ownedListener = ears.AddComponent<AudioListener>();
                }
                source.outputAudioMixerGroup = output;
                source.spatialBlend = 0; // Each individual contact is already spatialised.
                source.playOnAwake = false;
                source.priority = 0;
                source.loop = true;
                node.SetActive(true);
                sound.Configure(false);
                AudioSettings.OnAudioConfigurationChanged += sound.Configure;
                return sound;
            }
            catch
            {
                sound.Dispose();
                throw;
            }
        }

        void Configure(bool deviceChanged)
        {
            if (closed) return;
            int rate = AudioSettings.outputSampleRate;
            Volatile.Write(ref patch, null);
            source.Stop();
            source.clip = null;
            if (carrier) Object.Destroy(carrier);
            carrier = null;
            if (rate == 0) return; // A device change can leave the output temporarily unavailable.
            var next = new AudioPatch(rate, seed, timbres);
            next.Publish(scene);
            Volatile.Write(ref patch, next);
            // Force two channels even on a device whose default clip format
            // would be mono. The DSP callback replaces this silent buffer.
            carrier = AudioClip.Create("Stereo clock", 2048, 2, rate, false);
            source.clip = carrier;
            source.Play();
        }

        public void SetScene(in AcousticScene observation)
        {
            scene = observation;
            Volatile.Read(ref patch)?.Publish(observation);
        }

        public bool Emit(in SoundContact contact)
        {
            var current = Volatile.Read(ref patch);
            return current != null && current.Emit(contact, (long)Math.Round(AudioSettings.dspTime * current.Rate));
        }

        void OnAudioFilterRead(float[] data, int channels)
        {
            var current = Volatile.Read(ref patch);
            if (current == null) { Array.Clear(data, 0, data.Length); return; }
            long frame = (long)Math.Round(AudioSettings.dspTime * current.Rate);
            current.Read(data, channels, frame);
        }

        void OnDestroy() => Release();

        void Release()
        {
            if (closed) return;
            closed = true;
            AudioSettings.OnAudioConfigurationChanged -= Configure;
            Volatile.Write(ref patch, null);
            if (source) { source.Stop(); source.clip = null; }
            if (carrier) Object.Destroy(carrier);
            if (ownedListener) ownedListener.enabled = false;
        }

        public void Dispose()
        {
            if (closed) return;
            Release();
            Object.Destroy(gameObject);
        }
    }
}

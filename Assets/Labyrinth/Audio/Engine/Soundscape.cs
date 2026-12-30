using System;
using System.Threading;
using UnityEngine;
using UnityEngine.Audio;
using Object = UnityEngine.Object;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace Labyrinth.Audio
{
    [DisallowMultipleComponent]
    public sealed class Soundscape : MonoBehaviour, IDisposable
    {
        AudioListener ownedListener;
        bool closed;
#if UNITY_WEBGL && !UNITY_EDITOR
        // Unity does not invoke OnAudioFilterRead on Web. Submit a copy of
        // the same stereo mix to the browser after this frame's contacts.
        // https://docs.unity3d.com/6000.7/Documentation/ScriptReference/MonoBehaviour.OnAudioFilterRead.html
        [DllImport("__Internal")] static extern int LabyrinthSoundOpen(int rate, int limit);
        [DllImport("__Internal")] static extern double LabyrinthSoundLead(int bus, float volume, int paused);
        [DllImport("__Internal")] static extern double LabyrinthSoundElapsed(int bus);
        [DllImport("__Internal")] static extern double LabyrinthSoundRemaining(int bus);
        [DllImport("__Internal")] static extern int LabyrinthSoundWrite(int bus, float[] data, int frames, int overlap, int unchanged);
        [DllImport("__Internal")] static extern void LabyrinthSoundClose(int bus);
        int bus;
        BrowserMix browser;
        public int Dropped => browser?.Dropped ?? 0;
#else
        AudioSource source;
        AudioClip carrier;
        AudioPatch patch;
        ContactTimbres timbres;
        AcousticScene scene;
        ulong seed;
        public int Dropped => Volatile.Read(ref patch)?.Dropped ?? 0;
#endif

        public static Soundscape Attach(Camera camera, ulong seed, ContactTimbres timbres,
                                        AudioMixerGroup output = null)
        {
            if (!camera) throw new ArgumentNullException(nameof(camera));
            if (timbres == null) throw new ArgumentNullException(nameof(timbres));
            var node = new GameObject("Waterline stereo bus");
            node.SetActive(false);
            node.transform.SetParent(camera.transform, false);
#if !UNITY_WEBGL || UNITY_EDITOR
            var source = node.AddComponent<AudioSource>();
#endif
            var sound = node.AddComponent<Soundscape>();
#if !UNITY_WEBGL || UNITY_EDITOR
            sound.source = source;
            sound.seed = seed;
            sound.timbres = timbres;
#endif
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
#if UNITY_WEBGL && !UNITY_EDITOR
                sound.browser = new BrowserMix(seed, timbres);
                sound.bus = LabyrinthSoundOpen(BrowserMix.Rate, BrowserMix.MaxFrames);
                node.SetActive(true);
#else
                source.outputAudioMixerGroup = output;
                source.spatialBlend = 0; // Each individual contact is already spatialised.
                source.playOnAwake = false;
                source.priority = 0;
                source.loop = true;
                node.SetActive(true);
                sound.Configure(false);
                AudioSettings.OnAudioConfigurationChanged += sound.Configure;
#endif
                return sound;
            }
            catch
            {
                sound.Dispose();
                throw;
            }
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        public void SetScene(in AcousticScene observation)
        {
            if (closed) return;
            double lead = LabyrinthSoundLead(bus, AudioListener.volume, AudioListener.pause ? 1 : 0);
            browser.Begin(observation, lead, LabyrinthSoundElapsed(bus));
        }

        public bool Emit(in SoundContact contact) => !closed && browser.Emit(contact);

        void LateUpdate()
        {
            if (closed) return;
            browser.Refresh(LabyrinthSoundRemaining(bus));
            float[] stereo = browser.Render(out int frames, out int overlap);
            if (stereo != null)
                browser.Submitted(LabyrinthSoundWrite(bus, stereo, frames, overlap, browser.Unchanged(overlap)));
        }

        void OnDisable()
        {
            if (closed || bus == 0) return;
            LabyrinthSoundLead(bus, 0, 1);
            browser.Pause();
        }
#else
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
#endif

        void OnDestroy() => Release();

        void Release()
        {
            if (closed) return;
            closed = true;
#if UNITY_WEBGL && !UNITY_EDITOR
            if (bus != 0) LabyrinthSoundClose(bus);
            bus = 0;
            browser = null;
#else
            AudioSettings.OnAudioConfigurationChanged -= Configure;
            Volatile.Write(ref patch, null);
            if (source) { source.Stop(); source.clip = null; }
            if (carrier) Object.Destroy(carrier);
#endif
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

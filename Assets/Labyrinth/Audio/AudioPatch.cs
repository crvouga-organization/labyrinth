using System;
using System.Threading;
using Labyrinth.Contracts;

namespace Labyrinth.Audio
{
    // One publisher on the game thread, one consumer on the audio thread.
    // Three interchangeable scene slots keep the listener current even when
    // the device pauses. Contacts instead keep their order and emission times.
    internal sealed class AudioPatch
    {
        struct Message
        {
            public long Frame;
            public SoundContact Sound;
        }
        readonly Message[] events = new Message[256];
        readonly AcousticScene[] scenes = new AcousticScene[3];
        readonly SoundMix mix;
        int front, middle = 1, back = 2;
        int head, tail, dropped;
        const int Dirty = 4;
        public int Rate => mix.Rate;
        public int Dropped => Volatile.Read(ref dropped);

        public AudioPatch(int rate, ulong seed, ContactTimbres timbres = null)
        {
            mix = new SoundMix(rate, seed, timbres);
        }

        public void Publish(in AcousticScene scene)
        {
            scenes[back] = scene;
            back = Interlocked.Exchange(ref middle, back | Dirty) & ~Dirty;
        }

        public bool Emit(in SoundContact sound, long frame)
        {
            if (sound.Energy <= 0) return true;
            // Leave room for one crew action per seat and the single cradle
            // strike even when many footsteps arrive in one snapshot.
            int reserve = sound.Kind switch
            {
                Cue.Bank or Cue.Wake => 0,
                Cue.Lift or Cue.Latch or Cue.Discovery or Cue.Call or Cue.Thrust or
                    Cue.Growl or Cue.Hit or Cue.Chime or Cue.Burst or Cue.Beast => 1,
                _ => Rules.Crew + 1
            };
            int next = (head + 1) % events.Length;
            int free = (Volatile.Read(ref tail) - next + events.Length) % events.Length;
            if (free <= reserve)
            {
                Interlocked.Increment(ref dropped);
                return false;
            }
            events[head] = new Message { Sound = sound, Frame = frame };
            Volatile.Write(ref head, next);
            return true;
        }

        int Accept(long frame, bool insert = false)
        {
            if ((Volatile.Read(ref middle) & Dirty) != 0)
            {
                front = Interlocked.Exchange(ref middle, front) & ~Dirty;
                mix.SetScene(scenes[front]);
            }
            int before = mix.Discarded;
            int stop = Volatile.Read(ref head);
            while (tail != stop)
            {
                var item = events[tail];
                if (insert) item.Frame = frame;
                if (frame - item.Frame <= Rate / 4)
                    mix.Schedule(item.Sound, item.Frame);
                else Interlocked.Increment(ref dropped);
                Volatile.Write(ref tail, (tail + 1) % events.Length);
            }
            return before;
        }

        void CountDiscarded(int before)
        {
            int count = mix.Discarded - before;
            if (count > 0) Interlocked.Add(ref dropped, count);
        }

        public void Read(Span<float> output, int channels, long frame)
        {
            int before = Accept(frame);
            mix.Render(output, channels, frame);
            CountDiscarded(before);
        }

        public int InsertContacts(Span<float> stereo, long frame, Span<int> onsets)
        {
            int before = Accept(frame, true);
            int inserted = mix.InsertContacts(stereo, frame, onsets);
            CountDiscarded(before);
            return inserted;
        }
    }
}

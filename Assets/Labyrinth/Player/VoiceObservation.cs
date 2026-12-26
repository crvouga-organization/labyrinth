using System;
using System.Collections.Generic;
using Labyrinth.Audio;
using Labyrinth.Contracts;

namespace Labyrinth.Player
{
    // One value per resident. A greeting starts on the same confirmed event
    // heard by the mixer. No camera test, greeting pose or proximity triggers it.
    internal struct VoiceObservation
    {
        uint run;
        PlayContact last;
        HumanCall phrase;

        void Resume(uint current)
        {
            if (run == current) return;
            this = default;
            run = current;
        }

        // A fresh answer within the same exchange is shorter than a
        // greeting. Observe it even when the speaker is out of view.
        void Hear(in PlayContact c, bool named)
        {
            if (named)
            {
                float since = last.Kind == ContactKind.Voice && c.Source == last.Source && c.Tick >= last.Tick ?
                    (c.Tick-last.Tick)*Rules.Seconds : float.MaxValue;
                phrase = new HumanCall(c.Source, c.Loudness, c.Sequence, since, phrase);
            }
            else phrase = HumanCall.Neighbour(c.Source, c.Loudness, c.Sequence);
            last = c;
        }

        public SoundContact Speak(PlaySnapshot view, in PlayContact call, HuntCast cast)
        {
            Resume(view.Run);
            if (call.Sequence > last.Sequence) Hear(call, true);
            return Sound(view, call, cast, call.Sequence == last.Sequence ? phrase : default);
        }

        public static SoundContact Sound(PlaySnapshot view, in PlayContact call, HuntCast cast = null) =>
            Sound(view, call, cast, default);

        static SoundContact Sound(PlaySnapshot view, in PlayContact call, HuntCast cast, HumanCall speech)
        {
            int rival = call.Source - RunStory.FirstRival;
            Person speaker = RunStory.VoiceOwner(call.Source);
            if (cast != null && (speaker != Person.Count || (uint)rival < cast.RivalVoice.Length))
            {
                float voice = speaker == Person.Count ? cast.RivalVoice[rival] : cast.Voice[(int)speaker];
                if (speech.Speaker != call.Source) speech = new HumanCall(call.Source, call.Loudness, call.Sequence);
                return new SoundContact(Cue.Call, call.At, call.Y, call.Loudness, call.Sequence,
                    tone: CallShape.Tone(voice), speech: speech);
            }
            Cue cue = Cue.Call;
            byte tone = 0;
            bool crew = (uint)call.Source < (uint)view.Crew.Count && view.Crew[call.Source].Online;
            var actors = view.Actors;
            for (int i = 0; i < actors.Count && actors[i].Id <= call.Source; ++i)
            {
                var person = actors[i];
                if (person.Id != call.Source) continue;
                if (person.Kind == ActorKind.Bird) cue = Cue.Bird;
                else if (person.Kind == ActorKind.Resident && ContactSource.Actor(view, person, call))
                {
                    crew = false;
                    speech = HumanCall.Neighbour(person.Id, call.Loudness, call.Sequence);
                    if (person.Appearance is ResidentAppearance who)
                        tone = CallShape.Tone(ResidentAppearance.VoiceOf(who.Face, who.Age));
                }
                break;
            }
            // Look.Crew uses the same permanent face identity on each island.
            if (crew && cue == Cue.Call) tone = CallShape.Tone(ResidentAppearance.VoiceOf((ulong)call.Source));
            return new SoundContact(cue, call.At, call.Y, call.Loudness, call.Sequence, tone: tone, speech: speech);
        }

        public float Observe(PlaySnapshot view, in ActorPose resident, double seconds,
                             IReadOnlyList<PlayContact> contacts)
        {
            return Mouth(view, resident.Id, resident, seconds, contacts, true);
        }

        public float Observe(PlaySnapshot view, Person speaker, double seconds, IReadOnlyList<PlayContact> contacts) =>
            Mouth(view, RunStory.VoiceSource(speaker), default, seconds, contacts, false);

        public float Rival(PlaySnapshot view, int index, double seconds, IReadOnlyList<PlayContact> contacts) =>
            Mouth(view, RunStory.FirstRival + index % 2, default, seconds, contacts, false);

        float Mouth(PlaySnapshot view, int source, in ActorPose resident, double seconds,
                    IReadOnlyList<PlayContact> contacts, bool local)
        {
            Resume(view.Run);
            for (int i = 0; i < contacts.Count; ++i)
            {
                var c = contacts[i];
                if (c.Kind != ContactKind.Voice || c.Sequence <= last.Sequence || c.Tick > view.Tick ||
                    c.Source != source || local && !ContactSource.Actor(view, resident, c)) continue;
                Hear(c, !local);
            }
            if (last.Kind != ContactKind.Voice || last.Source != source) return 0;
            float elapsed = (float)(seconds - last.Tick / (double)Rules.Hz);
            // Even a quiet neighbour forms the vowels. Keep pressure in the
            // mixer, with enough jaw travel to read a soft answer up close.
            float open = local ? .52f + .48f * last.Loudness : last.Loudness;
            return open * phrase.Mouth(elapsed);
        }
    }
}

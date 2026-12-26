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

        // Both lips and voice must identify the same speaker. Seat
        // numbers overlap resident IDs. Compare the two real emitters.
        static bool From(PlaySnapshot view, in ActorPose resident, in PlayContact call)
        {
            if (call.Source != resident.Id) return false;
            if ((uint)call.Source >= (uint)view.Crew.Count) return true;
            var sailor = view.Crew[call.Source];
            if (!sailor.Online) return true;
            // Village calls can originate at ground or mouth height.
            float dy = call.Y - resident.Body.Bottom;
            float voice = MathF.Min(MathF.Abs(dy), MathF.Abs(dy - 1.4f));
            float crew = call.Y - sailor.Y - 1.5f;
            return (call.At - sailor.Position).Squared + crew * crew >
                   (call.At - resident.Body.At).Squared + voice * voice;
        }

        public static SoundContact Sound(PlaySnapshot view, in PlayContact call)
        {
            Cue cue = Cue.Call;
            byte tone = 0;
            bool crew = (uint)call.Source < (uint)view.Crew.Count && view.Crew[call.Source].Online;
            var actors = view.Actors;
            for (int i = 0; i < actors.Count && actors[i].Id <= call.Source; ++i)
            {
                var person = actors[i];
                if (person.Id != call.Source) continue;
                if (person.Kind == ActorKind.Bird) cue = Cue.Bird;
                else if (person.Kind == ActorKind.Resident && From(view, person, call))
                {
                    crew = false;
                    if (person.Appearance is ResidentAppearance who)
                        tone = CallShape.Tone(ResidentAppearance.VoiceOf(who.Face, who.Age));
                }
                break;
            }
            // Look.Crew uses the same permanent face identity on each island.
            if (crew && cue == Cue.Call) tone = CallShape.Tone(ResidentAppearance.VoiceOf((ulong)call.Source));
            return new SoundContact(cue, call.At, call.Y, call.Loudness, call.Sequence, tone: tone);
        }

        public float Observe(PlaySnapshot view, in ActorPose resident, double seconds,
                             IReadOnlyList<PlayContact> contacts)
        {
            if (run != view.Run) { run = view.Run; last = default; }
            for (int i = 0; i < contacts.Count; ++i)
            {
                var c = contacts[i];
                if (c.Kind != ContactKind.Voice || c.Sequence <= last.Sequence || c.Tick > view.Tick ||
                    !From(view, resident, c)) continue;
                last = c;
            }
            if (last.Kind != ContactKind.Voice || last.Source != resident.Id) return 0;
            float elapsed = (float)(seconds - last.Tick / (double)Rules.Hz);
            return last.Loudness * CallShape.At(elapsed);
        }
    }
}

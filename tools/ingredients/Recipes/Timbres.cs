using System;
using System.Collections.Generic;
using System.IO;
using Labyrinth.Art;
using Labyrinth.Audio;

namespace Labyrinth.Baking
{
    internal static class Timbres
    {
        const int Rate = 48000;
        internal static IngredientFamily Contacts(ulong seed)
        {
            // Dry single strikes. Distance, occlusion, motion, pressure, room
            // response and selection stay under the live mixer and contact code.
            var sounds = new List<IngredientSound>();
            var scene = new AcousticScene(default, 0, 0);
            void Strike(string name, Cue kind, Footing surface = Footing.Earth)
            {
                var voice = new ContactVoice(Rate);
                ulong key = ((ulong)kind << 8) | (byte)surface;
                voice.Begin(new SoundContact(kind, default, 0, id: key, surface: surface), seed, scene);
                var pcm = new List<short>();
                while (voice.Playing)
                {
                    if (pcm.Count >= Rate * 8) throw new InvalidDataException("Excessive contact decay.");
                    float left = 0, right = 0;
                    voice.Add(ref left, ref right);
                    pcm.Add(checked((short)MathF.Round((left + right) * (short.MaxValue * .5f))));
                }
                sounds.Add(new IngredientSound(name, Rate, pcm.ToArray()));
            }
            foreach (Footing surface in Enum.GetValues<Footing>())
                Strike(surface.ToString().ToLowerInvariant(), Cue.Foot, surface);
            foreach (var cue in new[] { Cue.Bell, Cue.Wheel, Cue.Mechanism, Cue.Latch, Cue.Lift, Cue.Discovery, Cue.Bank })
                Strike(cue.ToString().ToLowerInvariant(), cue);
            return new IngredientFamily(sounds: sounds.ToArray());
        }
    }
}

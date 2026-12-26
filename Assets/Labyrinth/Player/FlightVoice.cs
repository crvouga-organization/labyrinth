using Labyrinth.Audio;
using Labyrinth.Contracts;
using Labyrinth.Rendering;

namespace Labyrinth.Player
{
    internal static class FlightVoice
    {
        internal static SoundContact Sound(in FlightCall call)
        {
            Cue kind = call.Kind switch
            {
                FlightCall.Sound.Gull => Cue.Beast,
                FlightCall.Sound.Finch => Cue.Bird,
                _ => Cue.Wing
            };
            byte span = kind == Cue.Wing ? (byte)Rules.Clamp(100 * call.Length, 1, 255) : (byte)0;
            return new SoundContact(kind, call.At, call.Y, call.Strength, call.Id, tone: span);
        }
    }
}

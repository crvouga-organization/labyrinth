using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Labyrinth.Rendering
{
    // On the player's Mac a program costs what it carries, whether a dot runs
    // it or not. So everything lit has two programs, with the lamps and
    // without, and by day the short one is drawn. LabyrinthFrame.hlsl leaves
    // out what the word is not said for. Whoever owns the fact says it, and
    // only while the part left out adds nothing: both draw the same picture then.
    internal static class LitPrograms
    {
        public const string Lamps = "_LAB_LAMPS";
        static readonly GlobalKeyword lamps = GlobalKeyword.Create(Lamps);

        // LampLights: one lamp of its list or more reaches the picture.
        public static void Burning(bool on) => Shader.SetKeyword(lamps, on);

        // For the rehearsal: each kind of program a shader has, set while it is asked for.
        public static IEnumerable<string> Kinds(Shader shader)
        {
            Burning(false);
            yield return "";
            if (!shader.keywordSpace.FindKeyword(Lamps).isValid) yield break;
            Burning(true);
            yield return " by lamplight";
            Burning(false);
        }
    }
}

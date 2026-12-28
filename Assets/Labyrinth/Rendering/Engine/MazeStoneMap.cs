using Labyrinth.Contracts;
using UnityEngine;

namespace Labyrinth.Rendering
{
    // The one small map that tells the walls whose court they stand in. It
    // stays for the life of the player and is filled again for each island.
    internal static class MazeStoneMap
    {
        static readonly int Works = Shader.PropertyToID("_LabWorks");
        static Texture2D map;

        public static void Show(RunPlan plan, IIsland island)
        {
            if (!map)
                map = new Texture2D(MazeStone.Side, MazeStone.Side, TextureFormat.RGBA32, false, true, createUninitialized: true)
                {
                    name = "Maze stone", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave
                };
            map.SetPixelData(MazeStone.Map(plan, island), 0);
            map.Apply(false, false);
            Shader.SetGlobalTexture(Works, map);
        }
    }
}

namespace Labyrinth.Rendering
{
    // What the page does to the text of a program before the browser gets it.
    public static class PagePrograms
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void LabyrinthLoopsEnd();

        // Before the first program of ours is made, see LoopWeb.jslib.
        public static void Ready() => LabyrinthLoopsEnd();
#else
        public static void Ready() { }
#endif
    }
}

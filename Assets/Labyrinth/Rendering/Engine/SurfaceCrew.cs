using System;
using System.Collections.Generic;
using Labyrinth.Art;

namespace Labyrinth.Rendering
{
    // SurfaceWeb returns pictures out of order. Feed Unity the colour
    // slices in order, followed by the relief slices of the same array.
    internal sealed class SurfaceCrew : IDisposable
    {
        internal enum State { Waiting, Here, Lost }

        // Count coded inputs and returned mips until Unity consumes them.
        // Long loading frames need a deeper queue to keep all workers busy.
        const int PlayingBytes = 8 << 20, LoadingBytes = 32 << 20;
        static int everywhere;

        readonly bool blocks;
        readonly Queue<(int Job, int Bytes)> away = new Queue<(int, int)>();
        readonly IReadOnlyList<IngredientSurface> slices;
        readonly int size, whole;
        int sent, held;

        // The picture that Next found here, with all its levels.
        internal byte[] Bytes { get; private set; } = Array.Empty<byte>();

        SurfaceCrew(IReadOnlyList<IngredientSurface> slices, int size, bool blocks)
        {
            this.slices = slices;
            this.size = size;
            this.blocks = blocks;
            whole = Start(size, 32, blocks);
        }

        // Nothing where the page has no workers. They stay until the last
        // crew is disposed of.
        internal static SurfaceCrew For(IReadOnlyList<IngredientSurface> slices, int size, bool blocks)
        {
            if (Join() > 0) return new SurfaceCrew(slices, size, blocks);
            Leave();
            return null;
        }

        // Asks for the next picture and does not wait for it. One that is lost
        // is the caller's to unpack, and the next call is about the one after.
        internal State Next(bool hidden)
        {
            for (; sent < 2 * slices.Count; sent++)
            {
                var slice = slices[sent % slices.Count];
                bool second = sent >= slices.Count;
                var coded = second ? slice.Relief : slice.Colour;
                int cost = coded.Length + whole;
                int used = hidden ? everywhere : held;
                if (used > 0 && used + cost > (hidden ? LoadingBytes : PlayingBytes)) break;
                away.Enqueue((Ask(coded, coded.Length, size, blocks ? 1 : 0, second ? 2 : slice.Cutout ? 1 : 0), cost));
                held += cost;
                everywhere += cost;
            }
            if (away.Count == 0) return State.Waiting;
            int job = away.Peek().Job, length = Ready(job);
            if (length == 0) return State.Waiting;
            Drop();
            if (length == whole && Bytes.Length != whole) Bytes = new byte[whole];
            if (length == whole && Take(job, Bytes, whole) != 0) return State.Here;
            Take(job, null, 0);
            return State.Lost;
        }

        // Where a level begins in Bytes. The largest comes first.
        internal static int Start(int size, int level, bool blocks)
        {
            int at = 0;
            for (; level > 0 && size > 0; level--, size /= 2)
                at += blocks ? 16 * Math.Max(1, size / 4) * Math.Max(1, size / 4) : 4 * size * size;
            return at;
        }

        void Drop()
        {
            int cost = away.Dequeue().Bytes;
            held -= cost;
            everywhere -= cost;
        }

        public void Dispose()
        {
            while (away.Count > 0) { Take(away.Peek().Job, null, 0); Drop(); }
            Leave();
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal", EntryPoint = "LabyrinthSurfacesJoin")] static extern int Join();
        [System.Runtime.InteropServices.DllImport("__Internal", EntryPoint = "LabyrinthSurfacesLeave")] static extern void Leave();
        [System.Runtime.InteropServices.DllImport("__Internal", EntryPoint = "LabyrinthSurfacesAsk")]
        static extern int Ask(byte[] coded, int length, int widest, int blocks, int kind);
        [System.Runtime.InteropServices.DllImport("__Internal", EntryPoint = "LabyrinthSurfacesReady")] static extern int Ready(int job);
        [System.Runtime.InteropServices.DllImport("__Internal", EntryPoint = "LabyrinthSurfacesTake")]
        static extern int Take(int job, [System.Runtime.InteropServices.Out] byte[] bytes, int length);
#else
        static int Join() => 0;
        static void Leave() { }
        static int Ask(byte[] coded, int length, int widest, int blocks, int kind) => 0;
        static int Ready(int job) => -1;
        static int Take(int job, byte[] bytes, int length) => 0;
#endif
    }
}

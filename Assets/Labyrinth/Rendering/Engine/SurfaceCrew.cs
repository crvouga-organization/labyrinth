using System;
using System.Collections.Generic;
using Labyrinth.Art;
using UnityEngine;

namespace Labyrinth.Rendering
{
    // The pictures of a pair of arrays, unpacked by workers of the page while
    // the game's one thread does something else. They come in the order they
    // are wanted: the first map of every slice, then the second.
    // SurfaceWeb.jslib is the other half. Outside a page there is no crew.
    internal sealed class SurfaceCrew : IDisposable
    {
        internal enum State { Waiting, Here, Lost }

        // Whatever is away or waits to be taken lies in memory, so all the
        // arrays together stay below this. Each may always have a little out.
        // Behind the loading page a frame is long and the workers would run dry
        // in it, while most of what an island needs isn't there yet.
        const int Hidden = 32 << 20, Seen = 8 << 20, Least = 4 << 20;
        static int everywhere;

        readonly bool blocks;
        readonly Queue<(int Job, int Bytes)> away = new Queue<(int, int)>();
        IReadOnlyList<IngredientSurface> slices;
        int size, sent, held;

        // The picture that Next found here, with all its levels.
        internal byte[] Bytes { get; private set; } = Array.Empty<byte>();

        SurfaceCrew(bool blocks) { this.blocks = blocks; }

        // Nothing where the page has no workers. They stay until the last
        // crew is disposed of.
        internal static SurfaceCrew For(bool blocks)
        {
            if (Join() > 0) return new SurfaceCrew(blocks);
            Leave();
            return null;
        }

        // The next pictures will be those of these slices, this many texels wide.
        internal void Begin(IReadOnlyList<IngredientSurface> all, int widest)
        {
            Forget();
            slices = all;
            size = widest;
            sent = 0;
        }

        // Asks for the next picture and does not wait for it. One that is lost
        // is the caller's to unpack, and the next call is about the one after.
        internal State Next(bool hidden)
        {
            int whole = Start(size, 32, blocks);
            for (; sent < 2 * slices.Count; sent++)
            {
                var slice = slices[sent % slices.Count];
                bool second = sent >= slices.Count;
                var coded = second ? slice.Relief : slice.Colour;
                int cost = coded.Length + whole;
                if (away.Count > 0 && held + cost > Least && everywhere + cost > (hidden ? Hidden : Seen)) break;
                away.Enqueue((Ask(coded, coded.Length, size, blocks ? 1 : 0, second ? 2 : slice.Cutout ? 1 : 0), cost));
                held += cost;
                everywhere += cost;
            }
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

        void Forget()
        {
            while (away.Count > 0) { Take(away.Peek().Job, null, 0); Drop(); }
        }

        public void Dispose()
        {
            Forget();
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

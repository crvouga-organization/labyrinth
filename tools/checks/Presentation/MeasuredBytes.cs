using System;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // A background collection can charge unused allocation space to
        // this thread, even across an empty interval with no change in
        // CollectionCount. See https://github.com/dotnet/runtime/issues/134724.
        // Callers prepare and warm the batch first. The reservation keeps
        // GC out of this one observation. Every allocated byte still counts.
        static long MeasuredBytes(Action batch)
        {
            if (!GC.TryStartNoGCRegion(1 << 20))
                throw new InvalidOperationException("Could not isolate the allocation check");
            try
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                batch();
                return GC.GetAllocatedBytesForCurrentThread() - before;
            }
            finally
            {
                GC.EndNoGCRegion();
            }
        }

        static void CheckAllocationCounter()
        {
            int calls = 0;
            byte[] kept = null;
            void Empty() => ++calls;
            void Positive() => kept = new byte[40];
            Empty();
            Positive();
            var first = kept;
            Require(MeasuredBytes(Empty) == 0 && calls == 2, "unstable empty allocation interval");
            Require(MeasuredBytes(Positive) >= 40 && first != kept, "missed a live array allocation");
        }
    }
}

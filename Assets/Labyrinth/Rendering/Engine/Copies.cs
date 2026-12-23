using UnityEngine;

namespace Labyrinth.Rendering
{
    // The box of the copies that one call draws. The pipeline gives a call the
    // lamps that touch its box, eight at most. A box the size of the island would
    // get any eight, and every leaf would pay for lamps that never reach it.
    internal static class Copies
    {
        public static Bounds Box(Mesh mesh, Matrix4x4[] places, int from, int count)
        {
            var one = mesh.bounds;
            // Room for any turn about the vertical. The copies are scaled evenly.
            float side = new Vector2(Mathf.Abs(one.center.x) + one.extents.x, Mathf.Abs(one.center.z) + one.extents.z).magnitude;
            Vector3 low = Vector3.positiveInfinity, high = Vector3.negativeInfinity;
            for (int i = from; i < from + count; i++)
            {
                float size = places[i].m11, wide = side * size;
                var at = new Vector3(places[i].m03, places[i].m13, places[i].m23);
                low = Vector3.Min(low, at + new Vector3(-wide, one.min.y * size, -wide));
                high = Vector3.Max(high, at + new Vector3(wide, one.max.y * size, wide));
            }
            var box = new Bounds();
            box.SetMinMax(low, high);
            return box;
        }
    }
}

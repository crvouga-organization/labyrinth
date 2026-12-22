using System;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    internal sealed partial class Fittings
    {
        // The last gate falls shut behind whoever slipped in under it. Its
        // lever stands just inside, so what they turn round to is a lamp, the
        // lever under it, and a chain that climbs from there over the arch.
        static void Haul(Mason m)
        {
            Portal gate = m.Island.Works.Sluice;
            Point latch = m.Island.Works.Latch, right = gate.Outward.Right;
            float hand = (latch - gate.Center).Dot(right) < 0 ? -1 : 1, ground = m.Ground(latch);
            float across = Abs((latch - gate.Center).Dot(right)), into = (latch - gate.Center).Dot(gate.Outward);
            // Metres from the middle of the gate towards the lever, over its sill, and into the court.
            Vector3 At(float x, float y, float z) => m.Put(gate.Center + right * (hand * x) + gate.Outward * z, gate.Base + y);
            var f = m.Fine;
            Vector3 along = new Vector3(right.X * hand, 0, right.Z * hand), away = new Vector3(gate.Outward.X, 0, gate.Outward.Z);
            const float pier = 1.12f, front = 1.31f, edge = 2.32f, low = .34f, high = 3.98f;

            // Three wheels, each on a pin let into the stone.
            void Wheel(Vector3 at, float back)
            {
                f.Rod(at - away * back, at + away * .07f, .035f, .03f, Iron, Metal, 7);
                f.Rod(at - away * .045f, at - away * .02f, .15f, .15f, Oxide, Metal, 14);
                f.Rod(at - away * .02f, at + away * .02f, .115f, .115f, Rub, Metal, 14, false, false);
                f.Rod(at + away * .02f, at + away * .045f, .15f, .15f, Oxide, Metal, 14);
            }
            Vector3 foot = At(edge, low, front), top = At(edge, high, front), crown = At(0, 4.22f, front);
            Wheel(foot, front - pier + .1f); Wheel(top, front - pier + .1f); Wheel(crown, front - pier + .1f);
            // Out of the box under the lever, up the pier, over to the middle of the gate and into the stone.
            var start = m.Put(latch + right * (hand * .2f), ground + .1f);
            Links(f, start, foot - Y * .13f);
            Links(f, foot + along * .13f, top + along * .13f);
            Links(f, top + Y * .13f, crown + Y * .13f);
            Vector3 hole = At(-.13f, 4.02f, pier);
            Links(f, crown - along * .13f, hole + away * .02f);
            f.Rod(hole - away * .05f, hole + away * .035f, .1f, .1f, Iron, Metal, 10);

            // The lamp hangs from an arm over the lever.
            var arm = At(edge + .16f, 2.52f, pier - .05f);
            var end = At(across + .34f, 2.62f, into + .02f);
            f.Rod(arm, end, .032f, .024f, Iron, Metal, 7);
            f.Rod(arm - Y * .5f, Vector3.Lerp(arm, end, .55f), .02f, .02f, Iron, Metal, 6);
            f.Block(arm - Y * .24f, .16f, .72f, .16f, Iron, Metal, .02f);
            f.Rod(end, end - Y * .17f, .01f, .01f, Iron, Metal, 5, false, false);
            var lamp = end - Y * .64f;
            f.Lamp(lamp, 1.45f);
            m.Glow(lamp + Y * .15f, GlowKind.Lamp, true);
        }

        // Every other link stands on edge.
        static void Links(Fittings f, Vector3 a, Vector3 b)
        {
            const float pitch = .085f;
            float length = (b - a).Length();
            int n = Math.Max(1, (int)Round(length / pitch));
            Vector3 way = (b - a) / length, one = Vector3.Normalize(Vector3.Cross(way, Abs(way.Y) > .8f ? Vector3.UnitX : Y)), two = Vector3.Cross(way, one);
            for (int i = 0; i < n; i++)
            {
                Vector3 mid = a + way * (length * (i + .5f) / n), off = (i % 2 == 0 ? one : two) * .021f, half = way * (length / n * .62f);
                foreach (int s in Sides) f.Rod(mid - half + off * s, mid + half + off * s, .0105f, .0105f, i % 5 == 2 ? 0x8a6a48u : 0x565b5cu, Metal, 4, false, false);
            }
        }
    }
}

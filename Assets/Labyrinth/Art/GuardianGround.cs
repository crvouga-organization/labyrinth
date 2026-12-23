using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using V = System.Numerics.Vector3;
using static System.MathF;

namespace Labyrinth.Art
{
    // Leave room for the full mantle or mane between the root and its
    // surveyed visitor. Only this short approach needs the finer ground.
    internal readonly struct GuardianBed
    {
        internal readonly Point Center, Half;
        readonly Point axis;
        readonly float radius, inverse;

        internal GuardianBed(GuardianHome home)
        {
            axis = home.Visitor - home.At;
            Center = home.At + axis * .5f;
            radius = home.Radius;
            Half = new Point(radius + .5f * Abs(axis.X), radius + .5f * Abs(axis.Z));
            inverse = 1 / axis.Squared;
        }

        internal bool Occupied(Point at, float spread)
        {
            Point d = at - Center;
            if (Abs(d.X) > Half.X + spread || Abs(d.Z) > Half.Z + spread) return false;
            float t = Rules.Clamp(d.Dot(axis) * inverse, -.5f, .5f);
            float reach = radius + spread;
            return (d - axis * t).Squared < reach * reach;
        }
    }

    internal sealed partial class Workshop
    {
        GuardianBed[] guardianBeds = Array.Empty<GuardianBed>();

        void FitGuardianBeds(Action<Point, Point> bed)
        {
            var atlas = (island as ILayeredIsland)?.Atlas;
            if (atlas?.Ancients == null || atlas.Ruins == null) return;
            var homes = Guardians.For(island);
            if (homes.Count == 0) return;
            guardianBeds = new GuardianBed[homes.Count];
            for (int i = 0; i < guardianBeds.Length; ++i)
            {
                var patch = new GuardianBed(homes[i]);
                guardianBeds[i] = patch;
                bed(patch.Center, patch.Half);
            }
        }

        // Bank cuts, roots and measured tracks can split either triangle
        // of the contact grid. Retain just the facets below the guardian
        // while binding the two skins, then release them with the builder.
        internal static Func<Point, float> GuardianSupport(IIsland island, GuardianHome home,
                                                           IReadOnlyList<Chunk> district)
        {
            var patch = new List<(V A, V B, V C)>();
            if (district != null)
            {
                float x0 = home.At.X - home.Radius, x1 = home.At.X + home.Radius;
                float z0 = home.At.Z - home.Radius, z1 = home.At.Z + home.Radius;
                for (int i = 0; i < district.Count; ++i)
                {
                    var part = district[i];
                    var v = part.Vertices;
                    if (part.Group != 0 || v.Length == 0 || v[0].Material != Earth) continue;
                    var ix = part.Indices;
                    for (int j = 0; j < ix.Length; j += 3)
                    {
                        ref readonly var a = ref v[ix[j]];
                        ref readonly var b = ref v[ix[j + 1]];
                        ref readonly var c = ref v[ix[j + 2]];
                        if (a.X < x0 && b.X < x0 && c.X < x0 || a.X > x1 && b.X > x1 && c.X > x1 ||
                            a.Z < z0 && b.Z < z0 && c.Z < z0 || a.Z > z1 && b.Z > z1 && c.Z > z1) continue;
                        if (a.Material == Earth && b.Material == Earth && c.Material == Earth)
                            patch.Add((new V(a.X, a.Y, a.Z), new V(b.X, b.Y, b.Z), new V(c.X, c.Y, c.Z)));
                    }
                }
            }
            return p =>
            {
                foreach (var t in patch)
                    if (HeightOn(t.A, t.B, t.C, p, out float y)) return y;
                return island.Sample(p).Y;
            };
        }
    }

    public static partial class District
    {
        // Whether a guardian may stand on this part of the ground.
        public static bool Guarded(IIsland island, Chunk part)
        {
            float x0 = float.MaxValue, x1 = float.MinValue, z0 = x0, z1 = x1;
            foreach (ref readonly var v in part.Vertices.AsSpan()) { x0 = Min(x0, v.X); x1 = Max(x1, v.X); z0 = Min(z0, v.Z); z1 = Max(z1, v.Z); }
            foreach (var home in Guardians.For(island))
                if (x1 >= home.At.X - home.Radius && x0 <= home.At.X + home.Radius && z1 >= home.At.Z - home.Radius && z0 <= home.At.Z + home.Radius) return true;
            return false;
        }
    }
}

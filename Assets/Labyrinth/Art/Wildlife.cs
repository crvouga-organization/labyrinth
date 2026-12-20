using System;
using System.Runtime.InteropServices;
using Labyrinth.Contracts;
using M = System.Numerics.Matrix4x4;
using V = System.Numerics.Vector3;
using static System.MathF;

namespace Labyrinth.Art
{
    public static partial class Wildlife
    {
        public static AnimalSkin Sheep(ulong identity, float size = 1f) => AnimalSkin.Sheep(identity, size);
        public static AnimalSkin Martin(ulong identity) => AnimalSkin.Martin(identity);
    }

    // Keep one per animal. Posing overwrites world vertices in place. Indices,
    // bind coordinates, colours and joint influences are fixed for its lifetime.
    public sealed partial class AnimalSkin
    {
        // These two layouts go directly to the position and colour streams
        // in Animals. Only the 24-byte frame changes during play.
        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        public struct Frame
        {
            public V At, Normal;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        public readonly struct Coating
        {
            public readonly byte R, G, B, Family;
            public readonly V Surface;

            internal Coating(in Binding v, V uv)
            {
                R = (byte)(v.Color >> 16); G = (byte)(v.Color >> 8); B = (byte)v.Color;
                Family = v.Material == Metal ? (byte)2 : v.Material == Textile ? (byte)3 :
                         v.Material == Hide ? (byte)1 : (byte)0;
                // The same negative Z tags as human eyes, hair and leather.
                uv.Z = v.Material == Cornea ? -2 : v.Material == Fibre ? -3 : -4;
                Surface = uv;
            }
        }

        public readonly Frame[] Pose;
        public readonly Coating[] Coat;
        public readonly int[] Indices;

        const int Hide = 0, Cornea = 1, Metal = 2, Fibre = 3, Textile = 4;
        const float Tau = 2 * PI;
        static readonly V X = V.UnitX, Y = V.UnitY, Z = V.UnitZ;
        static readonly int[] Sides = { -1, 1 };
        readonly Binding[] bind;
        readonly M[] joints;
        readonly float size, offset;
        enum Species { Sheep, Martin, Hunter }
        readonly Species species;
        Point previousPosition;
        float previousHeight, previousYaw, travelPhase;

        AnimalSkin(AnimalForm form, int count, Species species, ulong identity, float size)
        {
            if (!(size > 0) || !Rules.Finite(size)) throw new ArgumentOutOfRangeException(nameof(size));
            this.species = species;
            this.size = size;
            offset = Tau * Rules.Unit(identity, 501);
            bind = form.Bindings();
            Indices = form.Indices();
            joints = new M[count];
            Pose = new Frame[bind.Length];
            Coat = new Coating[bind.Length];
            // The nap follows the spine on the back, the wing on flight
            // feathers, and gravity down the flanks. Bind in local metres so
            // these details cannot swim as the animal moves.
            for (int i = 0; i < bind.Length; ++i)
            {
                var v = bind[i];
                V p = v.At * size;
                V uv;
                if (species == Species.Martin && v.Joint >= Wing)
                    uv = new V(p.Z + .31f * p.Y, p.X, 0);
                else if (v.Joint == Body || v.Joint == Head || v.Joint == Tail)
                    uv = new V(p.Y - .29f * Abs(p.X) - .21f * p.Z, p.Z + .24f * p.Y, 0);
                else
                    uv = new V(p.X + .73f * p.Z, p.Y + .31f * p.Z, 0);
                if (v.Material == Fibre)
                {
                    // Bake guard hair streaks and pale tips in the rest frame.
                    float strand = Sin(61 * p.X + 29 * p.Z + offset) * Cos(47 * p.Y + 34 * p.Z);
                    uv.X += .009f * strand;
                    uv *= species == Species.Martin ? 3.7f : 2.35f;
                    float value = .95f + .14f * strand + .08f * v.Normal.Y;
                    if (species == Species.Hunter && v.Joint == Body)
                    {
                        float mantle = Rules.Ease((p.Y - .047f + .047f * strand) / .20f);
                        value *= 1f - .29f * mantle;
                    }
                    v.Color = Workshop.Tint(v.Color, value);
                }
                Coat[i] = new Coating(v, uv);
            }
        }

        // Each segment is authored in the parent joint's local frame. At a
        // joint, the second influence starts at the child's pivot in that frame.
        void Skin(Point position, float y, float yaw)
        {
            M root = M.CreateScale(size) * M.CreateRotationY(yaw) * M.CreateTranslation(position.X, y, position.Z);
            for (int i = 0; i < joints.Length; i++) joints[i] *= root;
            // All joints are rigid. Only the weighted seams need their
            // normals renormalized. Cancel the common scale once per animal.
            float inverse = 1 / size;
            for (int i = 0; i < Pose.Length; i++)
            {
                ref readonly Binding point = ref bind[i];
                ref readonly M a = ref joints[point.Joint];
                V p = V.Transform(point.At, a);
                V n = V.TransformNormal(point.Normal, a);
                if (point.Weight > 0)
                {
                    ref readonly M b = ref joints[point.Other];
                    p = V.Lerp(p, V.Transform(point.At - point.Pivot, b), point.Weight);
                    n = V.Normalize(V.Lerp(n, V.TransformNormal(point.Normal, b), point.Weight));
                }
                else n *= inverse;
                Pose[i] = new Frame { At = p, Normal = n };
            }
        }

        // A dark lid surrounds the convex, sky-reflecting cornea. Keep the
        // pupil on the eye so it can rotate independently of a grazing skull.
        static void Eye(AnimalForm form, int s, V at, float yaw, int brow, int iris, int pupil = -1)
        {
            bool lateral = pupil >= 0;
            V outwards = new V(Sin(yaw), 0, Cos(yaw));
            V along = V.Cross(Y, outwards) + Y * (s * (lateral ? .02f : .18f));
            Section Loop(float z, float w, float h, int c, int low = -1) =>
                new Section(Head, at + outwards * z, along * w, Y * h, c, low);
            form.Loft(12, Fibre, at - outwards * .068f, at + outwards * .007f,
                Loop(-.042f, .063f, .049f, brow),
                Loop(-.015f, .048f, .032f, brow, Workshop.Tint(brow, 1.29f)),
                Loop(.001f, .031f, .017f, 0x281e1b, 0x433029),
                Loop(.005f, .023f, .0125f, 0x1d1512));
            form.Loft(12, Cornea, at - outwards * .008f, at + outwards * .011f,
                Loop(.003f, .023f, .014f, 0x150f0e),
                Loop(.006f, .016f, .013f, 0x503322),
                Loop(.009f, .012f, .0115f, Workshop.Tint(iris, .72f), iris));
            if (lateral)
                form.Oval(pupil, Z * .011f, new V(.011f, .0043f, .001f), 0x150f0b, Cornea, 8);
            else
                form.Loft(10, Cornea, at + outwards * .008f, at + outwards * .013f,
                    Loop(.011f, .0072f, .0074f, 0x110c0a));
        }

        static M Place(V at, float pitch = 0, float yaw = 0, float roll = 0) =>
            M.CreateRotationZ(roll) * M.CreateRotationX(pitch) * M.CreateRotationY(yaw) * M.CreateTranslation(at);

        static float Cycle(float t) => t - Floor(t);
        static float Pulse(float t) => .5f - .5f * Cos(t);
    }
}

using System;
using Labyrinth.Contracts;
using V = System.Numerics.Vector3;
using M = System.Numerics.Matrix4x4;
using static System.MathF;

namespace Labyrinth.Art
{
    // One reusable skin per occupied species and level of detail. Author in
    // adult lengths along +Z, then convert to metres at the surveyed support.
    // The destination belongs to the whole flock. Posing allocates nothing
    // and carries no state from one member to the next.
    public sealed partial class WildBody
    {
        public readonly AnimalSpecies Species;
        public readonly AnimalSkin.Coating[] Coat;
        public readonly int[] Indices;
        readonly Binding[] bind;
        readonly M[] bones;
        readonly AnimalForm mesh;
        readonly bool fine;
        readonly Creature form;
        const int Body = 0, Neck = 1, Head = 2, Tail = 3, Tip = 4, Ear = 5, Leg = 8;
        const int Hide = 0, Eye = 1, Metal = 2, Fur = 3;
        const float Tau = 2 * PI;
        static readonly V X = V.UnitX, Y = V.UnitY, Z = V.UnitZ;
        static readonly int[] Sides = { -1, 1 };

        public WildBody(AnimalSpecies species, bool detailed) : this(species, detailed, false) { }

        // Keep articulated legs on mammals even in the distance.
        // At insect scale retain the thorax, head and moving abdomen.
        public WildBody Silhouette() => !fine && (Mammal || form == Creature.Ant || form == Creature.Beetle ||
            form == Creature.Cricket || Spider) ? new WildBody(Species, false, true) : this;

        WildBody(AnimalSpecies species, bool detailed, bool outline)
        {
            if (species.Form == Creature.None || !(species.Length > 0) || !Rules.Finite(species.Length))
                throw new ArgumentException("Animal has no adult dimensions", nameof(species));
            Species = species;
            form = species.Form;
            fine = detailed;
            mesh = new AnimalForm(smooth: outline && Mammal);
            if (Mammal) BuildMammal(outline);
            else if (Bird) BuildBird();
            else if (Small) BuildSmall(outline);
            else BuildRiver();
            bind = mesh.Bindings();
            if (Mammal) FitMuzzle();
            if (Bird) FitToes();
            Indices = mesh.Indices();
            mesh = null;
            Coat = new AnimalSkin.Coating[bind.Length];
            int count = 8;
            for (int i = 0; i < bind.Length; ++i)
            {
                if (Mammal && bind[i].Joint == UpperLid) FitLid(ref bind[i]);
                var b = bind[i];
                count = Math.Max(count, Math.Max(b.Joint, b.Other) + 1);
                // Align the nap along the spine or flight feathers. The
                // pattern lives on the skin, fixed through a stride.
                V p = b.At * species.Length;
                bool wing = Bird && b.Joint >= Leg && (b.Joint - Leg) % 3 != 2;
                V uv = wing ? new V(p.Z + .27f * p.Y, p.X, 0) :
                              new V(p.Y - .37f * Abs(p.X) + .28f * p.Z, p.Z + .18f * p.Y, 0);
                if (b.Material == Fur)
                {
                    if (Mammal) Pelt(ref b, ref uv, i < torso);
                    else if (Bird && !Bat) b.Color = Plume(b, wing);
                    float fleck = Sin(41 * p.Z + 67 * p.X) * Cos(55 * p.Y + 37 * p.Z);
                    uv.X += .006f * fleck;
                    uv *= wing ? 4.5f : 2.8f;
                    b.Color = Workshop.Tint(b.Color, .96f + .096f * b.Normal.Y + .095f * fleck);
                }
                Coat[i] = new AnimalSkin.Coating(b, uv);
            }
            bones = new M[count];
            if (Bird) FoldWings();
        }

        internal bool Mammal => form == Creature.Hare || form == Creature.Rodent || form == Creature.Deer ||
            form == Creature.Goat || form == Creature.Boar || form == Creature.Fox || form == Creature.Cat ||
            form == Creature.Wolf || form == Creature.Otter || form == Creature.Weasel;
        bool Bird => WildRange.HasWingBones(form);
        bool Small => form <= Creature.Snail || form == Creature.Dragonfly || form == Creature.Crab;

        static float Phase(int member) => member * .39f;

        V Articulate(in WildPose pose, float seconds, int member, in Buoyancy floating = default)
        {
            for (int i = 0; i < bones.Length; ++i) bones[i] = M.Identity;
            float size = Species.Length;
            float stride = pose.Travel / size;
            float time = seconds + Phase(member);
            float rise = 0;
            if (Mammal) rise = Stride(pose, stride, time);
            else if (Bird) rise = Flight(pose, time);
            else if (Small) rise = Crawl(pose, stride, time);
            else rise = Swim(pose, stride, time, floating);
            float pitch = pose.Pitch;
            // Approach grade belongs to the flight, never the perch.
            if (Bird) pitch *= pose.Speed > 0 ? 1 - foldWeight : 0;
            float yaw = pose.Forward.Yaw + (form == Creature.Crab ? .5f * PI : 0);
            M root;
            if (Bat && pose.Roost > 0)
            {
                float grip = pose.Roost;
                // Fold into the inverted roost about the hind claws.
                // On release the chest swings below the branch before
                // the first full wingstroke.
                root = M.CreateTranslation(-gripCenter * grip) *
                       M.CreateRotationX(pitch + (.5f * PI - pitch) * grip) * M.CreateRotationY(yaw);
                rise -= .386f * Sin(PI * grip);
            }
            else root = M.CreateRotationX(pitch) * M.CreateRotationY(yaw);
            var ride = floating.Attitude;
            if (ride.Pitch != 0 || ride.Roll != 0)
                root = Hinge(-rise * Y, -ride.Pitch, 0, -ride.Roll) * root;
            V origin = new V(pose.At.X, pose.Y + rise * size, pose.At.Z);
            for (int i = 0; i < bones.Length; ++i) bones[i] *= root;
            return origin;
        }

        public void Pose(in WildPose pose, float seconds, int member, AnimalSkin.Frame[] target, int start = 0,
                         in Buoyancy floating = default)
        {
            V origin = Articulate(pose, seconds, member, floating);
            if (floating.Shoal != null && Turtle && Marine) ClearBank(floating.Shoal, origin);
            float size = Species.Length;
            for (int i = 0; i < bind.Length; ++i)
            {
                ref readonly var b = ref bind[i];
                ref readonly var m = ref bones[b.Joint];
                V p = V.Transform(b.At, m);
                V n = V.TransformNormal(b.Normal, m);
                if (b.Weight > 0)
                {
                    ref readonly var other = ref bones[b.Other];
                    p = V.Lerp(p, V.Transform(b.At, other), b.Weight);
                    n = V.Normalize(V.Lerp(n, V.TransformNormal(b.Normal, other), b.Weight));
                }
                if (folded != null && folded[i].Normal != V.Zero && foldWeight > 0)
                {
                    p = V.Lerp(p, V.Transform(folded[i].At, bones[Body]), foldWeight);
                    n = V.Normalize(V.Lerp(n, V.TransformNormal(folded[i].Normal, bones[Body]), foldWeight));
                }
                // Scale around the support, leaving all normals unit length.
                target[start + i] = new AnimalSkin.Frame { At = origin + p * size, Normal = n };
            }
        }

        static float Cycle(float t) => t - Floor(t);

        // Roll, pitch, then yaw around the joint. Rotate the offset to the
        // pivot with the first turn and carry it through any remaining turns.
        internal static M Hinge(V pivot, float pitch, float yaw = 0, float roll = 0)
        {
            M m;
            if (roll != 0)
            {
                m = M.CreateRotationZ(roll);
                m.Translation = V.TransformNormal(-pivot, m);
                if (pitch != 0) m *= M.CreateRotationX(pitch);
                if (yaw != 0) m *= M.CreateRotationY(yaw);
            }
            else if (pitch != 0)
            {
                m = M.CreateRotationX(pitch);
                m.Translation = V.TransformNormal(-pivot, m);
                if (yaw != 0) m *= M.CreateRotationY(yaw);
            }
            else
            {
                if (yaw == 0) return M.Identity;
                m = M.CreateRotationY(yaw);
                m.Translation = V.TransformNormal(-pivot, m);
            }
            m.Translation += pivot;
            return m;
        }

        static Section Belt(int joint, V p, float w, float h, int pigment, int underside = -1,
                            int second = 0, float weight = 0) =>
            new Section(joint, p, X * w, Y * h, pigment, underside, second, default, weight);

        void Orb(int bone, V p, float w, float h, float d, int dye, int surface = Hide, int sides = 7) =>
            mesh.Oval(bone, p, new V(w, h, d), dye, surface, fine ? sides : 4);

        void Stem(int bone, V a, V b, float r, float tip, int color, int material = Hide) =>
            mesh.Reed(bone, a, b, r, tip, color, material, fine ? 5 : 3);

        // A tapered, cambered surface. Side is the chord at the widest
        // point. Flattening happens in bind space before normals are baked.
        void Blade(int bone, V a, V b, V side, float thickness, int baseColor, int tipColor, int material = Hide)
        {
            var up = V.Normalize(V.Cross(b - a, side)) * thickness;
            mesh.Loft(fine ? 5 : 3, material, a, b,
                new Section(bone, V.Lerp(a, b, .23f), side * .79f, up, baseColor),
                new Section(bone, V.Lerp(a, b, .64f), side, up * .66f, tipColor));
        }

        void Eyes(int bone, float width, float y, float z, float r, int iris, bool lateral = true)
        {
            if (!fine) return;
            foreach (int s in Sides)
            {
                var p = new V(s * width, y, z);
                var outwards = lateral ? new V(s * .87f, .07f, .49f) : new V(s * .33f, 0, .94f);
                Orb(bone, p, r, r, r, 0x251914, Hide, 6);
                p += outwards * (.28f * r);
                Orb(bone, p, .83f * r, .81f * r, .86f * r, iris, Eye, 6);
                p += outwards * (.50f * r);
                Orb(bone, p, .53f * r, .64f * r, .59f * r, 0x100d0b, Eye, 6);
            }
        }
    }
}

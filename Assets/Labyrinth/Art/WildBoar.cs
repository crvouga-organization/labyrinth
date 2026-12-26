using Labyrinth.Contracts;
using V = System.Numerics.Vector3;
using M = System.Numerics.Matrix4x4;
using static System.MathF;
using static Labyrinth.Art.Workshop;

namespace Labyrinth.Art
{
    public sealed partial class WildBody
    {
        // Weight over the forefeet. Carry the slope from a light rump
        // up to the bristled withers, below the measured head hinges.
        void BoarBack(ref V rear, Section[] shape)
        {
            float h = cut.High, w = cut.Wide, d = cut.Deep;
            rear.Y = h - .20f * d;
            void Rib(int i, float rise, float width, float depth)
            {
                var ring = shape[i];
                shape[i] = Belt(Body, new V(0, h + rise * d, ring.Center.Z),
                                w * width, d * depth, ring.Back, ring.Belly);
            }
            Rib(0, -.20f, .379f, .434f);
            Rib(1, -.18f, .715f, .795f);
            Rib(2, -.14f, .891f, .893f);
            Rib(3, -.06f, .919f, .935f);
            Rib(4,  .04f, 1.04f, 1.042f);
            Rib(5,  .08f, 1.08f, 1.091f);
        }

        // A single low mane from the rump to the base of the neck.
        // Bury its edges in the same dorsal rings and keep their weights
        // through the shoulder turn. The longest bristles lie back.
        void GuardHair(Section[] rings)
        {
            var ridge = new Section[11];
            for (int i = 0; i < ridge.Length; ++i)
            {
                var rib = rings[i + 3];
                float rise = Rules.Ease(i * .159f) * Rules.Ease((11 - i) * .292f);
                float lift = .068f + rise * (.113f + .016f * Sin(i * 2.29f));
                ridge[i] = new Section(rib.Joint, rib.Center + rib.Up * .886f,
                    rib.Side * (.272f + .247f * rise), rib.Up * lift - Z * (.024f * rise),
                    rib.Back, rib.Belly, rib.Other, rib.Pivot, rib.Weight);
            }
            mesh.Loft(8, Fur, rings[2].Center + rings[2].Up * .82f,
                      rings[14].Center + rings[14].Up * .82f, ridge);
        }

        // Lower canines emerge from the cheek, curling up and back.
        void Tusk(V gum, int side)
        {
            V outwards = X * side;
            mesh.Loft(6, Hide, gum - .021f * Y, gum + outwards * .047f + .087f * Y - .039f * Z,
                new Section(Head, gum, X * .012f, Z * .017f, 0x865b3d),
                new Section(Head, gum + outwards * .028f + Y * .019f, X * .013f, Z * .017f, 0xc79b69),
                new Section(Head, gum + outwards * .044f + Y * .057f - Z * .015f, X * .008f, Z * .010f, 0xf1d5a4));
        }

        const float BoarSnout = .488f; // half width, in units of cheek radius
        V Snout(V origin) => origin + V.Transform(bind[lip].At, bones[Head]) * Species.Length;

        internal V WakeSnout(in WildPose pose, int member, float seconds) =>
            Snout(Articulate(pose, seconds, member));

        // A low pass across the litter. Sample the same lip used to
        // set jaw height once per stroke, even behind the listener.
        // Do not replay contacts on first sight or after a long pause.
        internal void Scratch(in WildPose pose, int range, int member, float previous, float now,
                              System.Action<Point, float, ulong> heard)
        {
            if (pose.Action != WildAction.Feed || pose.Support != WildSupport.Ground ||
                pose.Effort < 1 || pose.Speed != 0 || previous >= now || now - previous > .2f) return;
            // A quarter of the way through the grounded half, the
            // rooting snout is sweeping sideways and gathering soil.
            const float touch = 1.25f * PI;
            float offset = Phase(member);
            int stroke = (int)Floor(((now + offset) * ForageRate - touch) / Tau);
            if (stroke <= Floor(((previous + offset) * ForageRate - touch) / Tau)) return;
            float seconds = (stroke * Tau + touch) / ForageRate - offset;
            V anchor = Articulate(pose, seconds, member);
            V nose = Snout(anchor);
            ulong id = Rules.Stream(((ulong)(uint)range << 32) | (uint)member, (uint)stroke);
            heard(new Point(nose.X, nose.Z), nose.Y, id);
        }

        // The snout works sideways through litter before lifting it.
        // Swing about the supported shoulder in the plane of the bank.
        // Neither the feet nor the waterline of a drink take that turn.
        void Root(in WildPose pose, float time, float reach)
        {
            float yaw = (.174f * Cos(time * ForageRate) + .048f * Sin(time * (.5f * ForageRate))) * reach;
            V center = V.Transform(collar, bones[Body]);
            V axis = V.Normalize(new V(-pose.CrossSlope, 1, 0));
            M turn = M.CreateTranslation(-center) * M.CreateFromAxisAngle(axis, yaw) * M.CreateTranslation(center);
            bones[Neck] *= turn;
            bones[Head] *= turn;
        }
    }

    public sealed partial class WildBatch
    {
        // Routed flocks remain in atlas order, with some species drawn
        // elsewhere. Read only the confirmed sleeper that just stirred.
        public bool WakingBoar(in WildEncounter e, int clock, float seconds, out V nose)
        {
            nose = default;
            int lo = 0, hi = all.Length;
            while (lo < hi)
            {
                int m = (lo + hi) / 2;
                if (all[m].Route.Index < e.Range) lo = m + 1;
                else hi = m;
            }
            if (lo == all.Length) return false;
            var r = all[lo].Route;
            if (r.Index != e.Range || r.Species.Form != Creature.Boar || e.Slot >= r.Slots ||
                !r.ObserveSlot(WildEncounter.Clock(clock, e.Delay), e.Slot, out int member, out var p)) return false;
            p = e.Adjust(p);
            if (p.Action != WildAction.Rest || p.Support != WildSupport.Ground ||
                p.Speed > 0 || p.Effort < .8f) return false;
            if (supports != null) p = supports.Place(r, p);
            nose = all[lo].Near.WakeSnout(p, member, seconds);
            return true;
        }
    }
}

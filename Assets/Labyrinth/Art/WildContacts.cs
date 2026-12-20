using System.Collections.Generic;
using Labyrinth.Contracts;
using V = System.Numerics.Vector3;
using static System.MathF;

namespace Labyrinth.Art
{
    // World metres. These three pieces follow the same joint matrices
    // as the coat. A guest can lower a held tool without consulting a
    // camera, skinning another mesh or predicting an animal's decision.
    public readonly struct WildCapsule
    {
        public readonly V A, B;
        public readonly float Radius;

        internal WildCapsule(V a, V b, float radius)
        {
            A = a; B = b; Radius = radius;
        }
    }

    public readonly struct WildContact
    {
        public readonly int Range, Member;
        public readonly AnimalSpecies Species;
        public readonly WildPose Pose;
        public readonly WildCapsule Trunk, Neck, Head;

        internal WildContact(int range, int member, AnimalSpecies species, in WildPose pose,
                             WildCapsule trunk, WildCapsule neck, WildCapsule head)
        {
            Range = range; Member = member; Species = species; Pose = pose;
            Trunk = trunk; Neck = neck; Head = head;
        }
    }

    public sealed partial class WildBody
    {
        internal WildContact Project(int range, int member, in WildPose pose, float seconds)
        {
            var root = Articulate(pose, seconds, member);
            float scale = Species.Length;
            V At(int bone, V p) => root + V.Transform(p, bones[bone]) * scale;
            if (form == Creature.Snake)
            {
                int last = bones.Length - 1;
                var tail = At(0, new V(0, .024f, -.48f));
                var mid = At(last / 2, new V(0, .039f, -.045f));
                var skull = At(last, jaw);
                return new WildContact(range, member, Species, pose, new WildCapsule(tail, mid, .097f * scale),
                    new WildCapsule(mid, skull, .097f * scale), new WildCapsule(skull, skull, .078f * scale));
            }

            float torso = Mammal ? Max(cut.Deep, cut.Wide) : Turtle ? .33f : .07f;
            float cheek = Mammal ? cut.Cheek : Turtle ? .095f : .08f;
            var shoulder = Mammal ? collar : new V(0, hip.Y, .17f);
            var rear = Mammal ? new V(0, hip.Y - .37f * cut.Deep, -.312f) : hip + Z * torso * .6f;
            var nape = At(Neck, shoulder);
            var face = At(Head, jaw);
            var nose = At(Head, jaw - Y * (.39f * cheek) +
                Z * (Mammal ? cut.Nose - jaw.Z - .53f * cheek : .5f * cheek));
            return new WildContact(range, member, Species, pose,
                new WildCapsule(At(Body, rear), At(Body, shoulder), torso * 1.08f * scale),
                new WildCapsule(nape, face, (cheek + .21f * torso) * scale),
                new WildCapsule(face, nose, 1.12f * cheek * scale));
        }
    }

    public sealed partial class WildBatch
    {
        // Use the spatial index at the sailor, even when the sailor is
        // off screen. Search a full body beyond the reach of the tool.
        public ContactVisits Contacts(Point at, float radius, float clock, float seconds, in WildPassage passage) =>
            new ContactVisits(this, at, radius, clock, seconds, passage);

        public struct ContactVisits
        {
            readonly WildBatch batch;
            readonly List<Flock> bank;
            readonly Point at;
            readonly float radius, clock, seconds;
            readonly WildPassage passage;
            readonly int count;
            int index, slot;
            public WildContact Current { get; private set; }

            internal ContactVisits(WildBatch batch, Point at, float radius, float clock,
                                   float seconds, in WildPassage passage)
            {
                this.batch = batch;
                this.at = at;
                this.radius = radius;
                this.clock = clock;
                this.seconds = seconds;
                this.passage = passage;
                // The narrowest walking range in the index includes
                // at least 22 metres around its full fitted path.
                int chunk = radius > 20 ? -1 : SurveyGrid.Owner(batch.frame.ToGeographic(at));
                bank = chunk < 0 ? null : batch.nearby[chunk];
                count = chunk < 0 ? batch.all.Length : bank?.Count ?? 0;
                index = slot = 0;
                Current = default;
            }

            public ContactVisits GetEnumerator() => this;

            public bool MoveNext()
            {
                for (; index < count; ++index, slot = 0)
                {
                    var f = bank == null ? batch.all[index] : bank[index];
                    var r = f.Route;
                    if (!r.Walking) continue;
                    float reach = radius + 1.5f * r.Species.Length;
                    if (at.X + reach < r.Minimum.X || at.X - reach > r.Maximum.X ||
                        at.Z + reach < r.Minimum.Z || at.Z - reach > r.Maximum.Z) continue;
                    while (slot < r.Slots)
                    {
                        if (!passage.Observe(r, slot++, clock, out int member, out var pose) ||
                            (at - pose.At).Squared > reach * reach) continue;
                        if (batch.supports != null) pose = batch.supports.Place(r, pose);
                        Current = f.Near.Project(r.Index, member, pose, seconds);
                        return true;
                    }
                }
                return false;
            }
        }
    }
}

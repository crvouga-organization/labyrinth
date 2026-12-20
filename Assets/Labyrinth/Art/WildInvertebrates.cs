using Labyrinth.Contracts;
using V = System.Numerics.Vector3;
using M = System.Numerics.Matrix4x4;
using static System.MathF;
using static Labyrinth.Art.Workshop;

namespace Labyrinth.Art
{
    public sealed partial class WildBody
    {
        bool Crab => form == Creature.Crab;
        bool Spider => form == Creature.Spider;
        bool Darter => form == Creature.Dragonfly;
        bool Fly => form == Creature.Fly;
        bool Bee => form == Creature.Bee;
        bool Skipper => form == Creature.Butterfly;
        int Pairs => Crab || Spider ? 4 : 3;

        void BuildSmall(bool outline)
        {
            if (form == Creature.Snail) { Shell(); return; }
            bool ant = form == Creature.Ant, beetle = form == Creature.Beetle;
            bool cricket = form == Creature.Cricket;
            bool band = Bee || (Fly && Species.Activity == Behaviour.Pollinate);
            int ink = 0x281914;
            int dye = form switch
            {
                Creature.Ant => 0x8c3517,
                Creature.Beetle => 0x725727,
                Creature.Moth => 0x866653,
                Creature.Butterfly => 0xd47f18,
                Creature.Crab => 0x9e4029,
                Creature.Dragonfly => 0x208692,
                Creature.Spider => 0x9b5027,
                _ => band ? (Species.Home == Refuge.Burrow ? 0xab692c : 0xe5a425) : 0x4f3b26
            };
            float y = Crab ? .239f : Darter ? .117f : Spider ? .269f : beetle ? .206f : .161f;
            float w = Crab ? .567f : Spider ? .187f : beetle ? .249f : ant ? .093f : Darter ? .067f : .151f;
            float h = Crab ? .204f : Darter ? .067f : w * .818f;
            float head = Darter ? .371f : Crab ? .263f : .319f;
            int material = beetle || Darter ? Metal : Bee || form == Creature.Moth ? Fur : Hide;
            jaw = new V(0, y, head);
            if (Crab)
                mesh.Loft(fine ? 10 : 5, Hide, new V(0, y, -.47f), new V(0, y, .48f),
                    Belt(Body, new V(0, y, -.336f), w * .74f, h * .72f, dye, 0xd6ae78),
                    Belt(Body, new V(0, y, 0), w, h, 0xaa5a3c, 0xe29e60),
                    Belt(Body, new V(0, y, .308f), w * .834f, h * .78f, dye, ink));
            else
            {
                float waist = ant ? .18f : Spider ? .52f : .82f;
                float broad = Darter ? .373f : ant ? 1.39f : Spider ? 1.24f : 1;
                if (outline)
                {
                    // Single connected volume. Share the true mass and
                    // articulation of each section with the nearer rig.
                    float r = Spider ? .12f : beetle ? .14f : ant ? .124f : .135f;
                    float thorax = (y + h) * .5f;
                    mesh.Loft(4, material, new V(0, y, -.53f), jaw + Z * r,
                        Belt(Tail, new V(0, y, -.28f), w * broad, h * broad, dye, ink),
                        Belt(Body, new V(0, y, -.031f), w * waist, h * waist, dye),
                        // Include the shadow of the planted legs in
                        // the underside of the distant thorax.
                        Belt(Body, new V(0, thorax, .115f), w, thorax, dye, ink),
                        Belt(Head, jaw, r, .863f * r, ant ? dye : ink));
                    return;
                }
                mesh.Loft(fine ? 8 : 4, material, new V(0, y, -.53f), jaw,
                    Belt(Tail, new V(0, y, -.446f), w * broad * .596f, h * broad * .61f, ink),
                    Belt(Tail, new V(0, y, -.36f), w * broad * .859f, h * broad * .861f, dye),
                    Belt(Tail, new V(0, y, -.293f), w * broad, h * broad, band || Darter ? ink : dye),
                    Belt(Tail, new V(0, y, -.212f), w * broad, h * broad, dye),
                    Belt(Tail, new V(0, y, -.155f), w * broad * .8f, h * broad * .819f, band || Darter ? ink : dye),
                    Belt(Body, new V(0, y, -.031f), w * waist, h * waist, dye),
                    Belt(Body, new V(0, y, .115f), w, h, band ? 0x926128 : dye),
                    Belt(Body, new V(0, y, head - .062f), w * .753f, h * .821f, ant ? dye : ink));
                float skull = Spider ? .12f : beetle ? .14f : ant ? .124f : .135f;
                Orb(Head, jaw, skull, skull * .863f, skull, ant ? dye : ink, material, 6);
                if (beetle && fine)
                    Stem(Body, new V(0, y + h, -.18f), new V(0, y + h, .227f), .012f, .006f, ink);
            }
            if (fine)
            {
                foreach (int s in Sides)
                {
                    V eye = jaw + new V(s * (Crab ? .243f : .081f), Crab ? .149f : .043f, .068f);
                    float r = Darter ? .094f : Fly ? .073f : .038f;
                    Orb(Head, eye, r, r, r, Darter ? 0x1e5d55 : Fly ? 0x711d10 : 0x160d09, Eye, 6);
                    if (Spider || Crab || Darter || Fly) continue;
                    float length = cricket ? .746f : ant ? .336f : .219f;
                    V tip = eye + length * new V(s * .736f, .735f, .813f);
                    Stem(Head, eye, tip, .009f, .003f, ink);
                    if (Skipper || Bee) Orb(Head, tip, .012f, .027f, .016f, 0x604523, Hide, 4);
                }
                if (Species.Activity == Behaviour.Pollinate)
                    Stem(Head, jaw + Z * .093f, jaw - Y * .108f + Z * .244f, .017f, .004f, ink);
            }
            if (WildRange.Flies(form))
            {
                Wings(0, dye);
                if (!Fly && !Bee) Wings(1, dye);
            }
            if (!fine && WildRange.Flies(form)) return;
            legs = new Limb[2 * Pairs];
            for (int j = 0; j < legs.Length; ++j)
            {
                float end = 1f - 2f * (j / 2) / (Pairs - 1);
                int s = Sides[j & 1], id = Leg + j * 2;
                float span = Crab ? 1.062f : Spider ? .821f : Darter ? .162f : cricket && end < 0 ? .486f : .387f;
                float r = Crab ? .061f : Spider ? .023f : .014f;
                V root = new V(s * w * .639f, y, Crab ? .284f * end : .126f + .089f * end);
                V knee = new V(s * span * .79f, cricket && end < 0 ? .658f : Crab ? .391f : y * 1.57f, .087f + .363f * end);
                V foot = new V(s * span, 0, .105f + (Spider ? .716f : Crab ? .64f : .433f) * end);
                legs[j] = new Limb(root, knee, foot, foot);
                Stem(id, root, knee + (knee - root) * .045f, cricket && end < 0 ? r * 2.62f : r, r * .82f, dye);
                Stem(id + 1, knee + (knee - foot) * .041f, foot, r * .72f, r * .132f, ink);
                if (!Crab || j >= 2) continue;
                V claw = new V(s * .577f, .352f, .738f);
                Stem(Head, root, claw, .102f, .117f, 0x87230d);
                Orb(Head, claw, .145f, .129f, .206f, 0xc54818, Hide, 6);
                foreach (int jawSide in Sides)
                    Blade(Head, claw, claw + new V(-s * .158f, jawSide * .088f, .314f),
                          X * .054f, .04f, 0xd05b24, 0xf2c396);
            }
        }

        void Wings(int pair, int dye)
        {
            bool moth = form == Creature.Moth;
            float span = Darter ? .726f : Fly ? .664f : Bee ? .793f : Skipper ? 1.19f : 1.069f;
            float chord = Darter ? .083f : Bee || Fly ? .171f : .342f;
            int surface = Skipper || moth ? Fur : Hide;
            int pigment = Darter || Fly || Bee ? 0xb8c4b2 : dye;
            for (int i = 0; i < 2; ++i)
            {
                int s = Sides[i], id = Tip + pair * 2 + i;
                var root = jaw + new V(s * .058f, .067f, -.171f - pair * .116f);
                var point = root + new V(s * span * (pair == 0 ? 1 : .766f), .052f,
                    Darter ? (pair == 0 ? .149f : -.271f) : Bee || Fly ? -.377f : pair == 0 ? .259f : -.612f);
                Blade(id, root, point, Z * chord, .014f, pigment, Skipper ? 0x442211 : Tint(pigment, .72f), surface);
                if (!fine) continue;
                if (moth || Skipper)
                {
                    V p = V.Lerp(root, point, .689f) + Y * .011f;
                    Orb(id, p, .136f, .009f, .093f, 0x3c2318, Hide, 6);
                    Orb(id, p + Y * .007f, .081f, .008f, .059f, 0xf0c671, Hide, 6);
                }
                else
                    Stem(id, root, point, .01f, .004f, 0x63574a);
            }
        }

        void Shell()
        {
            mesh.Loft(fine ? 9 : 4, Hide, new V(0, .031f, -.50f), new V(0, .146f, .514f),
                Belt(Tail, new V(0, .047f, -.36f), .119f, .048f, 0x805736),
                Belt(Body, new V(0, .063f, .054f), .159f, .065f, 0xa57a4a),
                Belt(Head, new V(0, .093f, .38f), .094f, .079f, 0xaa835b));
            jaw = new V(0, .128f, .417f);
            V p = new V(0, .349f, -.062f);
            int dark = 0x523219, amber = 0xb87e46;
            mesh.Loft(fine ? 15 : 6, Hide, p - X * .209f, p + X * .21f,
                new Section(Body, p - X * .183f, Z * .134f, Y * .136f, dark),
                new Section(Body, p - X * .117f, Z * .24f, Y * .243f, amber),
                new Section(Body, p, Z * .272f, Y * .271f, dark),
                new Section(Body, p + X * .126f, Z * .239f, Y * .234f, amber),
                new Section(Body, p + X * .18f, Z * .128f, Y * .127f, dark));
            foreach (int s in Sides)
            {
                V tip = jaw + new V(.118f * s, .202f, .131f);
                Stem(Head, jaw, tip, .019f, .008f, 0x6a4224);
                Orb(Head, tip, .019f, .023f, .019f, 0x241711, Eye, 5);
                if (!fine) continue;
                V last = p + X * (s * .214f);
                for (int j = 1; j <= 17; ++j)
                {
                    float a = .718f * j, r = .0098f * j;
                    V next = p + X * (s * (.216f - 1.76f * r * r)) + Y * (r * Cos(a)) + Z * (r * Sin(a));
                    Stem(Body, last, next, .008f, .009f, 0xe1af71);
                    last = next;
                }
            }
        }

        float Crawl(in WildPose pose, float distance, float t)
        {
            if (form == Creature.Snail)
            {
                float wave = Sin(distance * 31);
                bones[Head] = Hinge(jaw, .11f * wave, .146f * Sin(t * 1.683f));
                bones[Tail] = M.CreateTranslation(0, 0, .017f * wave);
                return 0;
            }
            bool air = pose.Support == WildSupport.Air;
            float reach = pose.Action == WildAction.Feed ? pose.Effort : 0;
            bones[Head] = Hinge(jaw, .218f * reach, .092f * Sin(t * 2.473f));
            bones[Tail] = Hinge(jaw - Z * .349f, air ? .154f : .023f, .044f * Sin(distance * 13));
            if (WildRange.Flies(form))
            {
                // Fast bee and fly strokes are shown as the exposed sweep,
                // never strobing at an aliased fraction of the camera rate.
                float beat = t * Tau * (Skipper ? 7.13f : 9.58f);
                for (int i = 0; i < 4; ++i)
                {
                    int s = Sides[i & 1];
                    int rear = i / 2;
                    var root = jaw + new V(s * .058f, .067f, -.171f - rear * .116f);
                    float angle = Darter ? .29f * Sin(beat + PI * rear) :
                        Bee || Fly ? .268f : .271f + .754f * Sin(beat - .249f * rear);
                    float fold = Skipper ? 1.41f : Darter ? .146f : .112f;
                    bones[Tip + i] = Hinge(root, 0, !air && !Skipper && !Darter ? s * .846f : 0, s * (air ? angle : fold));
                }
            }
            if (legs == null) return air || Darter || !WildRange.Flies(form) ? 0 : -.032f;
            float stride = Crab ? .493f : Spider ? .762f : .516f;
            float move = Rules.Ease(pose.Speed / (.046f + .33f * Species.Length));
            for (int j = 0; j < legs.Length; ++j)
            {
                int id = Leg + j * 2;
                var limb = legs[j];
                float phase = distance / stride + ((j & 1) + (j / 2)) * .5f;
                float foot = Foot(phase, Spider ? .59f : .648f, out float lift);
                V along = Crab ? -X : Z;
                V goal = air ? V.Lerp(limb.Ankle, limb.Top, .55f) - Z * .12f :
                    limb.Ankle + (along * (foot * stride) + Y * (lift * .107f)) * move;
                Reach(id, limb, limb.Top, goal);
            }
            return 0;
        }
    }
}

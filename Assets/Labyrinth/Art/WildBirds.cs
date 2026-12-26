using Labyrinth.Contracts;
using V = System.Numerics.Vector3;
using M = System.Numerics.Matrix4x4;
using static System.MathF;
using static Labyrinth.Art.Workshop;

namespace Labyrinth.Art
{
    public sealed partial class WildBody
    {
        bool Bat => form == Creature.Bat;
        bool Heron => form == Creature.Waterbird && Species.Activity == Behaviour.Fish;
        float wing, breast, foldedSpan, foldWeight;
        int mantle, underside;
        AnimalSkin.Frame[] folded;

        const float Hook = .47f;
        static readonly V Haunch = new V(0, .165f, -.198f);
        V gripCenter;

        // A corner of the last toe ring can reach below its tip.
        // Fit each foot to the actual extreme at this level of detail.
        // Hanging bats hook the hind claws, then turn about their grip.
        void FitToes()
        {
            var curl = Hinge(Haunch, Hook);
            for (int side = 0; side < 2; ++side)
            {
                int foot = Leg + 3 * side + 2;
                float floor = float.PositiveInfinity;
                foreach (var joint in bind)
                    if (joint.Joint == foot)
                    {
                        floor = Min(floor, joint.At.Y);
                        if (Bat)
                        {
                            var bent = V.Transform(joint.At, curl);
                            if (bent.Z < gripCenter.Z) gripCenter = new V(0, bent.Y, bent.Z);
                        }
                    }
                if (Bat) continue;
                for (int i = 0; i < bind.Length; ++i)
                    if (bind[i].Joint == foot) bind[i].At.Y -= floor;
            }
        }

        // Secondary rest coordinates. Overlap the primary feathers along
        // the flank as the hand closes. Keep toes outside the wing skin.
        void FoldWings()
        {
            folded = new AnimalSkin.Frame[bind.Length];
            for (int i = 0; i < bind.Length; ++i)
            {
                ref readonly var b = ref bind[i];
                if (b.Joint < Leg || (b.Joint - Leg) % 3 == 2) continue;
                int side = b.Joint < Leg + 3 ? -1 : 1;
                float u = Abs(b.At.X) / wing, chord = b.At.Z / wing;
                // A folded primary sweeps towards the tail. Leaving
                // the entire chord upright would turn a closed wing
                // into a tall comb. Transform the normal by the same
                // curved surface's cofactor matrix.
                float thick = b.At.Y - breast - .056f;
                float curve = Sin(PI * u), rate = PI * Cos(PI * u);
                float wide = foldedSpan * (1.017f - .689f * u + .408f * curve - 1.61f * chord * chord);
                var p = new V(side * (wide + thick * .627f),
                              breast + .047f - .103f * u + .013f * curve - .311f * chord,
                              .109f - .469f * u + .413f * chord);
                var x = new V(foldedSpan * (-.689f + .408f * rate),
                              side * (-.103f + .013f * rate), -side * .469f) / wing;
                var y = X * (side * .627f);
                var z = new V(-3.22f * chord * foldedSpan * side, -.311f, .413f) / wing;
                var n = V.Cross(y, z) * b.Normal.X + V.Cross(z, x) * b.Normal.Y + V.Cross(x, y) * b.Normal.Z;
                folded[i] = new AnimalSkin.Frame { At = p, Normal = V.Normalize(n) };
            }
        }
        readonly V[] shoulder = new V[2], wrist = new V[2];

        void BuildBird()
        {
            bool owl = form == Creature.Owl, hawk = form == Creature.Raptor;
            bool song = form == Creature.Songbird, gull = form == Creature.Gull;
            bool teal = form == Creature.Waterbird && !Heron;
            bool hunter = Species.Activity == Behaviour.Hunt;
            bool ocean = Species.Activity == Behaviour.Fish;
            wing = WildTrail.SemiSpan(Species);
            int back = mantle = form switch
            {
                Creature.Bat => hunter ? 0x553931 : 0x372826,
                Creature.Owl => 0x79604a,
                Creature.Raptor => ocean ? 0x604938 : 0xa45933,
                Creature.Gull => 0x8a9ca4,
                Creature.Waterbird => Heron ? 0x829398 : 0x725f48,
                _ => hunter ? 0x77814c : 0x9a5330
            };
            int bib = underside = Bat ? 0x8f5328 : teal ? 0xc5aa80 : song ? 0xe1ba75 : 0xefe7d5;
            int head = gull || ocean ? 0xe8e8db : teal ? 0x70462b : back;
            int tips = Bat ? 0x32211f : gull ? 0x242933 : Tint(back, .56f);
            int beak = gull || Heron ? 0xe5ae47 : hawk ? 0xca9654 : song ? 0xaf7750 : 0x353032;
            float y = breast = Heron ? .557f : owl ? .317f : Bat ? .201f : hawk ? .301f : teal ? .224f : .24f;
            float r = owl ? .19f : Heron ? .073f : Bat ? .124f : hawk || gull ? .107f : song && !hunter ? .131f : .119f;
            float w = foldedSpan = owl ? .20f : Bat ? .118f : Heron ? .128f : teal || hawk ? .172f :
                                    gull || song && hunter ? .141f : .158f;
            float h = w * (Heron ? .964f : teal ? .962f : owl ? 1.24f : 1.126f);
            float length = gull ? .67f : song || hawk ? .63f : .57f;
            collar = new V(0, y + .038f, .134f);
            float neck = Heron ? .39f : owl ? .267f : teal ? .203f : hawk ? .198f : gull ? .19f : .152f;
            jaw = new V(0, y + neck, owl ? .186f : hawk ? .243f : teal || gull ? .324f : .285f);
            hip = new V(0, y, -.185f);
            mesh.Loft(fine ? 16 : 6, Fur, new V(0, y + .014f, Bat ? -.49f : -.387f), new V(0, y + .029f, .31f),
                Belt(Body, new V(0, y + .011f, -.296f), w * .453f, h * .401f, back, bib),
                Belt(Body, new V(0, y + .017f, -.175f), w * .881f, h * .796f, back, bib),
                Belt(Body, new V(0, y + .008f, -.014f), w, h, back, bib),
                Belt(Body, new V(0, y, .091f), w * .982f, h * .981f, back, bib),
                Belt(Body, new V(0, y + .012f, .204f), w * .811f, h * .86f, back, bib),
                Belt(Body, new V(0, y + .019f, .277f), w * .505f, h * .544f, back, bib));
            if (Heron) HeronThroat();
            else
            {
                V neckUp = V.Normalize(V.Cross(jaw - collar, X));
                float throat = owl ? .742f : .978f;
                mesh.Loft(fine ? 12 : 4, Fur, collar - Z * .09f, jaw + Z * .049f,
                    new Section(Neck, collar, X * w * .871f, neckUp * h * .657f, back, bib, Body, default, .846f),
                    new Section(Neck, V.Lerp(collar, jaw, .323f) - Z * .009f, X * w * .829f, neckUp * h * .731f,
                                Mix(back, head, .44f), bib, Body, default, .39f),
                    new Section(Neck, V.Lerp(collar, jaw, .67f) - Z * .006f, X * r * .87f, neckUp * r * throat, head, bib),
                    new Section(Head, jaw - Z * .026f, X * r * .804f, neckUp * r * .71f, head, bib, Neck, default, .482f));
            }
            if (!Bat)
            {
                BirdHead(r, head, bib, beak);
                TailFan(owl ? .188f : Heron ? .096f : .131f, Heron ? .443f : length, back, tips);
            }
            else
            {
                Orb(Head, jaw, r, r * .977f, r * 1.129f, head, Fur, 10);
                V muzzle = Z * r - Y * .032f;
                Orb(Head, jaw + muzzle, .063f, .046f, .087f, 0x4b3028, Hide, 6);
                skim = Dip(muzzle + Z * .087f, .859f, PI * .5f, -WildTrail.Hover, -.039f);
                foreach (int side in Sides)
                {
                    var p = jaw + X * (side * .078f) + Y * .041f;
                    Blade(Head, p, p + new V(.067f * side, hunter ? .239f : .164f, -.038f), X * .071f, .023f, 0xa96b50, tips);
                }
            }
            if (Bat) Eyes(Head, .799f * r, jaw.Y + .131f * r, jaw.Z + .538f * r, r * .155f, 0x483327);
            for (int i = 0; i < 2; i++)
                BuildWing(i, w, back, tips, teal ? 0xe48038 : beak);
        }

        void BuildWing(int i, float width, int back, int tip, int claw)
        {
            int s = Sides[i], b = Leg + 3 * i;
            float w = wing;
            bool slim = form == Creature.Gull || form == Creature.Songbird;
            int leading = Bat ? 0x513a32 : Tint(back, 1.12f);
            V a = shoulder[i] = new V(s * .61f * width, breast + .068f, .085f);
            V mid = wrist[i] = new V(s * w * .565f, breast + .071f, .077f);
            V end = new V(s * w, breast + .087f, -w * (slim ? .197f : .088f));
            float chord = w * (slim ? .106f : .145f);
            int surface = Bat ? Hide : Fur;
            Section Wing(int j, V c, float span, float deep, int color, int k = 0, float mix = 0) =>
                new Section(j, c, Z * span, Y * deep, color, Tint(color, .85f), k, default, mix);
            if (Bat && !fine)
            {
                BatWing(s, b, mid, back, tip);
                return;
            }
            mesh.Loft(fine ? 8 : 4, surface, a - X * (.035f * s), end,
                Wing(b, a, chord, .048f, leading),
                Wing(b, V.Lerp(a, mid, .46f) - Z * .054f, chord * 1.176f, .043f, back),
                Wing(b, mid, chord, .032f, back, b + 1, .52f),
                Wing(b + 1, V.Lerp(mid, end, .58f), chord * .768f, .026f, tip),
                Wing(b + 1, V.Lerp(mid, end, .839f), chord * .382f, .014f, tip));
            if (Bat)
            {
                BatWing(s, b, mid, back, tip);
                return;
            }
            if (fine)
            {
                int n = slim ? 7 : 9;
                for (int j = 0; j < n; ++j)
                {
                    float t = (j + .5f) / n;
                    V p = V.Lerp(mid, end, .78f * t);
                    V q = new V(s * w * (.54f + .477f * t), breast + .048f,
                                -w * (.231f + .073f * Sin(t * PI)) - (slim ? .08f : .022f) * t);
                    var along = V.Normalize(q - p);
                    var side = V.Cross(along, Y);
                    Feather(b + 1, p, q, side * (w * .397f / n), .009f, back, tip);
                    if (j % 2 != 0) continue;
                    V from = V.Lerp(a, mid, t);
                    V to = from - Z * (w * (.316f + .045f * Sin(t * PI))) - Y * .034f;
                    Feather(b, from, to, X * (w * .086f), .012f, back, Tint(back, .78f));
                }
            }
            V thigh = new V(s * width * .53f, breast - .045f, -.038f);
            var heel = new V(thigh.X, .44f * breast, -.136f);
            var foot = new V(thigh.X, fine ? .021f : .002f, .024f);
            bool owl = form == Creature.Owl, hunter = form == Creature.Raptor || owl;
            if (Heron) claw = 0x756445;
            BirdLeg(b + 2, thigh, heel, foot, hunter ? .057f : .036f, hunter ? .028f : .017f,
                    Heron ? .012f : .015f, back, claw);
            if (!fine) return;
            bool webbed = form == Creature.Gull || (form == Creature.Waterbird && !Heron);
            // Most perching birds have one rear toe. An owl can turn
            // its outer toe backwards to oppose the two in front.
            for (int k = -1; k <= (webbed ? 1 : 2); ++k)
            {
                bool rear = k == 2 || owl && k == s;
                float dx = k == 2 ? -.023f * s : .047f * k;
                V toe = foot + new V(dx, -.019f, rear ? -.076f : .109f - .023f * Abs(k));
                if (hunter)
                {
                    V joint = toe + Y * .011f;
                    Stem(b + 2, foot, joint, .016f, .009f, claw);
                    Stem(b + 2, joint, toe + Z * (rear ? -.019f : .019f), .009f, .002f, 0x332822);
                }
                else Stem(b + 2, foot, toe, .012f, .004f, claw);
                if (webbed && k != 0)
                    Blade(b + 2, foot, toe - X * (k * .025f), X * .031f, .006f, claw, Tint(claw, .71f));
            }
        }

        // Continuous skin over the flexed hock. The last ring surrounds
        // the roots of the toes. A distant leg ends directly on the sole.
        void BirdLeg(int bone, V thigh, V heel, V foot, float hipWidth, float kneeWidth, float shinWidth,
                     int back, int claw)
        {
            var upper = V.Normalize(heel - thigh);
            var lower = V.Normalize(foot - heel);
            Section Ring(V center, V along, float radius, int colour, int joint, float bend = 0)
            {
                var up = V.Normalize(V.Cross(along, X));
                return new Section(Heron ? joint : bone, center, V.Cross(up, along) * radius, up * radius, colour,
                                   -1, Shank, default, Heron ? bend : 0);
            }
            mesh.Loft(fine ? 5 : 3, Bat ? Fur : Hide, thigh, fine ? foot + lower * .011f : foot,
                Ring(V.Lerp(thigh, heel, .08f), upper, hipWidth, back, Thigh),
                Ring(heel, V.Normalize(upper + lower), kneeWidth, Heron ? claw : back, Thigh, .5f),
                Ring(V.Lerp(heel, foot, .21f), lower, shinWidth, claw, Shank),
                Ring(fine ? foot : V.Lerp(heel, foot, .94f), lower, .012f, claw, fine ? Shank : bone));
        }

        // Between the arm, elongated fingers and ankle a bat carries
        // one thin membrane. Its trailing edge dips between the digits.
        void BatWing(int side, int bone, V wrist, int back, int tip)
        {
            float width = side * wing;
            int hand = bone + 1;
            Section Web(int joint, float u, float chord, float sag, int dye, float share = 0)
            {
                var p = new V(width * u, breast + .046f - sag, .073f - chord);
                return new Section(joint, p, Z * chord, Y * .009f, dye, Tint(dye, .69f), hand, default, share);
            }
            var root = new V(side * .051f, breast, -.163f);
            var end = new V(width, breast + .072f, -.12f);
            if (!fine)
                mesh.Loft(4, Hide, root, end,
                    Web(bone, .106f, .177f, .049f, back),
                    Web(bone, .56f, .264f, .052f, tip, .48f),
                    Web(hand, .802f, .217f, .032f, tip));
            else mesh.Loft(6, Hide, root, end,
                Web(bone, .06f, .141f, .067f, tip),
                Web(bone, .21f, .181f, .036f, back),
                Web(bone, .36f, .235f, .061f, tip),
                Web(bone, .47f, .201f, .039f, back, .18f),
                Web(bone, .56f, .264f, .053f, tip, .48f),
                Web(hand, .682f, .195f, .047f, back),
                Web(hand, .802f, .217f, .032f, tip),
                Web(hand, .898f, .151f, .009f, back));
            if (fine)
            {
                Stem(hand, wrist, new V(width * .56f, breast, -.458f), .014f, .004f, tip);
                Stem(hand, wrist, new V(width * .802f, breast + .014f, -.36f), .013f, .004f, tip);
                Stem(hand, wrist, new V(width * .98f, breast + .074f, -.129f), .019f, .005f, tip);
                Stem(hand, wrist, wrist + new V(.038f * side, .048f, .15f), .017f, .005f, tip);
            }
            var thigh = Haunch + X * (side * .076f);
            var heel = new V(side * .146f, .146f, -.348f);
            var foot = new V(side * .084f, fine ? .021f : .003f, fine ? -.48f : -.542f);
            BirdLeg(bone + 2, thigh, heel, foot, .051f, .029f, .02f, back, tip);
            if (fine)
                for (int i = -1; i <= 1; ++i)
                {
                    var claw = foot + new V(i * .021f, -.02f, -.067f + Abs(i) * .014f);
                    Stem(bone + 2, foot, claw, .01f, .005f, tip);
                    Stem(bone + 2, V.Lerp(claw, foot, .084f), claw + Y * .026f + Z * .009f, .005f, .002f, tip);
                }
        }

        // The shoulders and the air off the primaries share the glide,
        // clearance, beat rate and member phase. During an alert the
        // bird drives harder, staying on the same surveyed flight.
        readonly struct Stroke
        {
            public readonly float Spread, Drive, Flare, Beat, Flap, Rate;

            public Stroke(in AnimalSpecies species, in WildPose pose, float t)
            {
                bool bat = species.Form == Creature.Bat, air = pose.Support == WildSupport.Air;
                float speed = pose.Speed / (.69f + .98f * species.Length);
                float spread = air ? Rules.Ease(speed) : 0;
                if (air && pose.Action != WildAction.Outward && pose.Action != WildAction.Return) spread = pose.Effort;
                spread *= pose.WingRoom;
                if (bat) spread *= 1 - pose.Roost;
                Spread = spread;
                Rate = Min(bat ? 13 : 12, 1.85f + 1.78f / Sqrt(species.Length));
                Beat = t * Rate * Tau;
                Drive = spread;
                if (species.Form != Creature.Songbird && !bat && air && pose.Speed > 1)
                {
                    float glide = Rules.Ease((pose.Speed - 1) * .843f);
                    float stroke = Max(.094f, Rules.Ease(.595f + 1.21f * Sin(1.32f * t) + pose.Slope));
                    Drive *= 1 - glide * (1 - stroke) * (1 - pose.Alert);
                }
                Flare = 1 - Rules.Ease((speed - .896f) * 1.43f);
                Flap = (.69f - .189f * Flare) * Sin(Beat) * Drive;
            }
        }

        // The feathers begin to load just past the top of the stroke.
        // Return one onset as the wing descends, independent of frame rate.
        public static bool Downstroke(in AnimalSpecies species, in WildPose pose, int member,
                                      float prior, float now, out int cycle, out float drive)
        {
            cycle = 0; drive = 0;
            if (pose.Support != WildSupport.Air || prior >= now || now - prior > .2f) return false;
            float phase = Phase(member);
            var stroke = new Stroke(species, pose, now + phase);
            const float load = .32f;
            cycle = (int)Floor((now + phase) * stroke.Rate - load);
            if ((prior + phase) * stroke.Rate - load >= cycle || stroke.Drive < .19f) return false;
            drive = stroke.Drive;
            return true;
        }

        float Flight(in WildPose pose, float t)
        {
            bool swim = pose.Support == WildSupport.Water, air = pose.Support == WildSupport.Air;
            var stroke = new Stroke(Species, pose, t);
            float spread = stroke.Spread, drive = stroke.Drive, flare = stroke.Flare;
            float flap = stroke.Flap, beat = stroke.Beat;
            foldWeight = 1 - spread;
            float rise = swim ? -WildTrail.Immersion(form) : air ? -.037f * flap : 0;
            float peck = pose.Action == WildAction.Feed || pose.Action == WildAction.Drink ? pose.Effort : 0;
            float pitch = .035f * flap;
            float chin = -.038f * flap;
            if (Bat && !air)
            {
                pitch += .762f * peck;
                chin += .279f * peck;
            }
            else if (peck > 0)
            {
                // Keep the feet planted. Nod the breast, neck and bill
                // until the tip reaches the ground or water.
                if (pose.Action == WildAction.Feed && !air)
                {
                    float rhythm = t * (5.19f / Sqrt(Species.Length));
                    peck *= .194f + .806f * Rules.Ease(.58f + .529f * Cos(rhythm));
                }
                V pivot = new V(0, breast, air ? -.039f : .028f);
                var dip = swim ? dabble : air ? skim : pecking;
                bones[Body] = Hinge(pivot, dip.X * peck);
                pitch += peck * (dip.Y - pitch);
                chin += peck * (dip.Z - chin);
                if (air) rise *= 1 - peck;
            }
            // Brief turns separated by steady fixes. Keep the bill
            // over the contact as the head dips to feed.
            float survey = 1 - Max(peck, spread);
            float side = Sin(1.53f * t) + .36f * Sin(t * 3.94f);
            float gaze = (Rules.Ease(side * 2.68f + .5f) - .5f) * (form == Creature.Owl ? 1.61f : .781f);
            float aim = gaze * survey + .052f * side * spread * (1 - peck);
            if (air && pose.Alert > 0)
            {
                float check = pose.Alert * (1 - peck);
                aim += check * (pose.Glance - aim);
                chin += .29f * check;
            }
            bones[Neck] = Hinge(collar, pitch, .21f * aim) * bones[Body];
            M nape = bones[Neck];
            if (Heron) nape = FoldHeron(pose, spread * (1 - peck), ref chin);
            bones[Head] = Hinge(jaw, chin + .057f * survey * Sin(2.88f * t),
                                .79f * aim, form == Creature.Owl ? .089f * aim : .018f * survey) * nape;
            bones[Tail] = Hinge(hip, -.069f * flap - .089f * peck, .065f * Sin(2.26f * t)) * bones[Body];
            for (int i = 0; i < 2; i++)
            {
                int s = Sides[i], b = Leg + 3 * i;
                float fold = 1 - spread;
                // The wrist folds more during recovery than on the working
                // stroke. Fold the secondaries alongside the breast on land.
                V a = shoulder[i];
                float lift = (.128f + .278f * flare) * spread + flap - .139f * fold;
                bones[b] = Hinge(a, .047f * flap, s * fold * 1.412f, s * lift) * bones[Body];
                bones[b + 1] = Hinge(wrist[i], 0, s * (.388f * fold + .325f * drive * Max(0, Cos(beat))),
                                     -s * .274f * drive * Cos(beat - .42f)) * bones[b];
                if (Heron) continue;
                V foot = Bat ? Haunch : new V(s * .071f, breast - .046f, -.036f);
                float sweep = Bat ? Hook * Max(spread, pose.Roost) : spread * 1.717f;
                if (!Bat && pose.Buoyancy > 0)
                    sweep += pose.Buoyancy * (-.47f + s * .547f * Sin(t * 6) - sweep);
                bones[b + 2] = Hinge(foot, sweep);
            }
            return rise;
        }
    }
}

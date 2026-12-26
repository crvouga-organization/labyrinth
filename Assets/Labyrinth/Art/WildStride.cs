using Labyrinth.Contracts;
using V = System.Numerics.Vector3;
using M = System.Numerics.Matrix4x4;
using Q = System.Numerics.Quaternion;
using static System.MathF;
using static Labyrinth.Art.Workshop;

namespace Labyrinth.Art
{
    public sealed partial class WildBody
    {
        readonly struct Limb
        {
            internal readonly V Top, Knee, Hock, Ankle;
            internal readonly float Upper, Lower;
            internal Limb(V a, V b, V c, V d)
            {
                Top = a; Knee = b; Hock = c; Ankle = d;
                Upper = V.Distance(a, b); Lower = V.Distance(b, c);
            }
        }
        Limb[] legs;

        bool Cloven => form == Creature.Deer || form == Creature.Goat || form == Creature.Boar;
        float PadRise => Cloven ? .084f : .094f;
        float Toe(bool front) => form == Creature.Hare && !front ? .164f :
            form == Creature.Rodent || form == Creature.Weasel ? .074f : 2.086f * cut.Flank;

        void MakeLegs(bool outline)
        {
            legs = new Limb[4];
            bool shortFoot = form == Creature.Rodent || form == Creature.Weasel;
            float g = cut.Flank, high = cut.High;
            for (int i = 0; i < 4; i++)
            {
                int side = Sides[i & 1], bone = Leg + 4 * i;
                bool front = i < 2;
                float x = cut.Wide * side;
                var top = new V(x * .548f, high, front ? .129f : -.29f);
                var ankle = new V(x * .663f, g * .81f, top.Z + (front ? .015f : -.024f));
                var hock = V.Lerp(ankle, top, front ? .395f : .339f) + Z * (front ? .009f : -.116f * high);
                hock.Y = Min(hock.Y, Max(ankle.Y + g * .341f, high - cut.Deep * 1.148f));
                var knee = V.Lerp(top, hock, front ? .425f : .461f) + Z * (front ? -.109f * high : .181f * high);
                legs[i] = new Limb(top, knee, hock, ankle);
                int pelt = cut.Pelt, dark = cut.Limb;
                float r = Min(high * .298f, Min(front ? .074f : .106f, cut.Wide * (front ? .577f : .738f)));
                Section Ring(int b, V at, float wide, float deep, int dye, int other = 0, float share = 0) =>
                    new Section(b, at, X * wide, Z * deep, dye, dye, other, default, share);
                float toe = Toe(front);
                V foot = ankle - Y * ankle.Y;
                int pad = bone + 3;
                if (outline)
                {
                    // One tapered strip from the shoulder to the pad.
                    // Keep the hock, ankle, resting tip and stride even
                    // when the hoof itself spans one or two pixels.
                    mesh.Loft(3, Fur, top + Y * r, foot + Z * toe * .507f,
                        Ring(bone, V.Lerp(top, knee, .9f), r * .708f, r * .968f, pelt, Body, .125f),
                        Ring(bone + 1, hock, g * .913f, g * 1.057f, dark),
                        Ring(bone + 2, ankle, g * .807f, g * .898f, dark),
                        Ring(pad, foot + Y * g * .129f + Z * toe * .357f, g * .933f, toe * .76f, dark));
                    continue;
                }
                var sole = ankle - Y * g * .62f;
                if (fine)
                {
                    // In the fitted coat row four crosses the hip and
                    // row ten the shoulders. Columns eleven and sixteen
                    // face down and out towards the left and right legs.
                    int center = 1 + (front ? 10 : 4) * Girth + (side < 0 ? 11 : 16);
                    V muscle = new V(.721f * x, knee.Y, front ? .092f : top.Z);
                    V thigh = V.Lerp(knee, hock, .104f);
                    mesh.Graft(center, Girth, Fur, sole,
                        Ring(bone, muscle, r * .763f, r, pelt, Body, .6f),
                        Ring(bone, V.Lerp(muscle, thigh, .512f), r * .727f, r * .942f, pelt, Body, .2f),
                        Ring(bone, thigh, r * .598f, r * .779f, pelt, bone + 1, .2f),
                        Ring(bone, V.Lerp(thigh, hock, .526f), g * .988f, g * 1.222f, dark, bone + 1, .6f),
                        Ring(bone + 1, hock, g * .862f, g * 1.003f, dark),
                        Ring(bone + 1, V.Lerp(hock, ankle, .489f), g * .663f, g * .776f, dark, bone + 2, .489f),
                        Ring(bone + 2, ankle, g * .718f, g * .854f, dark));
                }
                else
                    mesh.Loft(4, Fur, top + Y * r, sole,
                        Ring(bone, top, r * .59f, r, pelt, Body, .874f),
                        Ring(bone, knee, r * .669f, r * .853f, pelt),
                        Ring(bone + 1, hock, g * .864f, g, dark),
                        Ring(bone + 2, ankle, g * .721f, g * .822f, dark));
                if (!fine)
                    mesh.Loft(4, Cloven ? Hide : Fur, ankle + Y * g * .419f, foot + Z * toe * .507f,
                        Ring(pad, ankle, g * .77f, g * .98f, dark),
                        Ring(pad, foot + Y * g * .129f + Z * toe * .357f, g * .879f, toe * .684f, dark));
                else if (Cloven)
                {
                    foreach (int s in Sides)
                    {
                        var split = foot + X * g * s * .408f;
                        mesh.Loft(6, Hide, ankle + Y * g * .376f, split + Z * .394f * g,
                            Ring(pad, ankle + X * g * .314f * s, .413f * g, .783f * g, dark),
                            Ring(pad, split + Y * g * .443f + Z * g * .337f, .456f * g, 1.081f * g, 0x473628),
                            Ring(pad, split + Y * g * PadRise + Z * g * .553f, .429f * g, 1.224f * g, 0x2e241f));
                    }
                }
                else
                {
                    mesh.Loft(8, Fur, ankle + Y * g * .708f, foot + Z * toe * .184f,
                        Ring(pad, ankle, g * .902f, g * .955f, dark),
                        Ring(pad, foot + Y * g * .484f + Z * toe * .276f, g, toe * .685f, dark),
                        Ring(pad, foot + Y * g * PadRise + Z * toe * .287f, g * .937f, toe * .632f, dark));
                    if (shortFoot) continue;
                    for (int j = -1; j <= 1; ++j)
                    {
                        V at = foot + Z * toe * (.81f - Abs(j) * .115f) + X * (g * j * .588f);
                        mesh.Loft(5, Fur, at + Y * g * .798f, at,
                            Ring(pad, at + Y * g * .516f, g * .351f, .496f * g, dark),
                            Ring(pad, at + Y * g * .227f, g * .363f, .588f * g, Tint(dark, 1.136f)));
                    }
                }
            }
        }

        // Carry the direction with a shortest-arc rotation. The two bones
        // meet at the solved knee, and rotation preserves the fur normals.
        static M Swing(V a, V b, V from, V to)
        {
            V p = b - a, q = to - from;
            float product = Sqrt(p.LengthSquared() * q.LengthSquared());
            Q turn = Q.Normalize(new Q(V.Cross(p, q), product + V.Dot(p, q)));
            return M.CreateTranslation(-a) * M.CreateFromQuaternion(turn) * M.CreateTranslation(from);
        }

        // Two segments for an arthropod or a sprawled reptile. Keep
        // both ends attached and use the resting bend to choose a side.
        void Reach(int b, in Limb leg, V top, V foot)
        {
            V line = foot - top;
            float distance = Max(.0001f, line.Length());
            V axis = line / distance;
            float upper = leg.Upper, lower = leg.Lower;
            float d = Rules.Clamp(distance, Abs(upper - lower) + .0001f, upper + lower - .0001f);
            float along = (upper * upper - lower * lower + d * d) / (2 * d);
            V guide = leg.Knee - leg.Top;
            V outward = guide - axis * V.Dot(guide, axis);
            V knee = top + axis * along;
            if (outward.LengthSquared() > .000001f)
                knee += V.Normalize(outward) * Sqrt(Max(0, upper * upper - along * along));
            bones[b] = Swing(leg.Top, leg.Knee, top, knee);
            bones[b + 1] = Swing(leg.Ankle, leg.Knee, foot, knee);
        }

        void Plant(int id, V at)
        {
            var leg = legs[id];
            V hipAt = V.Transform(leg.Top, bones[Body]);
            // The pastern follows the ankle with a small lag in the
            // direction of travel, keeping a distinct rear hock.
            V hock = at + leg.Hock - leg.Ankle;
            hock.Z += .24f * (leg.Ankle.Z - at.Z);
            float raised = Max(0, (at.Y - leg.Ankle.Y) - (hipAt.Y - leg.Top.Y));
            hock.Y = Max(at.Y + cut.Flank * .276f, hock.Y - .612f * raised);
            V line = hock - hipAt;
            float reach = line.Length();
            V axis = line * (1 / reach);
            float d = Rules.Clamp(reach, Abs(leg.Upper - leg.Lower) + .0001f, leg.Upper + leg.Lower - .0001f);
            float run = (leg.Upper * leg.Upper - leg.Lower * leg.Lower + d * d) / (2 * d);
            float bend = Sqrt(Max(0, leg.Upper * leg.Upper - run * run));
            V across = V.Normalize(V.Cross(axis, X)) * (id < 2 ? -1 : 1);
            V knee = hipAt + axis * run + across * bend;
            int b = Leg + 4 * id;
            // Share displacement across the skin over each joint.
            // A rigid swing about the elbow would turn the broad
            // rings inside out as the foot folds under the chest.
            V carry = V.Transform(leg.Knee, bones[Body]);
            V pad = V.Lerp(carry, knee, .681f) - leg.Knee;
            pad.Y = ((hipAt.Y - leg.Top.Y) + (hock.Y - leg.Hock.Y)) * .5f;
            bones[b] = M.CreateTranslation(pad);
            bones[b + 1] = M.CreateTranslation(hock - leg.Hock);
            bones[b + 2] = M.CreateTranslation(at - leg.Ankle);
            bones[b + 3] = M.CreateTranslation(at - leg.Ankle);
        }

        static float Foot(float t, float stance, out float lift, bool brake = false)
        {
            t = Cycle(t);
            if (t < stance)
            {
                lift = 0;
                return .5f * stance - t;
            }
            float u = (t - stance) / (1 - stance);
            lift = .5f - .5f * Cos(Tau * u);
            // For a planted paw, ease the distance in world space so
            // its speed reaches zero at both toe-off and landing.
            return brake ? Rules.Ease(u) + .5f * stance - t : stance * (Rules.Ease(u) - .5f);
        }

        float muzzleTilt, muzzle, restPitch, neckLength;
        int lip;

        // Align the nose or lower lip with the feeding plane. The length
        // of the neck and the lowest point of the angled muzzle come
        // from this particular skin, including the coarse silhouette.
        void FitMuzzle()
        {
            muzzleTilt = WildMuzzle.For(form).Tilt;
            float c = Cos(muzzleTilt), s = Sin(muzzleTilt);
            V v = jaw - collar;
            restPitch = Atan2(v.Y, v.Z);
            neckLength = v.Length();
            for (int i = 0; i < bind.Length; ++i)
            {
                ref readonly var b = ref bind[i];
                if (b.Joint != Head || b.At.Z <= jaw.Z) continue;
                float low = (b.At.Y - jaw.Y) * c - (b.At.Z - jaw.Z) * s;
                if (low < muzzle) { muzzle = low; lip = i; }
            }
        }

        const float ForageRate = 3.78f;

        void Browse(in WildPose pose, float time, float amount, float bodyPitch,
                    ref float neckPitch, ref float skullPitch)
        {
            // At the bank the forefeet retain weight until the depth
            // supports a swimmer. Preserve the same waterline on either
            // side of the change from wading to floating.
            float surface = WildTrail.Immersion(form) * Min(1, 2 * pose.Buoyancy);
            var shoulder = V.Transform(collar, bones[Body]);
            float height = shoulder.Y;
            float grade = 0;
            bool measured = !float.IsNaN(pose.Waterline);
            if (measured)
            {
                surface = pose.Waterline / Species.Length;
                if (pose.Support == WildSupport.Water) surface += cut.High;
                grade = pose.Pitch;
                height = shoulder.Y * Cos(grade) - shoulder.Z * Sin(grade);
            }
            float cycle = pose.Action == WildAction.Drink ? 5.74f : ForageRate;
            float lift = Max(0, Sin(time * cycle));
            float contact = measured ? surface - WildMuzzle.Dip + lift * lift * .044f * cut.High :
                                       surface + .0015f + lift * lift * .068f * cut.High;
            float lower = restPitch + Asin(Rules.Clamp((height + muzzle - contact) / neckLength, -WildMuzzle.Limit, WildMuzzle.Limit));
            neckPitch += (lower - grade - bodyPitch - neckPitch) * amount;
            skullPitch += (muzzleTilt - lower - skullPitch) * amount;
        }

        // Walk the turn in alternating diagonal pairs. A planted
        // ankle stays at the heading and fold of its last touchdown.
        // Reconstruct that contact analytically on the measured plane
        // so that a reload or a change of detail needs no last frame.
        void PivotPair(in WildPose pose, int swings, int lead)
        {
            float phase = pose.Effort * swings;
            float beat = Floor(phase);
            float step = Rules.Clamp((phase - beat) * 2 - lead, 0, 1);
            // Accelerate and brake over the outer fifths of each
            // step. Bound the peak speed through the middle.
            float t = Min(step, 1 - step);
            float progress = (t < .2f ? 2.5f * t * t : t - .1f) / .8f;
            float fold = (beat + (step <= .5f ? progress : 1 - progress)) / swings;
            float lift = 4 * step * (1 - step);
            float yaw = pose.Pivot * (pose.Effort - fold);
            float c = Cos(yaw), s = Sin(yaw);
            float grade = pose.Slope * c + pose.CrossSlope * s;
            float cross = pose.CrossSlope * c - pose.Slope * s;
            var basis = M.CreateRotationX(WildPose.Incline(grade, 0)) *
                        M.CreateRotationY(yaw) * M.CreateRotationX(-pose.Pitch);
            fold *= fold;
            int front = pose.Pivot < 0 ? 1 - lead : lead;
            Place(front);
            Place(3 - front);

            void Place(int i)
            {
                var anchor = legs[i].Ankle;
                var pad = anchor + Fold(i, fold);
                pad.Y += cross * pad.X + lift * (.5f + .5f * lift) * .116f * cut.High;
                V at = V.Transform(pad, basis);
                Plant(i, at);
                bones[Leg + i * 4 + 3] = M.CreateTranslation(-anchor) * basis * M.CreateTranslation(at);
            }
        }

        V Fold(int i, float amount) => new V(Sides[i & 1] * .14f * cut.Wide * amount, 0,
                                               (i < 2 ? -.159f : .23f) * cut.High * amount);

        float Stride(in WildPose pose, float stride, float time)
        {
            float h = cut.High;
            bool hare = form == Creature.Hare, low = form == Creature.Weasel;
            bool mouse = form == Creature.Rodent;
            bool swimming = pose.Support == WildSupport.Water;
            // At commuting speed a mouse covers most of its length
            // in each gallop. A scaled-down walk would take 40 Hz.
            float period = hare ? .69f : low ? .43f : mouse ? .939f : h * 1.05f;
            float gait = stride / period;
            float move = Rules.Ease(pose.Speed / (.45f + .55f * Species.Length));
            float eat = (pose.Action == WildAction.Feed || pose.Action == WildAction.Drink) ? pose.Effort : 0;
            float rest = pose.Action == WildAction.Rest ? pose.Effort : 0;
            // Keep weight on the legs until most of the turn is
            // complete. Let the chest settle between the last steps.
            float scan = pose.Action == WildAction.Search || pose.Action == WildAction.Rest ? .30f : .055f;
            float sway = Sin(gait * Tau) * move;
            float pulse = (1 - Cos(gait * 2 * Tau)) * .5f * move;
            int swings = 0;
            if (pose.Pivot != 0)
            {
                // Keep each change of bearing at most sixty degrees
                // even for a near reversal on the way back to bed.
                swings = Abs(pose.Pivot) > 2 * PI / 3 ? 3 : 2;
                float transfer = Sin(rest * swings * Tau);
                sway += (pose.Pivot < 0 ? -.54f : .54f) * transfer;
                pulse += transfer * transfer * .47f;
                rest *= rest;
                scan = .055f + .245f * rest;
            }
            float jump = (hare || low || mouse) ? Max(0, Sin((gait - .177f) * Tau)) * move : 0;
            float down = h * (.027f * pulse + WildMuzzle.Lower * eat - .006f * Sin(time * 2.48f) - .40f * jump);
            down += Max(0, h - cut.Deep - .039f) * rest;
            bool boar = form == Creature.Boar;
            float doze = boar ? rest * (1 - pose.Alert) : 0;
            down += .012f * doze;
            float bodyPitch = .044f * jump + WildMuzzle.Lean * eat - rest * .036f;
            // A brief call from a walker leaves a bearing while the sleeper
            // lifts its head. Never turn further than the neck has risen.
            float arc = WildPose.LookLimit * pose.Alert;
            float turnTo = Rules.Clamp(pose.Glance, -arc, arc);
            float brace = boar && !swimming ? rest * Rules.Ease(pose.Alert) : 0;
            // A startled boar props its chest on flexed forelegs, keeping
            // the rump and hooves supported while it listens.
            bodyPitch -= .093f * brace;
            bones[Body] = Hinge(hip, bodyPitch, sway * .017f + .107f * brace * turnTo, -.031f * sway) *
                          M.CreateTranslation(.014f * sway, -down, 0);
            float pitch = .045f * pulse - .208f * pose.Buoyancy;
            pitch += rest * (.164f + .061f * Sin(.53f * time));
            float nod = .053f * Sin(3.16f * time) - .31f * pitch + rest * .14f;
            if (eat > 0) Browse(pose, time, eat, bodyPitch, ref pitch, ref nod);
            // The lip keeps its measured purchase through the meal.
            // Carry attention in the neck first as the jaw comes free.
            float alert = pose.Alert * (1 - eat);
            float look = ((scan * Sin(time * 1.27f) + .043f * sway) * (1 - pose.Alert) +
                          turnTo) * (1 - eat);
            if (doze > 0)
            {
                float breathe = Sin(.92f * time);
                pitch += doze * (.218f + .011f * breathe - pitch);
                nod += doze * (.104f + .006f * breathe - nod);
                // Only the idle scan settles into the bank. The turn
                // toward a sound is already limited by the head lift.
                look += doze * (Rules.Clamp(-1.84f * pose.CrossSlope, -.22f, .22f) - .96f * (look - turnTo));
            }
            pitch -= .147f * alert + .16f * brace;
            nod -= .062f * alert + .049f * brace;
            bones[Neck] = Hinge(collar, pitch, look * .42f) * bones[Body];
            bones[Head] = Hinge(jaw, nod, look * .58f, -.037f * sway) * bones[Neck];
            if (boar && pose.Action == WildAction.Feed && pose.Support == WildSupport.Ground && eat > 0)
                Root(pose, time, eat);
            if (fine)
            {
                float periodSeconds = 3.31f + .315f * (Species.Id % 7);
                float away = Abs(Cycle(time / periodSeconds) - .5f) * periodSeconds;
                float closing = Rules.Ease((.128f - away) / .114f) * (.968f * irisRadius);
                closing = Max(closing, .943f * irisRadius * doze);
                bones[UpperLid] = M.CreateTranslation(0, -closing, 0) * bones[Head];
                bones[LowerLid] = M.CreateTranslation(0, closing, 0) * bones[Head];
            }
            bones[Tail] = Hinge(hip, -.08f * pulse, .18f * Sin(time * 2.34f) + sway * .18f + rest * .69f) * bones[Body];
            bones[Tip] = Hinge(sweep, .097f * Sin(time * 2.47f), .19f * Sin(time * 2.34f - .8f) - sway * .25f) * bones[Tail];
            for (int i = 0; i < 2; ++i)
            {
                float flick = Max(0, Sin(time * 2.71f + 8 * i) - .89f);
                float turn = boar ? .29f * alert - .52f * doze : 0;
                bones[Ear + i] = Hinge(ears[i], -jump * .49f - flick * 1.8f, look * .32f, Sides[i] * (flick + turn)) * bones[Head];
            }
            if (swings > 0)
            {
                PivotPair(pose, swings, 0);
                PivotPair(pose, swings, 1);
                return 0;
            }
            for (int i = 0; i < 4; i++)
            {
                float offset = (i & 1) * .5f + (i < 2 ? .21f : 0);
                if (hare || low || mouse) offset = (i < 2 ? .48f : .02f) + (i & 1) * .059f;
                // A bound starts under load on the hind feet. Lift
                // the body off them, then gather the feet in flight.
                float stance = hare ? .366f : low ? .422f : mouse ? .238f : .62f;
                float z = Foot(gait + offset, stance, out float lift, brake: true);
                var step = (Z * (period * z) + Y * ((.173f + jump * .263f) * h * lift)) * move;
                if (pose.Buoyancy > 0)
                {
                    var stroke = Y * (h * .33f) + Z * (.07f * Sin((gait + offset) * Tau));
                    step = V.Lerp(step, stroke, pose.Buoyancy);
                }
                if (rest > 0) step += Fold(i, rest);
                // Keep the torso upright on a side slope. Each ankle
                // takes its share of the difference in ground height.
                step.Y += pose.CrossSlope * (legs[i].Ankle.X + step.X);
                Plant(i, legs[i].Ankle + step);
            }
            return swimming ? -h : 0;
        }
    }
}

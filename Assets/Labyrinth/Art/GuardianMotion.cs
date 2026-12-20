using M = System.Numerics.Matrix4x4;
using V = System.Numerics.Vector3;
using static System.MathF;
using static Labyrinth.Contracts.Rules;

namespace Labyrinth.Art
{
    // World observations are resolved by the player. Angles are radians
    // from the rest axis, wind is the lateral component in metres/second.
    public struct GuardianGesture
    {
        public float Phase, Open, Watch, Voice, Offer, Intake;
        public float BodyYaw, HeadYaw, GazeYaw, Elevation, Wind;
    }

    public sealed partial class GuardianSkin
    {
        static M Pivot(V p, float pitch, float yaw = 0, float roll = 0) =>
            M.CreateTranslation(-p) * M.CreateRotationZ(roll) * M.CreateRotationX(pitch) *
            M.CreateRotationY(yaw) * M.CreateTranslation(p);

        static float Breath(float phase) =>
            phase < .5f ? Ease(2 * phase) : 1 - Ease((phase - .5f) * 2.29f);

        public void Pose(in GuardianGesture action)
        {
            float phase = action.Phase;
            float breath = Breath(phase);
            breath += (1 - breath) * action.Intake;
            float follow = Breath(phase < .052f ? phase + .948f : phase - .052f);
            float watch = action.Watch, open = action.Open, voice = action.Voice, offer = action.Offer;
            float blink = Ease((phase - .818f) * 60) * Ease((.872f - phase) * 34);
            float turn = vey ? .17f + .53f * open : .70f;
            float head = Clamp(action.HeadYaw - action.BodyYaw, -turn, turn);
            float glance = Clamp(action.GazeYaw - action.BodyYaw - head, -.29f, .29f);
            float lift = .013f * breath + .007f * watch + .005f * voice;
            float nod = .085f * (1 - watch) - .49f * action.Elevation + .072f * offer - .046f * voice;
            float incline = .018f * head - .014f * (breath - follow);
            V nape = vey ? new V(0, 1.222f, .036f) : new V(0, 1.458f, .018f);
            V jaw = vey ? new V(0, 1.220f, .144f) : new V(0, 1.402f, .162f);

            bone[Chest] = M.CreateTranslation(0, lift - .012f, .008f * breath + .014f * offer) *
                          M.CreateRotationY(action.BodyYaw) * root;
            // Expand the resonating chamber about the bearing under its
            // sternum. Uniform dilation preserves the directions of normals.
            float swell = 1 + (vey ? .043f : .023f) * breath + (vey ? .038f : .020f) * voice;
            V sternum = new V(0, .86f, -.061f);
            bone[Breast] = M.CreateTranslation(-sternum) * M.CreateScale(swell) *
                           M.CreateTranslation(sternum) * bone[Chest];
            bone[Neck] = Pivot(nape - Y * .15f, .23f * nod, .35f * head, incline) * bone[Chest];
            bone[Head] = Pivot(nape, .77f * nod, .65f * head, incline) * bone[Neck];
            bone[Jaw] = Pivot(jaw, (vey ? .32f : .205f) * voice + .017f * breath) * bone[Head];
            foreach (int s in Sides)
            {
                int j = Side(s);
                V forward = P(s, Sin(EyeAngle), 0, Cos(EyeAngle));
                V pivot = Canthus(s) - forward * .009f;
                bone[Eye + j] = Pivot(pivot, -.36f * action.Elevation, glance - s * (.132f + watch * .105f)) * bone[Head];
                // Lift the inner brow to attend. The more attentive side
                // leads slightly before the head has caught the glance.
                float liftBrow = .094f * watch + .059f * voice + .063f * s * glance;
                V temple = Canthus(s) + P(s, .068f, .031f, -.085f);
                bone[Brow + j] = Pivot(temple, 0, 0, -s * liftBrow) * bone[Head];
                float shut = blink + (1 - blink) * (.23f * (1 - watch) + .10f * voice);
                bone[Lid + j] = M.CreateTranslation(-pivot) * M.CreateFromAxisAngle(EyeAxis(s), 1.61f * shut) *
                                M.CreateTranslation(pivot) * bone[Head];
                if (vey)
                {
                    // Release the paired ligaments. Soft palps trail the head
                    // before the tips draw together on an accepted exchange.
                    float unfold = Clamp(open + .14f * (follow - breath) + .08f * voice, 0, 1);
                    bone[Mantle + j] = Pivot(Hinge(s), -.029f * follow, -s * (1 - unfold) * 1.05f) * bone[Chest];
                    bone[Arm + j] = Pivot(Palp(s), -.084f * offer - .028f * breath, -.28f * head,
                                          s * (.08f * open + .06f * voice - .118f * offer)) * bone[Head];
                    bone[Hand + j] = Pivot(P(s, .196f, 1.004f, .204f), -.272f * offer - .041f * follow,
                                           -s * .12f * offer) * bone[Arm + j];
                }
                else
                {
                    // Only the pinna bends. The antler stays fixed to the
                    // brow. On the exposed side the fronds bend downwind.
                    float flick = Ease((phase - .68f - .042f * j) * 36) * Ease((.753f + .042f * j - phase) * 24);
                    bone[Ear + j] = Pivot(Pin(s), .082f * voice, s * (.27f - .45f * open) - .44f * glance,
                                          s * (.37f * open - .22f + .28f * flick)) * bone[Head];
                    float gust = Clamp(action.Wind * .012f, -.12f, .12f);
                    bone[Mantle + j] = Pivot(Shoulder(s), -.06f * follow, -.13f * head,
                                             s * (.079f * open + .071f * follow + .10f * offer) + gust) * bone[Chest];
                    // Pinch, draw a rush through, then relax the opposite
                    // wrist. A visitor interrupts work before an offering.
                    float work = (1 - watch) * (1 - offer);
                    float pinch = Ease((phase - .096f) * 8) * Ease((.57f - phase) * 7) * work;
                    float draw = Ease((phase - .41f) * 9) * Ease((.92f - phase) * 7) * work;
                    bone[Arm + j] = Pivot(Shoulder(s), -.34f * offer - .041f * open, 0,
                                          s * (.027f * watch + .042f * draw)) * bone[Chest];
                    bone[Elbow + j] = Pivot(Crook(s), -.12f * offer + .029f * follow + s * (.096f * pinch - .071f * draw),
                                           -s * .084f * offer) * bone[Arm + j];
                    bone[Hand + j] = Pivot(Wrist(s), .23f * offer + .22f * pinch, s * .21f * draw,
                                           s * .12f * offer) * bone[Elbow + j];
                    bone[Digit + j] = Pivot(P(s, .092f, .876f, .348f), -.31f * offer - .31f * pinch - .065f * follow) * bone[Hand + j];
                }
            }

            foreach (var span in spans)
            {
                M transform = bone[span.Joint];
                M direction = span.Joint == Breast ? bone[Chest] : transform;
                bool mixed = span.Weight > 0;
                if (mixed)
                {
                    transform = M.Lerp(transform, bone[span.Other], span.Weight);
                    direction = M.Lerp(direction, bone[span.Other], span.Weight);
                }
                for (int i = span.Begin; i < span.End; ++i)
                {
                    ref readonly var v = ref rest[i];
                    V n = V.TransformNormal(v.Normal, direction);
                    Frames[i] = new AnimalSkin.Frame
                    {
                        At = V.Transform(v.At, transform), Normal = mixed ? V.Normalize(n) : n
                    };
                }
            }
        }
    }
}

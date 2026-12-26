using System;
using System.Numerics;
using Labyrinth.Art;
using Labyrinth.Contracts;

namespace Labyrinth.Motion
{
    // A short ash staff keeps the line outboard of the pier. The free hand
    // pays out to the eye at its tip and draws in by the same route.
    public readonly struct Handline
    {
        public readonly LiftNet Net;
        public readonly float Hold, Draw;
        readonly float height;
        public bool Active => Hold > 0;
        public float Spread => Rules.Ease(Net.Extended * 2);
        internal Handline(in LiftNet net, float hold, float height)
        {
            this.height = height;
            Net = net;
            Hold = hold;
            // A haul ends at the chest. Pause there when the hoop is clear.
            float pulls = net.Angling ? MathF.Min(6, MathF.Round(net.Near.Distance(net.At) * 1.3f) + 2) : 5;
            Draw = .5f + .5f * MathF.Cos(2 * MathF.PI * (net.Paying * (net.Angling ? 1 : 3) + net.Hauling * pulls));
        }

        // At either end the rim comes into the usual carrying position.
        internal Vector3 Palm(int side, in BodyPose pose, float height)
        {
            var ahead = Point.Forward(pose.ChestYaw);
            Vector3 forward = new Vector3(ahead.X, 0, ahead.Z);
            Vector3 right = new Vector3(ahead.Z, 0, -ahead.X);
            var up = Vector3.UnitY;
            Vector3 closed = right * (side * WickerBasket.Palm / WickerBasket.Bearer)
                           + forward * .211f - up * .169f;
            Vector3 at = side > 0
                ? right * .074f + forward * (.289f + .017f * Draw) - up * (.112f - .035f * Draw)
                : right * -.064f + forward * (.298f - .137f * Draw) - up * (.075f + .076f * Draw);
            // Swing the cork out on a short underhand cast. The line runs
            // freely under the left thumb, then is gathered on the haul.
            if (Net.Angling && side > 0)
            {
                float toss = Rules.Ease((Net.Progress - .108f) / .052f) * (1 - Rules.Ease(Net.Paying * 1.7f));
                at += toss * (up * .105f - forward * .027f);
            }
            return pose.Chest + Vector3.Lerp(closed, at, Net.Extended) * height;
        }

        public Vector3 Rim(in BodyPose pose)
        {
            var closed = (pose.LeftArm.Hand + pose.RightArm.Hand) * .5f;
            if (Hold < 1)
            {
                var down = pose.RightArm.Hand + BodyMotion.XYZ(Point.Forward(pose.ChestYaw).Right) * .156f;
                closed = Vector3.Lerp(down, closed, Hold);
            }
            // The creel stays on the wrist while a float is out.
            var forward = BodyMotion.XYZ(Point.Forward(pose.ChestYaw));
            var aim = Net.Angling
                ? pose.LeftArm.Hand + (forward * .095f - Vector3.UnitY * .191f) * height
                : new Vector3(Net.At.X, Net.Rim(height), Net.At.Z);
            return Vector3.Lerp(closed, aim, Net.Extended);
        }

        public Vector3 Cork(in BodyPose pose)
        {
            var at = Net.Contact;
            var towards = new Vector3(at.X, Net.Rim(height), at.Z);
            return Vector3.Lerp(pose.LeftArm.Hand - Vector3.UnitY * .11f, towards, Net.Extended);
        }

        public Vector3 Eye(in BodyPose pose)
        {
            var hand = pose.RightArm.Hand;
            float aim = Net.Angling ? .048f + .10f * Rules.Ease(Net.Paying * 2) * (1 - Net.Hauling) : .048f;
            var tip = new Vector3(Net.At.X, hand.Y + aim * height, Net.At.Z);
            Vector3 delta = tip - hand;
            // Carry the short staff across the hoop on the return.
            var shut = -BodyMotion.XYZ(Point.Forward(pose.ChestYaw).Right);
            var along = Vector3.Normalize(Vector3.Lerp(shut, Vector3.Normalize(delta), Net.Extended));
            // Keep the bar rigid. Both grips close on the same span of
            // the rim that will support the catch.
            float length = 2 * WickerBasket.Palm * (height / WickerBasket.Bearer);
            var grip = Vector3.Lerp(pose.LeftArm.Hand - hand, along * length, Spread);
            return hand + (grip.LengthSquared() > 1e-6f ? Vector3.Normalize(grip) : along) * length;
        }
    }

    public sealed partial class BodyMotion
    {
        LiftNet overboard;
        float line;

        // A nearby call can interrupt the catch. Keep the line in hand
        // through the startled step and the walk back to the same place.
        void Fishing(in BodyInput input, float dt, bool cut)
        {
            if (input.Net.Active) overboard = input.Net;
            bool tied = !cut && line > 0 && overboard.Lowered > 0 &&
                        input.Position.Distance(overboard.Near) < 1.6f &&
                        (input.Alarm > 0 || input.Velocity.Squared > 0);
            bool holding = input.Net.Active || tied;
            if (cut || input.LoadKg > 0 || input.Life != Condition.Awake)
                line = input.Net.Active ? 1 : 0;
            else line = Rules.Clamp(line + (holding ? 3.5f : -4) * dt, 0, 1);
        }
    }
}

using System;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Motion;

namespace Labyrinth.Player
{
    // The shelf and the patch of ground at the fire are real supports.
    // Between them the parcel follows the palms, even on a steep trail.
    internal static class HuntScavenger
    {
        static float Height(Ware lot) => lot == Ware.Honey ? .095f : lot == Ware.Broth ? .12f : .079f;
        static float Half(Ware lot) => lot == Ware.Honey ? .085f : lot == Ware.Broth ? .106f : .139f;
        static Vector3 At(Point p, float y) => new Vector3(p.X, y, p.Z);
        public static void Observe(IIsland island, BodyMotion motion, RunPlan plan, RunState run, int index, float alpha,
                                   ref BodyInput body, short before = 0)
        {
            var f = run.Foes[index];
            var m = run.Minds[index];
            Point ahead = Point.Forward(body.Yaw);
            motion.Ground(island, body.Position, ahead, out body.Left, out body.Right);
            // The freight road crosses on planks. A trailing boot can
            // still be on the bank as the other one finds the deck.
            Block deck = island.Port.Bridge;
            if (body.Bottom + motion.Height > deck.Top)
            {
                if (deck.Contains(body.Left.At)) body.Left = new FootSupport(body.Left.At, deck.Top);
                if (deck.Contains(body.Right.At)) body.Right = new FootSupport(body.Right.At, deck.Top);
            }
            if (!f.Alive) return;
            if (m.Clock > 0)
                body.WalkCycle = Walking.Blend(before > 0 ? Walking.Unpack((byte)before) : .25f,
                                               Walking.Unpack((byte)m.Clock), alpha);
            body.Alarm = f.State == FoeState.Notice ? 1 : 0;
            if (Scavenger.OnGuard(f, m))
            {
                // The hound stays below eye level. Lower into a
                // cautious stance without losing the bearing of the store.
                float remaining = f.Timer + 1 - alpha;
                float ease = Rules.Ease(MathF.Min(remaining, Scavenger.Patience - remaining) / (Rules.Hz * .3f));
                body.Alarm = .55f * ease;
                body.Kneel = .31f * ease;
                body.Gaze = Point.Forward(f.Yaw);
                body.Pitch = -ease * MathF.Atan2(.85f * motion.Height - Foes.Card(FoeKind.Hound).AimHeight,
                                                 Scavenger.StandOff);
            }
            else if (f.State == FoeState.Notice) body.Gaze = m.Aim - body.Position;
            if (Scavenger.LookingBack(f, m))
            {
                // Turn the eyes before the feet come to rest. Never
                // follow a player who has fallen silent or gone unseen.
                body.Alarm = Rules.Ease((f.Timer + 1 - alpha) / Scavenger.Listen);
                if (f.Timer <= Scavenger.Listen + Rules.Hz / 3)
                    body.Gaze = m.Aim - body.Position;
            }
            if (f.State == FoeState.Stunned) body.Hurt = .9f;
            if (m.Phase == Scavenger.Rest)
            {
                int fire = plan.Supply.Fire;
                if (f.Target < 0 && run.Burning(fire))
                {
                    body.Pitch = -.49f;
                    body.Kneel = .61f;
                    body.Gaze = plan.Spots[fire].At - body.Position;
                }
                return;
            }
            Point point = body.Position + ahead * .36f;
            Vector3 center = At(point, body.Bottom + motion.Height * .605f);
            float left = f.Timer + 1 - alpha;
            Ware item = m.Loot;
            int site = m.Step < plan.Supply.Turns.Count ? plan.Supply.Turns[m.Step].Store : -1;
            if (f.State == FoeState.Rest && m.Phase == Scavenger.Seen && site >= 0)
            {
                var spot = plan.Spots[site];
                float t = Rules.Ease((Scavenger.Lift - left) / (Scavenger.Lift - 3));
                point = Scavenger.Counter(spot);
                body.Gaze = point - body.Position;
                body.Pitch = -.69f + t * .42f;
                if (!m.Laden)
                {
                    if (left < Scavenger.Lift || !Scavenger.Exposed(plan, run, site)) return;
                    item = spot.A.Ware;
                }
                center = Vector3.Lerp(At(point, spot.Y + Scavenger.TableY + Height(item)), center, t);
            }
            else if (m.Laden && f.State == FoeState.Rest && m.Phase == Scavenger.Home)
            {
                float t = Rules.Ease((Scavenger.Stow - left) / (Scavenger.Stow - Scavenger.Release - 3));
                point = body.Position + ahead * Scavenger.Drop;
                body.Pitch = -.77f;
                if (t > .04f) body.Kneel = .25f;
                center = Vector3.Lerp(center, At(point, island.Sample(point).Y + Height(item)), t);
            }
            else if (!m.Laden) return;
            Vector3 span = At(ahead.Right * Half(item), 0);
            body.Handles = new Handholds(center - span, center + span);
        }

        public static Matrix4x4 Held(in BodyPose pose, Ware ware) =>
            Matrix4x4.CreateRotationY(pose.ChestYaw) *
            Matrix4x4.CreateTranslation((pose.LeftArm.Hand + pose.RightArm.Hand) * .5f - Vector3.UnitY * Height(ware));
    }
}

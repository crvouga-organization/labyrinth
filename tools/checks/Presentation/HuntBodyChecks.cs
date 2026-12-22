using System;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Motion;
using Labyrinth.Player;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // What a hunt does to a body, from the bytes everybody already gets.
        static void CheckHuntBody()
        {
            var me = new Sailor { Online = true, Occupied = true, Life = Condition.Awake };
            var friend = new Sailor { Online = true, Occupied = true, Life = Condition.Awake, Position = new Point(0, 1.2f) };
            var v = new Vital();
            var seen = new HuntBody();
            BodyInput See(float dt = Rules.Seconds)
            {
                var input = new BodyInput(me.Position, 0, 0, default, default, default) { Life = me.Life };
                seen.Observe(new[] { me, friend, default, default }, 0, v, 1, dt, ref input);
                return input;
            }
            var whole = See();
            Require(whole.Hurt == 0 && whole.Blow.Squared == 0 && whole.Dodge == 0 && whole.Kneel == 0, "a whole sailor limps");
            v.Health--; v.Push = new Point(0, -3);
            See(); var struck = See();
            Require(struck.Blow.Z < -.2f && MathF.Abs(struck.Blow.X) < .001f, "a blow does not throw the body the way it pushes");
            for (int i = 0; i < 20; i++) struck = See();
            Require(struck.Blow.Squared == 0, "a blow never ends");
            v.Health = 1;
            Require(See().Hurt > .7f, "one heart left and no sign of it");
            v.Health = v.Most;
            for (int i = 0; i < 20; i++) See();
            Require(See().Hurt == 0 && See().Blow.Squared == 0, "mending looks like a blow");

            // One dodge goes over once and comes up standing.
            var body = new BodyMotion(BodyShape.For(0));
            var figure = new FigureRig(People, Outfit.Crew(People, 0).Body);
            v.Dash = new Point(0, 1); v.DodgeWait = RunRules.DodgeRest; v.Dodge = RunRules.DodgeTicks;
            float last = 0, low = 9, turned = 0;
            for (int i = 0; i < RunRules.DodgeRest; i++)
            {
                var input = See();
                Require(input.Dodge >= last || input.Dodge == 0, "a dodge runs backwards");
                Require(input.Dodge > 0 == i < HuntBody.Over, $"a dodge lasts {i} ticks");
                last = input.Dodge;
                var pose = body.Step(input, Rules.Seconds);
                figure.Solve(pose);
                low = MathF.Min(low, pose.Pelvis.Y);
                turned = MathF.Max(turned, pose.Tumble.Length());
                foreach (var joint in new[] { Joint.Head, Joint.Chest, Joint.FootL, Joint.FootR, Joint.Pelvis })
                {
                    float y = figure.Carry((int)joint, figure.Resting((int)joint)).Y;
                    Require(y > -.02f && y < 2, $"{joint} at {y:F2} m on tick {i} of a dodge");
                }
                v.DodgeWait--; if (v.Dodge > 0) v.Dodge--;
            }
            Require(low < .5f && turned > 5.5f && body.Step(See(), Rules.Seconds).Pelvis.Y > .8f, "a dodge does not go over and up again");

            // On one knee beside a friend, and only then.
            Require(See().Kneel == 0, "kneels to somebody who stands");
            friend.Life = Condition.Down;
            BodyPose knelt = default;
            float knee = 9;
            for (int i = 0; i < 40; i++)
            {
                var input = See();
                Require(input.Kneel > 0, "stands by while a friend bleeds");
                knelt = body.Step(input, Rules.Seconds);
                knee = MathF.Min(knelt.LeftFoot.Knee.Y, knelt.RightFoot.Knee.Y);
            }
            Require(knee < .22f && knee > .02f && knelt.LeftFoot.Planted && knelt.RightFoot.Planted &&
                    knelt.RightArm.Hand.Y < .6f && knelt.RightArm.Hand.Z > .3f, $"a knee at {knee:F2} m and hands at {knelt.RightArm.Hand}");
            friend.Position = new Point(0, -1.2f);
            Require(See().Kneel == 0, "kneels with a friend behind");
            Console.WriteLine($"A dodge turns once with the hips down to {low:F2} m, a knee rests at {knee:F2} m beside a friend");
        }
    }
}
